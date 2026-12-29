#if DEBUG
using System.Text.Json;
namespace Korvi;

static class MediaExportChecks
{
    internal static async Task Run(string root,Action<bool,string> expect){
        var folder=Directory.CreateDirectory(Path.Combine(root,"media-exports")).FullName;
        var previous=MediaTools.TestInstall;
        var home=Environment.GetEnvironmentVariable("KORVI_TEST_HOME");
        try{
            Environment.SetEnvironmentVariable("KORVI_TEST_HOME",folder);
            MediaTools.TestInstall=null;
            using var m=new Manager(Path.Combine(folder,"queue"),folder);
            m.Configure(m.Settings with{Mode=DownloadMode.Gaming});
            var forms=new List<CaptureRequest>();
            m.ReviewCapture+=forms.Add;
            string id=Guid.NewGuid().ToString();
            string url="https://cdn.example.org/file.mp4";
            CaptureReceipt Send(string source,string media,string name,string type="captureMediaFile",string? batch=null)=>
                (CaptureReceipt)Bridge.TestDispatch(m,JsonSerializer.SerializeToElement(new{type,batch=batch??Guid.NewGuid().ToString(),source,media,name}));
            async Task Reject(Func<Task> action,string description){
                try{await action();}
                catch(Exception e)when(e is InvalidDataException or MediaError or OperationCanceledException){
                    expect(true,description);return;
                }
                throw new Exception(description);
            }
            foreach(var source in new[]{"file:///C:/x.webm","https://127.0.0.1/file.mp4","https://user:pass@cdn.example.org/media",
                "https://www.youtube.com/watch?v=abcdefghijk","https://cdn.googlevideo.com/videoplayback","https://cdn.example.org/video.mp4#secret"})
                await Reject(()=>Task.Run(()=>Send(source,"file-mp4","Video.mp4")),"Reject inappropriate generic page source");
            foreach(var media in new[]{"file-mp4","file-mp3","dash-mp4","dash-mp3","hls-mp4","hls-mp3"}){
                await Reject(()=>Task.Run(()=>Send(url,media,"Video.exe")),"Reject unexpected webpage output name");
                await Reject(()=>Task.Run(()=>Send(url,media,"Video."+media[^3..],"capture")),"Reject media in a legacy command");
            }
            expect(Send(url,"file-mp4","Video.mp4",batch:id).State=="review" && m.List().Length==0 && forms.Count==1,
                "Web media asks for local FFmpeg once before queueing");
            var ffmpeg=Environment.GetEnvironmentVariable("KORVI_TEST_FFMPEG");
            if(string.IsNullOrWhiteSpace(ffmpeg))return;
            var tools=await MediaTools.InspectTools(ffmpeg,default);
            MediaTools.TestInstall=tools;
            m.FinishMediaReview(forms[0]);
            expect(Send(url,"file-mp3","Video.mp3").State=="committed" &&
                Send(url,"file-mp4","Video.mp4",batch:id).State=="committed" && m.List().Length==2,
                "MP4 and MP3 can coexist with distinct receipts for one source");
            expect(Send("https://cdn.example.org/video.m3u8","hls-mp4","VOD.mp4").State=="committed" &&
                Send("https://cdn.example.org/audio.mpd","dash-mp3","Podcast.mp3").State=="committed",
                "Page manifest actions do not open the manual track picker");
            expect(m.List().Select(m.Folder).SequenceEqual(new[]{"Videos","Music","Videos","Music"}.Select(d=>Path.Combine(folder,d))),
                "Web media and playlists share destination folders by output format");
            m.Tick();
            expect(m.List().All(t=>t.UsesMediaTools && !t.Busy && t.Detail.Contains("Gaming")) &&
                m.List().Select(t=>t.MediaSourceKind).SequenceEqual(["file","file","hls","dash"]),
                "Web media routes survive dispatch and respect Gaming mode");
            string FileAt(string file)=>Path.Combine(folder,file);
            string input=FileAt("video.webm"),silent=FileAt("silent.mp4"),audio=FileAt("voice.wav");
            await MediaChecks.Fixture(tools,"-v","error","-f","lavfi","-i","color=purple:size=160x90:rate=10:duration=1",
                "-f","lavfi","-i","anullsrc=r=48000:cl=stereo:d=1",
                "-map","0:v","-map","1:a","-c:v","libvpx-vp9","-threads","1","-c:a","libopus",input,
                "-map","0:v","-c:v","libx264","-threads","1",silent,"-map","1:a","-c:a","pcm_s16le",audio);
            async Task Check(string from,string dest,string? videoCodec,string? audioCodec){
                var to=FileAt(dest);
                string format=dest[^3..];
                double progress=0;
                await MediaTools.ExportMediaFile(from,to,format,default,p=>progress=p);
                var result=await MediaTools.InspectAsync(to,default);
                await MediaChecks.Fixture(tools,"-v","error","-xerror","-i",to,"-f","null","-");
                expect(progress==1 && result.VideoCodec==videoCodec && result.Audio.SingleOrDefault()?.Codec==audioCodec &&
                    result.Duration is >0.9 and <1.2,"Decode and verify web export "+dest);
            }
            await Check(input,"converted.mp4","h264","aac");
            await Check(input,"sound.mp3",null,"mp3");
            await Check(FileAt("sound.mp3"),"copy.mp3",null,"mp3");
            await Check(FileAt("converted.mp4"),"remuxed.mp4","h264","aac");
            await Check(audio,"audio-only.mp4",null,"aac");
            await Check(silent,"silent-copy.mp4","h264",null);
            var invalid=FileAt("none.mp3");
            await Reject(()=>MediaTools.ExportMediaFile(silent,invalid,"mp3",default),"Silent video produces a clear audio error");
            await Reject(()=>MediaTools.ExportMediaFile(input,invalid,"mp4",default),"Web export rejects a mismatched extension");
            await Reject(()=>MediaTools.ExportMediaFile(input,invalid,"mp3",new CancellationToken(true)),"Cancel web conversion before execution");
            await Reject(()=>MediaTools.ExportMediaFile(audio,FileAt("sound.mp3"),"mp3",default),"Preserve existing export");
            expect(!File.Exists(invalid) && !Directory.EnumerateFiles(folder,".korvi-*").Any(),"No failed media outputs left behind");
        }finally{
            MediaTools.TestInstall=previous;
            Environment.SetEnvironmentVariable("KORVI_TEST_HOME",home);
        }
    }
}
#endif
