namespace Korvi;

internal record CaptureRequest(string Batch,string Source,string? Name=null,bool Provisional=false,string? Media=null,long? Size=null);
internal record CaptureReceipt(string Batch,string State);
internal record CaptureIdentity(long Length,string? Tag,string? Name);

static class FileCategories
{
    public static readonly string[] All=["General","Archives","Audio","Video","Images","Documents"];
    public static bool Known(string value)=>All.Contains(value);
    public static bool IsMedia(string category)=>category is "Audio" or "Video";
    public static bool SharedMedia(string category,IEnumerable<string> names)=>
        (category=="General" || IsMedia(category)) &&
        names.All(name=>category=="General"?IsMedia(For(name)):For(name)==category);
    public static string DefaultFolder(string root,string category)=>category switch{
        "Audio"=>Path.Combine(root,"Music"),
        "Video"=>Path.Combine(root,"Videos"),
        _=>root
    };
    public static string For(string name)=>Path.GetExtension(name).ToLowerInvariant() switch{
        ".rar" or ".7z" or ".zip" or ".tar" or ".gz" or ".bz2" or ".xz" or ".zst" or ".iso"=>"Archives",
        ".mp3" or ".flac" or ".ogg" or ".wav" or ".m4a" or ".opus" or ".aac" or ".mka"=>"Audio",
        ".mp4" or ".webm" or ".mov" or ".mkv" or ".m4v" or ".ts"=>"Video",
        ".jpg" or ".png" or ".jpeg" or ".webp"=>"Images",
        ".txt" or ".pdf" or ".srt" or ".vtt"=>"Documents",
        _=>"General"
    };
    public static string? FileFrom(Uri link){
        var leaf=Uri.UnescapeDataString(Path.GetFileName(link.AbsolutePath));
        if(string.IsNullOrWhiteSpace(leaf) || leaf.Length>200 || !Path.HasExtension(leaf))return null;
        try{Guard.Payload(leaf);return leaf;}
        catch(InvalidDataException){return null;}
    }
    public static bool IsStream(string url,string? media=null)=>media is "hls" or "dash" ||
        Path.GetExtension(Guard.Web(url).AbsolutePath).ToLowerInvariant() is ".m3u8" or ".mpd";
}

// A provisional transfer holds only a bounded prefix and a single response.
// No destination exists until the browser confirms ownership. A saved row is
// the durable receipt, even if native messaging closes while we reply.
sealed class PreparedFile(HttpResponseMessage response,byte[] prefix,long? end,CaptureIdentity identity):IDisposable
{
    public readonly byte[] Prefix=prefix;
    public readonly CaptureIdentity Identity=identity;
    HttpResponseMessage? pending=response;
    public HttpResponseMessage? Claim(long? requestedEnd){
        if(requestedEnd!=end){Dispose();return null;}
        return Interlocked.Exchange(ref pending,null);
    }
    public void Dispose()=>Interlocked.Exchange(ref pending,null)?.Dispose();
}

sealed partial class HttpTransfers
{
    static string? HeaderName(HttpResponseMessage response){
        var header=response.Content.Headers.ContentDisposition;
        var name=(header?.FileNameStar??header?.FileName)?.Trim('"');
        if(string.IsNullOrWhiteSpace(name))return null;
        Guard.Payload(name);
        return name;
    }

    internal async Task<PreparedFile> PrepareCapture(CaptureRequest request,int streams,CancellationToken ct){
        long? end=streams==1?null:FirstBlock-1;
        var response=await Get(Guard.Web(request.Source),0,end,ct,allowRedirects:false);
        try{
            bool partial=response.StatusCode==System.Net.HttpStatusCode.PartialContent;
            long length=(partial?response.Content.Headers.ContentRange?.Length:response.Content.Headers.ContentLength)??0;
            if(partial)CheckRange(response,0,Math.Min(length-1,end??long.MaxValue),null);
            if(request.Size is >0 && length!=request.Size)throw new InvalidDataException("Wrong file length");
            var identity=new CaptureIdentity(length,Tag(response),HeaderName(response));
            if(identity.Name is string name &&
               !string.Equals(Path.GetExtension(request.Name),Path.GetExtension(name),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The remote file changed");
            var input=await response.Content.ReadAsStreamAsync(ct);
            var test=new byte[512];
            int n=await input.ReadAtLeastAsync(test,test.Length,false,ct);
            if(n==0 || length>0 && n<Math.Min(length,512))throw new HttpRequestException("Incomplete response");
            CheckContent(test.AsSpan(0,n));
            return new PreparedFile(response,test[..n],end,identity);
        }catch{response.Dispose();throw;}
    }
}

sealed partial class Manager
{
    sealed class Ticket(CaptureRequest request){
        public readonly CaptureRequest Input=request;
        public readonly CancellationTokenSource Cancel=new();
        public PreparedFile? Probe;
        public bool Aborted;
        public void Discard(){
            Aborted=true;Cancel.Cancel();Probe?.Dispose();Probe=null;
        }
    }
    readonly Dictionary<string,Ticket> tickets=new();
    readonly Dictionary<string,CaptureRequest> reviews=new();
    internal event Action<CaptureRequest>? ReviewCapture;

    void CloseCaptures(){
        lock(gate){
            foreach(var ticket in tickets.Values.ToArray())ticket.Discard();
            tickets.Clear();reviews.Clear();
            foreach(var item in state.Items)item.Prepared?.Dispose();
        }
    }

    // A retry of the same message never creates another file.
    internal CaptureReceipt Capture(CaptureRequest request){
        if(!Guid.TryParseExact(request.Batch,"D",out _) || string.IsNullOrWhiteSpace(request.Source))
            throw new InvalidDataException("Invalid batch");
        if(request.Source.Any(char.IsControl) || request.Source.Contains('|'))throw new InvalidDataException("Only public HTTPS links are accepted");
        var uri=Guard.Web(request.Source);
        var export=MediaExport.From(request);
        bool stream=export==null && FileCategories.IsStream(request.Source,request.Media);
        var name=string.IsNullOrWhiteSpace(request.Name)?FileCategories.FileFrom(uri):request.Name;
        if(!stream && name!=null){
            Guard.Payload(name);
            if(name.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Expected .torrent");
        }
        request=request with{Name=name};
        lock(gate){
            var status=CaptureStatus(request.Batch);
            if(status.State!="missing"){
                // A UUID is a receipt for one particular transfer, not a bearer token
                // that can turn a different file into an apparent success.
                var prior=state.Items.FirstOrDefault(t=>t.Batch==request.Batch);
                if(prior!=null ? !prior.Sources.Contains(request.Source) || prior.MediaSourceKind!=export?.Kind || prior.MediaFileFormat!=export?.Format ||
                        (name!=null && !stream && name!=(prior.RequestedName??prior.Name)) ||
                        (prior.ExpectedFile!=null && request.Size is >0 && request.Size!=prior.ExpectedFile.Length)
                    : (tickets.GetValueOrDefault(request.Batch)?.Input??reviews.GetValueOrDefault(request.Batch))!=request)
                    throw new InvalidDataException("Duplicate capture");
                return status;
            }
            if(Closing || state.Items.Count>=8000)throw new InvalidDataException("Remove completed transfers first");
            bool SameRequest(CaptureRequest other)=>other.Source==request.Source && MediaExport.From(other)?.Format==export?.Format;
            if(state.Items.Any(t=>t.Batch==request.Batch ||
                    t.State!="Cancelled" && t.MediaFileFormat==export?.Format && t.Sources.Contains(request.Source)) ||
               reviews.Values.Any(SameRequest) || tickets.Values.Any(t=>!t.Aborted && SameRequest(t.Input)))
                throw new InvalidDataException("Duplicate capture");
            if(request.Provisional){
                if(stream || name==null || !CanAcceptCapture() || tickets.Count>=12 ||
                    tickets.Values.Count(t=>!t.Aborted)>=Math.Min(4,Settings.FileSlots))
                    return new(request.Batch,"aborted");
                var ticket=new Ticket(request);
                tickets.Add(request.Batch,ticket);
                _=Task.Run(()=>PrepareTicket(ticket));
                return new(request.Batch,"pending");
            }
            if(stream || name==null || export is {Ready:false}){
                if(ReviewCapture==null || reviews.Count>=5)
                    throw new InvalidDataException(export==null?"Missing filename":"Invalid batch");
                reviews.Add(request.Batch,request);
                try{ReviewCapture(request);}catch{reviews.Remove(request.Batch);throw;}
                return new(request.Batch,"review");
            }
            AddLinks(request.Batch,Path.GetFileNameWithoutExtension(name),[new(name,[request.Source])],
                FileCategories.For(name),true,export:export);
            return new(request.Batch,"committed");
        }
    }

    // Only a matching request still waiting for local tool approval may be committed.
    internal void FinishMediaReview(CaptureRequest request){
        lock(gate){
            if(reviews.GetValueOrDefault(request.Batch)!=request || MediaExport.From(request) is not {Ready:true} export)throw new InvalidDataException("Invalid batch");
            var name=request.Name!;
            AddLinks(request.Batch,Path.GetFileNameWithoutExtension(name),[new(name,[request.Source])],
                FileCategories.For(name),true,export:export);
            reviews.Remove(request.Batch);
        }
    }

    internal void EndReview(string batch){lock(gate)reviews.Remove(batch);}
    internal Task<(string? Name,long? Size)> Suggest(string source,CancellationToken ct)=>http.LinkInfo(source,ct);
    internal Task<StreamCatalog> Inspect(string source,CancellationToken ct)=>http.InspectStream(source,ct);
    bool CanAcceptCapture()=>!Closing && Settings.CanRun(DateTime.Now.Hour) &&
        state.Items.Count(t=>t.Busy || t.State=="Queued")<Settings.FileSlots;

    async Task PrepareTicket(Ticket ticket){
        using var cancel=ticket.Cancel;
        var key=ticket.Input.Batch;
        cancel.CancelAfter(TimeSpan.FromSeconds(45));
        try{
            var probe=await http.PrepareCapture(ticket.Input,Settings.Streams,cancel.Token).ConfigureAwait(false);
            lock(gate){
                if(ticket.Aborted || cancel.IsCancellationRequested){probe.Dispose();return;}
                ticket.Probe=probe;
            }
            await Task.Delay(Timeout.Infinite,cancel.Token).ConfigureAwait(false);
        }catch(Exception){
            // A failed probe leaves the browser in charge.
        }finally{
            lock(gate){
                if(tickets.TryGetValue(key,out var current) && current==ticket)tickets.Remove(key);
                ticket.Probe?.Dispose();
            }
        }
    }

    internal CaptureReceipt CaptureStatus(string batch,string operation="captureStatus"){
        if(!Guid.TryParseExact(batch,"D",out _))throw new InvalidDataException("Invalid batch");
        lock(gate){
            if(state.Items.Any(t=>t.Batch==batch && t.Captured))return new(batch,"committed");
            if(reviews.ContainsKey(batch))return new(batch,"review");
            if(!tickets.TryGetValue(batch,out var ticket))return new(batch,"missing");
            if(operation=="captureAbort" || ticket.Cancel.IsCancellationRequested ||
                operation=="captureCommit" && !CanAcceptCapture()){
                tickets.Remove(batch);ticket.Discard();
                return new(batch,"aborted");
            }
            if(ticket.Probe==null)return new(batch,"pending");
            if(operation!="captureCommit")return new(batch,"started");
            var input=ticket.Input;
            var name=input.Name!;
            AddLinks(batch,Path.GetFileNameWithoutExtension(name),[new(name,[input.Source])],
                FileCategories.For(name),true,null,ticket.Probe);
            ticket.Probe=null;
            tickets.Remove(batch);
            ticket.Cancel.Cancel();
            return new(batch,"committed");
        }
    }

    internal string CategoryFolder(string category)=>Settings.CategoryFolders.GetValueOrDefault(category)
        ??FileCategories.DefaultFolder(Downloads,category);

    // UI and capture paths supply a category key, never a destination path from a browser.
    internal void AddLinks(string batch,string title,Input[] files,string category,bool captured=false,
        StreamChoice? choice=null,PreparedFile? prepared=null,MediaExport? export=null){
        if(!Guid.TryParseExact(batch,"D",out _) || files.Length is <1 or >3000 || title.Length>350 ||
            !FileCategories.Known(category) || choice!=null && files.Length!=1)
            throw new InvalidDataException("Invalid batch");
        if(export!=null && (!captured || choice!=null || prepared!=null || files.Length!=1))
            throw new InvalidDataException("Invalid batch");
        if(string.IsNullOrWhiteSpace(title))title=category;
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var urls=new HashSet<string>();
        var added=files.Select(input=>{
            if(input.Torrent || input.AutomaticArticle!=null || input.Sources.Length!=1 ||
               input.Name.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Invalid batch");
            if(!names.Add(input.Name))throw new InvalidDataException("Duplicate filename");
            if(!urls.Add(input.Sources[0]))throw new InvalidDataException("Duplicate capture");
            var row=Validate(input,batch,title);
            row.Captured=captured;row.StreamChoice=choice;row.MediaSourceKind=export?.Kind;row.MediaFileFormat=export?.Format;
            row.Prepared=prepared;row.ExpectedFile=prepared?.Identity;
            return row;
        }).ToArray();
        lock(gate){
            if(state.Items.Any(i=>i.Batch==batch || captured && i.State!="Cancelled" && i.MediaFileFormat==export?.Format && i.Sources.Any(urls.Contains)))
                throw new InvalidDataException("Duplicate capture");
            if(state.Items.Count+added.Length>8000)throw new InvalidDataException("Remove completed transfers first");
            if(Closing)throw new InvalidOperationException("Closing");
            if(FileCategories.SharedMedia(category,added.Select(t=>t.Name))){
                // A pasted list can mix audio and video. Reserve names per
                // physical destination, including when both categories share one.
                foreach(var group in added.GroupBy(t=>CategoryFolder(FileCategories.For(t.Name)),StringComparer.OrdinalIgnoreCase)){
                    var destination=DownloadFolders.Normalize(group.Key);
                    DownloadFolders.EnsureRoot(destination,prepared!=null);
                    var reserved=state.Items.Where(t=>StringComparer.OrdinalIgnoreCase.Equals(Folder(t),destination))
                        .Select(t=>t.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
                    foreach(var t in group){
                        t.DownloadRoot=destination;
                        t.SharedMediaFolder=true;
                        var name=DownloadFolders.MediaName(destination,t.Name,reserved);
                        if(name!=t.Name){t.RequestedName=t.Name;t.Name=name;}
                    }
                }
            }else{
                var location=Settings.CategoryFolders.GetValueOrDefault(category)??Settings.DownloadRoot;
                if(prepared!=null)DownloadFolders.EnsureRoot(location??DefaultDownloads,true);
                var folder=ReserveFolder(added[0],location??DefaultDownloads);
                foreach(var t in added){t.DownloadRoot=location;t.FolderName=folder;}
            }
            Append(added);
            if(prepared!=null)_=ExpireResponse(prepared);
        }
    }
    static async Task ExpireResponse(PreparedFile response){
        await Task.Delay(TimeSpan.FromSeconds(45)).ConfigureAwait(false);
        response.Dispose();
    }
    void Append(Transfer[] added){
        state.Items.AddRange(added);
        try{Save();}catch{state.Items.RemoveRange(state.Items.Count-added.Length,added.Length);throw;}
    }
}
