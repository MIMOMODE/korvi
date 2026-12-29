using MonoTorrent;

namespace Korvi;

sealed partial class Manager
{
    // Desktop-only action. Never accept a path or destructive command from a page.
    public async Task RemoveAsync(IEnumerable<Transfer> selection,bool deleteFiles){
        Transfer[] targets;
        Task[] workers;
        lock(gate){
            var requested=selection.ToHashSet();
            targets=state.Items.Where(requested.Contains).ToArray();
            if(targets.Length==0)return;
            var batches=targets.Select(t=>t.Batch).ToHashSet();
            if(Closing || state.Items.Any(t=>t.Removing && batches.Contains(t.Batch)))
                throw new InvalidOperationException("Please wait for the current removal to finish.");
            if(deleteFiles && targets.Any(t=>t.Torrent && t.ReviewedHash!=null &&
                state.Items.Any(other=>other!=t && other.Torrent && other.Batch==t.Batch &&
                    other.TorrentDirectory==t.TorrentDirectory && other.ReviewedHash!=null)))
                throw new IOException("Two torrents share this folder. Remove from the list and check the files manually.");

            // An extractor on part one may still have another selected volume open.
            var stopping=state.Items.Where(t=>requested.Contains(t) ||
                (deleteFiles && t.State=="Extracting" && batches.Contains(t.Batch))).ToArray();
            workers=stopping.Select(t=>t.Worker).OfType<Task>().ToArray();
            foreach(var t in targets)t.Removing=true;
            foreach(var t in stopping){
                if(t.Busy){
                    t.Requested="Cancelled";
                    t.Stop!.Cancel();
                }else if(t.State!="Complete"){
                    Interlocked.Exchange(ref t.Prepared,null)?.Dispose();
                    t.State="Cancelled";
                }
            }
            Changed?.Invoke();
        }
        var removed=new HashSet<Transfer>();
        Exception? failure=null;
        try{
            // Never wait under gate. Finish takes the same lock after releasing file handles.
            await Task.WhenAll(workers).ConfigureAwait(false);
            lock(gate)Save(); // A crash during cleanup must not restart these jobs.
            if(deleteFiles){
                await Task.Run(async ()=>{
                    foreach(var t in targets){
                        try{
                            await DeleteOwnedFiles(t);
                            removed.Add(t);
                        }catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException){
                            failure??=error;
                        }
                    }
                }).ConfigureAwait(false);
            }else removed.UnionWith(targets);
            lock(gate){
                var previous=state.Items;
                state.Items=previous.Where(t=>!removed.Contains(t)).ToList();
                try{Save();}
                catch{state.Items=previous;throw;}
            }
            if(failure!=null)
                throw new IOException($"Could not delete {targets.Length-removed.Count} download(s). They remain in the list. "+failure.Message,failure);
        }finally{
            lock(gate){
                foreach(var t in targets)t.Removing=false;
                Changed?.Invoke();
            }
        }
    }

    static bool Present(string path,bool directory=false){
        FileAttributes flags;
        try{flags=File.GetAttributes(path);}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
        if(flags.HasFlag(FileAttributes.ReparsePoint) || flags.HasFlag(FileAttributes.Directory)!=directory)
            throw new IOException("A file or folder was replaced by a link or changed type.");
        return true;
    }
    static bool PlainFolder(string path){
        var dir=new DirectoryInfo(DownloadFolders.Normalize(path));
        if(dir.Parent==null)return Present(dir.FullName,true) ? true : throw new IOException("The download drive is unavailable.");
        return PlainFolder(dir.Parent.FullName) && Present(dir.FullName,true);
    }
    static void DeleteFile(string path){
        if(Present(path))File.Delete(path);
    }
    static void DropEmpty(string folder){
        // Directory.Delete without recursion is also safe if a file appears during cleanup.
        try{Directory.Delete(folder,false);}catch(IOException){}catch(UnauthorizedAccessException){}
    }
    async Task DeleteOwnedFiles(Transfer job){
        if(!Guid.TryParseExact(job.Id,"N",out _))throw new InvalidDataException("Invalid transfer identity.");
        Guard.FileName(job.FolderName??job.Batch);
        Guard.Payload(job.Name);
        var folder=Folder(job);
        var exists=PlainFolder(folder);
        if(job.Torrent){
            DeleteTorrent(job,folder,exists);
        }else if(exists){
            var output=Path.Combine(folder,job.Name);
            // The staging hash can be ready before the final move. If another
            // writer won that name, an unfinished transfer owns only its staging.
            if(job.Hash!=null && (!job.SharedMediaFolder || job.State=="Complete") && Present(output)){
                if(!await HttpTransfers.VerifyFile(output,job.Hash,default))
                    throw new IOException("A completed file changed on disk. It was kept.");
                DeleteFile(output);
            }
            if(job.YouTubeFormat!=null)HttpTransfers.DeleteYouTubeFiles(job,folder);
            else if(job.MediaFileFormat!=null)HttpTransfers.DeleteMediaFiles(job,folder);
            else if(job.StreamChoice!=null)HttpTransfers.DeleteStreamFiles(job,folder);
            var prefix=Path.Combine(folder,".fg-"+job.Id);
            for(int i=0;i<16;i++)DeleteFile(prefix+"."+i);
            foreach(string suffix in new[]{".assembling",".partial",".partial.ranges",".partial.ranges.new"})
                DeleteFile(prefix+suffix);
        }
        // Keep the folder available if a sibling can still open a file in it.
        if(exists && !job.SharedMediaFolder){
            lock(gate){
                if(state.Items.Any(t=>t!=job && (!t.Removing || t.SharedMediaFolder) &&
                    StringComparer.OrdinalIgnoreCase.Equals(Folder(t),folder)))return;
            }
            DropEmpty(folder);
        }
    }

    void DeleteTorrent(Transfer job,string folder,bool exists){
        // Use only the cached, reviewed file list. Never touch the imported .torrent.
        var metadata=torrents.PathFor(job);
        var cache=PlainFolder(Path.GetDirectoryName(metadata)!);
        var root=Path.Combine(folder,job.TorrentDirectory);
        if(job.ReviewedHash!=null && exists && Present(root,true)){
            if(!cache || !Present(metadata) || new FileInfo(metadata).Length>8*1024*1024)
                throw new IOException("The reviewed torrent file list is unavailable.");
            var torrent=Torrent.Load(File.ReadAllBytes(metadata));
            Torrents.Identity(torrent,job.ReviewedHash,job);
            var excluded=Torrents.ExcludedMember(torrent,job);
            var basePath=torrent.Files.Count==1?root:Path.Combine(root,torrent.Name);
            var parents=new HashSet<string>(StringComparer.OrdinalIgnoreCase){root};
            foreach(var file in torrent.Files){
                if(file.Path==excluded)continue;
                var path=Path.Combine(basePath,file.Path);
                var parent=Path.GetDirectoryName(path)!;
                if(!PlainFolder(parent))continue;
                for(var p=parent;p.Length>root.Length;p=Path.GetDirectoryName(p)!)parents.Add(p);
                if(Present(path) && new FileInfo(path).Length!=file.Length)
                    throw new IOException("A torrent file changed size and was kept.");
                DeleteFile(path);
                DeleteFile(path+".!mt");
            }
            foreach(var parent in parents.OrderByDescending(p=>p.Length))DropEmpty(parent);
        }
        if(cache){
            DeleteFile(metadata+".new");
            DeleteFile(metadata);
        }
    }
}
