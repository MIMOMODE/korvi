#if DEBUG
using MonoTorrent;
using MonoTorrent.BEncoding;
using MonoTorrent.Client;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
namespace Korvi;

static partial class Checks
{
    const string Page="""<div data-links='[{"file_name":"Example.v1-OFME.rar","direct_link":"https://pixeldrain.com/u/Abc123De","is_dangerous":false},{"file_name":"demo.rar","direct_link":"https://pixeldrain.com/u/Abc123Df","is_dangerous":false}]'></div>""";
    sealed class MirrorPeer(byte[] game,byte[] repair):HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage message,CancellationToken ct){
            Requests++;
            var link=message.RequestUri!.AbsoluteUri;
            if(link=="https://hosters.online-fix.me:2053/Example")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(Page,System.Text.Encoding.UTF8,"text/html")});
            var bytes=link switch{
                "https://pixeldrain.com/api/file/Abc123De"=>game,
                "https://pixeldrain.com/api/file/Abc123Df"=>repair,
                _=>throw new InvalidDataException("Unexpected mirror link")
            };
            var range=message.Headers.Range!.Ranges.Single();
            int start=(int)range.From!.Value,end=(int)range.To!.Value;
            var response=new HttpResponseMessage(HttpStatusCode.PartialContent){Content=new ByteArrayContent(bytes,start,end-start+1)};
            response.Content.Headers.ContentRange=new ContentRangeHeaderValue(start,end,bytes.Length);
            response.Content.Headers.ContentType=new MediaTypeHeaderValue("application/octet-stream");
            return Task.FromResult(response);
        }
    }
    static async Task MirrorTests(string root){
        var node="https://node42.datanodes.to:8443/d/"+new string('A',72)+"/Sample%201.zip";
        Expect(Guard.Web(node).Port==8443,"Recognize a named DataNodes archive on its HTTPS port");
        foreach(var bad in new[]{node.Replace("8443","8444"),node.Replace("node42","other"),
            node.Replace(".to:",".to.example:"),node.Replace("/d/","/other/"),node.Replace("https:","http:"),
            node.Replace("node42","user@node42"),node+"?next=1",node+"#anchor",node.Replace("%20","%2F"),
            node.Replace(".zip",".exe"),node.Replace("/d/A","/d/")})
            await Reject(()=>Task.Run(()=>Guard.Web(bad)),"Refuse alternate ports, hosts and unsafe DataNodes paths");
        byte[] game=RandomNumberGenerator.GetBytes(111111),repair=RandomNumberGenerator.GetBytes(34567);
        var sizes=new Dictionary<string,long>{{"Example.v1-OFME.rar",game.Length},{"demo.rar",repair.Length}};
        Expect(HttpTransfers.MirrorLinks(Page,sizes).Count==2,"Match every Online-Fix mirror member exactly");
        foreach(var bad in new[]{Page.Replace("false","true"),Page.Replace("Abc123Df","Abc123De"),
            Page.Replace("v1-OFME","v2-OFME"),Page.Replace("pixeldrain.com/","pixeldrain.com.example/"),
            Page+Page.Replace("Abc123Df","Abc123Dd")})
            await Reject(()=>Task.Run(()=>HttpTransfers.MirrorLinks(bad,sizes)),"Reject incomplete, mismatched or dangerous mirrors");
        var files=new BEncodedList{
            new BEncodedDictionary{["length"]=new BEncodedNumber(game.Length),["path"]=new BEncodedList{new BEncodedString("Example.v1-OFME.rar")}},
            new BEncodedDictionary{["length"]=new BEncodedNumber(repair.Length),["path"]=new BEncodedList{new BEncodedString("Fix Repair"),new BEncodedString("demo.rar")}}
        };
        var hashes=game.Concat(repair).Chunk(32768).SelectMany(b=>SHA1.HashData(b)).ToArray();
        var info=new BEncodedDictionary{["name"]=new BEncodedString("Example"),["files"]=files,
            ["piece length"]=new BEncodedNumber(32768),["pieces"]=new BEncodedString(hashes)};
        var torrent=Torrent.Load(new BEncodedDictionary{["info"]=info}.Encode());
        var job=new Transfer{Torrent=true,AutomaticArticle="https://online-fix.me/games/test/12-example.html",Title="Example",
            Sources=["https://uploads.online-fix.me:2053/torrents/Example/Example.v1-OFME.torrent"]};
        var fixture=new MirrorPeer(game,repair);
        using var http=new HttpTransfers(()=>0,fixture);
        using var timer=new CancellationTokenSource(TimeSpan.FromSeconds(14));
        using var lease=http.AttachMirror(job,torrent,timer.Token);
        Expect(lease!=null && fixture.Requests==0,"Mirror discovery waits until a web seed is needed");
        using var engine=new ClientEngine(Torrents.OfflineSettings(Path.Combine(root,"mirror-store"),0),http.TorrentClients());
        string dest=Path.Combine(root,"mirror-output");
        var manager=await engine.AddAsync(torrent,dest);
        await manager.StartAsync();
        try{
            while(!manager.Complete && !timer.IsCancellationRequested)await Task.Delay(100);
            if(!manager.Complete)throw new Exception($"Mirror timed out in {manager.State} requests={fixture.Requests}, progress={manager.Progress}, hash fails={manager.HashFails}, peers={manager.OpenConnections}");
            Expect(manager.HashFails==0 && fixture.Requests>=3,"Use a verified mirror when no swarm peers are available");
        }finally{await manager.StopAsync(TimeSpan.FromSeconds(1));await engine.RemoveAsync(manager);}
        Expect(File.ReadAllBytes(Path.Combine(dest,"Example","Example.v1-OFME.rar")).SequenceEqual(game) &&
            File.ReadAllBytes(Path.Combine(dest,"Example","Fix Repair","demo.rar")).SequenceEqual(repair),
            "Check game and repair bytes including a piece crossing two mirror files");
    }
}
#endif
