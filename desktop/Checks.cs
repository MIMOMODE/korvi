#if DEBUG
using System.Net;
using System.Net.Http.Headers;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using MonoTorrent;
namespace Korvi;

static partial class Checks
{
    static readonly List<string> report=[];
    static void Expect(bool ok,string description){
        if(!ok)throw new Exception(description);
        report.Add("PASS "+description);
    }
    static async Task Reject(Func<Task> action,string description){
        try{await action();}catch(Exception){Expect(true,description);return;}
        throw new Exception(description);
    }

    internal sealed class Peer:HttpMessageHandler
    {
        public byte[] Content=RandomNumberGenerator.GetBytes(6*1024*1024);
        public int peak,count,attempts;
        public bool resumed,HoldTail;
        public TaskCompletionSource TailRequested {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            Interlocked.Increment(ref attempts);
            if(req.RequestUri!.Host=="flaky.test" && attempts==1)return new(HttpStatusCode.ServiceUnavailable);
            if(req.RequestUri.Host=="expired.test") return new(HttpStatusCode.Gone);
            if(req.Headers.Range==null)return new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(Content)};
            var range=req.Headers.Range.Ranges.Single();
            int start=(int)range.From!.Value,end=(int)Math.Min(range.To??long.MaxValue,Content.Length-1);
            if(HoldTail && start>=HttpTransfers.FirstBlock){
                TailRequested.TrySetResult();
                await Task.Delay(Timeout.Infinite,ct);
            }
            if(req.RequestUri.Host=="plain.test"){
                var simple=new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(Content)};
                return simple;
            }
            if(start>0 && start%Math.Max(1,Content.Length/4)!=0)resumed=true;
            if(end>0){
                int current=Interlocked.Increment(ref count);
                peak=Math.Max(peak,current);
                try{await Task.Delay(90,ct);}finally{Interlocked.Decrement(ref count);}
            }
            var res=new HttpResponseMessage(HttpStatusCode.PartialContent){Content=new ByteArrayContent(Content,start,end-start+1)};
            res.Headers.ETag=new EntityTagHeaderValue("\"data\"");
            res.Content.Headers.ContentRange=new ContentRangeHeaderValue(start,req.RequestUri.Host=="wrong.test"?end-1:end,Content.Length);
            return res;
        }
    }

    public static async Task<int> Run(string root){
        var path=Path.Combine(root,"report.txt");
        try{
            Directory.CreateDirectory(root);
            await CheckSetup(root);
            await MediaBootstrapChecks.Run(root,Expect);
            await RecoveryTests(root);
            await LargeBatchTests(root);
            await MediaChecks.Run(root,Expect);
            await StreamingTests(root);
            await CaptureTests(root);
            await YouTubeCaptureTests(root);
            await YouTubeToolsChecks.Run(root,Expect);
            await YouTubeDownloadChecks.Run(root,Expect);
            await MediaExportChecks.Run(root,Expect);
            await MediaFileChecks.Run(root,Expect);
            DiagnosticsTests();
            await ConnectionTests(root);
            await BudgetTests();
            var fake=new Peer();
            var http=new HttpTransfers(()=>0,fake);
            string url="https://mirror.test/file.bin";
            string hash=Convert.ToHexString(SHA256.HashData(fake.Content));
            Transfer job=new(){Name="good.bin",Sources=[url],Sha256=hash};
            await http.Fetch(job,root,4,default);
            Expect(fake.attempts==1 && job.PartCount==1 && job.Bytes==fake.Content.Length,"Small files use a single request including validation");
            Expect(hash.Equals(job.Hash,StringComparison.OrdinalIgnoreCase),"Inline SHA-256 matches reference");
            await Reject(()=>http.Fetch(new Transfer{Name="wrong.bin",Sources=["https://wrong.test/file.bin"]},root,4,default),
                "Reject inconsistent first response range");
            using(var rejected=new HttpTransfers(()=>0,new Peer{Content="MZtest"u8.ToArray()})){
                await Reject(()=>rejected.Fetch(new Transfer{Name="unsafe.bin",Sources=[url]},root,8,default),
                    "Inline streaming rejects executable content");
            }
            var largePeer=new Peer{Content=RandomNumberGenerator.GetBytes(2*HttpTransfers.FirstBlock+107)};
            using(var large=new HttpTransfers(()=>0,largePeer)){
                string digest=Convert.ToHexString(SHA256.HashData(largePeer.Content));
                var big=new Transfer{Name="big.bin",Sources=[url],Sha256=digest};
                await large.Fetch(big,root,8,default);
                Expect(big.PartCount==2 && largePeer.attempts==2 && big.FirstPartSize==HttpTransfers.FirstBlock,
                    "Adaptive layout consumes the first response without a probe");
                Expect(await HttpTransfers.VerifyFile(Path.Combine(root,big.Name),digest,default),"Adaptive parts assemble in order");
                var saved=new Transfer{Name="saved.bin",Sources=[url],Sha256=digest,Validator=digest,
                    Size=largePeer.Content.Length,PartCount=3,FirstPartSize=HttpTransfers.FirstBlock};
                await File.WriteAllBytesAsync(Path.Combine(root,".fg-"+saved.Id+".1"),
                    largePeer.Content[HttpTransfers.FirstBlock..(HttpTransfers.FirstBlock+357)]);
                string layoutDb=Path.Combine(root,"layout.v2");
                Store.Save(layoutDb,new Library{Items=[saved]});
                saved=Store.Load(layoutDb).Items.Single();
                Expect(saved.FirstPartSize==HttpTransfers.FirstBlock,"Persist first range length for restart");
                await large.Fetch(saved,root,1,default);
                Expect(saved.PartCount==3 && digest.Equals(saved.Hash,StringComparison.OrdinalIgnoreCase),
                    "Resume uneven chunks after switching to one stream");
                var fast=new Transfer{Name="single-stage.bin",Sources=[url],Sha256=digest};
                await large.Fetch(fast,root,8,default,true);
                Expect(fast.DirectRanges && fast.PartCount==2 && fast.Bytes==largePeer.Content.Length &&
                    await HttpTransfers.VerifyFile(Path.Combine(root,fast.Name),digest,default),
                    "Full speed writes multiple ranges in place and verifies in order");
                Expect(!Directory.EnumerateFiles(root,".fg-"+fast.Id+"*").Any(),"No staging files left after promotion");
                var paused=new Transfer{Name="checkpoint.bin",Sources=[url],Sha256=digest};
                string stage=Path.Combine(root,".fg-"+paused.Id+".partial");
                largePeer.HoldTail=true;
                using(var stop=new CancellationTokenSource(TimeSpan.FromSeconds(8))){
                    var transfer=large.Fetch(paused,root,8,stop.Token,true);
                    while(!transfer.IsCompleted && paused.Bytes<HttpTransfers.FirstBlock)await Task.Delay(10);
                    stop.Cancel();
                    try{await transfer;throw new Exception("Cancellation ignored");}catch(OperationCanceledException){}
                }
                largePeer.HoldTail=false;
                Expect(paused.Bytes==HttpTransfers.FirstBlock && File.Exists(stage+".ranges") &&
                    new FileInfo(stage).Length==largePeer.Content.Length && !File.Exists(Path.Combine(root,paused.Name)),
                    "Preallocated length does not count as received data");
                Store.Save(layoutDb,new Library{Items=[paused]});
                paused=Store.Load(layoutDb).Items.Single();
                int beforeResume=largePeer.attempts;
                await large.Fetch(paused,root,1,default);
                Expect(largePeer.attempts-beforeResume==2 && paused.Bytes==largePeer.Content.Length &&
                    await HttpTransfers.VerifyFile(Path.Combine(root,paused.Name),digest,default),
                    "Restart and resume only the missing range under the Gaming limit");
                var broken=new Transfer{Name="broken-map.bin",Sources=[url],Size=largePeer.Content.Length,
                    PartCount=2,FirstPartSize=HttpTransfers.FirstBlock,DirectRanges=true,Validator=digest,Sha256=digest};
                string corrupt=Path.Combine(root,".fg-"+broken.Id+".partial");
                using(var f=File.Create(corrupt))f.SetLength(broken.Size);
                File.WriteAllText(corrupt+".ranges","{\"Written\":[25165824,25165931],\"Checksum\":\"invalid\"}");
                int beforeRetry=largePeer.attempts;
                await large.Fetch(broken,root,8,default,true);
                Expect(largePeer.attempts-beforeRetry==3 && digest.Equals(broken.Hash,StringComparison.OrdinalIgnoreCase),
                    "Corrupt checkpoints force a full fetch, never trusting unwritten regions");
                var mismatch=new Transfer{Name="wrong-direct.bin",Sources=[url],Sha256=new string('0',64)};
                await Reject(()=>large.Fetch(mismatch,root,8,default,true),"Direct ranges reject incorrect SHA-256");
                Expect(!File.Exists(Path.Combine(root,mismatch.Name)) && !Directory.EnumerateFiles(root,".fg-"+mismatch.Id+"*").Any(),
                    "Failed integrity checks remove direct staging data");
                var fallback=new Transfer{Name="plain-fast.bin",Sources=["https://plain.test/file.bin"]};
                await large.Fetch(fallback,root,8,default,true);
                Expect(!fallback.DirectRanges && fallback.PartCount==1 && digest.Equals(fallback.Hash,StringComparison.OrdinalIgnoreCase),
                    "Full speed still accepts a non-range server with streaming verification");
            }
            Expect(await HttpTransfers.VerifyFile(Path.Combine(root,job.Name),hash,default),"Reassembly and SHA-256");
            var partial=new Transfer{Name="resume.bin",Sources=[url],Sha256=hash,Validator=hash,Size=fake.Content.Length,PartCount=4};
            await File.WriteAllBytesAsync(Path.Combine(root,".fg-"+partial.Id+".0"),fake.Content[..1024]);
            await http.Fetch(partial,root,4,default);
            Expect(fake.resumed && hash.Equals(partial.Hash,StringComparison.OrdinalIgnoreCase),"Resume existing part at offset");
            var obsolete=new Transfer{Name="stale.bin",Sources=[url],Size=fake.Content.Length,PartCount=2,
                Validator="old",FirstPartSize=1};
            await File.WriteAllBytesAsync(Path.Combine(root,".fg-"+obsolete.Id+".0"),[1,2,3]);
            await http.Fetch(obsolete,root,4,default);
            Expect(obsolete.FirstPartSize==0 && hash.Equals(obsolete.Hash,StringComparison.OrdinalIgnoreCase),
                "Discard stale chunks when the remote validator changes");
            var single=new Transfer{Name="plain.bin",Sources=["https://plain.test/file.bin"]};
            await http.Fetch(single,root,4,default);
            Expect(single.PartCount==1 && single.Bytes==fake.Content.Length,"Non-range server");
            var bad=new Transfer{Name="bad.bin",Sources=[url],Sha256=new string('0',64)};
            await Reject(()=>http.Fetch(bad,root,4,default),"Reject hash mismatch");
            Expect(!File.Exists(Path.Combine(root,bad.Name)),"Bad data never promoted");
            foreach(string name in new[]{"../escape.rar","file.exe.zip","NUL.txt","Setup.exe","test.rar:info"})
                await Reject(()=>Task.Run(()=>Guard.Payload(name)),"Reject "+name);
            Expect(!Guard.Public(IPAddress.Parse("10.1.2.3")) && !Guard.Public(IPAddress.Parse("::1")),"Block private HTTP destinations");
            await Reject(()=>Task.Run(()=>HttpTransfers.CheckContent("<!doctype html>"u8)),"Block disguised HTML");
            await Reject(()=>Task.Run(()=>HttpTransfers.CheckContent("MZfile"u8)),"Block disguised executable");
            var opts=new Options{StartHour=22,EndHour=6};
            Expect(opts.CanRun(23) && opts.CanRun(2) && !opts.CanRun(10),"Overnight schedule");
            var sw=System.Diagnostics.Stopwatch.StartNew();
            var limiter=new RateLimit();
            await limiter.Wait(4096,16,default);
            Expect(sw.ElapsedMilliseconds>=215,"Bandwidth pacing");
            var batch=Guid.NewGuid().ToString();
            var data=Path.Combine(root,"data");
            var server=new Peer();
            using(var m=new Manager(data,root,server)){
                var alerts=new List<string>();
                m.Notify+=(title,_)=>alerts.Add(title);
                Input[] files=[new("one.bin",["https://expired.test/part",url]),new("two.bin",[url])];
                m.Add(batch,"Test",files);m.Add(batch,"Test",files);
                Expect(m.List().Length==2,"Idempotent submission");
                m.Tick();
                Expect(m.List().All(t=>t.Busy),"Concurrent files");
                m.Control(m.List()[1].Id,"pause");
                await Wait(m);
                Expect(m.List()[0].State=="Complete" && m.List()[0].ActiveSource==1,"Automatic mirror fallback");
                Expect(m.List()[1].State=="Paused","Pause");
                m.Control(m.List()[1].Id,"resume");m.Tick();await Wait(m);
                Expect(m.List()[1].State=="Complete","Resume");
                Expect(alerts.SequenceEqual(["Download started","Download complete"]),"Start and completion notifications once per batch");
                m.Configure(new Options{Notify=false});
                m.Add(Guid.NewGuid().ToString(),"Expired",[new("stale.bin",["https://expired.test/link"],Page:"https://fuckingfast.co/file1")]);
                m.Tick();await Wait(m);
                var stale=m.List()[2];
                Expect(stale.State=="Refresh","Expired link requests renewal");
                m.Control(stale.Id,"renew",url);
                m.Control(stale.Id,"cancel");Expect(stale.State=="Cancelled","Cancel");
                m.Control(stale.Id,"retry");m.Tick();await Wait(m);
                Expect(stale.State=="Complete","Retry renewed link");
                Expect(alerts.Count==2,"Desktop notification opt-out");
            }
            using(var manager=new Manager(data,root,new Peer())){
                Expect(manager.List().Length==3 && manager.List().All(t=>t.State=="Complete"),"Reload after process restart");
                Expect(!Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(data,"library.v2"))).Contains("mirror.test"),"Protected persistent URLs");
            }
            foreach(bool attack in new[]{false,true}){
                string file=Path.Combine(root,attack?"attack.zip":"archive.zip");
                using(var z=ZipFile.Open(file,ZipArchiveMode.Create)){
                    var entry=z.CreateEntry(attack?"../outside.txt":"nested/example.txt");
                    using var writer=new StreamWriter(entry.Open());writer.Write("fixture");
                }
                if(attack)await Reject(()=>Archives.Extract(file,file+".out",default),"Block archive traversal");
                else{
                    await Archives.Extract(file,file+".out",default);
                    Expect(File.ReadAllText(Path.Combine(file+".out","nested","example.txt"))=="fixture","Safe extraction");
                }
            }
            // A tiny archive of sample-7z.txt, generated by libarchive.
            var seven=Path.Combine(root,"sample.7z");
            File.WriteAllBytes(seven,Convert.FromBase64String("N3q8ryccAAMkAj3TGQAAAAAAAAByAAAAAAAAAD/QXxwAOZpJ++bzJCDX1bfJjGZFnEg2//+lGAAAAQQGAAEJGQAHCwEAASMDAQEFXQAAgAAMDgAICgEp3dw6AAAFAREdAHMAYQBtAHAAbABlAC0ANwB6AC4AdAB4AHQAAAAUCgEA+3Tr382M3QESCgEAwE3r382M3QETCgEA+3Tr382M3QEVBgEAIIC2gQAA"));
            await Archives.Extract(seven,seven+".out",default);
            Expect(File.ReadAllText(Path.Combine(seven+".out","sample-7z.txt"))=="simple fixture","7z extraction");
            Expect(Archives.IsFirst("test.part001.rar") && !Archives.IsFirst("test.part002.rar"),"Only open the first RAR volume");
            var scheduled=Path.Combine(root,"scheduled");
            var fixture=File.ReadAllBytes(Path.Combine(root,"archive.zip"));
            using(var paused=new Manager(scheduled,root,new Peer{Content=fixture})){
                int h=DateTime.Now.Hour;
                paused.Configure(new(){StartHour=(h+3)%24,EndHour=(h+5)%24,Extract=true});
                paused.Add(Guid.NewGuid().ToString(),"Scheduled",[new("job.zip",[url])]);
                paused.Tick();
                Expect(!paused.List()[0].Busy && paused.List()[0].State=="Queued","Scheduled transfer held outside hours");
            }
            using(var reopened=new Manager(scheduled,root,new Peer{Content=fixture})){
                Expect(reopened.List()[0].State=="Queued" && reopened.Settings.Extract,"Reload a waiting queue with its settings");
                reopened.Configure(new(){Extract=true});
                reopened.Tick();await Wait(reopened);reopened.Tick();await Wait(reopened);
                var unpack=reopened.List()[0];
                Expect(unpack.Detail=="Extracted" && File.Exists(Path.Combine(reopened.Folder(unpack),"job.zip.contents","nested","example.txt")),"Auto-extract when a saved batch completes");
            }
            var payload=Encoding.ASCII.GetBytes("d4:infod6:lengthi4e4:name8:demo.bin12:piece lengthi16384e6:pieces20:")
                .Concat(SHA1.HashData("test"u8)).Concat("ee"u8.ToArray()).ToArray();
            var torrent=Torrent.Load(payload);
            var id=Torrents.Identity(torrent,null);
            Expect(id.Length==40,"Parse torrent info hash");
            var script=Torrent.Load(Encoding.ASCII.GetBytes("d4:infod6:lengthi4e4:name8:demo.bat12:piece lengthi16384e6:pieces20:")
                .Concat(SHA1.HashData("test"u8)).Concat("ee"u8.ToArray()).ToArray());
            try{Torrents.Identity(script,null);throw new Exception("Accepted script");}
            catch(InvalidDataException e){
                Expect(ErrorAdvice.Explain(e).Contains("demo.bat") && ErrorAdvice.Explain(e).Contains("script") &&
                    ErrorAdvice.Code(e)=="UnsafeTorrent" && !Encoding.UTF8.GetString(Bridge.Rejected(e)).Contains("demo.bat"),
                    "Name the blocked torrent file locally without leaking paths into bridge errors");
            }
            await Reject(()=>Task.Run(()=>Torrents.Identity(torrent,new string('a',40))),"Reject wrong torrent identity");
            using var tm=new Torrents(Path.Combine(root,"meta"),new HttpTransfers(()=>0,new Peer{Content=payload}));
            var review=new Transfer{Torrent=true,Sources=["https://plain.test/real.torrent"]};
            await tm.Fetch(review,root,()=>0,default);
            Expect(review.State=="Review" && review.Hash==id,"Torrent payload waits for metadata review");
            var magnet=new Transfer{Torrent=true,Sources=["magnet:?xt=urn:btih:"+id]};
            await tm.Fetch(magnet,root,()=>0,default);
            Expect(magnet.State=="Review" && magnet.MetadataReview,"Magnet approval required before peer contact");
            await Reject(()=>tm.Fetch(new Transfer{Torrent=true,Sources=magnet.Sources,InfoHash=new string('a',40)},root,()=>0,default),"Block mismatched magnet");
            await Reject(()=>tm.Fetch(new Transfer{Torrent=true,Sources=review.Sources,Sha256=new string('a',64)},root,()=>0,default),"Block wrong torrent checksum");
            string local=Path.Combine(root,"local.torrent");
            File.WriteAllBytes(local,payload);
            var offline=new Peer();
            using(var localApp=new Manager(Path.Combine(root,"local-data"),root,offline)){
                localApp.ImportTorrent(local);
                localApp.Tick();await Wait(localApp);
                var imported=localApp.List().Single();
                Expect(imported.State=="Review" && imported.Hash==id && offline.attempts==0,"Local torrent import stays offline before review");
                Expect(localApp.Members(imported).Single().StartsWith("demo.bin"),"Torrent review enumerates the complete file list");
                File.WriteAllText(local,"<html>not a torrent</html>");
                await Reject(()=>Task.Run(()=>localApp.ImportTorrent(local)),"Reject a fake local torrent");
            }
            var gameData=Path.Combine(root,"game-library");
            var gameRoot=Path.Combine(root,"games");
            var key=Guid.NewGuid().ToString();
            var peer=new Peer{Content=fixture};
            using(var games=new Manager(gameData,gameRoot,peer)){
                games.Add(key,"Distant Shores: Deluxe / Edition - FitGirl Repacks",
                    [new("game.part001.rar",[url]),new("game.part002.rar",[url])]);
                var volumes=games.List();
                Expect(volumes.All(t=>t.FolderName=="Distant Shores Deluxe Edition"),"Use one readable game folder for all parts");
                Expect(games.Folder(volumes[0])==Path.Combine(gameRoot,"Distant Shores Deluxe Edition"),"No batch ID in new paths");
                games.Add(Guid.NewGuid().ToString(),"Distant Shores Deluxe Edition",[new("dlc.rar",[url])]);
                Expect(games.List()[2].FolderName=="Distant Shores Deluxe Edition (2)","Disambiguate a second batch without overwriting");
                Directory.CreateDirectory(Path.Combine(gameRoot,"Existing"));
                games.Add(Guid.NewGuid().ToString(),"Existing",[new("extras.zip",[url])]);
                Expect(games.List()[3].FolderName=="Existing (2)","Respect existing directories");
                Expect(DownloadFolders.Title("..\\..\\A: / B *?","test.zip")=="A B","Strip unsafe folder characters");
                Expect(DownloadFolders.Title("NUL","test.zip")=="_NUL","Windows device names are reserved");
                Expect(DownloadFolders.Title("FuckingFast list","Demo_--_fitgirl-repacks.site_--_.part023.rar")=="Demo","Infer title for paste or direct part");
                Expect(games.Folder(new Transfer{Batch=key})==Path.Combine(gameRoot,key),"Keep legacy partial paths unchanged");
                games.Configure(new(){Mode=DownloadMode.Gaming,GamingKiB=1024,OnClose=CloseAction.Tray});
                Expect(games.Settings.FileSlots==1 && games.Settings.Streams==1 && games.Settings.Rate==1024,"Gaming concurrency and bandwidth");
                Expect((games.Settings with{LimitKiB=128}).Rate==128,"Gaming respects a lower user limit");
                int alerts=0;
                games.Notify+=(_,_)=>alerts++;
                games.Tick();
                Expect(games.List().Count(t=>t.Busy)==1,"Only one job enters gaming mode");
                await Wait(games);
                Expect(alerts==0,"Quiet gaming transfers");
                games.ControlMany(games.List().Skip(1),"pause");
                Expect(games.List().Skip(1).All(t=>t.State=="Paused"),"Batch pause");
                games.ControlMany(games.List().Skip(1),"resume");
                Expect(games.List().Skip(1).All(t=>t.State=="Queued"),"Batch resume");
            }
            using(var restored=new Manager(gameData,gameRoot,new Peer())){
                Expect(restored.Settings.Gaming && restored.Settings.OnClose==CloseAction.Tray &&
                    restored.List()[0].FolderName=="Distant Shores Deluxe Edition","Restore download mode, close behavior and game folder");
                var custom=restored.Settings with{Mode=DownloadMode.Balanced,LimitKiB=512,OnClose=CloseAction.Ask};
                var fast=custom with{Mode=DownloadMode.FullSpeed};
                Expect(fast.Rate==0 && fast.Streams==16 && fast.FileSlots==4,"Full speed removes app throttle and increases concurrency");
                Expect((fast with{Mode=DownloadMode.Balanced}).Rate==512,"Restore custom limit on leaving full speed");
                await Reject(()=>Task.Run(()=>(fast with{GamingKiB=0}).Validate()),"Reject invalid gaming limits");
            }
            var locations=Path.Combine(root,"locations");
            var other=Path.Combine(root,"Other folder");
            using(var move=new Manager(locations,gameRoot,new Peer())){
                move.Add(Guid.NewGuid().ToString(),"Same Title",[new("first.bin",[url])]);
                move.Configure(move.Settings with{DownloadRoot=other+Path.DirectorySeparatorChar});
                move.Add(Guid.NewGuid().ToString(),"Same Title",[new("second.bin",[url])]);
                var rows=move.List();
                Expect(move.Downloads==other && move.Folder(rows[0])==Path.Combine(gameRoot,"Same Title") &&
                    move.Folder(rows[1])==Path.Combine(other,"Same Title"),"Root change only affects new jobs and scopes duplicate names");
                await Reject(()=>Task.Run(()=>move.Configure(move.Settings with{DownloadRoot="relative"})),"Reject a relative download folder");
                await Reject(()=>Task.Run(()=>move.Configure(move.Settings with{DownloadRoot=local})),"Reject a file as the download root");
                Expect(move.Downloads==other && !Directory.EnumerateFileSystemEntries(other).Any(),"Invalid path preserves settings and cleans up probes");
            }
            using(var again=new Manager(locations,gameRoot,new Peer())){
                Expect(again.Downloads==other,"Restore custom download location after restart");
                again.Configure(again.Settings with{DownloadRoot=gameRoot});
                Expect(again.Downloads==gameRoot && again.Settings.DownloadRoot==null,"Reset download location");
                again.Tick();await Wait(again);
                Expect(File.Exists(Path.Combine(gameRoot,"Same Title","first.bin")) &&
                    File.Exists(Path.Combine(other,"Same Title","second.bin")),"Retain each transfer destination after restart and reset");
            }
            var switchedPeer=new Peer{Content=largePeer.Content,HoldTail=true};
            using(var switching=new Manager(Path.Combine(root,"change"),root,switchedPeer)){
                switching.Configure(new(){Mode=DownloadMode.FullSpeed});
                switching.Add(Guid.NewGuid().ToString(),"Switch",[new("transfer.bin",[url])]);
                switching.Tick();
                // Memory-backed reads can finish the first range synchronously. Hold
                // the next response until the mode change instead of racing a timer.
                await switchedPeer.TailRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
                switching.Configure(new(){Mode=DownloadMode.Gaming,GamingKiB=65536});
                await Wait(switching);
                var first=switching.List()[0];
                Expect(first.State=="Queued","Requeue resumable ranges when entering gaming mode");
                switchedPeer.HoldTail=false;switchedPeer.peak=0;
                switching.Tick();await Wait(switching);
                Expect(switchedPeer.peak==1 && first.State=="Complete","Finish resumed ranges serially during gaming");
                Expect(await HttpTransfers.VerifyFile(Path.Combine(switching.Folder(first),first.Name),
                    Convert.ToHexString(SHA256.HashData(switchedPeer.Content)),default),"Mode change preserves payload integrity");
            }
            await MirrorTests(root);
            await SpeedTests(root);
            await ExtractionTests(root);
            await RangeRecovery(root,largePeer.Content);
            await RemovalTests(root,largePeer.Content,payload);
            await ArticleTests(root,payload);
            report.Add("ALL PASSED");
            return 0;
        }catch(Exception error){report.Add(error.ToString());return 1;}
        finally{File.WriteAllLines(path,report);}
    }
    static async Task Wait(Manager m){
        for(int i=0;i<300 && m.List().Any(t=>t.Busy);i++)await Task.Delay(40);
        if(m.List().Any(t=>t.Busy))throw new TimeoutException();
    }
}
#endif
