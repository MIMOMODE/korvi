#if DEBUG
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Text;

namespace Korvi;

static partial class Checks
{
    sealed class VodPeer(Dictionary<string,byte[]> files):HttpMessageHandler
    {
        public readonly ConcurrentDictionary<string,int> Attempts=new();
        public string? FailOnce;
        int active;
        public int Peak;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken token){
            if(req.RequestUri?.Host!="media.test")throw new Exception("Unexpected origin");
            var name=req.RequestUri.AbsolutePath.TrimStart('/');
            var count=Attempts.AddOrUpdate(name,1,(_,n)=>n+1);
            if(name==FailOnce && count==1)return new(HttpStatusCode.ServiceUnavailable);
            if(!files.TryGetValue(name,out var data))throw new Exception("Missing fixture "+name);
            int running=Interlocked.Increment(ref active);
            lock(Attempts)Peak=Math.Max(Peak,running);
            try{
                await Task.Delay(10,token);
                if(req.Headers.Range?.Ranges.SingleOrDefault() is {} range){
                    var response=new HttpResponseMessage(HttpStatusCode.PartialContent){
                        Content=new ByteArrayContent(data,(int)range.From!.Value,(int)(range.To!.Value-range.From.Value+1))};
                    response.Content.Headers.ContentRange=new(range.From.Value,range.To.Value,data.Length);
                    return response;
                }
                return new(HttpStatusCode.OK){Content=new ByteArrayContent(data),RequestMessage=req};
            }finally{Interlocked.Decrement(ref active);}
        }
    }

    static async Task StreamingTests(string root){
        var origin=new Uri("https://media.test/folder/master.m3u8");
        VodManifest Parse(string text)=>new(origin,Encoding.UTF8.GetBytes(text));
        Task<VodManifest> NoLoad(Uri u)=>throw new Exception("Unexpected manifest request");
        async Task Refused(string body,string reason){
            try{await Parse(body).Select(new(),NoLoad);}
            catch(InvalidDataException e) when(e.Message==reason){Expect(true,"VOD refused "+reason);return;}
            throw new Exception("Expected VOD rejection "+reason);
        }
        const string playlist="#EXTM3U\n#EXTINF:2.0,\nsample.ts\n#EXT-X-ENDLIST";
        await Refused("#EXTM3U\n#EXTINF:1,\nstream.ts","Live stream");
        await Refused("#EXTM3U\n#EXT-X-KEY:METHOD=AES-128,URI=\"test\"\n"+playlist,"Protected stream");
        await Refused("#EXTM3U\n#EXT-X-SESSION-KEY:METHOD=SAMPLE-AES","Protected stream");
        await Refused(playlist.Replace("sample.ts","https://127.0.0.1/sample.ts"),"Only public HTTPS links are accepted");
        await Refused(playlist.Replace("sample.ts","file:///C:/media"),"Only public HTTPS links are accepted");
        await Refused(playlist.Replace("sample.ts","#EXT-X-DISCONTINUITY\nsample.ts"),"Unsupported stream");
        await Refused("<MPD type=\"dynamic\"/>","Live stream");
        await Refused("<MPD><Period><ContentProtection/></Period></MPD>","Protected stream");
        await Refused("<!DOCTYPE MPD SYSTEM 'https://media.test/secret'><MPD/>","Invalid stream manifest");
        const string dash="""
            <MPD type="static" mediaPresentationDuration="PT6S" xmlns="urn:mpeg:dash:schema:mpd:2011">
              <BaseURL>../media/</BaseURL><Period>
                <AdaptationSet mimeType="video/mp4" codecs="avc1.4d401f">
                  <SegmentTemplate timescale="100" startNumber="7" initialization="init-$RepresentationID$.mp4" media="$Number%03d$-$Time$.m4s">
                    <SegmentTimeline><S t="0" d="200" r="-1"/></SegmentTimeline>
                  </SegmentTemplate>
                  <Representation id="q" bandwidth="320000" height="360"/>
                </AdaptationSet>
                <AdaptationSet mimeType="audio/mp4" lang="fra">
                  <Representation id="s" bandwidth="64000"><BaseURL>audio.mp4</BaseURL>
                    <SegmentList><Initialization range="0-31"/><SegmentURL mediaRange="32-1023"/></SegmentList>
                  </Representation>
                </AdaptationSet>
              </Period>
            </MPD>
            """;
        var doc=Parse(dash);
        var selection=await doc.Select(new(),NoLoad);
        Expect(doc.Catalog.Videos[0].Height==360 && doc.Catalog.Videos[0].Duration==6 &&
            selection.Video.Parts[3].Url.AbsoluteUri=="https://media.test/media/009-400.m4s" &&
            selection.AudioLanguage=="fra" && selection.Audio!.Parts[1].End==1023,
            "DASH template, bounded timeline, inheritance and SegmentList ranges");
        await Refused(dash.Replace("r=\"-1\"","r=\"25000\""),"Unsupported stream");
        await Refused(dash.Replace("../media/","https://localhost/"),"Only public HTTPS links are accepted");
        var hls=Parse("""
            #EXTM3U
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="A",NAME="French",LANGUAGE="fr",URI="audio.m3u8"
            #EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="T",NAME="Arabic",LANGUAGE="ar",URI="subs.m3u8"
            #EXT-X-STREAM-INF:BANDWIDTH=120000,RESOLUTION=640x360,CODECS="avc1.4d,mp4a.40",AUDIO="A",SUBTITLES="T"
            small.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=520000,RESOLUTION=1280x720,AUDIO="A",SUBTITLES="T"
            big.m3u8
            """);
        var chosen=await hls.Select(new(1,0,0,hls.Catalog.Identity),uri=>Task.FromResult(Parse(uri.AbsolutePath switch{
            "/folder/big.m3u8"=>"""
                #EXTM3U
                #EXT-X-MAP:URI="all.mp4",BYTERANGE="50@0"
                #EXTINF:1,
                #EXT-X-BYTERANGE:200@50
                all.mp4
                #EXTINF:1,
                #EXT-X-BYTERANGE:50
                all.mp4
                #EXT-X-ENDLIST
                """,
            "/folder/subs.m3u8"=>playlist.Replace(".ts",".vtt"),
            "/folder/audio.m3u8"=>playlist.Replace(".ts",".aac"),
            _=>throw new Exception("Unselected variant fetched")
        })));
        Expect(chosen.Video.Parts[2].Start==250 && chosen.AudioLanguage=="fr" && chosen.SubtitleLanguage=="ar" &&
            hls.Catalog.Videos[0].Codecs=="avc1.4d,mp4a.40","HLS quality, external audio, subtitles and implicit byte-range offsets");
        await Reject(()=>hls.Select(new(Identity:doc.Catalog.Identity),NoLoad),"Changed playlist cannot reuse prior selection");
        await Reject(()=>hls.Select(new(10),NoLoad),"Unavailable VOD quality cannot silently fall back");
        var sensitive=Parse("#EXTM3U\n#EXT-X-STREAM-INF:AUDIO=\"https://media.test/?key=private\"\nchild.m3u8?key=private");
        Expect(!System.Text.Json.JsonSerializer.Serialize(sensitive.Catalog).Contains("private"),
            "Manifest labels and group IDs do not expose signed URLs");

        string? directory=Environment.GetEnvironmentVariable("KORVI_TEST_FFMPEG");
        if(string.IsNullOrWhiteSpace(directory))return;
        var previous=MediaTools.TestInstall;
        try{
            var tools=await MediaTools.InspectTools(directory,default);
            MediaTools.TestInstall=tools;
            string folder=Directory.CreateDirectory(Path.Combine(root,"vod")).FullName;
            async Task Generate(params string[] options){
                var start=new ProcessStartInfo(Path.Combine(tools.Directory,"ffmpeg.exe")){
                    WorkingDirectory=folder,UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true};
                string[] args=["-nostdin","-v","error","-f","lavfi","-i","testsrc2=size=160x90:rate=12:duration=3",
                    "-f","lavfi","-i","sine=frequency=440:sample_rate=48000:duration=3","-map","0:v","-map","1:a",
                    "-c:v","libx264","-preset","ultrafast","-g","12","-threads","1","-c:a","aac",..options];
                foreach(string option in args)start.ArgumentList.Add(option);
                using var child=Process.Start(start)??throw new Exception("Cannot start FFmpeg fixture");
                var error=child.StandardError.ReadToEndAsync();
                await child.WaitForExitAsync();
                if(child.ExitCode!=0)throw new Exception(await error);
            }
            await Generate("-f","hls","-hls_time","1","-hls_playlist_type","vod","-hls_segment_filename","clip-%02d.ts","clip.m3u8");
            await Generate("-f","hls","-hls_time","1","-hls_playlist_type","vod","-hls_segment_type","fmp4",
                "-hls_flags","single_file","-hls_segment_filename","ranges.mp4","ranges.m3u8");
            await Generate("-f","dash","-seg_duration","1","-adaptation_sets","id=0,streams=v id=1,streams=a","film.mpd");
            var files=Directory.GetFiles(folder).ToDictionary(p=>Path.GetFileName(p),File.ReadAllBytes);
            var peer=new VodPeer(files){FailOnce="clip-01.ts"};
            files.Add("master.m3u8",Encoding.UTF8.GetBytes("""
                #EXTM3U
                #EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="captions",LANGUAGE="fra",NAME="French",URI="captions.m3u8"
                #EXT-X-STREAM-INF:BANDWIDTH=900000,RESOLUTION=160x90,SUBTITLES="captions"
                clip.m3u8
                """));
            files.Add("captions.m3u8",Encoding.UTF8.GetBytes(
                "#EXTM3U\n#EXTINF:1.5,\n1.vtt\n#EXTINF:1.5,\n2.vtt\n#EXT-X-ENDLIST"));
            files.Add("1.vtt",Encoding.UTF8.GetBytes("WEBVTT\n\n00:00:00.100 --> 00:00:01.000\nFirst\n"));
            files.Add("2.vtt",Encoding.UTF8.GetBytes("WEBVTT\n\n00:00:01.510 --> 00:00:02.200\nSecond\n"));
            using var http=new HttpTransfers(()=>0,peer);
            foreach(string manifest in new[]{"master.m3u8","film.mpd","ranges.m3u8"}){
                string url="https://media.test/"+manifest;
                var catalog=await http.InspectStream(url,default);
                bool captions=manifest=="master.m3u8";
                var job=new Transfer{StreamChoice=new(Subtitle:captions?0:-1,Identity:catalog.Identity),Name=manifest+".mkv",Sources=[url]};
                string output=Path.Combine(folder,job.Name);
                if(captions){
                    try{await http.FetchStream(job,folder,1,default);throw new Exception("Expected dropped segment");}
                    catch(HttpRequestException e) when(e.StatusCode==HttpStatusCode.ServiceUnavailable){}
                    Expect(!File.Exists(output) && job.Bytes==files["clip-00.ts"].Length,
                        "Interrupted VOD checkpoints only ordered durable segments");
                    job=System.Text.Json.JsonSerializer.Deserialize<Transfer>(System.Text.Json.JsonSerializer.Serialize(job))!;
                    var partial=Path.Combine(folder,".fg-"+job.Id+".vod","track-0.ts");
                    var good=await File.ReadAllBytesAsync(partial);
                    var altered=good.ToArray();altered[0]^=1;
                    await File.WriteAllBytesAsync(partial,altered);
                    try{await http.FetchStream(job,folder,4,default);throw new Exception("Damaged prefix accepted");}
                    catch(InvalidDataException e) when(e.Message=="Stream checkpoint damaged"){}
                    Expect(!File.Exists(output) && peer.Attempts["clip-00.ts"]==1,
                        "Tampering with the stream checkpoint blocks continuation without overwriting the output");
                    await File.WriteAllBytesAsync(partial,good);
                    var media=files["clip.m3u8"];
                    files["clip.m3u8"]=[..media,..Encoding.UTF8.GetBytes("\n#new-source")];
                    try{await http.FetchStream(job,folder,4,default);throw new Exception("Changed rendition accepted");}
                    catch(InvalidDataException e) when(e.Message=="Stream changed"){}
                    files["clip.m3u8"]=media;
                    Expect(!File.Exists(output),"A changed child playlist cannot mix old and new media segments");
                }
                if(manifest=="ranges.m3u8"){
                    job.Sha256=new string('0',64);
                    try{await http.FetchStream(job,folder,4,default);throw new Exception("Bad checksum accepted");}
                    catch(InvalidDataException e) when(e.Message=="SHA-256 mismatch"){}
                    job.Sha256=null;
                    Expect(!File.Exists(output) && peer.Attempts["ranges.mp4"]==4,
                        "HLS init + three byte ranges downloaded, invalid expected checksum prevents publication");
                }
                await http.FetchStream(job,folder,16,default);
                var report=await MediaTools.InspectAsync(output,default);
                Expect(report.Videos==1 && report.Audio.Length==1 && report.Subtitles==(captions?1:0) && report.Duration is >2.8 and <3.4 &&
                    job.Bytes==new FileInfo(output).Length && await HttpTransfers.VerifyFile(output,job.Hash!,default),
                    "Real FFmpeg verifies generated "+manifest+" video, audio, subtitle selection, duration and completed hash");
            }
            Expect(peer.Peak is >1 and <=4 && peer.Attempts["clip-00.ts"]==1 && peer.Attempts["ranges.mp4"]==4 &&
                !Directory.EnumerateDirectories(folder,"*.vod").Any(),
                "Resumed HLS reuses checked prefix, bounds concurrent requests and removes scratch files");
        }finally{MediaTools.TestInstall=previous;}
    }
}
#endif
