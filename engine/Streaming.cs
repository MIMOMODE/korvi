using System.Buffers;
using System.Buffers.Binary;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Korvi;

sealed partial class HttpTransfers
{
    // A fixed pool bounds memory and open connections even across many queued
    // manifests. Hosts in the same bucket conservatively share a limit.
    static readonly SemaphoreSlim StreamSlots=new(8,8);
    static readonly SemaphoreSlim[] HostSlots=Enumerable.Range(0,16).Select(_=>new SemaphoreSlim(4,4)).ToArray();
    const int MaxParallel=4;
    static SemaphoreSlim StreamHost(Uri url)=>HostSlots[StringComparer.OrdinalIgnoreCase.GetHashCode(url.IdnHost)&15];

    async Task<VodManifest> GetManifest(Uri url,CancellationToken ct,bool allowAudioOnly=false){
        var host=StreamHost(url);
        await host.WaitAsync(ct);
        try{
            await StreamSlots.WaitAsync(ct);
            try{
                using var reply=await Get(url,null,null,ct);
                if(reply.StatusCode!=HttpStatusCode.OK || reply.Content.Headers.ContentLength>VodManifest.MaxBytes)
                    throw VodManifest.Invalid();
                var bytes=await ReadBounded(reply,VodManifest.MaxBytes,ct);
                return new(reply.RequestMessage?.RequestUri??url,bytes,allowAudioOnly);
            }catch(IOException e){throw new HttpRequestException("Cannot read stream manifest",e);}
            finally{StreamSlots.Release();}
        }finally{host.Release();}
    }

    internal async Task<StreamCatalog> InspectStream(string url,CancellationToken ct)=>
        (await GetManifest(Guard.Web(url),ct)).Catalog;

    sealed record Prefix(int Count=0,long Bytes=0,string Hash="");
    sealed record StreamSave(string Identity,Prefix[] Tracks,string? Output=null);
    static string StreamFolder(Transfer job,string folder){
        if(!Guid.TryParseExact(job.Id,"N",out _))throw VodManifest.Invalid();
        return Path.Combine(folder,".fg-"+job.Id+".vod");
    }
    static bool VodFile(string path){
        FileAttributes flags;
        try{flags=File.GetAttributes(path);}
        catch(FileNotFoundException){return false;}
        catch(DirectoryNotFoundException){return false;}
        if((flags&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)throw new IOException("Unexpected stream file");
        return true;
    }
    static void DropVodFile(string path){
        if(VodFile(path))File.Delete(path);
    }
    internal static void DeleteStreamFiles(Transfer job,string folder){
        var dir=StreamFolder(job,folder);
        if(!Directory.Exists(dir))return;
        Guard.SafeDirectory(dir);
        // No wildcard/recursive removal. Foreign files in a partial folder stay.
        foreach(var extension in new[]{"ts","aac","mp4","webm","vtt","srt"})
            for(int i=0;i<3;i++)DropVodFile(Path.Combine(dir,$"track-{i}.{extension}"));
        for(int i=0;i<MaxParallel;i++)DropVodFile(Path.Combine(dir,$"pending-{i}"));
        foreach(var name in new[]{"resume.json.new","resume.json","video.mkv"})
            DropVodFile(Path.Combine(dir,name));
        if(!Directory.EnumerateFileSystemEntries(dir).Any())Directory.Delete(dir,false);
    }
    static void SaveStream(string path,StreamSave state){
        var temp=path+".new";
        DropVodFile(temp);
        using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
            JsonSerializer.Serialize(output,state);
            output.Flush(true);
        }
        File.Move(temp,path,true);
    }

    // Rehash the durable prefix once on resume. The journal holds no links,
    // cookies, or caller-controlled filesystem paths.
    static async Task ReadPrefix(FileStream file,Prefix state,IncrementalHash hash,CancellationToken ct){
        if(file.Length<state.Bytes)throw new InvalidDataException("Stream checkpoint damaged");
        var rented=ArrayPool<byte>.Shared.Rent(128*1024);
        try{
            while(file.Position<state.Bytes){
                int n=await file.ReadAsync(rented.AsMemory(0,(int)Math.Min(rented.Length,state.Bytes-file.Position)),ct);
                if(n==0)throw new InvalidDataException("Stream checkpoint damaged");
                hash.AppendData(rented,0,n);
            }
            if(state.Bytes>0 && Convert.ToHexString(hash.GetCurrentHash())!=state.Hash)
                throw new InvalidDataException("Stream checkpoint damaged");
            if(file.Length!=state.Bytes)file.SetLength(state.Bytes);
        }finally{ArrayPool<byte>.Shared.Return(rented);}
    }

    async Task GetPart(Transfer job,VodManifest.Part part,string path,long limit,CancellationToken ct,long? contiguousLength){
        var host=StreamHost(part.Url);
        await host.WaitAsync(ct);
        try{
            await StreamSlots.WaitAsync(ct);
            Interlocked.Increment(ref job.Streams);
            try{
                using var res=await Get(part.Url,part.Start,part.End,ct,redirectAllowed:contiguousLength!=null?YouTubePlan.IsPlayback:null);
                long? expected=res.Content.Headers.ContentLength;
                if(part.Start is long first && part.End is long last){
                    CheckRange(res,first,last,contiguousLength);
                    expected=checked(last-first+1);
                }else if(res.StatusCode!=HttpStatusCode.OK)throw VodManifest.Invalid();
                if(expected>limit)throw VodManifest.Unsupported();
                using var connection=new ConnectionInfo(job,res,part.Url);
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(40));
                Stream body;
                try{body=await res.Content.ReadAsStreamAsync(timeout.Token);}
                catch(IOException ex){throw new HttpRequestException("Cannot read media segment",ex);}
                using var input=body;
                using var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None,65536,true);
                var buffer=ArrayPool<byte>.Shared.Rent(65536);
                try{
                    while(true){
                        int kib=rate();
                        int size=kib==0?65536:Math.Clamp(kib*64,1024,65536);
                        int n;
                        timeout.CancelAfter(TimeSpan.FromSeconds(40));
                        try{n=await input.ReadAsync(buffer.AsMemory(0,size),timeout.Token);}
                        catch(IOException ex){throw new HttpRequestException("Media segment interrupted",ex);}
                        timeout.CancelAfter(Timeout.Infinite);
                        if(n==0)break;
                        if(file.Position+n>limit || file.Position+n>expected)throw VodManifest.Invalid();
                        await limiter.Wait(n,kib,ct);
                        await file.WriteAsync(buffer.AsMemory(0,n),ct);
                        job.AddBytes(n);
                        connection.Received(n);
                    }
                    if(file.Length==0 || expected.HasValue && file.Length!=expected)
                        throw new HttpRequestException("Truncated media segment");
                }finally{ArrayPool<byte>.Shared.Return(buffer);}
            }finally{Interlocked.Decrement(ref job.Streams);StreamSlots.Release();}
        }finally{host.Release();}
    }

    // Encryption markers live in metadata, not the compressed payload. A
    // literal four-byte sequence in a large mdat is not a box declaration.
    static bool ProtectedMp4(ReadOnlySpan<byte> header){
        while(header.Length>=8){
            long size=BinaryPrimitives.ReadUInt32BigEndian(header);
            var type=header.Slice(4,4);
            if(size==1 && header.Length>=16)size=BinaryPrimitives.ReadInt64BigEndian(header[8..]);
            if(size==0)size=header.Length;
            if(size<8)throw VodManifest.Invalid();
            if(!type.SequenceEqual("mdat"u8)){
                var box=header[..(int)Math.Min(header.Length,size)];
                if(box.IndexOf("pssh"u8)>=0 || box.IndexOf("tenc"u8)>=0 || box.IndexOf("senc"u8)>=0)return true;
            }
            if(size>=header.Length)break;
            header=header[(int)size..];
        }
        return false;
    }

    static void InspectBytes(string extension,ReadOnlySpan<byte> header,bool first){
        CheckContent(header);
        if(header.StartsWith("#EXTM3U"u8) || header.StartsWith("<?xml"u8))throw VodManifest.Invalid();
        if(extension=="mp4"){
            if(header.Length<8)throw VodManifest.Invalid();
            var box=header.Slice(4,4);
            if(!box.SequenceEqual("ftyp"u8) && !box.SequenceEqual("moof"u8) && !box.SequenceEqual("moov"u8) &&
               !box.SequenceEqual("sidx"u8) && !box.SequenceEqual("styp"u8) && !box.SequenceEqual("emsg"u8))
                throw VodManifest.Invalid();
            if(ProtectedMp4(header))
                throw new InvalidDataException("Protected stream");
        }
        if(extension=="ts" && !header.StartsWith("ID3"u8)){
            if(header[0]!=0x47 || header.Length<188)throw VodManifest.Invalid();
            for(int pos=0;pos+188<=header.Length;pos+=188){
                if(header[pos]!=0x47)throw VodManifest.Invalid();
                if((header[pos+3]&0xc0)!=0)throw new InvalidDataException("Protected stream");
            }
        }
        if(extension=="aac" && header[0]!=0xff && !header.StartsWith("ID3"u8))throw VodManifest.Invalid();
        if(extension=="webm" && first && !header.StartsWith((ReadOnlySpan<byte>)[0x1a,0x45,0xdf,0xa3]))throw VodManifest.Invalid();
    }

    static async Task AppendPart(string path,string extension,FileStream target,IncrementalHash hash,CancellationToken ct,bool contiguous){
        using var source=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        if(extension is "vtt" or "srt"){
            using var reader=new StreamReader(source,new UTF8Encoding(false,true));
            var text=(await reader.ReadToEndAsync(ct)).ReplaceLineEndings("\n").Trim();
            if(extension=="vtt"){
                if(!text.StartsWith("WEBVTT",StringComparison.Ordinal))throw VodManifest.Invalid();
                // Each VTT segment has a header. Keep only one and require a
                // shared time origin rather than silently offsetting cues.
                if(target.Length>0){
                    var start=text.IndexOf("\n\n",StringComparison.Ordinal);
                    if(start<0)return;
                    var expected=Encoding.UTF8.GetBytes(text[..(start+2)]);
                    if(expected.Length>4096 || target.Length<expected.Length)throw VodManifest.Unsupported();
                    long resume=target.Position;
                    target.Position=0;
                    byte[] header=new byte[expected.Length];
                    await target.ReadExactlyAsync(header,ct);
                    target.Position=resume;
                    if(!expected.AsSpan().SequenceEqual(header))throw VodManifest.Unsupported();
                    text=text[(start+2)..];
                }
            }else if(target.Length>0)throw VodManifest.Unsupported();
            var caption=Encoding.UTF8.GetBytes(text+"\n\n");
            await target.WriteAsync(caption,ct);
            hash.AppendData(caption);return;
        }
        var buffer=ArrayPool<byte>.Shared.Rent(65536);
        try{
            bool first=true;
            while(source.Position<source.Length){
                int n=(int)Math.Min(buffer.Length,source.Length-source.Position);
                await source.ReadExactlyAsync(buffer.AsMemory(0,n),ct);
                // Direct files are split on byte boundaries, not media box boundaries.
                if(first && (!contiguous || target.Length==0))InspectBytes(extension,buffer.AsSpan(0,n),target.Length==0);
                first=false;
                await target.WriteAsync(buffer.AsMemory(0,n),ct);
                hash.AppendData(buffer,0,n);
            }
        }finally{ArrayPool<byte>.Shared.Return(buffer);}
    }

    async Task AssembleTrack(Transfer job,string dir,string path,StreamSave checkpoint,int index,VodManifest.Track track,
        int parallel,string journal,CancellationToken ct,long? contiguousLength=null){
        var saved=checkpoint.Tracks[index];
        if(saved==null || saved.Count<0 || saved.Count>track.Parts.Length || saved.Bytes<0 ||
            (saved.Count==0)!=(saved.Bytes==0))throw new InvalidDataException("Stream checkpoint damaged");
        bool exists=VodFile(path);
        if(!exists && saved.Count!=0)throw new InvalidDataException("Stream checkpoint damaged");
        using var output=new FileStream(path,exists?FileMode.Open:FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,65536,true);
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await ReadPrefix(output,saved,hash,ct);
        var caption=track.Extension is "vtt" or "srt";
        long limit=caption?4L<<20:track.Parts.Length==1?64L<<30:256L<<20;
        for(int offset=saved.Count;offset<track.Parts.Length;offset+=parallel){
            ct.ThrowIfCancellationRequested();
            int count=Math.Min(parallel,track.Parts.Length-offset);
            var paths=Enumerable.Range(0,count).Select(i=>Path.Combine(dir,"pending-"+i)).ToArray();
            foreach(var pending in paths)DropVodFile(pending);
            job.Detail=$"Track {index+1} · {offset} of {track.Parts.Length} segments";
            var window=paths.Select((p,n)=>GetPart(job,track.Parts[offset+n],p,limit,ct,contiguousLength)).ToArray();
            try{
                try{await Task.WhenAll(window);}
                catch when(!ct.IsCancellationRequested){
                    var delay=window.SelectMany(t=>t.Exception?.InnerExceptions.AsEnumerable()??[])
                        .OfType<RetryAfterException>().MaxBy(e=>e.Until);
                    if(delay!=null)throw delay;
                    throw;
                }
                foreach(var pending in paths)await AppendPart(pending,track.Extension,output,hash,ct,contiguousLength!=null);
                output.Flush(true);
                checkpoint.Tracks[index]=new(offset+count,output.Length,Convert.ToHexString(hash.GetCurrentHash()));
                SaveStream(journal,checkpoint);
            }finally{foreach(var pending in paths)DropVodFile(pending);}
        }
    }

    static async Task<StreamSave?> ReadCheckpoint(string journal,CancellationToken ct){
        StreamSave? saved=null;
        if(VodFile(journal)){
            if(new FileInfo(journal).Length>4096)throw VodManifest.Invalid();
            try{saved=JsonSerializer.Deserialize<StreamSave>(await File.ReadAllBytesAsync(journal,ct));}
            catch(JsonException){throw new InvalidDataException("Stream checkpoint damaged");}
            if(saved?.Tracks==null || saved.Tracks.Length!=3 || saved.Tracks.Any(p=>p==null))
                throw new InvalidDataException("Stream checkpoint damaged");
        }
        return saved;
    }

    static async Task<bool> ExistingOutput(Transfer job,string output,StreamSave? saved,CancellationToken ct){
        if(VodFile(output)){
            var expected=job.Hash??saved?.Output;
            if(job.Sha256!=null && !StringComparer.OrdinalIgnoreCase.Equals(expected,job.Sha256))
                throw new InvalidDataException("SHA-256 mismatch");
            if(expected==null || !await VerifyFile(output,expected,ct))throw new InvalidDataException("Destination already exists");
            Guard.Mark(output);
            job.Hash=expected;job.Bytes=job.Size=new FileInfo(output).Length;
            return true;
        }
        return false;
    }

    static async Task PublishStream(Transfer job,string output,string staging,string journal,StreamSave saved,CancellationToken ct){
        using(var completed=File.OpenRead(staging)){
            string digest=Convert.ToHexString(await SHA256.HashDataAsync(completed,ct));
            if(job.Sha256!=null && !StringComparer.OrdinalIgnoreCase.Equals(digest,job.Sha256))
                throw new InvalidDataException("SHA-256 mismatch");
            job.Hash=digest;
            job.Size=job.Bytes=completed.Length;
        }
        ct.ThrowIfCancellationRequested();
        Guard.Mark(staging);
        SaveStream(journal,saved with {Output=job.Hash});
        ct.ThrowIfCancellationRequested();
        File.Move(staging,output,false);
    }

    internal async Task FetchStream(Transfer job,string folder,int streams,CancellationToken ct){
        if(!MediaTools.Available)throw new MediaError(MediaTools.MissingMessage);
        if(job.StreamChoice==null || job.Sources.Length!=1 ||
            !Guard.FileName(job.Name).EndsWith(".mkv",StringComparison.OrdinalIgnoreCase))throw VodManifest.Invalid();
        var output=Path.Combine(folder,job.Name);
        var dir=StreamFolder(job,folder);
        Guard.SafeDirectory(dir);
        var journal=Path.Combine(dir,"resume.json");
        var saved=await ReadCheckpoint(journal,ct);
        if(await ExistingOutput(job,output,saved,ct)){DeleteStreamFiles(job,folder);return;}
        job.State="Metadata";job.Detail="Reading video manifest";
        var manifest=await GetManifest(Guard.Web(job.Sources[0]),ct);
        var plan=await manifest.Select(job.StreamChoice,url=>GetManifest(url,ct));
        if(saved!=null && saved.Identity!=plan.Identity)throw new InvalidDataException("Stream changed");
        if(saved==null){
            if(Directory.EnumerateFileSystemEntries(dir).Any(f=>f!=journal+".new"))throw new InvalidDataException("Stream checkpoint damaged");
            saved=new(plan.Identity,[new(),new(),new()]);
            SaveStream(journal,saved);
        }
        int width=Math.Clamp(streams,1,MaxParallel);
        VodManifest.Track?[] tracks=[plan.Video,plan.Audio,plan.Subtitle];
        var parts=tracks.OfType<VodManifest.Track>().SelectMany(t=>t.Parts).ToArray();
        job.Size=parts.All(p=>p.Start.HasValue)?parts.Sum(p=>checked(p.End!.Value-p.Start!.Value+1)):0;
        job.Bytes=saved.Tracks.Sum(t=>t.Bytes);
        job.Previous=job.Bytes;
        job.State="Downloading";
        string?[] inputs=new string?[3];
        string staging=Path.Combine(dir,"video.mkv");
        DropVodFile(staging);
        try{
            for(int i=0;i<tracks.Length;i++){
                if(tracks[i] is not {} track)continue;
                string path=Path.Combine(dir,$"track-{i}.{track.Extension}");
                inputs[i]=path;
                await AssembleTrack(job,dir,path,saved,i,track,width,journal,ct);
            }
            job.State="Checking";job.Detail="Combining media tracks";job.Speed=0;
            await MediaTools.MuxAsync(inputs[0]!,inputs[1],inputs[2],staging,ct,
                p=>job.Detail=$"Combining media tracks · {p:P0}",plan.AudioLanguage,plan.SubtitleLanguage);
            await PublishStream(job,output,staging,journal,saved,ct);
        }catch{
            job.Bytes=saved.Tracks.Sum(t=>t.Bytes);
            throw;
        }finally{DropVodFile(staging);}
        DeleteStreamFiles(job,folder);
    }
}
