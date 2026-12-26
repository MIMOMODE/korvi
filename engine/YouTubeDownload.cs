using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Korvi;

sealed record YouTubeTrack(Uri Url,long Length,string Extension)
{
    // Split a single direct file at fixed boundaries. Checkpoints therefore
    // remain valid after a speed mode change or a fresh signed playback URL.
    internal VodManifest.Track Segments(){
        const int block=8<<20;
        if(Length==0)return new(Extension,[new(Url)]);
        var parts=new List<VodManifest.Part>();
        for(long start=0;start<Length;start+=block)
            parts.Add(new(Url,start,Math.Min(start+block,Length)-1));
        return new(Extension,parts.ToArray());
    }
}

sealed record YouTubePlan(string Identity,double Duration,YouTubeTrack[] Tracks)
{
    static MediaError Unsupported()=>new("No compatible direct YouTube stream was found. Try another public video or update the approved YouTube tools.");
    internal static bool IsPlayback(Uri uri)=>uri.Scheme=="https" && uri.IsDefaultPort && uri.UserInfo=="" &&
        uri.IdnHost.EndsWith(".googlevideo.com",StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath=="/videoplayback" && uri.Query.Length>=2 && uri.Fragment=="";
    static string Field(JsonElement source,string key)=>
        source.TryGetProperty(key,out var value) && value.ValueKind==JsonValueKind.String?value.GetString()!:"";
    static void RejectDrm(JsonElement source){
        if(source.TryGetProperty("has_drm",out var drm) && drm.ValueKind is not (JsonValueKind.Null or JsonValueKind.False))
            throw new InvalidDataException("Protected stream");
    }

    // Never keep the resolver's raw output. In particular the playback URLs
    // can contain a unique signature, an IP address and an expiry timestamp.
    internal static YouTubePlan Parse(string json,string id,string format){
        try{
            using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=12});
            var item=doc.RootElement;
            if(Field(item,"extractor")!="youtube" || Field(item,"id")!=id || format is not ("mp4" or "mp3"))
                throw new MediaError("The YouTube result did not match the selected video.");
            if(Field(item,"availability")!="public")throw new MediaError("Only public YouTube videos are supported. Korvi does not sign in.");
            if(Field(item,"live_status")!="not_live")throw new InvalidDataException("Live stream");
            RejectDrm(item);
            if(!item.TryGetProperty("duration",out var duration) || !duration.TryGetDouble(out var seconds) ||
               !(seconds>0 && seconds<=7*86400))throw Unsupported();
            var tracks=new List<YouTubeTrack>(2);
            var marker=new StringBuilder(id).Append('/').Append(format).Append('/').Append(seconds.ToString("R",CultureInfo.InvariantCulture));
            void Add(JsonElement track,bool video,bool audio){
                RejectDrm(track);
                var ext=Field(track,"ext");
                var codec=Field(track,"vcodec");
                var sound=Field(track,"acodec");
                var tag=Field(track,"format_id");
                var raw=Field(track,"url");
                if(Field(track,"protocol")!="https" || raw.Any(char.IsControl) || raw.Contains('\\') ||
                   tag.Length is <1 or >64 || tag.Any(c=>!(char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.')) ||
                   sound=="" || codec=="" || audio!=(sound!="none") || video!=(codec!="none") ||
                   (video?ext!="mp4":ext!="m4a" && !(format=="mp3" && ext=="webm")))throw Unsupported();
                var uri=Guard.Web(raw);
                if(!IsPlayback(uri))throw Unsupported();
                long length=0;
                if(track.TryGetProperty("filesize",out var size) && size.ValueKind!=JsonValueKind.Null &&
                   (!size.TryGetInt64(out length) || length<=0 || length>64L<<30))throw Unsupported();
                string? stamp=uri.Query[1..].Split('&').FirstOrDefault(x=>x.StartsWith("lmt=",StringComparison.Ordinal));
                // Without a revision marker, do not combine chunks from different URLs.
                marker.Append('/').Append(tag).Append('/').Append(ext).Append('/').Append(length)
                    .Append('/').Append(stamp??raw);
                tracks.Add(new(uri,length,ext=="m4a"?"mp4":ext));
            }
            if(item.TryGetProperty("requested_formats",out var selected) && selected.ValueKind!=JsonValueKind.Null){
                if(format!="mp4" || selected.GetArrayLength()!=2)throw Unsupported();
                Add(selected[0],true,false);
                Add(selected[1],false,true);
            }else Add(item,format=="mp4" || Field(item,"vcodec")!="none",true);
            return new(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(marker.ToString()))),seconds,tracks.ToArray());
        }catch(Exception e) when(e is JsonException or InvalidOperationException or FormatException){throw Unsupported();}
    }
}

static partial class MediaTools
{
    static readonly SemaphoreSlim ResolverSlots=new(2,2);
    const string YouTubeVideo="bv[protocol=https][ext=mp4][vcodec^=avc1]+ba[protocol=https][ext=m4a]/"+
        "b[protocol=https][ext=mp4][vcodec^=avc1]/bv[protocol=https][ext=mp4]+ba[protocol=https][ext=m4a]/b[protocol=https][ext=mp4]";
    const string YouTubeAudio="ba[protocol=https][ext=m4a]/ba[protocol=https][ext=webm]/b[protocol=https][ext=mp4]";
    const string Projection="%(.{id,extractor,availability,live_status,duration,has_drm,requested_formats,protocol,format_id,url,ext,acodec,vcodec,filesize})j";

#if DEBUG
    // Exercise the real resolver offline with self-authored metadata.
    internal static string? TestYouTubeFixture;
#endif
    internal static async Task<YouTubePlan> ResolveYouTube(string url,string format,CancellationToken ct,bool checkFormats=false){
        var id=YouTubeSource.Id(url);
        if(format is not ("mp4" or "mp3"))throw new InvalidDataException("Invalid batch");
        await ResolverSlots.WaitAsync(ct);
        DirectoryInfo? probe=null;
        try{
            using var tools=await OpenYouTubeTools(ct);
            var start=new ProcessStartInfo(tools.Downloader){
                UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
                RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,
                WorkingDirectory=Environment.SystemDirectory
            };
            CleanYouTubeEnvironment(start);
            string runtime=Path.GetFileNameWithoutExtension(tools.Runtime).ToLowerInvariant();
            if(runtime is not ("node" or "deno"))throw new MediaError("Choose an approved JavaScript runtime.");
            // On renewal, let the resolver probe its candidate formats before
            // returning new URLs. No browser profile, cookies, user config,
            // plugins, playlist expansion or external post-processing.
            string[] args=["--ignore-config","--no-plugin-dirs","--no-remote-components","--no-js-runtimes",
                "--js-runtimes",runtime+":"+tools.Runtime,"--no-cache-dir","--no-playlist","--no-cookies",
                "--no-cookies-from-browser",checkFormats?"--check-formats":"--no-check-formats","--use-extractors","^youtube$",
                "--socket-timeout","15","--extractor-retries","1","--simulate","--no-warnings",
                "--print",Projection,"--format",format=="mp4"?YouTubeVideo:YouTubeAudio];
            foreach(var arg in args)start.ArgumentList.Add(arg);
#if DEBUG
            if(TestYouTubeFixture is string fixture){
                start.ArgumentList.Add("--load-info-json");start.ArgumentList.Add(fixture);
            }else
#endif
            {start.ArgumentList.Add("--");start.ArgumentList.Add(url);}
            if(checkFormats){
                // yt-dlp writes a disposable sample in its working directory.
                // System32 is read-only and the user's transfer folder may
                // already contain unrelated files. Isolate each invocation.
                probe=Directory.CreateTempSubdirectory("Korvi-probe-");
                start.WorkingDirectory=probe.FullName;
            }
            var info=await RunYouTube(start,ct);
            return YouTubePlan.Parse(info,id,format);
        }finally{
            ResolverSlots.Release();
            if(probe!=null){
                try{
                    if(!probe.Attributes.HasFlag(FileAttributes.ReparsePoint)){
                        foreach(var file in probe.EnumerateFiles("tmp*.tmp"))
                            if(!file.Attributes.HasFlag(FileAttributes.ReparsePoint))file.Delete();
                        probe.Delete(false);
                    }
                }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
            }
        }
    }

    static Exception ResolveFailure(string text){
        bool Has(string part)=>text.Contains(part,StringComparison.OrdinalIgnoreCase);
        if(Has("sign in") || Has("private video") || Has("members-only") || Has("login required") || Has("captcha"))
            return new MediaError("YouTube requires sign-in or verification. Korvi cannot download this video.");
        if(Has("DRM"))return new InvalidDataException("Protected stream");
        if(Has("timed out") || Has("connection reset") || Has("unable to download webpage"))return new HttpRequestException();
        if(Has("unsupported url") || Has("no such option") || Has("javascript runtime"))
            return new MediaError("Check the approved versions of yt-dlp and the JavaScript runtime in Media → YouTube tools.");
        return new MediaError("YouTube did not offer a compatible stream. Try another public video or update the approved YouTube tools.");
    }

    static async Task<string> RunYouTube(ProcessStartInfo start,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        using var process=new Process{StartInfo=start};
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(90));
        try{
            if(!process.Start())throw new MediaError("Could not start yt-dlp.");
        }catch(System.ComponentModel.Win32Exception){throw new MediaError("Windows could not run yt-dlp. Check the approved YouTube tools.");}
        void Stop(){
            try{if(!process.HasExited)process.Kill(true);}
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
        }
        using var cancel=deadline.Token.Register(Stop);
        try{
            process.StandardInput.Close();
            try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}
            catch(Exception e) when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
            // Drain both pipes concurrently. Cap them independently and never
            // include command output, URLs or filesystem paths in user errors.
            async Task<string> Drain(StreamReader reader){
                try{return await ReadOutput(reader,null,deadline.Token);}
                catch{Stop();throw;}
            }
            var result=await Task.WhenAll(Drain(process.StandardOutput),Drain(process.StandardError));
            await process.WaitForExitAsync(deadline.Token);
            deadline.Token.ThrowIfCancellationRequested();
            if(process.ExitCode!=0)throw ResolveFailure(result[1]);
            return result[0];
        }catch(OperationCanceledException) when(!ct.IsCancellationRequested){
            throw new MediaError("YouTube did not respond in time. Check your connection and retry.");
        }finally{Stop();await process.WaitForExitAsync();}
    }
}

sealed partial class HttpTransfers
{
#if DEBUG
    internal Func<string,string,CancellationToken,bool,Task<YouTubePlan>>? TestYouTubeResolver;
#endif
    internal static void DeleteYouTubeFiles(Transfer job,string folder){
        string dir=StreamFolder(job,folder);
        if(!Directory.Exists(dir))return;
        Guard.SafeDirectory(dir);
        if(job.YouTubeFormat is "mp4" or "mp3")DropVodFile(Path.Combine(dir,"media."+job.YouTubeFormat));
        DeleteStreamFiles(job,folder);
    }

    internal async Task DownloadYouTube(Transfer job,string target,CancellationToken ct){
        // A media URL can expire before the first byte or between tracks.
        // Reopen the checkpoint so no uncommitted part can enter the result.
        bool refreshed=false;
        while(true){
            try{
                await DownloadYouTubeAttempt(job,target,ct,refreshed);
                return;
            }catch(HttpRequestException ex) when(ex.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Gone){
                ct.ThrowIfCancellationRequested();
                if(refreshed)throw new MediaError($"YouTube denied the stream after checking fresh links (HTTP {(int)ex.StatusCode}). Try again later.");
                refreshed=true;
                job.Speed=0;
            }catch(HttpRequestException ex) when(ex.StatusCode==HttpStatusCode.Unauthorized){
                throw new MediaError("YouTube requires authorization. Korvi only downloads public videos.");
            }
        }
    }

    async Task DownloadYouTubeAttempt(Transfer job,string target,CancellationToken ct,bool refreshed){
        if(job.YouTubeFormat is not ("mp4" or "mp3") || job.Sources.Length!=1 || job.Torrent || job.StreamChoice!=null)
            throw new InvalidDataException("Invalid batch");
        var format=job.YouTubeFormat;
        YouTubeSource.Validate(job.Sources[0],job.Name,format);
        var folder=Path.GetDirectoryName(target);
        if(string.IsNullOrEmpty(folder) || Path.GetFileName(target)!=job.Name)throw new InvalidDataException("Unsafe filename");
        ct.ThrowIfCancellationRequested();
        var dir=StreamFolder(job,folder);
        Guard.SafeDirectory(dir);
        string journal=Path.Combine(dir,"resume.json");
        var saved=await ReadCheckpoint(journal,ct);
        if(await ExistingOutput(job,target,saved,ct)){DeleteYouTubeFiles(job,folder);return;}
        if(!MediaTools.Available)throw new MediaError(MediaTools.MissingMessage);
        job.State="Metadata";
        job.Detail=refreshed?"Checking fresh YouTube links":"Checking the public YouTube video";
        Func<string,string,CancellationToken,bool,Task<YouTubePlan>> resolve=MediaTools.ResolveYouTube;
#if DEBUG
        resolve=TestYouTubeResolver??resolve;
#endif
        var plan=await resolve(job.Sources[0],format,ct,refreshed);
        if(saved!=null && saved.Identity!=plan.Identity){
            if(saved.Output!=null || saved.Tracks.Any(t=>t.Bytes!=0 || t.Count!=0))
                throw new MediaError("The YouTube tracks changed. Remove the partial download and choose the video again.");
            // A failed first request left no bytes to mix with the new URL.
            saved=saved with{Identity=plan.Identity};
            SaveStream(journal,saved);
        }
        if(saved==null){
            if(Directory.EnumerateFileSystemEntries(dir).Any(f=>f!=journal+".new"))throw new InvalidDataException("Stream checkpoint damaged");
            saved=new(plan.Identity,[new(),new(),new()]);
            SaveStream(journal,saved);
        }

        string staging=Path.Combine(dir,"media."+format);
        DropVodFile(staging);
        var inputs=new string[plan.Tracks.Length];
        job.Size=plan.Tracks.All(t=>t.Length>0)?plan.Tracks.Sum(t=>t.Length):0;
        job.Bytes=saved.Tracks.Sum(t=>t.Bytes);
        job.Previous=job.Bytes;
        job.State="Downloading";
        try{
            for(int i=0;i<plan.Tracks.Length;i++){
                var track=plan.Tracks[i];
                inputs[i]=Path.Combine(dir,$"track-{i}.{track.Extension}");
                await AssembleTrack(job,dir,inputs[i],saved,i,track.Segments(),1,journal,ct,track.Length);
                if(track.Length>0 && saved.Tracks[i].Bytes!=track.Length)throw new InvalidDataException("Wrong file length");
            }
            job.State="Checking";job.Speed=0;
            string label=format=="mp3"?"Encoding MP3":"Combining MP4 tracks";
            job.Detail=label;
            void Progress(double p)=>job.Detail=$"{label} · {p:P0}";
            if(format=="mp3"){
                var input=await MediaTools.InspectAsync(inputs[0],ct);
                if(input.Audio.Length!=1)throw new MediaError("The selected YouTube audio track is missing.");
                await MediaTools.ConvertAsync(inputs[0],staging,input.Audio[0],new(AudioFormat.MP3,320),ct,Progress);
            }else await MediaTools.MuxAsync(inputs[0],inputs.ElementAtOrDefault(1),null,staging,ct,Progress);
            var result=await MediaTools.InspectAsync(staging,ct);
            if(result.Videos!=(format=="mp4"?1:0) || result.Audio.Length!=1 ||
               Math.Abs(result.Duration-plan.Duration)>Math.Clamp(plan.Duration*.02,1.1,5))
                throw new MediaError("The output does not match the selected video's tracks or duration.");
            await PublishStream(job,target,staging,journal,saved,ct);
        }catch(InvalidDataException e) when(e.Message=="Unexpected mirror"){
            job.Bytes=saved.Tracks.Sum(t=>t.Bytes);
            throw new MediaError("YouTube redirected the media request. Retry to refresh the stream.");
        }catch{
            job.Bytes=saved.Tracks.Sum(t=>t.Bytes);
            throw;
        }finally{DropVodFile(staging);}
        DeleteYouTubeFiles(job,folder);
    }
}
