using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Korvi;

record BrowserTorrent(string Batch,string Title,string Article,string Name,long Size,long Finished,bool Notify);
record Input(string Name,string[] Sources,string? Sha256=null,string? Page=null,string? FileKeeper=null,
    string? DataNodes=null,bool Torrent=false,string? InfoHash=null,bool Notify=true,string? AutomaticArticle=null,long? CatalogBytes=null,RepackSelection? Selection=null);

static class Format
{
    public static string Bytes(long n){
        double value=n;int i=0;
        while(value>=1024 && i<4){value/=1024;i++;}
        return $"{value:0.#} "+new[]{"B","KiB","MiB","GiB","TiB"}[i];
    }
    public static string Eta(long size,long bytes,long speed){
        if(speed<=0 || size<=bytes) return "—";
        long seconds=(size-bytes)/speed;
        return $"{seconds/3600:00}:{seconds/60%60:00}:{seconds%60:00}";
    }
}

sealed partial class Manager : IDisposable
{
    readonly Lock gate=new();
    readonly Library state;
    readonly string db;
    readonly HttpTransfers http;
    readonly Torrents torrents;
    public string DefaultDownloads {get;}
    public string Downloads=>Settings.DownloadRoot??DefaultDownloads;
    public Options Settings=>state.Settings;
    public event Action<string,string>? Notify;
    public event Action? Changed;
    volatile int torrentsBusy;
    volatile bool hasHttp;
    public bool Closing;
    long checkpoint=Stopwatch.GetTimestamp();
    long previousTick=Stopwatch.GetTimestamp();
    public Manager(string data,string downloads,HttpMessageHandler? test=null){
        Guard.SafeDirectory(data);
        DefaultDownloads=DownloadFolders.Normalize(downloads);
        db=Path.Combine(data,"library.v2");
        state=Store.Load(db);
        http=new(()=>Settings.Rate==0?0:Math.Max(1,Settings.Rate/(1+torrentsBusy)),test);
        torrents=new(Path.Combine(data,"metadata"),http,()=>Settings.Mode);
    }
    public void Dispose(){CloseCaptures();http.Dispose();torrents.Dispose();}
    public Transfer[] List(){lock(gate) return state.Items.ToArray();}
    string Root(Transfer t)=>t.DownloadRoot??DefaultDownloads;
    public string Folder(Transfer t)=>t.SharedMediaFolder?Root(t):Path.Combine(Root(t),t.FolderName??t.Batch);
    string ReserveFolder(Transfer first,string? location=null){
        string root=location??Downloads;
        DownloadFolders.EnsureRoot(root);
        var local=state.Items.Where(t=>StringComparer.OrdinalIgnoreCase.Equals(Root(t),root));
        return DownloadFolders.Allocate(root,local,first);
    }
    void Save(){
        Store.Save(db,state);
        Changed?.Invoke();
    }
    public void Configure(Options opts){
        opts.Validate();
        if(opts.DownloadRoot is string selected){
            var root=DownloadFolders.Normalize(selected);
            opts=opts with{DownloadRoot=StringComparer.OrdinalIgnoreCase.Equals(root,DefaultDownloads)?null:root};
        }
        if(!StringComparer.OrdinalIgnoreCase.Equals(opts.DownloadRoot,Settings.DownloadRoot))
            DownloadFolders.EnsureRoot(opts.DownloadRoot??DefaultDownloads,true);
        lock(gate){
            var previous=Settings;
            state.Settings=opts;
            try{Save();}catch{state.Settings=previous;throw;}
            if(opts.Gaming && !previous.Gaming){
                // Requeue only work that can continue without throwing away bytes.
                foreach(var t in state.Items.Where(t=>t.Busy && t.Requested==null &&
                    (t.UsesMediaTools || t.State=="Downloading" && (t.Torrent || t.Validator!=null && t.PartCount>1)))){
                    t.Requested="Queued";t.Stop!.Cancel();
                }
            }
        }
    }
    public static Transfer Validate(Input input,string batch,string title){
        if(input==null || string.IsNullOrWhiteSpace(input.Name))throw new InvalidDataException("Missing filename");
        Guard.Payload(input.Name);
        if(input.Sources==null || input.Sources.Length is <1 or >8 || input.Sources.Any(string.IsNullOrWhiteSpace)) throw new InvalidDataException("Missing source");
        foreach(var url in input.Sources){
            if(input.Torrent && url.Length<=8192 && url.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase)){
                if(!MonoTorrent.MagnetLink.TryParse(url,out _)) throw new InvalidDataException("Invalid magnet");
            } else Guard.Web(url);
        }
        if(input.AutomaticArticle!=null)Torrents.ValidateAutomatic(input);
        input.Selection?.Validate(input.CatalogBytes);
        if(input.CatalogBytes!=null && (input.CatalogBytes is <=0 or >1099511627776 ||
            input.AutomaticArticle==null || new Uri(input.AutomaticArticle).Host!="dodi-repacks.site" ||
            input.InfoHash?.Length!=40 || input.Sha256!=null ||
            !input.Sources[0].StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase) ||
            !MonoTorrent.MagnetLink.Parse(input.Sources[0]).InfoHashes.V1OrV2.ToHex().Equals(input.InfoHash,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Invalid catalog torrent");
        if(input.Sha256!=null && !Regex.IsMatch(input.Sha256,"^[a-fA-F0-9]{64}$")) throw new InvalidDataException("Invalid SHA-256");
        if(input.InfoHash!=null && !Regex.IsMatch(input.InfoHash,"^([a-fA-F0-9]{40}|[a-fA-F0-9]{64})$")) throw new InvalidDataException("Invalid torrent identity");
        void Ref(string? u,string host){
            if(u!=null && Guard.Web(u).Host!=host) throw new InvalidDataException("Unexpected mirror");
        }
        Ref(input.Page,"fuckingfast.co");Ref(input.FileKeeper,"filekeeper.net");Ref(input.DataNodes,"datanodes.to");
        return new Transfer {Batch=batch,Title=title,Name=input.Name,Sources=input.Sources,Sha256=input.Sha256,
            Page=input.Page,FileKeeper=input.FileKeeper,DataNodes=input.DataNodes,Torrent=input.Torrent,
            InfoHash=input.InfoHash,Notify=input.Notify,AutomaticArticle=input.AutomaticArticle,CatalogBytes=input.CatalogBytes,Selection=input.Selection};
    }

    // The browser supplies a basename only. Never open a path from a message.
    // The browser's default Downloads folder is separate from the game library.
    internal void AddBrowserTorrent(BrowserTorrent request){
        if(!Guid.TryParseExact(request.Batch,"D",out _) || string.IsNullOrWhiteSpace(request.Title) ||
           request.Title.Length>350 || request.Size is <1 or >8*1024*1024 ||
           !Regex.IsMatch(request.Article,@"^https://dodi-repacks\.site/[\w-]+/$",RegexOptions.IgnoreCase) ||
           request.Article.Length>2048 || !request.Name.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid browser torrent request");
        Guard.Payload(request.Name);
        lock(gate){
            if(state.Items.Any(item=>item.Batch==request.Batch))return;
            if(state.Items.Count>=8000)throw new InvalidDataException("Remove old transfers first");
            var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads");
#if DEBUG
            root=Path.Combine(DefaultDownloads,"browser-fixtures");
#endif
            var path=Path.Combine(root,request.Name);
            var finished=DateTimeOffset.FromUnixTimeMilliseconds(request.Finished).UtcDateTime;
            if((File.GetAttributes(root)&FileAttributes.ReparsePoint)!=0 ||
               (File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0 ||
               Math.Abs((DateTime.UtcNow-finished).TotalMinutes)>15)
                throw new InvalidDataException("Only recent downloads in the Downloads folder can be imported");
            var transfer=torrents.Import(path,request);
            try{
                transfer.DownloadRoot=Settings.DownloadRoot;
                transfer.FolderName=ReserveFolder(transfer);
                state.Items.Add(transfer);
                Save();
            }catch{
                state.Items.Remove(transfer);
                File.Delete(torrents.PathFor(transfer));
                throw;
            }
        }
    }

    public void ImportTorrent(string path){
        lock(gate){
            if(state.Items.Count>=8000) throw new InvalidDataException("Remove old transfers first");
            var transfer=torrents.Import(path);
            transfer.DownloadRoot=Settings.DownloadRoot;
            transfer.FolderName=ReserveFolder(transfer);
            state.Items.Add(transfer);
            try{Save();}catch{state.Items.Remove(transfer);throw;}
        }
    }
    public string[] Members(Transfer job)=>torrents.Members(job);

    // Upgrade an unstarted URL transfer when a fresh article supplies its
    // verified identity. Keep its local ID, metadata file and chosen folder.
    // The new batch ID lets the extension watch and control the same row.
    bool StartPendingTorrent(Transfer incoming){
        if(!incoming.Torrent || incoming.AutomaticArticle==null)return false;
        var candidates=state.Items.Where(old=>old.Torrent && old.State=="Review" &&
            !old.Busy && !old.Removing && old.Bytes==0 && old.Hash!=null &&
            old.Sources.Length==1 && old.AutomaticArticle==null && !old.MetadataReview &&
            old.Title==incoming.Title && (old.Sources[0]==incoming.Sources[0] ||
            old.Hash.Equals(incoming.InfoHash,StringComparison.OrdinalIgnoreCase))).Take(2).ToArray();
        if(candidates.Length==0)return false;
        if(candidates.Length!=1 || state.Items.Count(item=>item.Batch==candidates[0].Batch)!=1)
            throw new InvalidDataException("Ambiguous pending transfer");
        var prior=candidates[0];
        incoming.Id=prior.Id;
        incoming.FolderName=prior.FolderName;
        incoming.DownloadRoot=prior.DownloadRoot;
        torrents.VerifyPending(prior,incoming);
        int index=state.Items.IndexOf(prior);
        state.Items[index]=incoming;
        try{Save();}catch{state.Items[index]=prior;throw;}
        return true;
    }

    public void Add(string batch,string title,Input[] files){
        if(!Guid.TryParseExact(batch,"D",out _) || string.IsNullOrWhiteSpace(title) || title.Length>350 || files==null || files.Length is <1 or >3000)
            throw new InvalidDataException("Invalid batch");
        // Preflight the complete selection before reserving a folder or modifying the queue.
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var added=new Transfer[files.Length];
        for(int i=0;i<files.Length;i++){
            try{
                var file=added[i]=Validate(files[i],batch,title);
                if(files.Length!=1 && file.AutomaticArticle!=null)
                    throw new InvalidDataException("Automatic torrent requires a single source");
                if(!names.Add(file.Name))throw new InvalidDataException("Duplicate filename");
            }catch(InvalidDataException e){e.Data[ErrorAdvice.FileIndex]=i+1;throw;}
        }
        lock(gate){
            if(state.Items.Any(i=>i.Batch==batch)) return; // Idempotent handoff
            if(added.Length==1 && StartPendingTorrent(added[0]))return;
            if(state.Items.Count+files.Length>8000) throw new InvalidDataException("Remove completed transfers first");
            var folder=ReserveFolder(added[0]);
            foreach(var t in added){
                t.DownloadRoot=Settings.DownloadRoot;
                t.FolderName=folder;
            }
            Append(added);
        }
    }

    public void Control(string id,string command,string? replacement=null){
        lock(gate){
            var t=state.Items.SingleOrDefault(item=>item.Id==id) ?? throw new InvalidDataException("Unknown transfer");
            Change(t,command,replacement);
            Save();
        }
    }
    public void ControlMany(IEnumerable<Transfer> items,string command){
        lock(gate){
            var ids=items.Select(t=>t.Id).ToHashSet();
            foreach(var t in state.Items.Where(t=>ids.Contains(t.Id)).ToArray()){
                try{Change(t,command,null);}catch(InvalidDataException){}
            }
            Save();
        }
    }
    void Change(Transfer t,string command,string? replacement){
            if(t.Removing)throw new InvalidDataException("Removal in progress");
            switch(command){
                case "pause" when t.State is "Queued" or "Waiting" or "Connecting" or "Downloading" or "Checking" or "Refresh" or "Metadata":
                case "cancel" when t.State is not ("Complete" or "Cancelled" or "Extracting"):
                    var next=command=="pause"?"Paused":"Cancelled";
                    if(t.Busy){t.Requested=next;t.Stop!.Cancel();}
                    else{Interlocked.Exchange(ref t.Prepared,null)?.Dispose();t.State=next;}
                    break;
                case "approve" when t.State=="Review" && t.Hash!=null && !t.Busy:
                    if(t.MetadataReview) t.AllowMetadata=true;
                    else t.ReviewedHash=t.Hash;
                    t.State="Queued";break;
                case "resume" or "retry" when !t.Busy && t.State is "Paused" or "Failed" or "Cancelled" or "Refresh" or "Waiting":
                    t.Renewals=0;t.RetryCount=0;t.RetryAt=default;t.ActiveSource=0;t.IssueCode=null;t.State="Queued";t.Detail="";break;
                case "renew" when !t.Busy && t.State=="Refresh" && t.RetryAt<=DateTime.UtcNow:
                    Renew(t,replacement,DateTime.UtcNow);
                    break;
                case "extract" when !t.Busy && t.State=="Complete" && t.ExtractionFailed && !t.RepairCheckFailed && t.FromOnlineFix && Settings.ExtractOnlineFix:
                    t.Unpacked=false;t.ExtractionFailed=false;t.Detail="Waiting to extract";break;
                case "remove" when !t.Busy:
                    Interlocked.Exchange(ref t.Prepared,null)?.Dispose();state.Items.Remove(t);break;
                default:throw new InvalidDataException("Action unavailable");
            }
    }
    public void Tick(){
        lock(gate){
            var now=Stopwatch.GetTimestamp();
            double elapsed=Stopwatch.GetElapsedTime(previousTick,now).TotalSeconds;
            bool sample=elapsed>=0.65;
            if(sample)previousTick=now;
            bool window=Settings.CanRun(DateTime.Now.Hour);
            foreach(var t in state.Items){
                if(t.UsesMediaTools && !t.Busy && t.State=="Queued")
                    t.Detail=Settings.Gaming?"Waiting for Gaming mode to end":"";
                if(!t.Removing && t.Bytes>0 && t.State=="Downloading") Started(t);
                if(!t.Torrent && sample){
                    t.Speed=t.State=="Downloading"?Math.Max(0,(long)((t.Bytes-t.Previous)/elapsed)):0;
                    t.Previous=t.Bytes;
                }
                if((Closing || !window) && t.Busy && t.Requested==null && (Closing || t.State!="Extracting")){
                    t.Requested="Queued"; t.Stop!.Cancel();
                }
            }
            if((Closing || Stopwatch.GetElapsedTime(checkpoint,now).TotalSeconds>=10) && state.Items.Any(t=>t.Busy)){
                checkpoint=now;
                try{Save();}catch(Exception e) when(e is IOException or UnauthorizedAccessException){SaveWarning();}
            }
            if(Closing || !window) return;
            var utc=DateTime.UtcNow;
            int available=Settings.FileSlots-state.Items.Count(t=>t.Busy);
            foreach(var t in state.Items.Where(t=>!t.Busy && !t.Removing && (!Settings.Gaming || !t.UsesMediaTools) &&
                (t.State=="Queued" || t.State is "Waiting" or "Refresh" && t.RetryDue<=utc)).Take(Math.Max(0,available))){
                // If the browser never replied, try the saved source again.
                t.RetryAt=default;
                t.Stop=new();t.Requested=null;t.IssueCode=null;t.State="Connecting";t.Detail="";
                t.Previous=t.Bytes;
                t.Worker=Task.Run(()=>Run(t,t.Stop.Token));
            }
            torrentsBusy=state.Items.Count(t=>t.Busy && t.Torrent);
            hasHttp=state.Items.Any(t=>t.Busy && !t.Torrent);
            if((Settings.Extract || Settings.ExtractOnlineFix) && !Settings.Gaming && state.Items.All(t=>t.State!="Extracting")){
                foreach(var group in state.Items.GroupBy(t=>t.Batch)){
                    if(group.Any(t=>t.Busy || t.Removing || t.State!="Complete")) continue;
                    bool online=group.Any(t=>t.FromOnlineFix);
                    if(!(online ? Settings.ExtractOnlineFix : Settings.Extract))continue;
                    var item=group.FirstOrDefault(t=>!t.Unpacked && !t.ExtractionFailed &&
                        (t.Torrent?t.HasArchive:Archives.IsFirst(t.Name)));
                    if(online && (group.Any(t=>!t.FromOnlineFix) || group.Any(t=>t.Unpacked || t.ExtractionFailed)))continue;
                    if(item==null) continue;
                    item.State="Extracting";item.Detail="Unpacking archives";item.Stop=new();
                    item.Worker=Task.Run(()=>Extract(item,item.Stop.Token));
                    break;
                }
            }
        }
    }

    async Task Extract(Transfer t,CancellationToken ct){
        string path=Path.Combine(Folder(t),t.Name);
        string detail="Extracted";
        bool failed=false,repairFailed=false;
        try{
            if(t.FromOnlineFix){
                detail=await OnlineExtraction.Extract(OnlineFiles(t),Folder(t),ct);
            }else if(t.Torrent){
                var files=Directory.EnumerateFiles(Path.Combine(Folder(t),t.TorrentDirectory),"*",new EnumerationOptions{
                    RecurseSubdirectories=true,AttributesToSkip=FileAttributes.ReparsePoint
                }).Where(f=>Archives.IsFirst(Path.GetFileName(f))).ToArray();
                foreach(var file in files) await Archives.Extract(file,file+".contents",ct);
            }else await Archives.Extract(path,path+".contents",ct);
        }
        catch(OperationCanceledException) when(ct.IsCancellationRequested){
            lock(gate){t.State="Complete";t.Detail="Extraction deferred";Finish(t);}
            return;
        }
        catch(RepairCheckException error){
            failed=repairFailed=true;
            detail=error.Message;
        }
        catch(Exception ex){
            failed=true;
            detail=ex is InvalidOperationException && ex.Message is "Install WinRAR to unpack encrypted multipart RAR files." or "Game folder already exists. Move it before retrying."
                ? ex.Message : "Extraction failed. Check volumes, password and space.";
        }
        lock(gate){
            t.Unpacked=!failed;t.ExtractionFailed=failed;t.RepairCheckFailed=repairFailed;
            t.State="Complete";t.Detail=detail;
            Finish(t);
            if(t.FromOnlineFix){Alert(t,detail);return;}
            var archives=state.Items.Where(f=>f.Batch==t.Batch && (f.Torrent || Archives.IsFirst(f.Name))).ToArray();
            if(archives.Any(f=>!f.Unpacked && !f.ExtractionFailed))return;
            var errors=archives.Count(f=>f.ExtractionFailed);
            Alert(t,archives.Length==1?detail:errors==0?$"Extracted {archives.Length} archives":
                $"{errors} of {archives.Length} archives failed. Open Attention for details.");
        }
    }
    void Started(Transfer t){
        if(t.StartNotified) return;
        foreach(var file in state.Items.Where(f=>f.Batch==t.Batch)) file.StartNotified=true;
        Alert(t,"Download started");
    }
    long? lastSaveWarning;
    void SaveWarning(){
        if(!Settings.Notify || Settings.Gaming || lastSaveWarning is long whenSent &&
            Stopwatch.GetElapsedTime(whenSent)<TimeSpan.FromMinutes(5))return;
        lastSaveWarning=Stopwatch.GetTimestamp();
        Notify?.Invoke("Unable to save queue","Check free disk space and folder permissions.");
    }
    void Alert(Transfer t,string text){
        if(Settings.Notify && t.Notify && !Settings.Gaming)
            Notify?.Invoke(text,string.IsNullOrWhiteSpace(t.Title)?t.Name:t.Title);
    }
    // Finish runs inside the queue lock. Only the last active item can announce
    // the result, regardless of worker completion order or the number of retries.
    void ReportBatch(Transfer last){
        if(!Settings.Notify || !last.Notify || Settings.Gaming)return;
        int total=0,failed=0,review=0,complete=0;
        foreach(var item in state.Items){
            if(item.Batch!=last.Batch || item.Removing)continue;
            if(item.Busy || item.State is "Queued" or "Refresh" or "Waiting")return;
            total++;
            if(item.State=="Failed")failed++;
            if(item.State=="Review")review++;
            if(item.State=="Complete")complete++;
        }
        if(failed>0){
            if(total==1)Alert(last,last.Detail);
            else Alert(last,$"{failed} of {total} files failed. Open Attention for details.");
        }
        else if(review>0)Alert(last,"Review torrent before downloading");
        else if(complete==total)Alert(last,"Download complete");
    }
    void Finish(Transfer t){
        t.Speed=0;t.Streams=0;t.Stop?.Dispose();t.Stop=null;t.Requested=null;t.Worker=null;
        try{Save();}catch(Exception e) when(e is IOException or UnauthorizedAccessException){SaveWarning();}
    }

    async Task Run(Transfer t,CancellationToken ct){
        string next="Failed",detail="Transfer failed";
        Exception? httpFailure=null;
        try{
            DownloadFolders.EnsureRoot(Root(t));
            var folder=Folder(t); Guard.SafeDirectory(folder);
            if(t.Torrent){
                await torrents.Fetch(t,folder,()=>Settings.Rate==0?0:Math.Max(1,Settings.Rate/
                    Math.Max(1,torrentsBusy+(hasHttp?1:0))),ct,()=>Settings.Gaming);
                if(t.State=="Review"){next="Review";detail=t.Detail;return;}
            } else {
                httpFailure=await FetchHttp(t,folder,ct);
                if(httpFailure!=null)return;
            }
            next="Complete";
            detail=t.Torrent?"Torrent pieces verified":t.Sha256==null?"SHA-256 computed":"SHA-256 verified";
        }catch(Exception error){
            if(t.Torrent && t.State=="Metadata" && error is OperationCanceledException && !ct.IsCancellationRequested &&
                t.Sources.FirstOrDefault()?.StartsWith("magnet:",StringComparison.OrdinalIgnoreCase)==true)
                error=new InvalidDataException("No torrent peers");
            t.IssueCode=ErrorAdvice.Code(error);
            detail=ErrorAdvice.Explain(error);
        }
        finally{
            lock(gate){
                if(t.Requested!=null && next!="Complete"){next=t.Requested;detail="";}
                if(!t.Removing && next=="Complete") Started(t);
                if(httpFailure!=null && t.Requested==null && !t.Removing)
                    RecoverHttp(t,httpFailure,DateTime.UtcNow);
                else{
                    if(next=="Complete")t.RetryCount=0;
                    if(next!="Failed")t.IssueCode=null;
                    t.State=next;t.Detail=detail;
                }
                Finish(t);
                if(!t.Removing && t.State is "Review" or "Failed" or "Complete") ReportBatch(t);
            }
        }
    }
}
