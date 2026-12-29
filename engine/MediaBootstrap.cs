using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;

namespace Korvi;

// Setup activates both tool pairs in one per-user DPAPI record. Explicit
// selections in Audio tools and YouTube tools remain independent overrides.
sealed record MediaPack(string Folder,MediaInstall? Media,YouTubeInstall? YouTube);
static partial class MediaTools
{
    static string PackPath(string root)=>Path.Combine(root,"media-pack.json");
    internal static MediaPack? ManagedSelection(string? root=null)=>LoadApproval<MediaPack>(PackPath(root??Bridge.Root));
    internal static async Task CheckPack(MediaPack pack,CancellationToken ct){
        if(pack.Media==null || pack.YouTube==null)throw new MediaError("Media setup is incomplete.");
        await CheckEncoder(pack.Media,ct);
        await CheckResolver(pack.YouTube,ct);
    }
    internal static Task Activate(string root,MediaPack pack,CancellationToken ct)=>SaveApproval(PackPath(root),pack,ct);
    static void DisableManaged(bool youtube){
        if(ManagedSelection() is not {} pack)return;
        // SaveApproval contains asynchronous file I/O. Keep the synchronous
        // Windows settings click independent of the UI synchronization context.
        var next=youtube?pack with{YouTube=null}:pack with{Media=null};
        Task.Run(()=>Activate(Bridge.Root,next,default)).GetAwaiter().GetResult();
    }
    internal static async Task VerifyConfigured(CancellationToken ct){
        var pair=Required();
        await CheckEncoder(pair,ct);
        await CheckResolver(ConfiguredYouTube()??throw new MediaError(MissingYouTubeTools),ct);
    }
}

internal static class MediaBootstrap
{
    // The installer carries the release pins. No remotely supplied manifest,
    // PATH lookup, system installation or webpage can select an executable.
    internal sealed record Binary(string Name,long Length,string Hash,string? Entry=null);
    internal sealed record Artifact(string Label,long Length,string Hash,string[] Urls,Binary[] Files);
    static readonly Binary Encoder=new("ffmpeg.exe",110590976,"ED8F66CB877087A96F5BBB40A2944F0E764F2AD8870D5CB647360D912E62BC07","ffmpeg-9.1-essentials_build/bin/ffmpeg.exe");
    static readonly Binary Probe=new("ffprobe.exe",110374912,"DF0199F606FAA88E9AD192732A7C3987ACFB647663534C297772E17730611A08","ffmpeg-9.1-essentials_build/bin/ffprobe.exe");
    static readonly Binary Node=new("node.exe",91081032,"48D1892809AC34D21AED7B21B3FBF6D6A4273B34A6637215E02F2D8FCEFCB38E","node-v24.24.0-win-x64/node.exe");
    static readonly Binary Downloader=new("yt-dlp.exe",23676803,"4ECF269CF8D492DF9A1E5C8B52658A2B531BB18CB7739045229707FA3D8C76B6");
    static readonly Artifact[] Packages=[
        new("FFmpeg and FFprobe",119467219,"B9BBBB3ACECE000CBEEC994F856649354E52C773807841E78908374B24D658FD",
            ["https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip",
             "https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip"],[Encoder,Probe]),
        new("Node.js",37858374,"97CDE0E6F2BFC44422CDB37EA507CA06F257B8BD70852EE532D44684E46561FC",
            ["https://nodejs.org/dist/v24.24.0/node-v24.24.0-win-x64.zip",
             "https://nodejs.org/download/release/v24.24.0/node-v24.24.0-win-x64.zip"],[Node]),
        new("yt-dlp",Downloader.Length,Downloader.Hash,
            ["https://github.com/yt-dlp/yt-dlp/releases/download/2026.12.12/yt-dlp.exe"],[Downloader])
    ];
    static readonly Binary[] Binaries=Packages.SelectMany(p=>p.Files).ToArray();
    const string Connection="Check your connection and select Retry tools.";
    static MediaPack Selection(string dir)=>new(dir,new(dir,Encoder.Hash,Probe.Hash),
        new(Path.Combine(dir,Downloader.Name),Path.Combine(dir,Node.Name),Downloader.Hash,Node.Hash));

    internal static async Task EnsureAsync(IProgress<string>? progress,CancellationToken ct){
        using var http=new HttpClient(new SocketsHttpHandler{
            UseCookies=false,AllowAutoRedirect=false,ConnectTimeout=TimeSpan.FromSeconds(20)
        }){Timeout=Timeout.InfiniteTimeSpan};
        http.DefaultRequestHeaders.UserAgent.ParseAdd($"Korvi-Setup/{typeof(MediaTools).Assembly.GetName().Version!.ToString(3)}");
        await EnsureAt(Bridge.Root,http,progress,ct).ConfigureAwait(false);
    }

    internal static bool Allowed(Uri url)=>url is {Scheme:"https",IsDefaultPort:true,UserInfo:"",Fragment:""} &&
        url.IdnHost is "www.gyan.dev" or "nodejs.org" or "github.com" or "release-assets.githubusercontent.com" or "objects.githubusercontent.com";

    static async Task<HttpResponseMessage> Open(HttpClient http,Uri url,CancellationToken ct){
        for(int hop=0;hop<6;hop++){
            if(!Allowed(url))throw new InvalidDataException("Unexpected download host");
            using var request=new HttpRequestMessage(HttpMethod.Get,url);
            var response=await http.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,ct);
            if(response.StatusCode==HttpStatusCode.OK)return response;
            using(response){
                if((int)response.StatusCode is >=300 and <400 && response.Headers.Location is Uri next)
                    url=new Uri(url,next);
                else throw new HttpRequestException("Media server unavailable",null,response.StatusCode);
            }
        }
        throw new InvalidDataException("Too many redirects");
    }

    // Pin the byte count as well as the digest. Do not unpack or execute a
    // response unless the entire stream matches the selected distribution.
    internal static async Task CopyVerified(Stream input,string path,long length,string hash,CancellationToken ct,
        Action<long>? update=null,CancellationTokenSource? idle=null){
        using var digest=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer=new byte[131072];
        long total=0;
        await using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,buffer.Length,true);
        while(true){
            idle?.CancelAfter(TimeSpan.FromSeconds(45));
            int n=await input.ReadAsync(buffer,ct);
            if(n==0)break;
            total+=n;
            if(total>length)throw new InvalidDataException("Incorrect tool size");
            digest.AppendData(buffer,0,n);
            await file.WriteAsync(buffer.AsMemory(0,n),ct);
            update?.Invoke(total);
        }
        if(total!=length || Convert.ToHexString(digest.GetHashAndReset())!=hash)
            throw new InvalidDataException("Tool checksum mismatch");
        await file.FlushAsync(ct);
    }

    internal static async Task Download(HttpClient http,Artifact asset,string path,IProgress<string>? progress,CancellationToken ct){
        for(int attempt=0;attempt<3;attempt++){
            ct.ThrowIfCancellationRequested();
            var uri=new Uri(asset.Urls[attempt%asset.Urls.Length]);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(45));
            progress?.Report($"Downloading {asset.Label}"+(attempt==0?"…":$" · attempt {attempt+1} of 3"));
            try{
                using var response=await Open(http,uri,timeout.Token);
                if(response.Content.Headers.ContentLength is long n && n!=asset.Length)
                    throw new InvalidDataException("Unexpected size");
                await using var data=await response.Content.ReadAsStreamAsync(timeout.Token);
                int last=-1;
                await CopyVerified(data,path,asset.Length,asset.Hash,timeout.Token,bytes=>{
                    int percent=(int)(bytes*100/asset.Length);
                    if(percent==last)return;
                    last=percent;
                    progress?.Report($"Downloading {asset.Label} · {percent}%");
                },timeout);
                return;
            }catch(Exception e) when(!ct.IsCancellationRequested && e is
                HttpRequestException or OperationCanceledException or IOException or InvalidDataException){
                File.Delete(path);
                if(attempt==2){
                    if(e is InvalidDataException)throw new MediaError($"{asset.Label} failed verification. No unverified program was run. Retry tools later.");
                    throw new MediaError($"Could not download {asset.Label}. "+Connection);
                }
                await Task.Delay(TimeSpan.FromSeconds(attempt+1),ct);
            }
        }
    }

    static async Task Extract(Artifact asset,string source,string folder,CancellationToken ct){
        if(asset.Files.Length==1 && asset.Files[0].Entry==null){
            File.Move(source,Path.Combine(folder,asset.Files[0].Name));return;
        }
        // Only two known archive layouts. Never use member paths as output paths.
        using var archive=ZipFile.OpenRead(source);
        foreach(var file in asset.Files){
            var entry=archive.GetEntry(file.Entry!)??throw new InvalidDataException();
            if(entry.Length!=file.Length)throw new InvalidDataException();
            using var data=entry.Open();
            await CopyVerified(data,Path.Combine(folder,file.Name),file.Length,file.Hash,ct);
        }
    }

    static bool OrdinaryFile(string path)=>File.Exists(path) && !File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint);
    static async Task<bool> Matches(string folder,Binary file,CancellationToken ct){
        string path=Path.Combine(folder,file.Name);
        if(!OrdinaryFile(path) || new FileInfo(path).Length!=file.Length)return false;
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,131072,true);
        return Convert.ToHexString(await SHA256.HashDataAsync(input,ct))==file.Hash;
    }
    static bool Owned(string tools,string? folder){
        if(string.IsNullOrWhiteSpace(folder) || !Path.IsPathFullyQualified(folder) ||
            !string.Equals(Path.GetDirectoryName(folder),tools,StringComparison.OrdinalIgnoreCase))return false;
        var name=Path.GetFileName(folder);
        return name.StartsWith("pack-",StringComparison.Ordinal) && Guid.TryParseExact(name[5..],"N",out _) &&
            Directory.Exists(folder) && !File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint);
    }
    static bool CleanFolder(string dir)=>Directory.EnumerateFileSystemEntries(dir).All(path=>
        OrdinaryFile(path) && Binaries.Any(f=>f.Name==Path.GetFileName(path)));

    // Restrict cleanup to the known paths inside a generated tool directory.
    // Unknown files and linked folders are never followed or removed.
    static void Cleanup(string tools,string? folder){
        try{
            if(!Owned(tools,folder))return;
            foreach(string name in Binaries.Select(f=>f.Name).Append("package.tmp")){
                string path=Path.Combine(folder!,name);
                if(OrdinaryFile(path))File.Delete(path);
            }
            if(!Directory.EnumerateFileSystemEntries(folder!).Any())Directory.Delete(folder!,false);
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
    }

    internal static async Task EnsureAt(string root,HttpClient http,IProgress<string>? progress,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        string tools=Path.Combine(root,"tools");
        string? pending=null;
        try{
            DownloadFolders.EnsureRoot(tools);
            var lockPath=Path.Combine(tools,"setup.lock");
            if(File.Exists(lockPath) && !OrdinaryFile(lockPath))throw new MediaError("Choose a standard local installation folder.");
            using var guard=Lock(lockPath);
            progress?.Report("Checking installed media tools…");
            string? prior=MediaTools.ManagedSelection(root)?.Folder;
            if(!Owned(tools,prior))prior=null;
            var ready=new HashSet<Artifact>();
            if(prior!=null){
                foreach(var asset in Packages){
                    bool valid=true;
                    foreach(var file in asset.Files)valid&=await Matches(prior,file,ct);
                    if(valid)ready.Add(asset);
                }
            }
            string dir;
            if(prior!=null && ready.Count==Packages.Length && CleanFolder(prior))dir=prior;
            else{
                if(new DriveInfo(Path.GetPathRoot(tools)!).AvailableFreeSpace<400L<<20)
                    throw new MediaError("Free 400 MiB on the Windows drive and select Retry tools.");
                dir=pending=Path.Combine(tools,"pack-"+Guid.NewGuid().ToString("N"));
                Guard.SafeDirectory(dir);
                var temp=Path.Combine(dir,"package.tmp");
                foreach(var asset in Packages){
                    ct.ThrowIfCancellationRequested();
                    if(ready.Contains(asset)){
                        foreach(var file in asset.Files)File.Copy(Path.Combine(prior!,file.Name),Path.Combine(dir,file.Name));
                    }else{
                        await Download(http,asset,temp,progress,ct);
                        progress?.Report($"Preparing {asset.Label}…");
                        await Extract(asset,temp,dir,ct);
                        File.Delete(temp);
                    }
                    foreach(var file in asset.Files)Guard.Mark(Path.Combine(dir,file.Name));
                }
            }
            ct.ThrowIfCancellationRequested();
            if(!CleanFolder(dir))throw new InvalidDataException("Unexpected media package entry");
            var pack=Selection(dir);
            progress?.Report("Checking FFmpeg, FFprobe, Node.js and yt-dlp…");
            // CheckPack revalidates the exact bytes under read locks before
            // any program starts. Only switch the active pack after all pass.
            await MediaTools.CheckPack(pack,ct);
            if(MediaTools.ManagedSelection(root)!=pack)await MediaTools.Activate(root,pack,ct);
            pending=null;
            if(prior!=null && dir!=prior)Cleanup(tools,prior);
            progress?.Report("Media tools ready");
        }catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
        catch(MediaError){throw;}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException){
            throw new MediaError("Cannot save media tools. Check free space and access to your Korvi folder, then select Retry tools.");
        }catch(Exception){
            throw new MediaError("Media tools could not be verified or unpacked. Run Retry tools to try again.");
        }finally{Cleanup(tools,pending);}
    }

    static FileStream Lock(string path){
        try{return new FileStream(path,FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);}
        catch(IOException){throw new MediaError("Another Korvi setup is preparing media tools. Retry when it finishes.");}
    }
}
