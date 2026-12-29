using MonoTorrent;
using MonoTorrent.Client;
using MonoTorrent.BEncoding;
using System.Net;
using System.Text.RegularExpressions;
namespace Korvi;

// A selective minimum includes the core files and the smallest voice pack.
sealed record RepackSelection(long MinimumBytes,long MaximumBytes,string[] Files,bool AudioOnly=false)
{
    public void Validate(long? total){
        if(total is null || MinimumBytes<=0 || MinimumBytes>=total || total>=MaximumBytes ||
            MaximumBytes>(1L<<40) || Files is not {Length:>=2 and <=32} ||
            Files.Any(f=>f==null || !Regex.IsMatch(f,@"^(?:ultra textures|[a-z]{3,25})\.doi\z")) ||
            !Files.Contains("english.doi") || Files.Distinct().Count()!=Files.Length)
            throw new InvalidDataException("Invalid selective repack description");
    }

    internal void Check(IEnumerable<(string Path,long Length)> members){
        var remaining=Files.ToHashSet(StringComparer.Ordinal);
        long mandatory=0,smallest=long.MaxValue;
        int installers=0,archives=0;
        foreach(var (path,length) in members){
            string file=path.ToLowerInvariant();
            if(length<=0)throw new InvalidDataException("Empty repack member");
            if(remaining.Remove(file)){
                if(file is not ("bonus.doi" or "ultra textures.doi"))smallest=Math.Min(smallest,length);
                continue;
            }
            if(file=="setup.exe")installers++;
            else if(Regex.IsMatch(file,@"^data\d{1,3}\.(?:dd|doi)\z"))archives++;
            else throw new InvalidDataException("Unlisted selective repack member");
            mandatory+=length;
        }
        bool missing=AudioOnly ? remaining.Contains("english.doi") || Files.Length-remaining.Count<2 :
            remaining.Count!=0;
        if(missing || archives==0 || installers!=1 || smallest==long.MaxValue)
            throw new InvalidDataException("Selective repack file list does not match the article");
        long delta=mandatory+smallest-MinimumBytes;
        if(delta < -0.055*(1L<<30) || delta >= (AudioOnly?0.1:0.055)*(1L<<30))
            throw new InvalidDataException("Selective repack files or minimum size do not match the article");
    }
}

sealed class Torrents(string cache,HttpTransfers http,Func<DownloadMode>? mode=null) : IDisposable
{
    readonly Lazy<ClientEngine> lazy=new(()=>new ClientEngine(Settings(cache),http.TorrentClients()));
    readonly SemaphoreSlim changingMode=new(1,1);
    internal static (int Global,int PerFile,int Connecting) Connections(DownloadMode mode)=>mode switch {
        DownloadMode.FullSpeed=>(256,160,24),
        DownloadMode.Gaming=>(32,16,4),
        _=>(80,60,8)
    };
    async Task ApplyMode(ClientEngine engine,DownloadMode target,CancellationToken ct){
        var limits=Connections(target);
        if(engine.Settings.MaximumConnections==limits.Global)return;
        await changingMode.WaitAsync(ct);
        try{
            if(engine.Settings.MaximumConnections!=limits.Global)
                await engine.UpdateSettingsAsync(new EngineSettingsBuilder(engine.Settings){
                    MaximumConnections=limits.Global,MaximumHalfOpenConnections=limits.Connecting
                }.ToSettings());
        }finally{changingMode.Release();}
    }
    static EngineSettings Settings(string cache){
#if DEBUG
        if(LocalSeed!=null)return OfflineSettings(cache,0);
#endif
        return new EngineSettingsBuilder {
            CacheDirectory=cache, AllowPortForwarding=false, AllowLocalPeerDiscovery=false,
            AutoSaveLoadFastResume=true, UsePartialFiles=true, MaximumConnections=Connections(DownloadMode.Balanced).Global,
            WebSeedDelay=TimeSpan.FromSeconds(20), WebSeedSpeedTrigger=16*1024
        }.ToSettings();
    }
#if DEBUG
    internal static PeerInfo? LocalSeed;
    internal static EngineSettings OfflineSettings(string cache,int port)=>new EngineSettingsBuilder{
        CacheDirectory=cache, AllowPortForwarding=false, AllowLocalPeerDiscovery=false,
        AutoSaveLoadDhtCache=false, DhtEndPoint=null, UsePartialFiles=true,WebSeedDelay=TimeSpan.FromSeconds(1),
        ListenEndPoints=new(){{"ipv4",new IPEndPoint(IPAddress.Loopback,port)}}
    }.ToSettings();
#endif
    public void Dispose(){ if(lazy.IsValueCreated) lazy.Value.Dispose();changingMode.Dispose(); }

    public static void ValidateAutomatic(Input input){
        var page=Guard.Web(input.AutomaticArticle!);
        bool online=page.Host=="online-fix.me" && Regex.IsMatch(page.AbsolutePath,
            @"^/(?:games/)?(?:[\w%-]+/){0,3}\d+-[\w%-]+\.html$",RegexOptions.IgnoreCase);
        bool dodi=page.Host=="dodi-repacks.site" && Regex.IsMatch(page.AbsolutePath,@"^/[\w-]+/?$");
        bool fitGirl=page.Host=="fitgirl-repacks.site" && Regex.IsMatch(page.AbsolutePath,@"^/[\w-]+/$") &&
            input.InfoHash?.Length==40 && input.Sources.Length==1 && input.Sources[0]=="magnet:?xt=urn:btih:"+input.InfoHash;
        if(!input.Torrent || input.Sources.Length!=1 || (!online && !dodi && !fitGirl) ||
            !page.IsDefaultPort || page.Query!="" || page.Fragment!="" ||
            !input.Name.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid automatic torrent request");
        var source=input.Sources[0];
        if(source.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase))return;
        var link=Guard.Web(source);
        if(link.AbsolutePath.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase)){
            if(Uri.UnescapeDataString(link.Segments[^1])!=input.Name || link.Port==2053 && !online)
                throw new InvalidDataException("Torrent filename or origin mismatch");
        }else if(link.Host!=page.Host || !Regex.IsMatch(link.AbsolutePath,@"^/(?:engine/download\.php|download/torrent/)"))
            throw new InvalidDataException("Unrecognized torrent link");
    }

    static string Canonical(string name)=>Regex.Replace(name.Normalize().ToLowerInvariant(),@"[^\p{L}\p{N}]","");
    // Match the full game title. In particular, a substring or article slug
    // must never turn a sequel, remake or different year into the same game.
    internal static bool DodiTitleMatches(string title,string name){
        static string TitleKey(string text){
            text=Regex.Replace(text,@"\s*[-–—]?\s*\[DODI\s+Repack(?:\s*,[^\]]*)?\]\s*(?:[-–—]\s*DODI Repacks)?$","",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"\s*[\[(]\s*(?:\+\s*update\s+)?(?:v(?:er(?:sion)?)?\.?\s*\d|build\s*#?\d|update\s*\d|multi\s*\d|all dlcs?|dlcs?\b|from\s*\d|fast install|bonus content)[^\])]*[\])]"," ",RegexOptions.IgnoreCase);
            text=Regex.Replace(text,@"[™®©’'‘]","").Normalize(System.Text.NormalizationForm.FormKC);
            return Regex.Replace(text.ToLowerInvariant(),@"[^\p{L}\p{N}]+"," ").Trim();
        }
        static string Version(string text){
            var value=Regex.Match(text,@"\b(?:v(?:er(?:sion)?)?\.?\s*(?:\d+(?:\.\d+){1,6}(?:\.?(?:hf|hotfix)\d+)?|\d{6,})|build\s*#?\d{3,}|update\s*\d+(?:\.\d+)*)\b",RegexOptions.IgnoreCase).Value;
            return Regex.Replace(value.ToLowerInvariant(),@"^v(?:er(?:sion)?)?\.?|[\s#]|(?:\.0)+$","");
        }
        var version=Version(name);
        if(version!="" && version!=Version(title))return false;
        var article=TitleKey(Regex.Replace(title,@"^\s*#?\d{1,6}\s*[-–—]\s*",""));
        var game=TitleKey(Regex.Replace(name,@"\.(?:bin|dd|doi|rar|7z|iso|zip|dat|pak|\d{3})$","",RegexOptions.IgnoreCase));
        return game.Length>=2 && (article==game || game==Regex.Replace(article,
            @" (?:complete|limited|deluxe|gold|ultimate|premium|supporter|season pass|standard|collectors|definitive) edition$",""));
    }

    internal static bool FitGirlTitleMatches(string title,string name){
        const string tag=" [FitGirl Repack]";
        if(!name.EndsWith(tag,StringComparison.OrdinalIgnoreCase))return false;
        string article=Regex.Split(title,@"\s+[-–—]\s+v?\d",RegexOptions.IgnoreCase)[0];
        string game=Canonical(name[..^tag.Length]);
        string standard=Regex.Replace(article,@"[:\s]+(?:gold|deluxe|complete|ultimate|definitive) edition$","",RegexOptions.IgnoreCase);
        return game.Length>=3 && (game==Canonical(article) || game==Canonical(standard));
    }
    static bool IsFitGirl(Transfer job)=>job.AutomaticArticle!=null &&
        new Uri(job.AutomaticArticle).Host=="fitgirl-repacks.site";

    internal static void CheckAutomaticContent(Torrent torrent,Transfer job){
        if(job.AutomaticArticle==null)return;
        if(job.CatalogBytes!=null){
            if(torrent.IsPrivate || torrent.Size!=job.CatalogBytes ||
               !StringComparer.OrdinalIgnoreCase.Equals(torrent.Name.Normalize()+".torrent",job.Name.Normalize()))
                throw new InvalidDataException("Public torrent name, size or visibility mismatch");
            job.Selection?.Validate(torrent.Size);
            job.Selection?.Check(torrent.Files.Select(f=>(f.Path,f.Length)));
        }
        // The article selects a game, never a stand-alone installer, shortcut or script.
        var page=new Uri(job.AutomaticArticle);
        bool hasData=false;
        foreach(var file in torrent.Files){
            if(Regex.IsMatch(file.Path,@"\.(?:exe|msi|scr|cmd|bat|lnk|ps1|vbs|js|hta)\.[^\\/]+$|\.(?:wsf|wsh|jse|vbe|msix|com)$",RegexOptions.IgnoreCase))
                throw BlockedMember(file.Path);
            if(Regex.IsMatch(file.Path,@"\.(?:rar|zip|7z|bin|iso|dat|pak|\d{3})$",RegexOptions.IgnoreCase) && file.Length>0)
                hasData=true;
            if(page.Host=="dodi-repacks.site" && file.Length>0 &&
               Regex.IsMatch(file.Path,@"(?:^|[\\/])data[0-9]{1,3}\.(?:dd|doi)$",RegexOptions.IgnoreCase))
                hasData=true;
        }
        if(!hasData)throw new InvalidDataException("No recognized game data in torrent");
        var link=job.Sources.Length==0?null:new Uri(job.Sources[0]);
        var name=Canonical(torrent.Name);
        var title=Canonical(job.Title);
        var slug=Canonical(Regex.Replace(Uri.UnescapeDataString(page.Segments[^1].Trim('/')),
            @"^\d+-|\.html$|-(?:po-seti|online)(?=\.html$)","",RegexOptions.IgnoreCase));
        if(link?.Host=="uploads.online-fix.me" && link.Port==2053){
            var folder=Canonical(Uri.UnescapeDataString(link.Segments[^2].Trim('/')));
            if(folder.Length==0 || !name.StartsWith(folder,StringComparison.Ordinal) ||
                !Regex.IsMatch(name[folder.Length..],@"^(?:$|bin$|rar$|zip$|7z$|ofme|v\d|build\d|steam|onlinefix)") ||
                !(title.Contains(folder) || slug.Contains(folder)))
                throw new InvalidDataException("Torrent does not match the selected game folder");
        }else if(page.Host=="online-fix.me" && torrent.Name.EndsWith("_Torrent",StringComparison.OrdinalIgnoreCase)){
            CheckOnlineParts(torrent,job.Title,slug);
        }else if(page.Host=="fitgirl-repacks.site"){
            if(job.InfoHash?.Length!=40 || torrent.IsPrivate || !FitGirlTitleMatches(job.Title,torrent.Name) ||
                !torrent.Files.Any(f=>f.Length>0 && Regex.IsMatch(f.Path,@"^fg-\d+\.bin$",RegexOptions.IgnoreCase)))
                throw new InvalidDataException("Torrent does not match the selected FitGirl release");
        }else if(page.Host=="dodi-repacks.site"){
            if(!DodiTitleMatches(job.Title,torrent.Name))
                throw new InvalidDataException("Torrent does not match the selected DODI release");
        }else{
            // Direct Online-Fix sources can use the article slug or translated title.
            var game=Canonical(Regex.Split(torrent.Name,@"\s*(?:\[|\(| - |–|—|v\d+\.)",RegexOptions.IgnoreCase)[0]);
            if(game.Length<2 || !(title.Contains(game) || slug.Contains(game) ||
                slug.Length>=3 && name.Contains(slug) || title.Length>=3 && name.Contains(title)))
                throw new InvalidDataException("Torrent does not match the selected article");
        }
    }

    // A shared client can use its server name rather than the base game.
    // Require the exact alias in both the article and the archive set.
    static void CheckOnlineParts(Torrent torrent,string title,string slug){
        var alias=torrent.Name[..^8];
        var key=Canonical(alias);
        if(key.Length<3 || !slug.Contains(key) ||
           !Regex.Matches(title,@"\(([^()]+)\)").Any(m=>Canonical(m.Groups[1].Value)==key))
            throw new InvalidDataException("Wrong client for the article");
        var parts=new HashSet<int>();
        var pattern=new Regex(@"^"+Regex.Escape(alias)+@"\.part(\d{1,4})\.(rar|exe)\z",RegexOptions.IgnoreCase);
        foreach(var file in torrent.Files){
            if(Regex.IsMatch(file.Path,@"^[^\\/]+\.(?:pdf|zip)\z",RegexOptions.IgnoreCase))continue;
            var part=pattern.Match(file.Path);
            if(!part.Success || file.Length<=0 || !int.TryParse(part.Groups[1].Value,out int number) ||
               number<1 || !parts.Add(number) || number>1 && file.Path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unexpected client archive");
        }
        if(parts.Count<2 || parts.Max()!=parts.Count)throw new InvalidDataException("Missing client volume");
    }

    // A few older DODI torrents append a web shortcut to the final shared
    // piece. Never publish it as a file. This exception is restricted to
    // hash-bound catalog metadata with the expected flat installer layout.
    internal static string? ExcludedMember(Torrent meta,Transfer? job){
        // A verification script can share the last piece with data.
        // Only isolate this exact filename in a title- and hash-bound FitGirl torrent.
        if(job!=null && IsFitGirl(job) && job.InfoHash?.Length==40 && meta.Files.Count is >=2 and <=512 &&
            meta.InfoHashes.V1?.ToHex().Equals(job.InfoHash,StringComparison.OrdinalIgnoreCase)==true &&
            FitGirlTitleMatches(job.Title,meta.Name)){
            var files=meta.Files.OrderBy(f=>f.OffsetInTorrent).ToArray();
            var end=files[^1];
            if(end.Path=="Verify BIN files before installation.bat" && end.Length is >0 and <=1024 &&
                end.StartPieceIndex==end.EndPieceIndex && end.StartPieceIndex==files[^2].EndPieceIndex)return end.Path;
        }
        if(job?.CatalogBytes!=meta.Size || job.InfoHash?.Length!=40 ||
           job.AutomaticArticle==null || new Uri(job.AutomaticArticle).Host!="dodi-repacks.site" ||
           !meta.Name.EndsWith("[DODI Repack]",StringComparison.OrdinalIgnoreCase) ||
           meta.Files.Count is <3 or >32 || job.Selection!=null)return null;
        var ordered=meta.Files.OrderBy(f=>f.OffsetInTorrent).ToArray();
        var last=ordered[^1];
        if(last.Length is <=0 or >1024 || !Regex.IsMatch(last.Path,@"^[\w .-]+\.url\z",RegexOptions.IgnoreCase) ||
            last.StartPieceIndex!=last.EndPieceIndex || last.StartPieceIndex!=ordered[^2].EndPieceIndex ||
            ordered.Count(f=>f.Path.Equals("Setup.exe",StringComparison.OrdinalIgnoreCase))!=1 ||
            ordered.SkipLast(1).Any(f=>!Regex.IsMatch(f.Path,@"^(?:Setup\.exe|data\d{1,3}\.(?:dd|doi))\z",RegexOptions.IgnoreCase)))
            return null;
        return last.Path;
    }
    // Preserve a useful error even when an HTML response has a .torrent suffix.
    internal static Torrent ReadMetadata(byte[] data){
        if(data.Length is <1 or >8*1024*1024 || !Torrent.TryLoad(data,out var meta))
            throw new InvalidDataException("Invalid torrent metadata");
        return meta;
    }
    static InvalidDataException BlockedMember(string path){
        var error=new InvalidDataException("Unsafe torrent member");
        // Keep the local explanation useful without publishing paths to the
        // native protocol, diagnostics or a tracker.
        error.Data["Korvi.BlockedMember"]=Path.GetFileName(path.Replace('/','\\'));
        return error;
    }
    static void CheckPath(string path){
        try{Guard.PathParts(path);}
        catch(InvalidDataException){throw new InvalidDataException("Unsafe torrent path");}
    }
    public static string Identity(Torrent meta,string? expected,Transfer? job=null){
        var hash=meta.InfoHashes.V1OrV2.ToHex().ToLowerInvariant();
        if(expected!=null && !new[]{meta.InfoHashes.V1?.ToHex(),meta.InfoHashes.V2?.ToHex()}.Contains(expected,StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Torrent info hash mismatch");
        if(meta.Files.Count is 0 or >50000 || meta.Size<=0 || meta.Size>(1L<<40) || meta.HttpSeeds.Any())
            throw new InvalidDataException("Unsupported torrent or web seed");
        try{Guard.FileName(meta.Name);}catch(InvalidDataException){throw new InvalidDataException("Unsafe torrent path");}
        var excluded=ExcludedMember(meta,job);
        var paths=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var f in meta.Files){
            CheckPath(f.Path);
            if(!paths.Add(f.Path.Replace('/','\\')))throw new InvalidDataException("Duplicate torrent member");
            if(f.Path!=excluded && Regex.IsMatch(f.Path,@"\.(lnk|url|hta|scr|cpl|cmd|bat|ps1|js|vbs|reg|pif)$",RegexOptions.IgnoreCase))
                throw BlockedMember(f.Path);
        }
        return hash;
    }
    static async Task CheckTrackers(IEnumerable<string> trackers,CancellationToken ct){
        var urls=trackers.Distinct().Take(65).ToArray();
        if(urls.Length>64) throw new InvalidDataException("Excessive tracker count");
        foreach(var raw in urls){
            if(!Uri.TryCreate(raw,UriKind.Absolute,out var u) || u.Scheme is not ("https" or "http" or "udp") ||
                u.UserInfo!="" || !u.Host.Contains('.') || u.IsLoopback) throw new InvalidDataException("Unsafe tracker");
            try {
                var ips=await Dns.GetHostAddressesAsync(u.Host,ct);
                if(!ips.All(Guard.Public)) throw new InvalidDataException("Private tracker refused");
            } catch(System.Net.Sockets.SocketException){ throw new InvalidDataException("Unresolved tracker"); }
        }
    }
    // A public catalog magnet carries a v1 info hash, not trusted trackers.
    // Keep tracker lists from third-party caches out of the engine.
    static readonly string[] PublicTrackers=[
        "udp://tracker.opentrackr.org:1337/announce","udp://open.stealth.si:80/announce",
        "udp://tracker.torrent.eu.org:451/announce","udp://open.demonii.com:1337/announce",
        "http://tracker.opentrackr.org:1337/announce"
    ];
    static async Task<string[]> CatalogTrackers(CancellationToken ct){
#if DEBUG
        if(LocalSeed!=null)return [];
#endif
        var checks=PublicTrackers.Select(async tracker=>{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(4));
            try{await CheckTrackers([tracker],timeout.Token);return tracker;}
            catch(InvalidDataException){return null;}
            catch(OperationCanceledException) when(!ct.IsCancellationRequested){return null;}
        });
        return (await Task.WhenAll(checks)).OfType<string>().ToArray();
    }

    internal static byte[] CatalogEnvelope(byte[] metadata,Transfer job,string[] trackers){
        var original=ReadMetadata(metadata);
        Identity(original,job.InfoHash,job);
        CheckAutomaticContent(original,job);
        return PublicEnvelope(metadata,job,trackers);
    }

    static byte[] PublicEnvelope(byte[] metadata,Transfer job,string[] trackers){
        var (source,_)=BEncodedDictionary.DecodeTorrent(metadata.AsSpan());
        var clean=new BEncodedDictionary {["info"]=source["info"]};
        if(trackers.Length>0){
            var tiers=new BEncodedList();
            foreach(var tracker in trackers)tiers.Add(new BEncodedList{new BEncodedString(tracker)});
            clean["announce"]=new BEncodedString(trackers[0]);
            clean["announce-list"]=tiers;
        }
        var bytes=clean.Encode();
        Identity(ReadMetadata(bytes),job.Hash??job.InfoHash,job);
        return bytes;
    }

    async Task<byte[]> CatalogMetadata(MagnetLink link,Transfer job,CancellationToken ct){
        var trackers=await CatalogTrackers(ct);
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        byte[] bytes;
        try{
            bytes=await http.Metadata("https://itorrents.net/torrent/"+job.InfoHash!.ToUpperInvariant()+".torrent",timeout.Token);
            // A cache can return HTTP 200 with a truncated bencoded response.
            // Retry missing metadata from the original magnet. Parsed metadata
            // still has to pass every identity check outside this retry block.
            if(!Torrent.TryLoad(bytes,out _))throw new InvalidDataException("Incomplete catalog metadata");
        }catch(Exception ex) when(!ct.IsCancellationRequested &&
            ex is HttpRequestException or IOException or OperationCanceledException or InvalidDataException){
            using var peers=CancellationTokenSource.CreateLinkedTokenSource(ct);
            peers.CancelAfter(TimeSpan.FromMinutes(3));
            var magnet=new MagnetLink(link.InfoHashes,null,trackers,[],null);
            bytes=(await lazy.Value.DownloadMetadataAsync(magnet,peers.Token)).ToArray();
        }
        if(bytes.Length>8*1024*1024)throw new InvalidDataException("Metadata too large");
        return CatalogEnvelope(bytes,job,trackers);
    }

    internal string PathFor(Transfer job)=>Path.Combine(cache,job.Id+".torrent");

    public Transfer Import(string source,BrowserTorrent? request=null){
        using var stream=File.OpenRead(source);
        if(request!=null){
            var finished=DateTimeOffset.FromUnixTimeMilliseconds(request.Finished).UtcDateTime;
            var written=File.GetLastWriteTimeUtc(stream.SafeFileHandle);
            if(stream.Length!=request.Size || Math.Abs((written-finished).TotalSeconds)>10)
                throw new InvalidDataException("Browser download changed");
        }
        if(stream.Length is <1 or >8*1024*1024) throw new InvalidDataException("Expected a torrent under 8 MiB");
        byte[] data=new byte[stream.Length];
        stream.ReadExactly(data);
        var torrent=ReadMetadata(data);
        var hash=Identity(torrent,null);
        var name=Path.GetFileName(source);
        Guard.Payload(name);
        if(!name.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Expected .torrent");
        var job=new Transfer{Batch=Guid.NewGuid().ToString(),Torrent=true,Name=name,Title=torrent.Name,
            InfoHash=hash,Sha256=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(data))};
        if(request!=null){
            job.Title=request.Title;
            job.Batch=request.Batch;
            job.AutomaticArticle=request.Article;
            job.Notify=request.Notify;
            CheckAutomaticContent(torrent,job);
        }
        Guard.SafeDirectory(cache);
        using var output=new FileStream(PathFor(job),FileMode.CreateNew,FileAccess.Write);
        output.Write(data);output.Flush(true);
        return job;
    }

    internal void VerifyPending(Transfer pending,Transfer incoming){
        var path=PathFor(pending);
        var file=new FileInfo(path);
        if(!file.Exists || file.Length is <=0 or >8*1024*1024 ||
           file.Attributes.HasFlag(FileAttributes.ReparsePoint))
            throw new InvalidDataException("Missing or invalid cached metadata");
        var bytes=File.ReadAllBytes(path);
        var torrent=ReadMetadata(bytes);
        var hash=Identity(torrent,pending.Hash,incoming);
        if(incoming.InfoHash!=null)Identity(torrent,incoming.InfoHash,incoming);
        if(torrent.IsPrivate || torrent.Size!=pending.Size ||
           (incoming.Sha256!=null && !Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes))
                .Equals(incoming.Sha256,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Pending torrent identity mismatch");
        CheckAutomaticContent(torrent,incoming);
        incoming.InfoHash??=hash;
        incoming.Hash=hash;
        incoming.Size=torrent.Size;
    }

    public string[] Members(Transfer job){
        if(job.State!="Review" || job.MetadataReview || job.Hash==null) throw new InvalidDataException("Metadata unavailable");
        var path=PathFor(job);
        if(new FileInfo(path).Length>8*1024*1024)throw new InvalidDataException("Torrent metadata too large");
        var torrent=ReadMetadata(File.ReadAllBytes(path));
        Identity(torrent,job.Hash,job);
        var excluded=ExcludedMember(torrent,job);
        return torrent.Files.Where(f=>f.Path!=excluded).Select(f=>f.Path+"   ("+Format.Bytes(f.Length)+")").ToArray();
    }
    public async Task Fetch(Transfer job,string root,Func<int> cap,CancellationToken ct,Func<bool>? gaming=null){
        job.State="Metadata";
        var url=job.Sources.FirstOrDefault() ?? "";
        string path=PathFor(job);
        Guard.SafeDirectory(cache);
        bool magnet=url.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase);
        byte[] bytes;
        bool cached=File.Exists(path);
        bool shared=magnet && job.InfoHash?.Length==40 && job.AutomaticArticle!=null &&
            new Uri(job.AutomaticArticle).Host=="online-fix.me" &&
            job.Name.EndsWith("_Torrent.torrent",StringComparison.OrdinalIgnoreCase);
        var staged=shared?HttpTransfers.OnlinePath(cache,job.InfoHash!):null;
        if(cached) bytes=await File.ReadAllBytesAsync(path,ct);
        else if(staged!=null && File.Exists(staged)){
            var file=new FileInfo(staged);
            if(file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.Length is <=0 or >8388608 ||
                !MagnetLink.Parse(url).InfoHashes.V1OrV2.ToHex().Equals(job.InfoHash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid shared torrent metadata");
            bytes=await File.ReadAllBytesAsync(staged,ct);
        }
        else if(url=="")throw new InvalidDataException("Local metadata missing. Reimport the torrent.");
        else if(magnet){
            var link=MagnetLink.Parse(url);
            var expected=link.InfoHashes.V1OrV2.ToHex();
            if(job.InfoHash!=null && !expected.Equals(job.InfoHash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Magnet identity mismatch");
            job.InfoHash=expected;
            if(job.AutomaticArticle!=null)job.AllowMetadata=true;
            if(!job.AllowMetadata){
                job.State="Review";
                job.Hash=expected;
                job.Detail="Approve peer contact to retrieve torrent metadata";
                job.TorrentSummary="Magnet info hash: "+expected;
                return;
            }
            if(job.CatalogBytes!=null || IsFitGirl(job))bytes=await CatalogMetadata(link,job,ct);
            else{
                await CheckTrackers(link.AnnounceUrls,ct);
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromMinutes(3));
                bytes=(await lazy.Value.DownloadMetadataAsync(new MagnetLink(link.InfoHashes,null,link.AnnounceUrls,[],null),timeout.Token)).ToArray();
            }
        } else bytes=await http.Metadata(url,ct);
        if(bytes.Length>8*1024*1024) throw new InvalidDataException("Metadata too large");
        if(job.Sha256!=null && !Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes)).Equals(job.Sha256,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Torrent metadata SHA-256 mismatch");
        Torrent torrent=ReadMetadata(bytes);
        var hash=Identity(torrent,job.ReviewedHash??job.InfoHash,job);
        var excluded=ExcludedMember(torrent,job);
        CheckAutomaticContent(torrent,job);
        if(shared){
            if(torrent.IsPrivate || torrent.Name+".torrent"!=job.Name)
                throw new InvalidDataException("Invalid shared client");
            // Drop third-party tracker lists before caching or contacting peers.
            bytes=PublicEnvelope(bytes,job,await CatalogTrackers(ct));
            torrent=ReadMetadata(bytes);
        }
        bool fileKeeper=Uri.TryCreate(url,UriKind.Absolute,out var page) && HttpTransfers.FileKeeperPage(page);
        if(fileKeeper && (torrent.IsPrivate || HttpTransfers.DisplayName(torrent.Name+".torrent")!=
            HttpTransfers.DisplayName(Uri.UnescapeDataString(page!.Segments[^1]))))
            throw new InvalidDataException("FileKeeper torrent name or visibility mismatch");
        if(!File.Exists(path)){
            await File.WriteAllBytesAsync(path+".new",bytes,ct);
            File.Move(path+".new",path,true);
            if(staged!=null)File.Delete(staged);
        }
        job.Size=torrent.Size;
        job.Hash=hash;
        job.TorrentSummary=torrent.Name+"\n"+torrent.Files.Count+" files   •   "+Format.Bytes(torrent.Size)+
            "\nInfo hash: "+hash+"\n\n"+string.Join("\n",torrent.Files.Take(12).Select(f=>f.Path==excluded?(IsFitGirl(job)?"[Verification script excluded]":"[Web shortcut excluded]"):f.Path))+
            (torrent.Files.Count>12 ? "\n…" : "");
        if(job.AutomaticArticle!=null)job.ReviewedHash=hash;
        if(job.ReviewedHash!=hash){
            job.State="Review";
            job.Detail="Review torrent identity and files in the desktop app";
            return;
        }
        // Public FileKeeper uploads can carry retired tracker domains. Keep
        // the verified original on disk and use the public tracker allowlist.
        // A catalog submission can reuse metadata from a pending FileKeeper
        // row. Validate the original bytes first, then replace old trackers.
        if(fileKeeper || (cached && (job.CatalogBytes!=null || IsFitGirl(job))))
            torrent=ReadMetadata(PublicEnvelope(bytes,job,await CatalogTrackers(ct)));
        await CheckTrackers(torrent.AnnounceUrls.SelectMany(t=>t),ct);
        var folder=Path.Combine(root,job.TorrentDirectory);
        Guard.SafeDirectory(folder);
        var engine=lazy.Value;
        using var mirror=http.AttachMirror(job,torrent,ct);
        var manager=await engine.AddAsync(torrent,folder);
        string? discard=null;
        try{
            if(excluded!=null){
                // The last piece is needed to hash the installer. Redirect any
                // overlapping bytes to an inert, disposable cache file *before*
                // starting the engine, even when the transfer is resumed.
                var file=manager.Files.Single(f=>f.Path==excluded);
                if(File.Exists(file.DownloadCompleteFullPath) || File.Exists(file.DownloadIncompleteFullPath))
                    throw new InvalidDataException("Unexpected existing excluded file");
                var temp=Path.Combine(cache,Guid.NewGuid().ToString("N")+".discard");
                await manager.MoveFileAsync(file,temp);
                if(!file.DownloadCompleteFullPath.Equals(temp,StringComparison.OrdinalIgnoreCase) ||
                   !file.DownloadIncompleteFullPath.StartsWith(temp+".",StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Could not isolate the excluded file");
                discard=temp;
                await manager.SetFilePriorityAsync(file,Priority.DoNotDownload);
            }
            bool online=job.AutomaticArticle!=null && new Uri(job.AutomaticArticle).Host=="online-fix.me";
            if((job.CatalogBytes!=null || fileKeeper || online || IsFitGirl(job)) && manager.Files.Count<=128 &&
               new DriveInfo(Path.GetPathRoot(folder)!).DriveFormat=="NTFS"){
                foreach(var file in manager.Files){
                    if(SparseParts.IsDataFile(file.Path,file.Length,online) &&
                       !File.Exists(file.DownloadCompleteFullPath))
                        SparseParts.Prepare(folder,file.DownloadIncompleteFullPath);
                }
            }
            job.State="Checking";
            job.CheckPercent=-1;
            manager.PieceHashed+=(_,e)=>{
                if(manager.State==TorrentState.Hashing)
                    Volatile.Write(ref job.CheckPercent,(int)(100L*(e.PieceIndex+1)/torrent.PieceCount));
            };
            int limit=-1,upload=-1,peers=-1;
            async Task SetLimits(){
                var next=cap();
                var target=gaming?.Invoke()==true?DownloadMode.Gaming:mode?.Invoke()??DownloadMode.Balanced;
                var upstream=target==DownloadMode.Gaming?32*1024:0;
                var connections=Connections(target).PerFile;
                if(limit==next && upload==upstream && peers==connections)return;
                await ApplyMode(engine,target,ct);
                limit=next;upload=upstream;peers=connections;
                await manager.UpdateSettingsAsync(new TorrentSettingsBuilder(manager.Settings){
                    MaximumDownloadRate=limit*1024,MaximumUploadRate=upload,MaximumConnections=peers
                }.ToSettings());
            }
            await SetLimits();
            await manager.StartAsync();
#if DEBUG
            if(LocalSeed!=null)await manager.AddPeerAsync(LocalSeed);
#endif
            long? quietSince=null;
            while(!manager.Complete){
                ct.ThrowIfCancellationRequested();
                if(manager.State==TorrentState.Error) throw new IOException("Torrent error");
                await SetLimits();
                bool downloading=manager.State==TorrentState.Downloading;
                // Hashing is a scan, not a new transfer. Keep the saved byte
                // count stable until the peer engine knows which pieces survived.
                if(downloading)job.Bytes=(long)(job.Size*manager.Progress/100.0);
                job.State=downloading?"Downloading":"Checking";
                job.Speed=downloading?manager.Monitor.DownloadRate:0;
                job.Streams=manager.OpenConnections;
                if(downloading && job.Speed==0 && job.Streams==0 && !job.UsingMirror){
                    quietSince??=Environment.TickCount64;
                    if(Environment.TickCount64-quietSince>=30000){
                        job.IssueCode="NoPeers";
                        job.Detail="Waiting for peers. Leave Manager open or try a torrent with active seeders.";
                    }
                }else{
                    quietSince=null;
                    if(job.IssueCode=="NoPeers"){job.IssueCode=null;job.Detail="";}
                }
                await Task.Delay(600,ct);
            }
            job.Bytes=job.Size;
        } finally {
            job.CheckPercent=-1;
            await manager.StopAsync(TimeSpan.FromSeconds(3));
            await engine.RemoveAsync(manager);
            if(discard!=null){
                File.Delete(discard);
                File.Delete(discard+".!mt");
            }
        }
        foreach(var file in Directory.EnumerateFiles(folder,"*",new EnumerationOptions {RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint})){
            Guard.Mark(file);
            if(Archives.IsFirst(Path.GetFileName(file)) || job.FromOnlineFix &&
                Regex.IsMatch(file,@"\.part0*1\.exe$",RegexOptions.IgnoreCase))job.HasArchive=true;
        }
    }
}
