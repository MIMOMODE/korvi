#if DEBUG
using System.Diagnostics;

namespace Korvi;

static class YouTubeToolsChecks
{
    internal static async Task Run(string root,Action<bool,string> expect){
        async Task Reject(Func<Task> action,string description){
            try{await action();}
            catch(Exception e) when(e is InvalidDataException or MediaError or OperationCanceledException){expect(true,description);return;}
            throw new Exception(description);
        }
        string folder=Directory.CreateDirectory(Path.Combine(root,"YouTube tools")).FullName;
        string loader=Path.Combine(folder,"yt-dlp.exe"),runtime=Path.Combine(folder,"node.exe");
        var original=MediaTools.TestYouTubeInstall;
        var media=MediaTools.TestInstall;
        try{
            var env=new ProcessStartInfo();
            foreach(string key in new[]{"NODE_OPTIONS","NODE_PATH","PYTHONPATH","DENO_AUTH_TOKENS","FFREPORT","HTTPS_PROXY","PATH"})
                env.Environment[key]="untrusted";
            MediaTools.CleanYouTubeEnvironment(env);
            expect(!env.Environment.Values.Contains("untrusted") && env.Environment["PATH"]==Environment.SystemDirectory,
                "YouTube processes ignore inherited script options and custom executable search paths");
            expect(MediaTools.SupportsRuntime("node.exe","v22.0.0\r\n") &&
                MediaTools.SupportsRuntime("DENO.EXE","deno 2.3.0 (stable, release, x86_64-pc-windows-msvc)\r\nv8 13.6.233.10\r\n") &&
                !MediaTools.SupportsRuntime("node.exe","v21.9.0") && !MediaTools.SupportsRuntime("deno.exe","deno 2.2.9") &&
                !MediaTools.SupportsRuntime("node.exe","deno 2.3.0"),"YouTube runtime identity and minimum versions");
            await Reject(()=>MediaTools.InspectYouTubeTools("https://example.org/yt-dlp.exe",runtime,default),
                "YouTube setup accepts local tools only");
            await Reject(()=>MediaTools.InspectYouTubeTools(loader,Path.Combine(folder,"other.exe"),default),
                "YouTube setup rejects unexpected program names");
            await File.WriteAllTextAsync(loader,"fake");
            var stub=new byte[4096];stub[0]=(byte)'M';stub[1]=(byte)'Z';
            await File.WriteAllBytesAsync(runtime,stub);
            await Reject(()=>MediaTools.InspectYouTubeTools(loader,runtime,default),"YouTube inspection rejects non-Windows inputs");
            stub[1024]=45;
            await File.WriteAllBytesAsync(loader,stub);
            var candidate=await MediaTools.InspectYouTubeTools(loader,runtime,default);
            MediaTools.TestYouTubeInstall=candidate;
            expect(candidate.DownloaderHash.Length==64 && candidate.DownloaderHash!=candidate.RuntimeHash,
                "YouTube inspection hashes each program without launching it");
            using(var locked=await MediaTools.OpenYouTubeTools(default)){
                foreach(string path in new[]{locked.Downloader,locked.Runtime}){
                    bool refused=false;
                    try{using var handle=File.OpenWrite(path);}
                    catch(IOException){refused=true;}
                    expect(refused,"Program locked until download finishes · "+Path.GetFileName(path));
                }
            }
            await Reject(()=>MediaTools.OpenYouTubeTools(new CancellationToken(true)),"Cancelled YouTube approval opens no programs");
            await File.WriteAllBytesAsync(runtime,stub);
            await Reject(()=>MediaTools.OpenYouTubeTools(default),"Replacing a YouTube runtime invalidates approval");
            stub[1024]=0;
            await File.WriteAllBytesAsync(runtime,stub);
            MediaTools.TestYouTubeInstall=candidate with{DownloaderHash=new string('0',64)};
            await Reject(()=>MediaTools.OpenYouTubeTools(default),"Changing the yt-dlp hash invalidates approval");
            string? downloader=Environment.GetEnvironmentVariable("KORVI_TEST_YTDLP");
            string? js=Environment.GetEnvironmentVariable("KORVI_TEST_JS_RUNTIME");
            string? ffmpeg=Environment.GetEnvironmentVariable("KORVI_TEST_FFMPEG");
            if(string.IsNullOrWhiteSpace(downloader) || string.IsNullOrWhiteSpace(js) || string.IsNullOrWhiteSpace(ffmpeg))return;
            // Use only the test overrides. Neither configuration file is touched.
            var tools=await MediaTools.InspectYouTubeTools(downloader,js,default);
            var pair=await MediaTools.InspectTools(ffmpeg,default);
            MediaTools.TestInstall=pair with{ProbeHash=new string('0',64)};
            await MediaTools.ApproveYouTubeTools(tools,pair,default);
            expect(MediaTools.YouTubeAvailable && MediaTools.TestYouTubeInstall==tools && MediaTools.TestInstall==pair,
                "Official local yt-dlp, runtime, FFmpeg and FFprobe pass offline version checks");
            MediaTools.DisconnectYouTube();
            expect(MediaTools.TestYouTubeInstall==null && MediaTools.TestInstall==pair,
                "Disabling YouTube leaves audio tools available");
        }finally{
            MediaTools.TestInstall=media;
            MediaTools.TestYouTubeInstall=original;
        }
    }
}
#endif
