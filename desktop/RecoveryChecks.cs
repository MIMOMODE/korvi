#if DEBUG
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;

namespace Korvi;

static partial class Checks
{
    sealed class RetryPeer(Func<HttpRequestMessage,int,HttpResponseMessage> respond):HttpMessageHandler
    {
        public int Requests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(respond(request,Interlocked.Increment(ref Requests)));
        }
    }

    sealed class DroppedBody(byte[] data):MemoryStream(data)
    {
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken ct=default){
            if(Position!=0)throw new IOException("Simulated network reset");
            return base.ReadAsync(buffer[..Math.Min(buffer.Length,2048)],ct);
        }
    }

    static async Task RangeRecovery(string root,byte[] data){
        const int start=HttpTransfers.FirstBlock;
        int tails=0;
        var peer=new RetryPeer((request,_)=>{
            var r=request.Headers.Range!.Ranges.Single();
            int from=(int)r.From!.Value,to=(int)Math.Min(data.Length-1,r.To??long.MaxValue);
            if(from==start && Interlocked.Increment(ref tails)==1)return new(HttpStatusCode.ServiceUnavailable);
            var response=new HttpResponseMessage(HttpStatusCode.PartialContent){
                Content=new ByteArrayContent(data,from,to-from+1)
            };
            response.Content.Headers.ContentRange=new(from,to,data.Length);
            return response;
        });
        var digest=Convert.ToHexString(SHA256.HashData(data));
        using var app=new Manager(Path.Combine(root,"range-retry"),root,peer);
        app.Configure(new(){Mode=DownloadMode.FullSpeed});
        app.Add(Guid.NewGuid().ToString(),"Range retry",[new("part.rar",["https://mirror.test/file"],digest)]);
        var file=app.List().Single();
        app.Tick();await Wait(app);
        Expect(file.State=="Waiting" && file.DirectRanges && file.Streams==0 &&
            File.Exists(Path.Combine(app.Folder(file),".fg-"+file.Id+".partial.ranges")),
            "A failed Full speed stream releases workers and checkpoints its ranges");
        file.RetryAt=DateTime.UtcNow.AddSeconds(-1);app.Tick();await Wait(app);
        Expect(file.State=="Complete" && tails==2 && file.Bytes==data.Length &&
            await HttpTransfers.VerifyFile(Path.Combine(app.Folder(file),file.Name),digest,default),
            "Automatic retry after a failed parallel stream produces the expected file");
    }

    static async Task RecoveryTests(string root){
        const string original="https://mirror.test/part",page="https://fuckingfast.co/part1";
        string folder=Path.Combine(root,"recovery");
        Manager Open(string key,HttpMessageHandler handler)=>new(Path.Combine(root,"retry-"+key),folder,handler);
        static string Id()=>Guid.NewGuid().ToString();
        static JsonElement Poll(Manager app)=>JsonSerializer.SerializeToElement(
            Bridge.TestDispatch(app,JsonSerializer.SerializeToElement(new{type="poll"})),Store.Json);
        static HttpResponseMessage Ok()=>new(HttpStatusCode.OK){Content=new ByteArrayContent("good data"u8.ToArray())};
        static void Due(Transfer file)=>file.RetryAt=DateTime.UtcNow.AddSeconds(-1);

        string tunnel="https://tunnel5.dlproxy.uk/download/"+new string('t',448)+"?sig="+new string('s',43);
        const string nodePage="https://datanodes.to/abcd1234/part.rar";
        Expect(HttpTransfers.DataNodesTunnel(new Uri(tunnel)) &&
            !HttpTransfers.DataNodesTunnel(new Uri(tunnel.Replace(".uk/",".uk.example/"))) &&
            !HttpTransfers.DataNodesTunnel(new Uri(tunnel.Replace("?sig=","?redirect="))) &&
            !HttpTransfers.DataNodesTunnel(new Uri(tunnel.Replace("tunnel5","other"))),
            "Only the numbered, signed DataNodes download endpoint gets tunnel handling");
        var tunnelPeer=new RetryPeer((request,i)=>{
            if(request.Headers.Range!=null || request.RequestUri?.AbsoluteUri!=tunnel)
                throw new Exception("Unexpected segmented or mirror request");
            if(i==1){
                var busy=new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
                busy.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromSeconds(5));
                return busy;
            }
            return Ok();
        });
        using(var app=Open("dataNodesTunnel",tunnelPeer)){
            app.Configure(new(){Mode=DownloadMode.FullSpeed});
            app.Add(Id(),"DataNodes",[new("part.rar",[tunnel],DataNodes:nodePage)]);
            var file=app.List().Single();
            var start=DateTime.UtcNow;
            app.Tick();await Wait(app);
            Expect(file.State=="Waiting" && file.RetryAt>=start.AddSeconds(5) && tunnelPeer.Requests==1,
                "The tunnel observes Retry-After without submitting another range or mirror");
            // The next instance gets a fresh HTTP budget. Its saved deadline
            // is advanced below to exercise the retry without a real delay.
        }
        using(var app=Open("dataNodesTunnel",tunnelPeer)){
            var file=app.List().Single();
            Due(file);app.Tick();await Wait(app);
            Expect(file.State=="Complete" && file.Bytes==9 && tunnelPeer.Requests==2 &&
                File.ReadAllText(Path.Combine(app.Folder(file),file.Name))=="good data",
                "A signed DataNodes transfer starts with an ordinary GET even in Full Speed");
        }

        foreach(var code in new[]{HttpStatusCode.RequestedRangeNotSatisfiable,HttpStatusCode.PartialContent}){
            var ranged=new RetryPeer((request,i)=>{
                if(i==1 && request.Headers.Range!=null){
                    var refused=new HttpResponseMessage(code){Content=new ByteArrayContent([1,2])};
                    if(code==HttpStatusCode.PartialContent)refused.Content.Headers.ContentRange=new ContentRangeHeaderValue(1,2,8);
                    return refused;
                }
                if(i==2 && request.Headers.Range==null)return Ok();
                throw new Exception("Unexpected plain GET fallback");
            });
            using var app=Open("plain-"+code,ranged);
            app.Add(Id(),"Archive",[new("part.rar",[original],Page:page)]);
            app.Tick();await Wait(app);
            var file=app.List().Single();
            Expect(file.State=="Complete" && file.Bytes==9 && ranged.Requests==2 &&
                File.ReadAllText(Path.Combine(app.Folder(file),file.Name))=="good data",
                $"Clean single GET after {code} writes no rejected range bytes");
        }

        var refusedHost=new RetryPeer((_,_)=>new(HttpStatusCode.Forbidden));
        using(var app=Open("refreshbacklog",refusedHost)){
            app.Configure(new(){Simultaneous=12});
            var inputs=Enumerable.Range(1,150).Select(n=>new Input($"batch.part{n:000}.rar",
                [$"https://dl.fuckingfast.co/dl/fixture-{n}"],Page:page)).ToArray();
            app.Add(Id(),"Queue",inputs);
            for(int i=0;i<13;i++){app.Tick();await Wait(app);}
            var items=app.List().OrderBy(t=>t.RetryAt).ToArray();
            var requests=Poll(app).GetProperty("renew");
            Expect(requests.GetArrayLength()==6 && requests[0].GetProperty("failedHost").GetString()=="FuckingFast" &&
                !requests.GetRawText().Contains("fixture-") && items.All(t=>t.State=="Refresh" && t.RetryCount==1),
                "A 150-file refusal identifies the provider without leaking signed URLs");
            foreach(var file in items)file.RetryAt=DateTime.UtcNow.AddMinutes(-4);
            foreach(var file in items.Take(6))app.Control(file.Id,"renew","https://mirror.test/next");
            app.Tick();await Wait(app);
            Expect(items.Skip(6).All(t=>t.State=="Refresh" && t.RetryCount==1) && refusedHost.Requests==156,
                "Unserved volumes do not spend retry attempts behind the first browser checks");
            Expect(Poll(app).GetProperty("renew")[0].GetProperty("id").GetString()==items[6].Id,
                "Newly rejected sources go behind files still waiting for a mirror");
        }

        var data=RandomNumberGenerator.GetBytes(16384);
        var digest=Convert.ToHexString(SHA256.HashData(data));
        var offsets=new List<long>();
        int sibling=0;
        HttpResponseMessage Serve(HttpRequestMessage request,int attempt){
            if(request.RequestUri!.Host=="sibling.test"){sibling++;return Ok();}
            var range=request.Headers.Range!.Ranges.Single();
            int start=(int)range.From!.Value,end=(int)Math.Min(range.To??long.MaxValue,data.Length-1);
            offsets.Add(start);
            var reply=new HttpResponseMessage(HttpStatusCode.PartialContent){
                Content=offsets.Count==1?new StreamContent(new DroppedBody(data)):new ByteArrayContent(data,start,end-start+1)
            };
            reply.Headers.ETag=new("\"stable\"");
            reply.Content.Headers.ContentRange=new(start,end,data.Length);
            return reply;
        }
        var alerts=new List<string>();
        DateTime deadline;
        using(var app=Open("resume",new RetryPeer(Serve))){
            app.Notify+=(title,_)=>alerts.Add(title);
            app.Configure(new(){Simultaneous=1});
            app.Add(Id(),"Multipart",[new("game.part01.rar",[original],Page:page),new("game.part02.rar",["https://sibling.test/file"])]);
            app.Tick();await Wait(app);
            var file=app.List()[0];
            deadline=file.RetryAt;
            Expect(file.State=="Waiting" && !file.Busy && file.Bytes==2048 && file.RetryCount==1 &&
                deadline>DateTime.UtcNow && alerts.Count==0,"Dropped HTTP body releases its slot without a failure alert");
            var poll=Poll(app);
            Expect(poll.GetProperty("pending").GetBoolean() && !poll.GetProperty("busy").GetBoolean() &&
                poll.GetProperty("progress")[0].GetProperty("state").GetString()=="Waiting","Retry keeps the extension polling while no file is active");
            app.Tick();await Wait(app);
            Expect(sibling==1 && app.List()[1].State=="Complete" && offsets.Count==1,"A healthy part proceeds during backoff");
        }
        using(var app=Open("resume",new RetryPeer(Serve))){
            app.Notify+=(title,_)=>alerts.Add(title);
            var file=app.List()[0];
            Expect(file.State=="Waiting" && file.RetryCount==1 && file.RetryAt==deadline,"Restart preserves the retry budget and deadline");
            int hour=DateTime.Now.Hour;
            app.Configure(app.Settings with{StartHour=(hour+3)%24,EndHour=(hour+4)%24});
            Due(file);app.Tick();
            Expect(!file.Busy && offsets.Count==1,"Scheduled retry honors the download window");
            app.Configure(app.Settings with{StartHour=0,EndHour=0});
            app.Tick();await Wait(app);
            Expect(file.State=="Complete" && file.RetryCount==0 && offsets.SequenceEqual([0L,0L,2048L]) && sibling==1 &&
                await HttpTransfers.VerifyFile(Path.Combine(app.Folder(file),file.Name),digest,default),
                "Automatic retry resumes the verified range and never repeats finished siblings");
            Expect(alerts.SequenceEqual(["Download started","Download complete"]),"One start and one completion across retries and restart");
        }

        var mirrors=new RetryPeer((request,_)=>new(request.RequestUri!.Host=="mirror.test"?
            HttpStatusCode.NotFound:HttpStatusCode.BadGateway));
        using(var app=Open("mirrors",mirrors)){
            alerts.Clear();app.Notify+=(title,_)=>alerts.Add(title);
            app.Add(Id(),"Mirrors",[new("test.rar",[original,"https://alternate.test/file"])]);
            var file=app.List().Single();
            int[] delays=[3,10,30,60,120,300];
            for(int i=0;i<delays.Length;i++){
                var before=DateTime.UtcNow;
                app.Tick();await Wait(app);
                Expect(file.State=="Waiting" && file.RetryCount==i+1 && file.RetryAt>=before.AddSeconds(delays[i]) &&
                    mirrors.Requests==(i+1)*2 && alerts.Count==0,$"Retry {i+1} visits each mirror once and backs off");
                Due(file);
            }
            app.Tick();await Wait(app);app.Tick();
            Expect(file.State=="Failed" && !file.Busy && mirrors.Requests==14 && alerts.Count==1 && alerts[0].StartsWith("HTTP 502"),
                "Exhausted mirrors stop once and report the last temporary error");
            app.Control(file.Id,"retry");
            Expect(file.State=="Queued" && file.RetryCount==0 && file.RetryAt==default,"Explicit retry resets the budget");
        }
        var limited=new RetryPeer((_,_)=>{
            var reply=new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            reply.Headers.RetryAfter=new RetryConditionHeaderValue(TimeSpan.FromMinutes(5));
            return reply;
        });
        using(var app=Open("controls",limited)){
            app.Add(Id(),"Controls",[new("rate.bin",[original],Page:page)]);
            var file=app.List().Single();
            var start=DateTime.UtcNow;
            app.Tick();await Wait(app);
            Expect(file.State=="Waiting" && file.RetryAt>=start.AddMinutes(5),"Honor host Retry-After before trying again");
            app.Control(file.Id,"pause");Due(file);app.Tick();
            Expect(file.State=="Paused" && limited.Requests==1,"Pause prevents a scheduled retry");
            app.Control(file.Id,"resume");app.Tick();await Wait(app);
            app.Control(file.Id,"cancel");Due(file);app.Tick();
            Expect(file.State=="Cancelled" && limited.Requests==1,"Resume and cancel respect an active host Retry-After");
            app.Control(file.Id,"retry");app.Tick();await Wait(app);
            await app.RemoveAsync([file],true);app.Tick();
            Expect(app.List().Length==0 && limited.Requests==1,"Explicit retry and removal cannot bypass a host Retry-After");
        }
        using(var app=Open("renew",new RetryPeer((_,attempt)=>attempt==1?new(HttpStatusCode.Forbidden):Ok()))){
            app.Add(Id(),"Renew",[new("part.rar",[original],Page:page)]);
            var file=app.List().Single();
            app.Tick();await Wait(app);
            Expect(file.State=="Refresh" && Poll(app).GetProperty("renew").GetArrayLength()==1,"Expired source requests browser recovery");
            app.Control(file.Id,"renew",null);
            Expect(file.State=="Waiting" && file.Sources.Single()==original &&
                Poll(app).GetProperty("renew").GetArrayLength()==0,"A failed renewal keeps the previous source for a delayed retry");
            Due(file);app.Tick();await Wait(app);
            Expect(file.State=="Complete","Original URL can recover without manual retry after a failed renewal");
        }
        using(var app=Open("offline",new RetryPeer((_,attempt)=>attempt==1?new(HttpStatusCode.Gone):Ok()))){
            app.Add(Id(),"Offline",[new("part.rar",[original],Page:page)]);
            var file=app.List().Single();
            app.Tick();await Wait(app);
            file.RetryAt=DateTime.UtcNow.AddMinutes(-3);app.Tick();await Wait(app);
            Expect(file.State=="Complete","An unanswered browser request cannot strand the last file");
        }
        using(var app=Open("same",new RetryPeer((_,attempt)=>attempt switch{
            1=>new(HttpStatusCode.OK){Content=new StringContent("<html>expired</html>",System.Text.Encoding.UTF8,"text/html")},
            2=>new(HttpStatusCode.Gone),
            _=>Ok()
        }))){
            app.Add(Id(),"Same link",[new("part.rar",[original],Page:page)]);
            var file=app.List().Single();
            app.Tick();await Wait(app);
            app.Control(file.Id,"renew",original);
            Expect(file.State=="Waiting" && file.Renewals==1 && file.RetryAt>DateTime.UtcNow.AddSeconds(40),
                "Receiving the same expired token waits instead of immediately hammering the host");
            await Reject(()=>Task.Run(()=>app.Control(file.Id,"renew",null)),"Ignore duplicate browser renewal replies");
            Due(file);app.Tick();await Wait(app);
            app.Control(file.Id,"renew","https://alternate.test/recovered");
            app.Tick();await Wait(app);
            Expect(file.State=="Complete" && file.Sources.Single()=="https://alternate.test/recovered",
                "A new browser source starts without a manual retry");
        }
        using(var app=Open("empty",new RetryPeer((_,attempt)=>attempt switch{
            1=>new(HttpStatusCode.OK){Content=new ByteArrayContent([])},
            2=>throw new TaskCanceledException("Simulated receive timeout"),
            3=>new(HttpStatusCode.BadGateway),
            _=>Ok()
        }))){
            app.Add(Id(),"Transient",[new("part.rar",[original],Page:page)]);
            var file=app.List().Single();
            app.Tick();await Wait(app);
            Expect(file.State=="Waiting" && !File.Exists(Path.Combine(app.Folder(file),file.Name)),
                "An empty HTTP success cannot publish a zero-byte file");
            Due(file);app.Tick();await Wait(app);
            Expect(file.State=="Waiting" && file.RetryCount==2,"Timeout without user cancellation retries");
            Due(file);app.Tick();await Wait(app);
            Expect(file.State=="Refresh" && file.RetryCount==3,"Repeated network failures ask for a fresh source");
            file.RetryAt=DateTime.UtcNow.AddMinutes(-3);app.Tick();await Wait(app);
            Expect(file.State=="Complete" && file.Renewals==0,"No browser response consumes no renewal attempts");
        }
        using(var app=Open("missing",new RetryPeer((_,_)=>new(HttpStatusCode.NotFound)))){
            app.Add(Id(),"Missing",[new("part.rar",[original])]);
            var file=app.List().Single();
            app.Tick();await Wait(app);
            Expect(file.State=="Failed" && file.RetryCount==0,"Permanent HTTP error without another source stops promptly");
        }
        using(var app=Open("unsafe",new RetryPeer((_,_)=>Ok()))){
            app.Add(Id(),"Validation",[new("bad.rar",[original],Sha256:new string('0',64),Page:page),
                new("exists.rar",[original],Page:page)]);
            var existing=app.List()[1];
            Directory.CreateDirectory(app.Folder(existing));
            var path=Path.Combine(app.Folder(existing),existing.Name);
            File.WriteAllText(path,"preserve");
            app.Tick();await Wait(app);
            Expect(app.List().All(t=>t.State=="Failed" && t.RetryCount==0) && File.ReadAllText(path)=="preserve",
                "Neither a checksum mismatch nor an existing destination triggers an automatic retry or renewal");
        }
    }
}
#endif
