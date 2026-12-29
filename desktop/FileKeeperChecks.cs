#if DEBUG
using System.Net;
using System.Text;

namespace Korvi;

static partial class Checks
{
    const string KeeperHtml="""
        <h2><span>Game 19 (Update 4) - [DODI Repack].torrent</span></h2>
        <div id="download-countdown" data-has-captcha="false" data-has-password="false"
         data-code="abcdefgh1234" data-countdown="1" data-rand="abc&amp;def" data-method="Free download"></div>
        """;
    const string KeeperSource="https://filekeeper.net/abcdefgh1234/Game_19_(Update_4)_-_[DODI_Repack].torrent";

    sealed class KeeperHandler:HttpMessageHandler
    {
        public int Calls;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
            var url=req.RequestUri!;
            static HttpResponseMessage Redirect(string location){
                var r=new HttpResponseMessage(HttpStatusCode.Found);
                r.Headers.Location=new Uri(location);
                return r;
            }
            Calls++;
            if(Calls==1 && url.AbsoluteUri==KeeperSource){
                var r=Redirect("https://filekeeper.net/download");
                r.Headers.Add("Set-Cookie","test=onlyhere; Secure; Path=/");
                return r;
            }
            if(url.AbsoluteUri=="https://filekeeper.net/download" &&
               req.Headers.GetValues("Cookie").Single()=="test=onlyhere"){
                if(Calls==2 && req.Method==HttpMethod.Get)
                    return new(HttpStatusCode.OK){Content=new StringContent(KeeperHtml,Encoding.UTF8,"text/html")};
                if(Calls==3 && req.Method==HttpMethod.Post &&
                    (await req.Content!.ReadAsStringAsync(token)).Contains("rand=abc%26def"))
                    return Redirect("https://edge01.fetchio.cc/f/test?sig=local");
            }
            if(Calls==4 && url.Host=="edge01.fetchio.cc" && !req.Headers.Contains("Cookie"))
                return new(HttpStatusCode.OK){Content=new ByteArrayContent("metadata"u8.ToArray())};
            throw new InvalidDataException("Unexpected FileKeeper request");
        }
    }

    static async Task KeeperTests(string root){
        var handler=new KeeperHandler();
        using var http=new HttpTransfers(()=>0,handler);
        var result=await http.Metadata(KeeperSource,CancellationToken.None);
        Expect(handler.Calls==4 && result.SequenceEqual("metadata"u8.ToArray()),
            "FileKeeper uses an isolated session and keeps the cookie off the CDN");
        await ArchiveFallback(root);
        await Reject(()=>Task.Run(()=>HttpTransfers.FreeForm(
            KeeperHtml.Replace("Game 19 (Update 4) - [DODI Repack].torrent","Game 19.part01.rar"),
            "abcdefgh1234","Game_19.part01.rar")),"Require the exact archive volume even for a matching FileKeeper code");
        var expected=new Uri(KeeperSource).Segments[^1];
        foreach(string invalid in new[]{KeeperHtml.Replace("Game 19","Game 20"),KeeperHtml.Replace("false","true"),
            KeeperHtml.Replace("abcdefgh1234","other"),KeeperHtml.Replace("countdown=\"1","countdown=\"301"),KeeperHtml+KeeperHtml})
            await Reject(()=>Task.Run(()=>HttpTransfers.FreeForm(invalid,"abcdefgh1234",expected)),
                "Reject mismatched or gated FileKeeper page");
        var pack=new RepackSelection(289L*(1L<<30)/10,45L<<30,["english.doi","dutch.doi","polish.doi"],true);
        (string Path,long Length)[] subset=[("Setup.exe",5428416),("data1.doi",30013992818),
            ("Dutch.doi",1114236248),("English.doi",3337652893)];
        pack.Check(subset);
        Expect(true,"Audio choices allow a subset matching a truncated size");
        await Reject(()=>Task.Run(()=>pack.Check(subset.Append(("Unexpected.doi",512L)))),"Reject unadvertised voice");
        await Reject(()=>Task.Run(()=>pack.Check(subset.SkipLast(1))),"Reject missing English voice");
        await Reject(()=>Task.Run(()=>(pack with {AudioOnly=false}).Check(subset)),"Explicit filenames remain mandatory");
    }

    sealed class MirrorTestPeer:HttpMessageHandler {
        public int Primary,Forms,Downloads;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            var url=request.RequestUri!;
            static HttpResponseMessage Found(string location){
                var message=new HttpResponseMessage(HttpStatusCode.Found);
                message.Headers.Location=new Uri(location);
                return message;
            }
            if(url.Host=="dl.fuckingfast.co"){
                Primary++;
                return new(HttpStatusCode.Forbidden);
            }
            if(url.Host=="cdn.datanodes.to"){
                Primary++;
                return new(HttpStatusCode.OK){Content=new StringContent("<html>login</html>",Encoding.UTF8,"text/html")};
            }
            if(url.Host=="filekeeper.net" && url.AbsolutePath=="/abcdefgh1234/Game.part01.rar")
                return Found("https://filekeeper.net/download?f=example_key");
            if(url.AbsoluteUri=="https://filekeeper.net/download?f=example_key"){
                if(request.Method==HttpMethod.Get)
                    return new(HttpStatusCode.OK){Content=new StringContent(
                        KeeperHtml.Replace("Game 19 (Update 4) - [DODI Repack].torrent","Game.part01.rar")
                            .Replace("data-countdown=","data-dl-token=\"token+xyz\" data-countdown="),Encoding.UTF8,"text/html")};
                if(request.Method==HttpMethod.Post && (await request.Content!.ReadAsStringAsync(ct)).Contains("dl_token=token%2Bxyz")){
                    Forms++;
                    return Found("https://edge02.fetchio.cc/f/test?sig=fixture");
                }
            }
            if(url.Host=="edge02.fetchio.cc" && !request.Headers.Contains("Cookie")){
                Downloads++;
                return new(HttpStatusCode.OK){Content=new ByteArrayContent("data"u8.ToArray())};
            }
            throw new Exception("Unexpected mirror request");
        }
    }
    static async Task ArchiveFallback(string root){
        var home=Path.Combine(root,"archive-fallback");
        var peer=new MirrorTestPeer();
        using var manager=new Manager(Path.Combine(home,"data"),Path.Combine(home,"downloads"),peer);
        const string fk="https://filekeeper.net/abcdefgh1234/Game.part01.rar";
        foreach(var url in new[]{"https://dl.fuckingfast.co/dl/demo","https://cdn.datanodes.to/d/demo"}){
            var file=new Transfer{Name="Game.part02.rar",FileKeeper=fk,Sources=[url]};
            Expect(!HttpTransfers.ArchiveMirror(file,out _),"Reject the wrong part before a mirror request");
            manager.Add(Guid.NewGuid().ToString(),"Test",[new("Game.part01.rar",[url],FileKeeper:fk)]);
            manager.Tick();await Wait(manager);
        }
        Expect(peer.Primary==2 && peer.Forms==2 && peer.Downloads==2 &&
            manager.List().All(t=>t.State=="Complete" && t.Bytes==4 && t.Sources.Length==1 && t.RetryCount==0),
            "403 and HTML both recover the exact volume via FileKeeper through its keyed form");
    }
}
#endif
