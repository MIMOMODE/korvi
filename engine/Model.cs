using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace Korvi;

enum DownloadMode { Balanced, FullSpeed, Gaming }
enum CloseAction { Ask, Tray, Exit }

sealed record Options
{
    public string? DownloadRoot {get;set;}
    public Dictionary<string,string> CategoryFolders {get;set;}=new();
    public int Simultaneous {get;set;}=3;
    public int Connections {get;set;}=4;
    public int LimitKiB {get;set;}
    public bool Extract {get;set;}
    public bool ExtractOnlineFix {get;set;}
    public bool Notify {get;set;}=true;
    public int StartHour {get;set;}
    public int EndHour {get;set;}
    public DownloadMode Mode {get;set;}
    public CloseAction OnClose {get;set;}
    public int GamingKiB {get;set;}=1024;
    [JsonIgnore] public bool Gaming=>Mode==DownloadMode.Gaming;
    [JsonIgnore] public int FileSlots=>Mode switch {
        DownloadMode.Gaming=>1, DownloadMode.FullSpeed=>Math.Max(4,Simultaneous), _=>Simultaneous
    };
    [JsonIgnore] public int Streams=>Mode switch {
        DownloadMode.Gaming=>1, DownloadMode.FullSpeed=>16, _=>Connections
    };
    [JsonIgnore] public int Rate=>Mode switch {
        DownloadMode.Gaming=>LimitKiB==0?GamingKiB:Math.Min(LimitKiB,GamingKiB),
        DownloadMode.FullSpeed=>0,_=>LimitKiB
    };
    public bool CanRun(int hour) => StartHour==EndHour || (StartHour<EndHour
        ? hour>=StartHour && hour<EndHour : hour>=StartHour || hour<EndHour);
    public void Validate(){
        if(CategoryFolders==null || CategoryFolders.Count>6)throw new InvalidDataException("Invalid category folders");
        foreach(var (category,location) in CategoryFolders){
            if(!FileCategories.Known(category))throw new InvalidDataException("Invalid category");
            DownloadFolders.Normalize(location);
        }
        if (!Enum.IsDefined(Mode) || !Enum.IsDefined(OnClose) || GamingKiB is <16 or >1000000
            || Simultaneous is <1 or >12 || Connections is <1 or >16 || LimitKiB is <0 or >1000000
            || StartHour is <0 or >23 || EndHour is <0 or >23) throw new InvalidDataException("Invalid settings");
    }
}

sealed class Transfer
{
    public override string ToString()=>Name;
    public string Id {get;set;}=Guid.NewGuid().ToString("N");
    public string Batch {get;set;}="";
    public string Title {get;set;}="";
    // Null is the original Downloads/Korvi location, even after the preference changes.
    public string? DownloadRoot {get;set;}
    public string? FolderName {get;set;}
    // A shared media destination is already the final directory. Legacy
    // transfers keep their original per-batch directories and checkpoints.
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool SharedMediaFolder {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? RequestedName {get;set;}
    [JsonIgnore] public string TorrentDirectory=>FolderName==null?Id:"Torrent files";
    public string Name {get;set;}="";
    public string[] Sources {get;set;}=[];
    public string? Page {get;set;}
    public string? FileKeeper {get;set;}
    public string? DataNodes {get;set;}
    public string? Sha256 {get;set;}
    public string? Hash {get;set;}
    public string? InfoHash {get;set;}
    public string? ReviewedHash {get;set;}
    public string? AutomaticArticle {get;set;}
    public long? CatalogBytes {get;set;}
    public RepackSelection? Selection {get;set;}
    public string? TorrentSummary {get;set;}
    public bool Torrent {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public StreamChoice? StreamChoice {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? MediaFileFormat {get;set;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? MediaSourceKind {get;set;}
    [JsonIgnore] public string? YouTubeFormat=>MediaSourceKind=="youtube"?MediaFileFormat:null;
    [JsonIgnore] public bool UsesMediaTools=>StreamChoice!=null || MediaFileFormat!=null;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingDefault)] public bool Captured {get;set;}
    [JsonIgnore] internal PreparedFile? Prepared;
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public CaptureIdentity? ExpectedFile {get;set;}
    public bool AllowMetadata {get;set;}
    public bool HasArchive {get;set;}
    [JsonIgnore] public bool MetadataReview=>Torrent && !AllowMetadata && Sources.Length>0 && Sources[0].StartsWith("magnet:",StringComparison.OrdinalIgnoreCase);
    public bool Notify {get;set;}=true;
    public bool StartNotified {get;set;}
    public bool Unpacked {get;set;}
    public bool ExtractionFailed {get;set;}
    public bool RepairCheckFailed {get;set;}
    [JsonIgnore] public bool FromOnlineFix {
        get {
            if(Torrent)return AutomaticArticle?.StartsWith("https://online-fix.me/",StringComparison.OrdinalIgnoreCase)==true;
            if(Sources.Length==0 || !Uri.TryCreate(Sources[0],UriKind.Absolute,out var link))return false;
            return link.Host=="online-fix.me" || link.Host.EndsWith(".online-fix.me",StringComparison.Ordinal);
        }
    }
    [JsonIgnore] public int CheckPercent=-1;
    [JsonIgnore] public long MirrorUntil;
    [JsonIgnore] public bool UsingMirror=>State=="Downloading" && Environment.TickCount64<Interlocked.Read(ref MirrorUntil);
    public string State {get;set;}="Queued";
    public string Detail {get;set;}="";
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] public string? IssueCode {get;set;}
    public long Size {get;set;}
    public long Bytes {get=>Interlocked.Read(ref downloaded);set=>Interlocked.Exchange(ref downloaded,value);}
    long downloaded;
    public void AddBytes(long n)=>Interlocked.Add(ref downloaded,n);
    public string? Validator {get;set;}
    public int PartCount {get;set;}
    public bool DirectRanges {get;set;}
    public long FirstPartSize {get;set;}
    public int ActiveSource {get;set;}
    public int Renewals {get;set;}
    public int RetryCount {get;set;}
    public DateTime RetryAt {get;set;}
    // Browser resolution has a 120 s timeout. Allow one background poll as well.
    [JsonIgnore] public DateTime BrowserDeferredUntil;
    [JsonIgnore] public DateTime RetryDue=>State=="Refresh" ?
        (BrowserDeferredUntil>RetryAt.AddSeconds(150)?BrowserDeferredUntil:RetryAt.AddSeconds(150)) : RetryAt;
    [JsonIgnore] public long Speed;
    [JsonIgnore] public int Streams;
    [JsonIgnore] internal List<ConnectionInfo>? LiveConnections;
    [JsonIgnore] public long Previous;
    [JsonIgnore] public CancellationTokenSource? Stop;
    [JsonIgnore] public string? Requested;
    [JsonIgnore] public Task? Worker;
    [JsonIgnore] public volatile bool Removing;
    [JsonIgnore] public double Percent => Size>0 ? Math.Clamp(100.0*Bytes/Size,0,100) : 0;
    [JsonIgnore] public bool Busy=>Stop!=null;
    public bool NeedsRenewal()=>!Torrent && Renewals<3 &&
        (Page!=null || FileKeeper!=null || DataNodes!=null);
}

sealed class Library
{
    public Options Settings {get;set;}=new();
    public List<Transfer> Items {get;set;}=[];
}

static class Store
{
    public static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
    public static void Save(string path,Library state){
        var plain=JsonSerializer.SerializeToUtf8Bytes(state,Json);
        byte[] data=ProtectedData.Protect(plain,null,DataProtectionScope.CurrentUser);
        string temp=path+".new";
        using(var f=new FileStream(temp,FileMode.Create,FileAccess.Write,FileShare.None)){
            f.Write(data); f.Flush(true);
        }
        if(File.Exists(path)) File.Replace(temp,path,path+".bak",true);
        else File.Move(temp,path);
    }

    public static Library Load(string path){
        if(!File.Exists(path) && !File.Exists(path+".bak")) return new();
        foreach(string file in new[]{path,path+".bak"}){
            try {
                byte[] data=ProtectedData.Unprotect(File.ReadAllBytes(file),null,DataProtectionScope.CurrentUser);
                var state=JsonSerializer.Deserialize<Library>(data,Json)!;
                state.Settings.Validate();
                foreach(var t in state.Items){
                    if(t.FolderName!=null) Guard.FileName(t.FolderName);
                    if(t.State is "Connecting" or "Downloading" or "Checking" or "Metadata" or "Stopping" ||
                       t.State=="Waiting" && t.RetryCount==0)
                        t.State="Queued";
                    if(t.State=="Refresh" && t.RetryCount==0){
                        t.RetryCount=1;t.RetryAt=DateTime.UtcNow;
                    }
                    if(t.State=="Extracting") t.State="Complete";
                    if(t.Unpacked && t.FromOnlineFix && t.Detail.StartsWith("Extraction failed.",StringComparison.Ordinal)){
                        t.Unpacked=false;t.ExtractionFailed=false;t.Detail="Waiting for Online-Fix extraction";
                    }
                }
                return state;
            } catch(Exception ex) when(ex is IOException or CryptographicException or JsonException or InvalidDataException){}
        }
        throw new InvalidDataException("Cannot decrypt the saved queue. Preserve the queue and backup before recovery.");
    }
}

static partial class Guard
{
    [GeneratedRegex(@"^(con|prn|aux|nul|com[0-9¹²³]|lpt[0-9¹²³])(\.|$)", RegexOptions.IgnoreCase)]
    private static partial Regex Reserved();
    public static string FileName(string name){
        if(string.IsNullOrWhiteSpace(name) || name.Length>200 || name!=name.Trim() || name.EndsWith('.') ||
           name.IndexOfAny(Path.GetInvalidFileNameChars())>=0 || Reserved().IsMatch(name) ||
           Regex.IsMatch(name,@"[\u202a-\u202e\u2066-\u2069]"))
            throw new InvalidDataException("Unsafe filename");
        return name;
    }
    public static void Payload(string name){
        FileName(name);
        if(!Regex.IsMatch(name,@"\.(zip|7z|rar|bin|iso|dat|tar|gz|bz2|xz|zst|[0-9]{3}|torrent|pdf|mp4|mkv|webm|m4a|mov|m4v|ogg|opus|wav|aac|ts|mka|vtt|srt|flac|mp3|png|jpe?g|webp|txt)$",RegexOptions.IgnoreCase)
           || Regex.IsMatch(name,@"\.(exe|scr|cmd|lnk|url|bat|ps1|js|vbs|msi|hta|com|pif|dll|cpl|reg)\.",RegexOptions.IgnoreCase))
            throw new InvalidDataException("Executable or unsupported file. Choose a data archive.");
    }
    public static void PathParts(string name){
        foreach(var part in name.Replace('\\','/').TrimEnd('/').Split('/')) FileName(part);
    }
    public static void SafeDirectory(string path){
        Directory.CreateDirectory(path);
        if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new InvalidDataException("Linked directory refused");
    }
    public static bool Public(IPAddress address){
        if(address.IsIPv4MappedToIPv6) address=address.MapToIPv4();
        var b=address.GetAddressBytes();
        if(IPAddress.IsLoopback(address)) return false;
        if(b.Length==16) return (b[0]&0xe0)==0x20 && !(b[0]==0x20 && b[1]==2);
        return b[0] is not (0 or 10 or 127) && b[0]<224 &&
            !(b[0]==172 && b[1] is >=16 and <=31) && !(b[0]==169 && b[1]==254)
            && !(b[0]==192 && b[1] is 168 or 0) && !(b[0]==100 && b[1] is >=64 and <=127)
            && !(b[0]==198 && b[1] is 18 or 19);
    }
    static bool OnlineTorrent(Uri u){
        if(u.Host!="uploads.online-fix.me" || u.Port!=2053 || u.Query!="" || u.Fragment!="")return false;
        var parts=u.AbsolutePath.Split('/');
        if(parts.Length!=4 || parts[1]!="torrents" || !parts[3].EndsWith(".torrent",StringComparison.OrdinalIgnoreCase))return false;
        FileName(Uri.UnescapeDataString(parts[2]));
        FileName(Uri.UnescapeDataString(parts[3]));
        return true;
    }
    static bool DataNodesArchive(Uri u){
        if(u.Port!=8443 || u.Query!="" || u.Fragment!="" ||
           !Regex.IsMatch(u.Host,@"^node[0-9]{1,4}\.datanodes\.to\z") ||
           !Regex.IsMatch(u.AbsolutePath,@"^/d/[a-zA-Z0-9_-]{72}/[^/]+\z") ||
           u.OriginalString!=u.AbsoluteUri)return false;
        string name=Uri.UnescapeDataString(u.Segments[^1]);
        Payload(name);
        return Regex.IsMatch(name,@"\.(zip|rar|7z|tar|gz|bz2|xz|zst|bin|iso|dat|[0-9]{3})\z",RegexOptions.IgnoreCase);
    }
    public static Uri Web(string raw){
        if(raw.Length>8192 || !Uri.TryCreate(raw,UriKind.Absolute,out Uri? u) || u.Scheme!="https" ||
           (!u.IsDefaultPort && !OnlineTorrent(u) && !DataNodesArchive(u)) || u.UserInfo!="" || !u.Host.Contains('.') || u.IsLoopback ||
           IPAddress.TryParse(u.Host,out var ip) && !Public(ip))
            throw new InvalidDataException("Only public HTTPS links are accepted");
        return u;
    }
    public static void Mark(string path){
        File.WriteAllText(path+":Zone.Identifier","[ZoneTransfer]\r\nZoneId=3\r\n");
    }
}
