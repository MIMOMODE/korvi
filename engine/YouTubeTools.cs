using System.Diagnostics;

namespace Korvi;

sealed record YouTubeInstall(string Downloader,string Runtime,string DownloaderHash,string RuntimeHash);

// A browser request cannot choose a program or its arguments. Only the paths
// and hashes pinned by Setup or approved locally can be used for a transfer.
static partial class MediaTools
{
    internal const string MissingYouTubeTools="Run Korvi Setup to repair the automatic tools, or choose custom versions in Media → YouTube tools.";
    static string YouTubeConfig=>Path.Combine(Bridge.Root,"youtube-tools.json");

#if DEBUG
    internal static YouTubeInstall? TestYouTubeInstall;
#endif
    internal static YouTubeInstall? ConfiguredYouTube(){
#if DEBUG
        if(TestYouTubeInstall!=null || Environment.GetEnvironmentVariable("KORVI_TEST_HOME")!=null)return TestYouTubeInstall;
#endif
        var pair=LoadApproval<YouTubeInstall>(YouTubeConfig)??ManagedSelection()?.YouTube;
        return pair is {Downloader.Length:>0,Runtime.Length:>0,DownloaderHash.Length:64,RuntimeHash.Length:64}?pair:null;
    }
    internal static bool YouTubeAvailable=>ConfiguredYouTube() is {} pair && File.Exists(pair.Downloader) && File.Exists(pair.Runtime)
        && Configured() is {} media && Names.All(name=>File.Exists(Path.Combine(media.Directory,name)));

    internal static void DisconnectYouTube(){
#if DEBUG
        if(TestYouTubeInstall!=null || Environment.GetEnvironmentVariable("KORVI_TEST_HOME")!=null){TestYouTubeInstall=null;return;}
#endif
        DisableManaged(true);
        File.Delete(YouTubeConfig);
    }

    internal sealed record YouTubeLock(FileStream First,FileStream Second):IDisposable
    {
        internal string Downloader=>First.Name;
        internal string Runtime=>Second.Name;
        public void Dispose(){First.Dispose();Second.Dispose();}
    }

    static YouTubeLock OpenYouTubeFiles(string downloader,string runtime){
        if(!string.Equals(Path.GetFileName(downloader),"yt-dlp.exe",StringComparison.OrdinalIgnoreCase))
            throw new MediaError("Choose the standalone Windows yt-dlp.exe from the official release.");
        if(Path.GetFileName(runtime).ToLowerInvariant() is not ("node.exe" or "deno.exe"))
            throw new MediaError("Choose deno.exe (2.3 or newer) or node.exe (22 or newer).");
        FileStream? first=null;
        try{
            first=OpenRead(downloader);
            return new(first,OpenRead(runtime));
        }catch(Exception ex){
            first?.Dispose();
            if(ex is FileNotFoundException or DirectoryNotFoundException)throw new MediaError(MissingYouTubeTools);
            throw;
        }
    }
    static async Task<YouTubeInstall> InspectYouTubeFiles(YouTubeLock pair,CancellationToken ct){
        const string error="Choose Windows executables for yt-dlp and the JavaScript runtime.";
        return new(pair.Downloader,pair.Runtime,await Digest(pair.First,ct,error),await Digest(pair.Second,ct,error));
    }
    internal static async Task<YouTubeInstall> InspectYouTubeTools(string downloader,string runtime,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        using var pair=OpenYouTubeFiles(downloader,runtime);
        return await InspectYouTubeFiles(pair,ct);
    }
    internal static Task<YouTubeLock> OpenYouTubeTools(CancellationToken ct)=>
        OpenYouTubeTools(ConfiguredYouTube()??throw new MediaError(MissingYouTubeTools),ct);

    static async Task<YouTubeLock> OpenYouTubeTools(YouTubeInstall selected,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        var pair=OpenYouTubeFiles(selected.Downloader,selected.Runtime);
        try{
            if(await InspectYouTubeFiles(pair,ct)!=selected)
                throw new MediaError("A YouTube tool changed. Check its source and approve it again in Media → YouTube tools.");
            return pair;
        }catch{pair.Dispose();throw;}
    }

    // Exclude inherited script settings (especially NODE_OPTIONS), proxy
    // credentials, logging paths and custom search paths from the child.
    internal static void CleanYouTubeEnvironment(ProcessStartInfo info){
        info.Environment.Clear();
        foreach(var key in new[]{"SystemRoot","SystemDrive","WINDIR","TEMP","TMP","LOCALAPPDATA","APPDATA","USERPROFILE",
            "ProgramData","ProgramFiles","ProgramFiles(x86)","HOMEDRIVE","HOMEPATH","PROCESSOR_ARCHITECTURE","NUMBER_OF_PROCESSORS"})
            if(Environment.GetEnvironmentVariable(key) is string value)info.Environment[key]=value;
        info.Environment["PATH"]=Environment.SystemDirectory;
        info.Environment["NoDefaultCurrentDirectoryInExePath"]="1";
        info.Environment["DENO_NO_UPDATE_CHECK"]="1";
    }

    // The first tool invocations happen only after confirming the hashes.
    static Task<string> YouTubeToolVersion(string path,bool downloader,CancellationToken ct){
        var info=new ProcessStartInfo(path){
            UseShellExecute=false,CreateNoWindow=true,WorkingDirectory=Environment.SystemDirectory,
            RedirectStandardInput=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        CleanYouTubeEnvironment(info);
        if(downloader){
            foreach(var arg in new[]{"--ignore-config","--no-plugin-dirs","--no-remote-components","--no-js-runtimes"})
                info.ArgumentList.Add(arg);
        }
        info.ArgumentList.Add("--version");
        return RunTool(info,TimeSpan.FromSeconds(20),ct,null,
            $"Could not verify {Path.GetFileName(path)}. Choose a current Windows release.");
    }
    internal static bool SupportsRuntime(string runtime,string output){
        bool deno=Path.GetFileName(runtime).Equals("deno.exe",StringComparison.OrdinalIgnoreCase);
        string prefix=deno?"deno ":"v";
        string line=output.Trim().Split('\n')[0].Trim();
        return line.StartsWith(prefix,StringComparison.Ordinal) &&
            Version.TryParse(line[prefix.Length..].Split(' ')[0],out var version) &&
            version>=(deno?new Version(2,3):new Version(22,0));
    }
    static async Task CheckResolver(YouTubeInstall selected,CancellationToken ct){
        using var pair=await OpenYouTubeTools(selected,ct);
        if(!SupportsRuntime(pair.Runtime,await YouTubeToolVersion(pair.Runtime,false,ct)))
            throw new MediaError("Use Deno 2.3 or newer, or Node.js 22 or newer.");
        string output=await YouTubeToolVersion(pair.Downloader,true,ct);
        if(!Version.TryParse(output.Trim(),out var version) || version.Major<2025)
            throw new MediaError("Choose a current standalone yt-dlp.exe from the official release.");
    }
    internal static async Task ApproveYouTubeTools(YouTubeInstall selected,MediaInstall media,CancellationToken ct){
        await CheckResolver(selected,ct);
        // FFmpeg approval is shared with local audio export and video imports.
        if(media!=Configured())await Approve(media,ct);
        ct.ThrowIfCancellationRequested();
#if DEBUG
        if(TestYouTubeInstall!=null || Environment.GetEnvironmentVariable("KORVI_TEST_HOME")!=null){TestYouTubeInstall=selected;return;}
#endif
        await SaveApproval(YouTubeConfig,selected,ct);
    }
}
