using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Korvi;

sealed partial class HttpTransfers
{
    static IEnumerable<string> MediaParts(Transfer job,string dir){
        var prefix=Path.Combine(dir,".fg-"+job.Id);
        for(int i=0;i<16;i++)yield return prefix+"."+i;
        foreach(var suffix in new[]{".assembling",".partial",".partial.ranges",".partial.ranges.new"})
            yield return prefix+suffix;
    }

    internal static void DeleteMediaFiles(Transfer job,string folder){
        var dir=StreamFolder(job,folder);
        if(!Directory.Exists(dir))return;
        Guard.SafeDirectory(dir);
        if(job.MediaFileFormat is "mp4" or "mp3")DropVodFile(Path.Combine(dir,"export."+job.MediaFileFormat));
        if(job.MediaSourceKind=="file"){
            DropVodFile(Path.Combine(dir,"source.bin"));
            foreach(var part in MediaParts(job,dir))DropVodFile(part);
        }
        DeleteStreamFiles(job,folder);
    }

    // Keep browser credentials and page scripts out of the media tools. Even
    // direct files use the Manager's HTTPS client and local-only FFmpeg input.
    static async Task CheckMediaSource(string path,CancellationToken ct){
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,65536,true);
        var bytes=new byte[65536];
        int n=(int)Math.Min(bytes.Length,file.Length);
        await file.ReadExactlyAsync(bytes.AsMemory(0,n),ct);
        CheckContent(bytes.AsSpan(0,n));
        if(bytes.AsSpan(0,n).StartsWith("#EXTM3U"u8) || bytes.AsSpan(0,n).StartsWith("ffconcat"u8))
            throw new MediaError("Choose a public video or audio file, or a supported on-demand playlist.");
        if(n<8 || !bytes.AsSpan(4,4).SequenceEqual("ftyp"u8))return;

        // A complete MP4 may place the movie metadata after a large mdat.
        // Walk the top-level boxes, skipping the compressed payload entirely.
        long pos=0;
        for(int boxes=0;pos<=file.Length-8 && boxes<8192;boxes++){
            file.Position=pos;
            await file.ReadExactlyAsync(bytes.AsMemory(0,8),ct);
            long length=BinaryPrimitives.ReadUInt32BigEndian(bytes);
            int header=8;
            if(length==1){
                await file.ReadExactlyAsync(bytes.AsMemory(8,8),ct);
                length=BinaryPrimitives.ReadInt64BigEndian(bytes.AsSpan(8));
                header=16;
            }
            if(length==0)length=file.Length-pos;
            if(length<header || length>file.Length-pos)throw new MediaError("The video file is incomplete.");
            if(bytes.AsSpan(4,4).SequenceEqual("pssh"u8))throw new InvalidDataException("Protected stream");
            if(bytes.AsSpan(4,4).SequenceEqual("moov"u8) || bytes.AsSpan(4,4).SequenceEqual("moof"u8)){
                for(long offset=header;offset<length;offset+=bytes.Length-3){
                    file.Position=pos+offset;
                    n=(int)Math.Min(length-offset,bytes.Length);
                    await file.ReadExactlyAsync(bytes.AsMemory(0,n),ct);
                    var data=bytes.AsSpan(0,n);
                    if(data.IndexOf("pssh"u8)>=0 || data.IndexOf("tenc"u8)>=0 || data.IndexOf("senc"u8)>=0)
                        throw new InvalidDataException("Protected stream");
                }
            }
            pos+=length;
        }
    }

    async Task<string> DirectMediaSource(Transfer job,string dir,StreamSave saved,string journal,int streams,CancellationToken ct){
        string input=Path.Combine(dir,"source.bin");
        var checkpoint=saved.Tracks[0];
        if(checkpoint.Count==0){
            // A crash between the source rename and the journal commit leaves
            // no trusted checksum. Never encode an unverified leftover.
            DropVodFile(input);
            foreach(string part in MediaParts(job,dir))VodFile(part);
            var digest=await FetchSource(job,dir,streams,ct,streams==16,true);
            saved.Tracks[0]=new(1,job.Bytes,digest);
            SaveStream(journal,saved);
        }else{
            job.State="Checking";job.Detail="Verifying the saved media file";
            if(checkpoint.Count!=1 || !VodFile(input) || new FileInfo(input).Length!=checkpoint.Bytes ||
               !await VerifyFile(input,checkpoint.Hash,ct))throw new InvalidDataException("Stream checkpoint damaged");
            job.Size=job.Bytes=checkpoint.Bytes;
        }
        await CheckMediaSource(input,ct);
        return input;
    }

    async Task<VodManifest.Plan> SelectMediaTracks(Uri uri,string format,CancellationToken ct){
        var manifest=await GetManifest(uri,ct,true);
        var catalog=manifest.Catalog;
        var ordered=catalog.Videos.OrderByDescending(v=>v.Height).ThenByDescending(v=>v.Bandwidth);
        var variant=format=="mp3"?ordered.FirstOrDefault(v=>catalog.Audio.Any(a=>a.AudioGroup==v.AudioGroup))??ordered.First():ordered.First();
        var choices=catalog.Audio.Where(a=>a.AudioGroup==variant.AudioGroup).ToArray();
        // HLS defaults come first. For DASH, prefer the highest bitrate in
        // the initial language over an arbitrary alternate-language track.
        var audio=choices.Where(a=>a.Language==choices[0].Language).OrderByDescending(a=>a.Bandwidth).FirstOrDefault();
        return await manifest.Select(new(variant.Index,audio?.Index??-1),url=>GetManifest(url,ct,true));
    }

    async Task<string> PlaylistMediaSource(Transfer job,string dir,StreamSave saved,string journal,
        VodManifest.Plan plan,int streams,CancellationToken ct){
        var tracks=new List<VodManifest.Track>();
        if(job.MediaFileFormat!="mp3" || plan.Audio==null)tracks.Add(plan.Video);
        if(plan.Audio!=null)tracks.Add(plan.Audio);
        var parts=tracks.SelectMany(t=>t.Parts).ToArray();
        job.Size=parts.All(p=>p.Start.HasValue)?parts.Sum(p=>checked(p.End!.Value-p.Start!.Value+1)):0;
        job.Previous=job.Bytes=saved.Tracks.Sum(t=>t.Bytes);
        job.State="Downloading";
        string[] inputs=new string[tracks.Count];
        for(int i=0;i<tracks.Count;i++){
            var track=tracks[i];
            inputs[i]=Path.Combine(dir,$"track-{i}.{track.Extension}");
            await AssembleTrack(job,dir,inputs[i],saved,i,track,Math.Clamp(streams,1,MaxParallel),journal,ct);
        }
        if(inputs.Length==1)return inputs[0];
        var joined=Path.Combine(dir,"video.mkv");
        DropVodFile(joined);
        job.State="Checking";job.Speed=0;job.Detail="Combining video and audio";
        await MediaTools.MuxAsync(inputs[0],inputs[1],null,joined,ct,
            p=>job.Detail=$"Combining video and audio · {p:P0}",plan.AudioLanguage);
        return joined;
    }

    internal async Task DownloadMediaFile(Transfer job,string target,int streams,CancellationToken ct){
        var format=job.MediaFileFormat;
        var kind=job.MediaSourceKind;
        if(format is not ("mp4" or "mp3") || kind is not ("file" or "hls" or "dash") ||
           job.Torrent || job.StreamChoice!=null || job.Sources.Length!=1 || job.ActiveSource!=0)
            throw new InvalidDataException("Invalid batch");
        var source=job.Sources[0];
        MediaExport.From(new(job.Batch,source,job.Name,Media:kind+"-"+format));
        var folder=Path.GetDirectoryName(target);
        if(string.IsNullOrEmpty(folder) || Path.GetFileName(target)!=job.Name)throw new InvalidDataException("Unsafe filename");
        ct.ThrowIfCancellationRequested();
        var dir=StreamFolder(job,folder);
        Guard.SafeDirectory(dir);
        var journal=Path.Combine(dir,"resume.json");
        var saved=await ReadCheckpoint(journal,ct);
        if(await ExistingOutput(job,target,saved,ct)){DeleteMediaFiles(job,folder);return;}
        if(!MediaTools.Available)throw new MediaError(MediaTools.MissingMessage);
        job.State="Metadata";job.Detail="Checking the public media source";
        var plan=kind=="file"?null:await SelectMediaTracks(Guard.Web(source),format,ct);
        var identity=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(kind+"/"+format+"/"+(plan?.Identity??source))));
        if(saved!=null && saved.Identity!=identity)throw new InvalidDataException("Stream changed");
        if(saved==null){
            if(Directory.EnumerateFileSystemEntries(dir).Any(f=>f!=journal+".new"))throw new InvalidDataException("Stream checkpoint damaged");
            saved=new(identity,[new(),new(),new()]);
            SaveStream(journal,saved);
        }
        string staging=Path.Combine(dir,"export."+format);
        DropVodFile(staging);
        try{
            var input=plan==null
                ? await DirectMediaSource(job,dir,saved,journal,Math.Clamp(streams,1,16),ct)
                : await PlaylistMediaSource(job,dir,saved,journal,plan,streams,ct);
            job.State="Checking";job.Speed=0;
            var label=format=="mp3"?"Exporting MP3":"Exporting MP4";
            job.Detail=label;
            await MediaTools.ExportMediaFile(input,staging,format,ct,p=>job.Detail=$"{label} · {p:P0}");
            await PublishStream(job,target,staging,journal,saved,ct);
        }catch{
            if(plan!=null || saved.Tracks[0].Count!=0)job.Bytes=saved.Tracks.Sum(t=>t.Bytes);
            throw;
        }finally{DropVodFile(staging);}
        DeleteMediaFiles(job,folder);
    }
}
