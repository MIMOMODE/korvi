#if DEBUG
using System.Text.Json;
namespace Korvi;

static partial class Checks
{
    static async Task YouTubeCaptureTests(string root){
        var folder=Directory.CreateDirectory(Path.Combine(root,"youtube-messages")).FullName;
        var data=Path.Combine(folder,"data");
        const string url="https://www.youtube.com/watch?v=abcDefg-1_2";
        string NewId()=>Guid.NewGuid().ToString();
        var video=new CaptureRequest(NewId(),url,"Aurora.mp4",Media:"youtube-mp4");
        var audio=video with{Batch=NewId(),Name="Aurora.mp3",Media="youtube-mp3"};
        var previous=MediaTools.TestInstall;
        var resolver=MediaTools.TestYouTubeInstall;
        var home=Environment.GetEnvironmentVariable("KORVI_TEST_HOME");
        try{
            Environment.SetEnvironmentVariable("KORVI_TEST_HOME",folder);
            MediaTools.TestInstall=null;
            MediaTools.TestYouTubeInstall=null;
            using(var manager=new Manager(data,folder)){
                object Call(object value)=>Bridge.TestDispatch(manager,JsonSerializer.SerializeToElement(value,Store.Json));
                CaptureReceipt Send(CaptureRequest r,string type="captureYouTube")=>(CaptureReceipt)Call(new{
                    type,r.Batch,r.Source,r.Name,r.Provisional,r.Media,r.Size});
                Expect(JsonSerializer.SerializeToElement(Call(new{type="status"}),Store.Json).GetProperty("youTube").GetBoolean(),
                    "YouTube actions use a distinct, advertised Manager capability");
                await Reject(()=>Task.Run(()=>Send(video,"capture")),"YouTube pages cannot use ordinary file capture");
                foreach(var input in new[]{
                    video with{Source=url+"&list=others"},video with{Source=url+"#ignore"},video with{Source=url[..^1]},
                    video with{Source=url[..^1]+"!"},video with{Source=url.Replace(".com",".com.example")},
                    video with{Source=url.Replace("www.","user@www.")},video with{Source=url.Replace("watch","redirect")},
                    video with{Source=url.Replace("https","http")},video with{Source="https://127.0.0.1/"},
                    video with{Provisional=true},video with{Size=1},video with{Media=null},video with{Media="video"},
                    video with{Media="youtube-exe"},video with{Name="movie.mp3"},video with{Name="../movie.mp4"},
                    video with{Name="movie.cmd.mp4"},video with{Name=null},video with{Name=".mp4"}})
                    await Reject(()=>Task.Run(()=>Send(input)),"Reject invalid YouTube capture before opening tool setup");
                manager.Configure(manager.Settings with{Mode=DownloadMode.Gaming,CategoryFolders=new(){
                    ["Audio"]=Path.Combine(folder,"music"),["Video"]=Path.Combine(folder,"videos")}});
                var pending=new List<CaptureRequest>();
                manager.ReviewCapture+=pending.Add;
                Expect(Send(video).State=="review" && Send(video).State=="review" && pending.Count==1 &&
                    manager.List().Length==0,"Missing YouTube tools request local setup once without reporting a transfer");
                await Reject(()=>Task.Run(()=>Send(audio with{Batch=video.Batch})),"A pending video receipt cannot acknowledge an audio file");
                Expect(Send(audio).State=="review" && pending.Count==2,"The same watch ID supports two distinct outputs");
                manager.EndReview(audio.Batch);
                await Reject(()=>Task.Run(()=>manager.FinishMediaReview(video)),"Missing tools never queue the watch page");
                // Only test the queue and scheduler here. These empty files must never run.
                foreach(var name in new[]{"yt-dlp.exe","node.exe","ffmpeg.exe","ffprobe.exe"})
                    File.WriteAllBytes(Path.Combine(folder,name),[]);
                MediaTools.TestInstall=new(folder,"","");
                MediaTools.TestYouTubeInstall=new(Path.Combine(folder,"yt-dlp.exe"),Path.Combine(folder,"node.exe"),"","");
                await Reject(()=>Task.Run(()=>manager.FinishMediaReview(audio)),"A cancelled setup cannot commit a stale request");
                manager.FinishMediaReview(video);
                Expect(Send(video).State=="committed" && Send(audio).State=="committed" && manager.List().Length==2,
                    "A successful setup queues the original format and acknowledges retries exactly once");
                await Reject(()=>Task.Run(()=>Send(video with{Batch=NewId()})),"Repeat YouTube captures cannot queue duplicate outputs");
                await Reject(()=>Task.Run(()=>Send(audio with{Batch=video.Batch})),"Format and receipt remain bound after commit");
                manager.Tick();
                Expect(manager.List().All(t=>t.State=="Queued" && !t.Busy && t.Detail.Contains("Gaming")),
                    "Gaming mode defers YouTube downloads before any process starts");
            }
            using(var again=new Manager(data,folder)){
                var items=again.List();
                Expect(items.Length==2 && items.Select(t=>t.YouTubeFormat).SequenceEqual(["mp4","mp3"]) &&
                    items.All(t=>t.Captured && t.Sources.SequenceEqual([url])) &&
                    again.Folder(items[0])==Path.Combine(folder,"videos") && again.Folder(items[1])==Path.Combine(folder,"music"),
                    "Restart preserves each format, canonical ID and exact custom category folder");
            }
            if(Environment.GetEnvironmentVariable("KORVI_TEST_YOUTUBE_ID") is {Length:>0} liveId)
                await YouTubeSmokeTest(folder,liveId);
        }finally{
            MediaTools.TestInstall=previous;
            MediaTools.TestYouTubeInstall=resolver;
            Environment.SetEnvironmentVariable("KORVI_TEST_HOME",home);
        }
    }
    // Explicit opt-in only. The normal suite uses generated media and never
    // contacts YouTube. Test selections live only in the isolated debug process.
    static async Task YouTubeSmokeTest(string root,string id){
        string Required(string key)=>Environment.GetEnvironmentVariable(key)??throw new InvalidOperationException(key);
        string url="https://www.youtube.com/watch?v="+id;
        YouTubeSource.Id(url);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(105));
        var ct=timeout.Token;
        var pair=await MediaTools.InspectYouTubeTools(Required("KORVI_TEST_YTDLP"),Required("KORVI_TEST_JS_RUNTIME"),ct);
        var media=await MediaTools.InspectTools(Required("KORVI_TEST_FFMPEG"),ct);
        await MediaTools.ApproveYouTubeTools(pair,media,ct);
        using var app=new Manager(Path.Combine(root,"smoke-data"),Path.Combine(root,"output"));
        foreach(var format in new[]{"mp4","mp3"}){
            var command=new{type="captureYouTube",batch=Guid.NewGuid().ToString(),source=url,name="Sample."+format,media="youtube-"+format};
            var receipt=(CaptureReceipt)Bridge.TestDispatch(app,JsonSerializer.SerializeToElement(command,Store.Json));
            Expect(receipt.State=="committed","Live YouTube capture committed for "+format);
        }
        app.Tick();
        var items=app.List();
        try{
            await Task.WhenAll(items.Select(t=>t.Worker??Task.CompletedTask)).WaitAsync(ct);
            foreach(var t in items){
                Expect(t.State=="Complete","Live YouTube "+t.YouTubeFormat+" finished · "+t.State+" · "+t.Detail);
                var file=Path.Combine(app.Folder(t),t.Name);
                var output=await MediaTools.InspectAsync(file,ct);
                Expect(t.Size>0 && t.Bytes==t.Size && t.Hash!=null && await HttpTransfers.VerifyFile(file,t.Hash,ct) &&
                    output.Videos==(t.YouTubeFormat=="mp4"?1:0) && output.Audio.Length==1,
                    $"Live YouTube {t.YouTubeFormat} verified · {output.Duration:F1} seconds · {t.Size} bytes");
            }
        }finally{
            app.Closing=true;
            app.Tick();
            await Task.WhenAll(items.Select(t=>t.Worker??Task.CompletedTask));
        }
    }
}
#endif
