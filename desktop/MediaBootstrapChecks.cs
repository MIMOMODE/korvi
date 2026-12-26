#if DEBUG
using System.Net;
using System.Security.Cryptography;
namespace Korvi;

static class MediaBootstrapChecks
{
    sealed class Stub(Func<int,HttpRequestMessage,HttpResponseMessage> reply):HttpMessageHandler
    {
        internal int Calls;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(reply(++Calls,r));
        }
    }

    internal static async Task Run(string root,Action<bool,string> expect){
        var home=Directory.CreateDirectory(Path.Combine(root,"automatic-tools")).FullName;
        expect(SetupPackage.SilentTargets(home,null).SequenceEqual([SetupBrowser.Chrome]) &&
            SetupPackage.SilentTargets(home,"zen").SequenceEqual([SetupBrowser.Zen]) &&
            SetupPackage.SilentTargets(home,"1").Length==0,"Silent setup accepts named browsers only and defaults to Chrome");
        foreach(var browser in new[]{SetupBrowser.Brave,SetupBrowser.Firefox})
            File.WriteAllText(Path.Combine(home,browser.Guide()),"");
        expect(SetupPackage.SilentTargets(home,null).SequenceEqual([SetupBrowser.Firefox,SetupBrowser.Brave]),
            "Unattended upgrades preserve installed browser choices");
        const string trusted="https://github.com/yt-dlp/yt-dlp/releases/download/test/example.exe";
        foreach(string url in new[]{"http://github.com/a","https://user@github.com/a","https://github.com:8443/a",
            "https://github.com.evil.test/a","https://127.0.0.1/a","https://example.org/video.mp4"})
            expect(!MediaBootstrap.Allowed(new Uri(url)),"Media setup refuses unauthorized origins");
        var bytes="synthetic data"u8.ToArray();
        var pin=Convert.ToHexString(SHA256.HashData(bytes));
        var artifact=new MediaBootstrap.Artifact("Fixture",bytes.Length,pin,[trusted],[]);
        int idx=0;
        foreach(var bad in new[]{bytes[..^1],bytes.Append((byte)1).ToArray(),bytes.Reverse().ToArray()}){
            var name=Path.Combine(home,"wrong"+(++idx));
            try{
                await MediaBootstrap.CopyVerified(new MemoryStream(bad),name,bytes.Length,pin,default);
                throw new Exception("Untrusted material accepted");
            }catch(InvalidDataException){expect(true,"Media setup rejects a wrong length or digest");}
        }
        static HttpResponseMessage Redirect(string destination)=>new(HttpStatusCode.Redirect){Headers={Location=new Uri(destination)}};
        var ok=new Stub((n,_)=>n==1?Redirect("https://release-assets.githubusercontent.com/test"):
            new(HttpStatusCode.OK){Content=new ByteArrayContent(bytes)});
        using(var client=new HttpClient(ok)){
            var name=Path.Combine(home,"sample");
            await MediaBootstrap.Download(client,artifact,name,null,default);
            expect(ok.Calls==2 && File.ReadAllBytes(name).SequenceEqual(bytes),"Pinned bytes survive an approved HTTPS redirect");
        }
        string tools=Path.Combine(home,"tools");
        var snapshot=new MediaPack(Path.Combine(tools,"pack-"+Guid.NewGuid().ToString("N")),null,null);
        await MediaTools.Activate(home,snapshot,default);
        var wrong=new Stub((_,request)=>request.RequestUri!.Host=="unexpected.test"
            ?throw new Exception("Untrusted redirect followed"):Redirect("https://unexpected.test/file"));
        using(var client=new HttpClient(wrong)){
            try{
                await MediaBootstrap.EnsureAt(home,client,null,default);
                throw new Exception("Wrong redirect succeeded");
            }catch(MediaError e){
                expect(wrong.Calls==3 && !e.Message.Contains("unexpected.test") && MediaTools.ManagedSelection(home)==snapshot &&
                    !Directory.EnumerateDirectories(tools).Any(),"Untrusted redirects never activate programs, leak URLs or disturb prior settings");
            }
        }
        using var cancel=new CancellationTokenSource();
        var aborted=new Stub((_,_)=>{cancel.Cancel();throw new OperationCanceledException(cancel.Token);});
        using(var client=new HttpClient(aborted)){
            try{
                await MediaBootstrap.EnsureAt(home,client,null,cancel.Token);
                throw new Exception("Cancellation ignored");
            }catch(OperationCanceledException){
                expect(aborted.Calls==1 && !Directory.EnumerateDirectories(tools).Any() && MediaTools.ManagedSelection(home)==snapshot,
                    "Cancellation leaves no partial media deployment or new active selection");
            }
        }
        using var locked=new FileStream(Path.Combine(tools,"setup.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        using(var client=new HttpClient(new Stub((_,_)=>throw new Exception("Lock bypassed")))){
            try{
                await MediaBootstrap.EnsureAt(home,client,null,default);
                throw new Exception("Concurrent setup");
            }catch(MediaError e){expect(e.Message.Contains("Another Korvi"),"Concurrent media setup cannot publish a second selection");}
        }
    }
}
#endif
