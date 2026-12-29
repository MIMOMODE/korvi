using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Korvi;

sealed partial class HttpTransfers
{
    static bool KeeperEndpoint(Uri uri)=>uri.Scheme=="https" && uri.Host=="filekeeper.net" &&
        uri.IsDefaultPort && uri.UserInfo=="" && uri.AbsolutePath=="/download" && uri.Fragment=="" &&
        (uri.Query=="" || Regex.IsMatch(uri.Query,@"^\?f=[A-Za-z0-9_=-]{1,128}\z"));
    internal static bool FileKeeperPage(Uri page)=>page.Scheme=="https" && page.IsDefaultPort &&
        page.Host=="filekeeper.net" && page.Query=="" && page.Fragment=="" && page.UserInfo=="" &&
        Regex.IsMatch(page.AbsolutePath,@"^/[A-Za-z0-9_-]{4,80}/[^/]+\.torrent\z",RegexOptions.IgnoreCase);

    internal static string DisplayName(string value)=>
        Regex.Replace(value.Normalize().Replace('_',' '),@"\s+"," ").Trim();

    // This is an HTML landing page even when its slug ends in .torrent.
    // Cookies and the signed CDN link are private to this one attempt.
    async Task<byte[]> FileKeeperMetadata(Uri page,CancellationToken ct){
        string expected=Uri.UnescapeDataString(page.Segments[^1]);
        Guard.Payload(expected);
        var signed=await KeeperLink(page,expected,ct);
        using var payload=await Get(signed,null,null,ct,allowRedirects:false);
        return await ReadBounded(payload,8*1024*1024,ct);
    }

    // Only a matching public mirror may replace a rejected archive. Never
    // derive a mirror URL from the game title or send browser cookies.
    internal static bool ArchiveMirror(Transfer file,out Uri? page){
        page=null;
        if(file.Torrent || file.UsesMediaTools || file.Captured || file.ExpectedFile!=null ||
           file.Sources.Length!=1 || !Uri.TryCreate(file.FileKeeper,UriKind.Absolute,out var u) ||
           u.Scheme!="https" || !u.IsDefaultPort || u.UserInfo!="" || u.Host!="filekeeper.net" ||
           u.Query!="" || u.Fragment!="" || !Regex.IsMatch(u.AbsolutePath,@"^/[\w-]{4,80}/[^/]+\z") ||
           Uri.UnescapeDataString(u.Segments[^1]).Normalize()!=file.Name.Normalize() ||
           !Regex.IsMatch(file.Name,@"\.(rar|bin|zip|7z|iso|\d{3})\z",RegexOptions.IgnoreCase))return false;
        var source=new Uri(file.Sources[0]);
        var host=source.Host;
        if(host!="fuckingfast.co" && !host.EndsWith(".fuckingfast.co",StringComparison.Ordinal) &&
           !host.EndsWith(".datanodes.to",StringComparison.Ordinal) &&
           !host.EndsWith(".datanodes.net",StringComparison.Ordinal) && !DataNodesTunnel(source))return false;
        page=u;
        return true;
    }
    readonly SemaphoreSlim keeperGate=new(1,1);
    DateTime keeperRetry;
    internal async Task<Uri?> ArchiveLink(Uri page,string expected,CancellationToken ct){
        await keeperGate.WaitAsync(ct);
        try{
            if(DateTime.UtcNow<keeperRetry)return null;
            using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(120));
            return await KeeperLink(page,expected,deadline.Token);
        }catch(RetryAfterException limit){
            keeperRetry=limit.Until;
            return null;
        }catch(Exception e) when(!ct.IsCancellationRequested && e is InvalidDataException or HttpRequestException or
              OperationCanceledException or IOException or CookieException or FormatException or RegexMatchTimeoutException){
            // Do not consume the original retry budget on a gated mirror.
            if(e is not HttpRequestException{StatusCode:HttpStatusCode.NotFound or HttpStatusCode.Gone})
                keeperRetry=DateTime.UtcNow.AddMinutes(1);
            return null;
        }finally{keeperGate.Release();}
    }

    async Task<Uri> KeeperLink(Uri page,string expected,CancellationToken ct){
        var jar=new CookieContainer();
        async Task<HttpResponseMessage> Send(Uri target,HttpContent? form=null){
            using var request=new HttpRequestMessage(form==null?HttpMethod.Get:HttpMethod.Post,target){Content=form};
            var cookie=jar.GetCookieHeader(target);
            if(cookie.Length>0)request.Headers.Add("Cookie",cookie);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            var res=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);
            try{
                if((int)res.StatusCode is 429 or 503){
                    var retry=res.Headers.RetryAfter;
                    throw new RetryAfterException(res.StatusCode,retry?.Date?.UtcDateTime ??
                        DateTime.UtcNow.Add(retry?.Delta??TimeSpan.FromMinutes(1)));
                }
                if(!res.IsSuccessStatusCode && (int)res.StatusCode is not (301 or 302 or 303 or 307 or 308))
                    res.EnsureSuccessStatusCode();
                if(res.Headers.TryGetValues("Set-Cookie",out var values))
                    foreach(var value in values)jar.SetCookies(target,value);
                return res;
            }catch{res.Dispose();throw;}
        }
        Uri endpoint;
        using(var first=await Send(page)){
            if((int)first.StatusCode is not (301 or 302 or 303 or 307 or 308) ||
               first.Headers.Location is not Uri loc || !KeeperEndpoint(endpoint=new Uri(page,loc)))
                throw new InvalidDataException("FileKeeper did not return the expected download page");
        }
        string html;
        using(var response=await Send(endpoint)){
            response.EnsureSuccessStatusCode();
            if(response.Content.Headers.ContentType?.MediaType!="text/html")
                throw new InvalidDataException("Unexpected FileKeeper page");
            html=Encoding.UTF8.GetString(await ReadBounded(response,1800000,ct));
        }
        var (seconds,fields)=FreeForm(html,page.Segments[1].TrimEnd('/'),expected);
        await Task.Delay(TimeSpan.FromMilliseconds(seconds*1000+300),ct);
        using var result=await Send(endpoint,new FormUrlEncodedContent(fields));
        if((int)result.StatusCode is not (302 or 303) || result.Headers.Location is not {IsAbsoluteUri:true} signed ||
           signed.Scheme!="https" || !signed.IsDefaultPort || signed.UserInfo!="" || signed.Fragment!="" ||
           !Regex.IsMatch(signed.Host,@"^edge[0-9]+\.fetchio\.cc\z") ||
           !Regex.IsMatch(signed.AbsolutePath,@"^/f/[^/]+\z") || !Regex.IsMatch(signed.Query,@"[?&]sig=[^&]+"))
            throw new InvalidDataException("FileKeeper did not release a signed file link");
        // Do not forward the FileKeeper cookie or follow a CDN redirect.
        return Guard.Web(signed.AbsoluteUri);
    }

    internal static (int Seconds,Dictionary<string,string> Fields) FreeForm(string html,string code,string expected){
        const RegexOptions options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
        var limit=TimeSpan.FromMilliseconds(350);
        var forms=Regex.Matches(html,@"<div\b[^>]{0,4096}\sid\s*=\s*[""']download-countdown[""'][^>]{0,4096}>",options,limit);
        if(forms.Count!=1)throw new InvalidDataException("FileKeeper requires verification or the file is unavailable");
        var data=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        foreach(Match attr in Regex.Matches(forms[0].Value,@"\sdata-([\w-]+)\s*=\s*([""'])(.*?)\2",options,limit)){
            if(!data.TryAdd(attr.Groups[1].Value,WebUtility.HtmlDecode(attr.Groups[3].Value)))
                throw new InvalidDataException("Duplicate FileKeeper field");
        }
        string Field(string name)=>data.GetValueOrDefault(name,"");
        if(Field("has-captcha")!="false" || Field("has-password")!="false")
            throw new InvalidDataException("FileKeeper requires verification");
        var headings=Regex.Matches(html,@"<h[123]\b[^>]{0,512}>([\s\S]{0,2048}?)</h[123]>",options,limit);
        // Torrent page slugs can replace spaces with underscores. Archive
        // volumes must match the full filename, just as in the browser.
        bool named=headings.Cast<Match>().Any(m=>{
            var caption=WebUtility.HtmlDecode(Regex.Replace(m.Groups[1].Value,@"<[^>]*>","")).Trim();
            return expected.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase)
                ? DisplayName(caption)==DisplayName(expected) : caption.Normalize()==expected.Normalize();
        });
        if(!named || Field("code")!=code || !int.TryParse(Field("countdown"),out var seconds) || seconds is <1 or >300)
            throw new InvalidDataException("FileKeeper details do not match the requested file");
        var values=new Dictionary<string,string>{
            ["op"]="download2",["id"]=code,["rand"]=Field("rand"),["referer"]=Field("referer"),
            ["method_free"]=Field("method"),["down_direct"]="1"
        };
        if(Field("dl-token") is {Length:>0} token)values["dl_token"]=token;
        return (seconds,values);
    }
}
