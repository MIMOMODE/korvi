#if DEBUG
using System.Net;
using System.Text.Json;

namespace Korvi;

static class YouTubeDownloadChecks
{
    const string Id="ABcd1234_-E",Watch="https://www.youtube.com/watch?v="+Id;
    const string Base="https://fixture.googlevideo.com/videoplayback?lmt=42&token=fixture&track=";
    static object Track(bool video,int size)=>new {
        format_id=video?"137":"140",ext=video?"mp4":"m4a",url=Base+(video?"video":"audio"),
        filesize=size,vcodec=video?"avc1.4d401f":"none",acodec=video?"none":"mp4a.40.2",protocol="https",
        has_drm=false
    };
    static string Metadata(int video,int audio,bool cli=false){
        object[] tracks=[Track(true,video),Track(false,audio)];
        var result=new Dictionary<string,object>{
            ["title"]="Synthetic video",["id"]=Id,["webpage_url"]=Watch,["extractor"]="youtube",["extractor_key"]="Youtube",
            ["availability"]="public",["live_status"]="not_live",["duration"]=2,[cli?"formats":"requested_formats"]=tracks
        };
        return JsonSerializer.Serialize(result);
    }
    static Transfer Item(string format)=>new(){Name="Synthetic video."+format,MediaSourceKind="youtube",MediaFileFormat=format,Sources=[Watch]};

    sealed class VideoPeer(byte[] video,byte[] audio):HttpMessageHandler
    {
        public bool DenyAudio,WrongOrigin;
        public HttpStatusCode? RejectVideo;
        public int VideoRequests,AudioRequests;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            var uri=request.RequestUri!;
            if(uri.Host=="fixture.googlevideo.com"){
                var redirect=new HttpResponseMessage(HttpStatusCode.Found);
                redirect.Headers.Location=new Uri("https://"+(WrongOrigin?"other.test":"cdn.googlevideo.com")+uri.PathAndQuery);
                return Task.FromResult(redirect);
            }
            if(uri.Host!="cdn.googlevideo.com")throw new Exception("Unexpected HTTP origin");
            bool isVideo=uri.Query.EndsWith("=video",StringComparison.Ordinal);
            if(isVideo){
                VideoRequests++;
                if(RejectVideo is {} status)return Task.FromResult(new HttpResponseMessage(status));
            }
            else{
                AudioRequests++;
                if(DenyAudio)return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden));
            }
            var data=isVideo?video:audio;
            var range=request.Headers.Range!.Ranges.Single();
            long first=range.From!.Value,last=range.To!.Value;
            var response=new HttpResponseMessage(HttpStatusCode.PartialContent){
                RequestMessage=request,Content=new ByteArrayContent(data,(int)first,(int)(last-first+1))
            };
            response.Content.Headers.ContentRange=new(first,last,data.Length);
            return Task.FromResult(response);
        }
    }

    internal static async Task Run(string root,Action<bool,string> expect){
        string good=Metadata(12<<20,1024);
        var plan=YouTubePlan.Parse(good,Id,"mp4");
        var segments=plan.Tracks[0].Segments().Parts;
        expect(segments.Length==2 && segments[0].Start==0 && segments[0].End==8388607 &&
            segments[1].Start==8388608 && segments[1].End==(12<<20)-1,"YouTube ranges have stable non-overlapping boundaries");
        expect(YouTubePlan.Parse(good.Replace("token=fixture","token=renewed"),Id,"mp4").Identity==plan.Identity &&
            YouTubePlan.Parse(good.Replace("lmt=42","lmt=43"),Id,"mp4").Identity!=plan.Identity,
            "Refreshing YouTube signatures preserves a checkpoint only for the same content revision");
        foreach(var (field,value,why) in new[]{
            (Id,"invalid","wrong video"),("public","private","private video"),("not_live","is_live","live video"),
            ("\"has_drm\":false","\"has_drm\":true","protected media"),("https://fixture","http://fixture","insecure origin"),
            ("fixture.googlevideo.com","fixture.googlevideo.com.other.test","deceptive host"),
            ("videoplayback","redirect","unexpected endpoint"),("mp4a.40.2","none","missing audio"),
            ("\"https\"","\"m3u8_native\"","playlist"),("137","../../a","unsafe format ID")
        }){
            try{YouTubePlan.Parse(good.Replace(field,value),Id,"mp4");throw new Exception("Accepted "+why);}
            catch(Exception e) when(e is MediaError or InvalidDataException){
                expect(!e.Message.Contains("token="),"YouTube rejected "+why+" without exposing signed URLs");
            }
        }
        var folder=Directory.CreateDirectory(Path.Combine(root,"youtube")).FullName;
        var previous=MediaTools.TestInstall;
        var previousYouTube=MediaTools.TestYouTubeInstall;
        var previousFixture=MediaTools.TestYouTubeFixture;
        try{
            string? ffmpeg=Environment.GetEnvironmentVariable("KORVI_TEST_FFMPEG");
            if(string.IsNullOrWhiteSpace(ffmpeg))return;
            var tools=await MediaTools.InspectTools(ffmpeg,default);
            MediaTools.TestInstall=tools;
            string picture=Path.Combine(folder,"picture.mp4"),sound=Path.Combine(folder,"silence.m4a");
            await MediaChecks.Fixture(tools,"-v","error","-f","lavfi","-i","color=c=blue:size=160x90:rate=10:duration=2",
                "-f","lavfi","-i","anullsrc=channel_layout=stereo:sample_rate=48000:d=2",
                "-map","0:v","-c:v","libx264","-threads","1",picture,"-map","1:a","-c:a","aac",sound);
            var video=await File.ReadAllBytesAsync(picture);
            var audio=await File.ReadAllBytesAsync(sound);
            var peer=new VideoPeer(video,audio){DenyAudio=true};
            using var http=new HttpTransfers(()=>0,peer);
            var mp4=YouTubePlan.Parse(Metadata(video.Length,audio.Length),Id,"mp4");
            var mp3=YouTubePlan.Parse(JsonSerializer.Serialize(new{
                id=Id,extractor="youtube",availability="public",live_status="not_live",duration=2,format_id="140",
                ext="m4a",protocol="https",url=Base+"audio",vcodec="none",acodec="mp4a.40.2",filesize=audio.Length
            }),Id,"mp3");
            var yt=Environment.GetEnvironmentVariable("KORVI_TEST_YTDLP");
            var js=Environment.GetEnvironmentVariable("KORVI_TEST_JS_RUNTIME");
            if(!string.IsNullOrWhiteSpace(yt) && !string.IsNullOrWhiteSpace(js)){
                MediaTools.TestYouTubeInstall=await MediaTools.InspectYouTubeTools(yt,js,default);
                string info=Path.Combine(folder,"fixture.json");
                await File.WriteAllTextAsync(info,Metadata(video.Length,audio.Length,true));
                MediaTools.TestYouTubeFixture=info;
                var resolvedVideo=await MediaTools.ResolveYouTube(Watch,"mp4",default);
                var resolvedAudio=await MediaTools.ResolveYouTube(Watch,"mp3",default);
                expect(resolvedVideo.Identity==mp4.Identity && resolvedAudio.Identity==mp3.Identity,
                    "Real yt-dlp selects separate video and audio for MP4 and only audio for MP3 on an offline fixture");
                mp4=resolvedVideo;mp3=resolvedAudio;
            }
            var checks=new List<bool>();
            http.TestYouTubeResolver=(url,format,ct,check)=>{
                checks.Add(check);
                return Task.FromResult(format=="mp4"?mp4:mp3);
            };
            var job=Item("mp4");
            string target=Path.Combine(folder,job.Name);
            try{await http.DownloadYouTube(job,target,default);throw new Exception("Expected audio denial");}
            catch(MediaError e) when(e.Message.Contains("denied")){
                string journal=Directory.EnumerateFiles(folder,"resume.json",SearchOption.AllDirectories).Single();
                expect(checks.SequenceEqual([false,true]) && peer.VideoRequests==1 && peer.AudioRequests==2 &&
                    e.Message.Contains("403") && job.Streams==0,"A denied YouTube audio track gets one verified refresh and reuses the completed video");
                expect(!File.Exists(target) && job.Bytes==video.Length && !(await File.ReadAllTextAsync(journal)).Contains("token="),
                    "YouTube never publishes video without audio or saves signed URLs on stream denial");
            }
            peer.DenyAudio=false;
            var original=mp4;
            mp4=mp4 with{Identity=new string('A',64)};
            try{await http.DownloadYouTube(job,target,default);throw new Exception("Expected changed tracks rejection");}
            catch(MediaError e) when(e.Message.Contains("changed")){
                expect(peer.VideoRequests==1 && peer.AudioRequests==2 && !File.Exists(target),"A changed YouTube revision cannot mix with verified video bytes");
            }
            mp4=original;
            await http.DownloadYouTube(job,target,default);
            var infoVideo=await MediaTools.InspectAsync(target,default);
            expect(peer.VideoRequests==1 && peer.AudioRequests==3 && infoVideo.Videos==1 && infoVideo.Audio.Length==1 &&
                job.Bytes==job.Size && job.Hash!=null && await HttpTransfers.VerifyFile(target,job.Hash,default),
                "YouTube resumes after a trusted CDN redirect, muxes both tracks and verifies MP4");
            await http.DownloadYouTube(job,target,default);
            expect(peer.AudioRequests==3,"YouTube recognizes an already verified MP4 without re-downloading");
            job=Item("mp3");
            target=Path.Combine(folder,job.Name);
            peer.WrongOrigin=true;
            try{await http.DownloadYouTube(job,target,default);throw new Exception("Expected untrusted redirect rejection");}
            catch(MediaError e) when(e.Message.Contains("redirected")){
                expect(peer.AudioRequests==3 && !File.Exists(target),"YouTube refused a cross-origin redirect before opening the remote file");
            }
            peer.WrongOrigin=false;
            mp3=mp3 with{Identity=new string('A',64)}; // No bytes checkpointed. A new URL is safe.
            await http.DownloadYouTube(job,target,default);
            var infoAudio=await MediaTools.InspectAsync(target,default);
            expect(peer.VideoRequests==1 && peer.AudioRequests==4 && infoAudio.Videos==0 && infoAudio.Audio.Single().Codec=="mp3" &&
                infoAudio.Audio[0].BitRate==320000 && !Directory.EnumerateDirectories(folder,".fg-*").Any(),
                "YouTube converts only the audio track to a verified 320 kb/s MP3 and clears its staging files");
            foreach(var status in new[]{HttpStatusCode.Forbidden,HttpStatusCode.Gone,HttpStatusCode.Unauthorized}){
                checks.Clear();
                job=Item("mp4");
                job.Name=$"Renew-{(int)status}.mp4";
                target=Path.Combine(folder,job.Name);
                http.TestYouTubeResolver=(url,format,ct,check)=>{
                    checks.Add(check);
                    peer.RejectVideo=check?null:status;
                    return Task.FromResult(check?original:original with{Identity=new string('B',64)});
                };
                if(status==HttpStatusCode.Unauthorized){
                    try{await http.DownloadYouTube(job,target,default);throw new Exception("Expected authorization refusal");}
                    catch(MediaError e) when(e.Message.Contains("authorization")){
                        expect(checks.SequenceEqual([false]) && !File.Exists(target),"YouTube does not retry an authorization requirement");
                    }
                    HttpTransfers.DeleteYouTubeFiles(job,folder);
                    continue;
                }
                await http.DownloadYouTube(job,target,default);
                expect(checks.SequenceEqual([false,true]) && job.Streams==0 && job.Bytes==job.Size &&
                    job.Hash!=null && await HttpTransfers.VerifyFile(target,job.Hash,default),
                    $"YouTube recovers a zero-byte HTTP {(int)status} with a new verified selection");
            }
        }finally{
            MediaTools.TestInstall=previous;
            MediaTools.TestYouTubeInstall=previousYouTube;
            MediaTools.TestYouTubeFixture=previousFixture;
        }
    }
}
#endif
