namespace Korvi;

// A page can request a known output format, never encoder flags, a local
// destination, browser credentials, or an executable path.
sealed record MediaExport(string Kind,string Format)
{
    internal bool Ready=>Kind=="youtube"?MediaTools.YouTubeAvailable:MediaTools.Available;
    internal static MediaExport? From(CaptureRequest request){
        var tag=request.Media;
        if(tag is null or "audio" or "video" or "dash" or "hls")return null;
        if(tag is not ("youtube-mp4" or "youtube-mp3" or "file-mp4" or "file-mp3" or
            "hls-mp4" or "hls-mp3" or "dash-mp4" or "dash-mp3") || request.Provisional || request.Size!=null ||
            string.IsNullOrWhiteSpace(request.Source))throw new InvalidDataException("Invalid batch");
        var kind=tag[..^4];
        var format=tag[^3..];
        if(kind=="youtube")YouTubeSource.Validate(request.Source,request.Name,format);
        else{
            var url=Guard.Web(request.Source);
            if(!url.IsDefaultPort || url.Fragment!="" || url.Host=="youtube.com" || url.Host.EndsWith(".youtube.com") ||
               url.Host.EndsWith(".googlevideo.com"))throw new InvalidDataException("Only public HTTPS links are accepted");
            if(request.Name is not {Length:>4} name || !name.EndsWith("."+format,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Unsafe filename");
            Guard.Payload(name);
        }
        return new(kind,format);
    }
}

static partial class MediaTools
{
    // FFmpeg gets local files only. The same low-priority encoder slot, timeouts,
    // cancellation and verified atomic publish apply to every page export.
    internal static async Task ExportMediaFile(string source,string target,string format,CancellationToken ct,
        Action<double>? progress=null){
        if(format is not ("mp3" or "mp4") || !Path.GetExtension(target).Equals("."+format,StringComparison.OrdinalIgnoreCase))
            throw new MediaError("Choose an MP4 or MP3 destination.");
        if(format=="mp3"){
            var info=await InspectAsync(source,ct);
            var track=info.Audio.FirstOrDefault()??throw new MediaError("This source has no audio track. Choose MP4 to save the silent video.");
            var profile=track.Codec=="mp3"?new AudioProfile(AudioFormat.Original):new AudioProfile(AudioFormat.MP3,320);
            await ConvertAsync(source,target,track,profile,ct,progress);
            return;
        }

        await Slots.WaitAsync(ct);
        try{
            using var input=OpenRead(source);
            using var pair=await OpenPair(Required(),ct);
            var info=await ReadInfo(pair.Tools,input.Name,ct);
            var audio=info.Audio.FirstOrDefault();
            bool video=info.Videos>0;
            if(!video && audio==null)throw new MediaError("This file has no supported video or audio tracks.");
            var args=Encoder();
            args.AddRange(Input(input.Name));
            if(video){
                args.AddRange(["-map","0:V:0"]);
                if(info.VideoCodec=="h264")args.AddRange(["-c:v","copy"]);
                else args.AddRange(["-c:v","libx264","-preset","veryfast","-crf","18","-threads:v","2",
                    "-vf","pad=ceil(iw/2)*2:ceil(ih/2)*2","-pix_fmt","yuv420p"]);
            }
            if(audio!=null){
                args.AddRange(["-map",$"0:{audio.Index}"]);
                if(audio.Codec=="aac")args.AddRange(["-c:a","copy"]);
                else{
                    args.AddRange(["-c:a","aac","-b:a","256k","-threads:a","2"]);
                    if(audio.Channels>2)args.AddRange(["-ac","2"]);
                }
            }
            args.AddRange(["-sn","-dn",..CleanTags,"-movflags","+faststart"]);
            await Publish(pair.Tools,target,args,info.Duration,result=>{
                if(result.Videos!=(video?1:0) || video && result.VideoCodec!="h264" ||
                   result.Audio.Length!=(audio==null?0:1) || audio!=null && result.Audio[0].Codec!="aac" || result.Subtitles!=0)
                    throw new MediaError("The MP4 did not contain the expected video and audio tracks.");
            },ct,progress);
        }finally{Slots.Release();}
    }
}
