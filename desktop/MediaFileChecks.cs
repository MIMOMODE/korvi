#if DEBUG
using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Korvi;

static class MediaFileChecks
{
    sealed class Peer(Dictionary<string,byte[]> data):HttpMessageHandler
    {
        public readonly ConcurrentDictionary<string,int> Requests=new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            if(req.RequestUri?.Host!="public.media.test" || req.Headers.Authorization!=null || req.Headers.Contains("Cookie"))
                throw new Exception("Unexpected media request.");
            var key=req.RequestUri.AbsolutePath.TrimStart('/');
            Requests.AddOrUpdate(key,1,(_,i)=>i+1);
            var bytes=data[key];
            var response=new HttpResponseMessage(HttpStatusCode.OK){RequestMessage=req};
            if(req.Headers.Range?.Ranges.SingleOrDefault() is {} range){
                long first=range.From!.Value,last=Math.Min(range.To??bytes.Length-1,bytes.Length-1);
                response.StatusCode=HttpStatusCode.PartialContent;
                response.Content=new ByteArrayContent(bytes,(int)first,(int)(last-first+1));
                response.Content.Headers.ContentRange=new(first,last,bytes.Length);
                response.Headers.ETag=new("\"media-fixture\"");
            }else response.Content=new ByteArrayContent(bytes);
            return Task.FromResult(response);
        }
    }

    internal static async Task Run(string root,Action<bool,string> expect){
        var toolDir=Environment.GetEnvironmentVariable("KORVI_TEST_FFMPEG");
        if(string.IsNullOrWhiteSpace(toolDir))return;
        string dir=Directory.CreateDirectory(Path.Combine(root,"media-downloads")).FullName;
        string PathFor(string name)=>Path.Combine(dir,name);
        Transfer Job(string source,string format,string kind="file")=>new(){
            Sources=["https://public.media.test/"+source+"?key=not-in-journal"],MediaFileFormat=format,MediaSourceKind=kind,
            Name="Export "+source+"."+format
        };
        var previous=MediaTools.TestInstall;
        try{
            var tools=await MediaTools.InspectTools(toolDir,default);
            MediaTools.TestInstall=tools;
            await MediaChecks.Fixture(tools,"-v","error","-f","lavfi","-i","color=c=blue:size=160x90:rate=10:duration=2",
                "-f","lavfi","-i","anullsrc=channel_layout=stereo:sample_rate=48000:d=2",
                "-map","0:v","-map","1:a","-c:v","libx264","-threads","1","-c:a","aac",PathFor("sample.mp4"));
            await MediaChecks.Fixture(tools,"-v","error","-i",PathFor("sample.mp4"),"-map","0:v","-c","copy",PathFor("video.mp4"),
                "-map","0:a","-c","copy",PathFor("audio.m4a"),"-map","0:v","-map","0:a","-c","copy","-f","mpegts",PathFor("part.ts"));
            var files=Directory.GetFiles(dir).ToDictionary(p=>Path.GetFileName(p),File.ReadAllBytes);
            void Text(string name,string value)=>files[name]=Encoding.UTF8.GetBytes(value);
            Text("master.m3u8","#EXTM3U\n#EXT-X-STREAM-INF:RESOLUTION=64x36,BANDWIDTH=40000\nlow.m3u8\n"+
                "#EXT-X-STREAM-INF:RESOLUTION=160x90,BANDWIDTH=200000\nclip.m3u8");
            Text("clip.m3u8","#EXTM3U\n#EXTINF:2,\npart.ts\n#EXT-X-ENDLIST");
            const string audio="<AdaptationSet mimeType=\"audio/mp4\"><Representation bandwidth=\"128000\"><BaseURL>audio.m4a</BaseURL></Representation></AdaptationSet>";
            const string video="<AdaptationSet mimeType=\"video/mp4\"><Representation height=\"90\"><BaseURL>video.mp4</BaseURL></Representation></AdaptationSet>";
            Text("video.mpd","<MPD mediaPresentationDuration=\"PT2S\"><Period>"+video+audio+"</Period></MPD>");
            Text("audio.mpd","<MPD mediaPresentationDuration=\"PT2S\"><Period>"+audio+"</Period></MPD>");
            Text("live.m3u8","#EXTM3U\n#EXTINF:2,\npart.ts");
            Text("private.mpd","<MPD><Period><ContentProtection/></Period></MPD>");
            files["protected.mp4"]=[0,0,0,8,.."ftyp"u8,0,0,0,8,.."mdat"u8,0,0,0,12,.."moov"u8,.."pssh"u8];
            var peer=new Peer(files);
            using var http=new HttpTransfers(()=>0,peer);
            Task Download(Transfer task)=>http.DownloadMediaFile(task,PathFor(task.Name),3,default);
            async Task Reject(Transfer task,string message){
                try{await Download(task);throw new Exception("Accepted "+message);}
                catch(InvalidDataException e) when(e.Message==message){
                    expect(!File.Exists(PathFor(task.Name)),message+" prevents publication · "+task.Name);
                }
            }
            foreach(var item in new[]{Job("live.m3u8","mp4","hls"),Job("private.mpd","mp3","dash"),Job("protected.mp4","mp4")}){
                await Reject(item,item.MediaSourceKind=="hls"?"Live stream":"Protected stream");
                HttpTransfers.DeleteMediaFiles(item,dir);
            }
            var pending=Job("sample.mp4","mp3");
            pending.Sha256=new string('0',64);
            await Reject(pending,"SHA-256 mismatch");
            var stage=PathFor(".fg-"+pending.Id+".vod");
            var source=Path.Combine(stage,"source.bin");
            expect(!File.ReadAllText(Path.Combine(stage,"resume.json")).Contains("not-in-journal"),
                "Media staging never stores the signed source URL");
            pending=JsonSerializer.Deserialize<Transfer>(JsonSerializer.Serialize(pending))!;
            pending.Sha256=null;
            await File.WriteAllBytesAsync(source,[0,1,2]);
            await Reject(pending,"Stream checkpoint damaged");
            await File.WriteAllBytesAsync(source,files["sample.mp4"]);
            await Download(pending);
            var recovered=await MediaTools.InspectAsync(PathFor(pending.Name),default);
            expect(peer.Requests["sample.mp4"]==1 && recovered.Videos==0 && recovered.Audio.Single().Codec=="mp3",
                "MP3 export resumes from the verified direct download after restart without another HTTP request");

            foreach(var item in new[]{Job("sample.mp4","mp4"),Job("master.m3u8","mp4","hls"),Job("clip.m3u8","mp3","hls"),
                Job("video.mpd","mp3","dash"),Job("video.mpd","mp4","dash"),Job("audio.mpd","mp3","dash")}){
                await Download(item);
                var output=PathFor(item.Name);
                var info=await MediaTools.InspectAsync(output,default);
                bool mp4=item.MediaFileFormat=="mp4";
                expect(info.Videos==(mp4?1:0) && info.Audio.Single().Codec==(mp4?"aac":"mp3") && info.Duration is >1.8 and <2.3 &&
                    item.Bytes==item.Size && item.Size==new FileInfo(output).Length && await HttpTransfers.VerifyFile(output,item.Hash!,default),
                    "Media download verified · "+item.Name);
                if(item.Name=="Export video.mpd.mp3")expect(!peer.Requests.ContainsKey("video.mp4"),
                    "MP3 from DASH downloads the dedicated audio representation alone");
            }
            expect(!peer.Requests.ContainsKey("low.m3u8") && !Directory.EnumerateDirectories(dir,"*.vod").Any(),
                "Automatic HLS selects the highest rendition and media exports clean up all staging files");
        }finally{MediaTools.TestInstall=previous;}
    }
}
#endif
