using System.Globalization;
using System.Text.Json;

namespace Korvi;

enum AudioFormat { Original, MP3, AAC, Opus, FLAC, WAV }
sealed record AudioProfile(AudioFormat Format,int Kbps=0)
{
    internal static readonly AudioProfile[] Choices=[
        new(AudioFormat.Original),new(AudioFormat.MP3,320),new(AudioFormat.MP3,192),
        new(AudioFormat.AAC,256),new(AudioFormat.AAC,128),new(AudioFormat.Opus,192),
        new(AudioFormat.Opus,96),new(AudioFormat.FLAC),new(AudioFormat.WAV)
    ];
    public override string ToString()=>Format switch{
        AudioFormat.Original=>"Original • no re-encoding",
        AudioFormat.FLAC=>"FLAC • lossless",
        AudioFormat.WAV=>"WAV • 24-bit PCM",
        _=>$"{Format} • {Kbps} kb/s"
    };
}
sealed record AudioTrack(int Index,string Codec,string Language,int Channels,int SampleRate,int BitRate,double Duration)
{
    public override string ToString()=>string.Join(" · ",new[]{
        Language.ToUpperInvariant(),Codec.ToUpperInvariant(),Channels>0?$"{Channels} ch":"",
        SampleRate>0?$"{SampleRate/1000.0:0.###} kHz":"",BitRate>0?$"{Math.Round(BitRate/1000.0)} kb/s":""
    }.Where(s=>s.Length>0));
}
sealed record MediaInfo(double Duration,int Videos,int Subtitles,AudioTrack[] Audio)
{
    public string? VideoCodec {get;init;}
}
static partial class MediaTools
{
    static readonly SemaphoreSlim Slots=new(1,1);
    static string? Lang(string? value)=>value is {Length:>=2 and <=15} &&
        value.All(c=>char.IsAsciiLetter(c) || c=='-') && !value.Equals("und",StringComparison.OrdinalIgnoreCase)?value:null;

    static async Task<MediaInfo> ReadInfo(MediaInstall tools,string file,CancellationToken ct){
        string json=await Run(tools,Names[1],["-v","error","-max_alloc","268435456",
            "-show_entries","format=duration:stream=index,codec_type,codec_name,channels,sample_rate,bit_rate,duration:stream_tags=language,DURATION:stream_disposition=attached_pic",
            "-of","json",..Input(file)],TimeSpan.FromSeconds(40),ct);
        try{
            using var doc=JsonDocument.Parse(json);
            var root=doc.RootElement;
            static string Value(JsonElement e,string key)=>e.TryGetProperty(key,out var p)?p.ToString():"";
            static int Number(JsonElement e,string key)=>int.TryParse(Value(e,key),out var n)?Math.Max(n,0):0;
            static double Length(JsonElement item)=>double.TryParse(Value(item,"duration"),NumberStyles.Float,
                CultureInfo.InvariantCulture,out var seconds) && seconds is >0 and <31536000?seconds:0;
            // Matroska carries the muxer's per-track timestamps in DURATION tags,
            // while MP4 usually exposes stream.duration directly.
            static double TrackLength(JsonElement stream){
                double length=Length(stream);
                if(length>0 || !stream.TryGetProperty("tags",out var tags))return length;
                var parts=Value(tags,"DURATION").Split(':');
                if(parts.Length!=3 || !int.TryParse(parts[0],out int h) || h is <0 or >=8760 ||
                    !int.TryParse(parts[1],out int m) || m is <0 or >=60 ||
                    !double.TryParse(parts[2],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double s) ||
                    !(s>=0 && s<60))return 0;
                return h*3600+m*60+s;
            }
            double duration=root.TryGetProperty("format",out var f)?Length(f):0;
            int video=0,subtitles=0;
            string? videoCodec=null;
            var tracks=new List<AudioTrack>();
            foreach(var s in root.GetProperty("streams").EnumerateArray()){
                var codec=Value(s,"codec_name");
                if(codec.Length==0 || codec.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='_'))continue;
                switch(Value(s,"codec_type")){
                    case "video":
                        if(!s.TryGetProperty("disposition",out var d) || Number(d,"attached_pic")==0){
                            video++;videoCodec??=codec;
                        }
                        break;
                    case "subtitle":subtitles++;break;
                    case "audio":
                        string? lang=s.TryGetProperty("tags",out var tags)?Lang(Value(tags,"language")):null;
                        double length=TrackLength(s);
                        tracks.Add(new(Number(s,"index"),codec,lang??"",Number(s,"channels"),Number(s,"sample_rate"),
                            Number(s,"bit_rate"),length>0?length:duration));
                        break;
                }
            }
            return new(duration,video,subtitles,tracks.ToArray()){VideoCodec=videoCodec};
        }catch(Exception e) when(e is JsonException or KeyNotFoundException or InvalidOperationException){
            throw new MediaError("No readable streams were found in this file.");
        }
    }
    internal static async Task<MediaInfo> InspectAsync(string file,CancellationToken ct){
        using var source=OpenRead(file);
        using var pair=await OpenPair(Required(),ct);
        return await ReadInfo(pair.Tools,source.Name,ct);
    }

    internal static string Extension(AudioFormat format,AudioTrack source)=>format switch{
        AudioFormat.MP3=>".mp3",AudioFormat.AAC=>".m4a",AudioFormat.Opus=>".opus",AudioFormat.FLAC=>".flac",
        AudioFormat.WAV=>".wav",AudioFormat.Original=>source.Codec switch{
            "aac" or "alac"=>".m4a","mp3"=>".mp3","flac"=>".flac","vorbis"=>".ogg","opus"=>".opus",
            "pcm_s16le" or "pcm_s24le" or "pcm_s32le"=>".wav",_=>".mka"
        },
        _=>throw new MediaError("Choose a supported audio format.")
    };

    internal static async Task ConvertAsync(string input,string output,AudioTrack track,AudioProfile profile,
        CancellationToken ct,Action<double>? progress=null){
        if(!AudioProfile.Choices.Contains(profile))throw new MediaError("Choose a supported audio profile.");
        var format=profile.Format;
        string bitrate=profile.Kbps.ToString(CultureInfo.InvariantCulture)+"k";
        await Slots.WaitAsync(ct);
        try{
            using var source=OpenRead(input);
            using var pair=await OpenPair(Required(),ct);
            var tools=pair.Tools;
            var info=await ReadInfo(tools,source.Name,ct);
            if(!info.Audio.Contains(track))throw new MediaError("This file or track changed. Select the source file again.");
            if(!Path.GetExtension(output).Equals(Extension(format,track),StringComparison.OrdinalIgnoreCase))
                throw new MediaError("The output extension must match the selected audio format.");
            string codec=format switch{
                AudioFormat.MP3=>"mp3",AudioFormat.AAC=>"aac",AudioFormat.Opus=>"opus",AudioFormat.FLAC=>"flac",
                AudioFormat.WAV=>"pcm_s24le",_=>track.Codec
            };
            string[] options=format switch{
                AudioFormat.Original=>["-c:a","copy"],
                AudioFormat.MP3=>["-c:a","libmp3lame","-b:a",bitrate],
                AudioFormat.AAC=>["-c:a","aac","-b:a",bitrate],
                AudioFormat.Opus=>["-c:a","libopus","-b:a",bitrate,"-vbr","on"],
                AudioFormat.FLAC=>["-c:a","flac","-compression_level","5"],
                AudioFormat.WAV=>["-c:a",codec,"-rf64","auto"],
                _=>throw new MediaError("Unknown audio format.")
            };
            var args=Encoder();
            args.AddRange(Input(source.Name));
            args.AddRange(["-map",$"0:{track.Index}","-vn","-sn","-dn",..CleanTags,..options,"-threads","2"]);
            if(format==AudioFormat.MP3 && track.Channels>2)args.AddRange(["-ac","2"]);
            Action<MediaInfo> check=result=>{
                var audio=result.Audio.SingleOrDefault();
                if(audio==null || audio.Codec!=codec || result.Videos!=0 || result.Subtitles!=0 ||
                    audio.Channels!=(format==AudioFormat.MP3?Math.Min(2,track.Channels):track.Channels))
                    throw new MediaError("The output track did not match the chosen codec or channel count.");
            };
            await Publish(tools,output,args,track.Duration,check,ct,progress);
        }finally{Slots.Release();}
    }

    internal static async Task MuxAsync(string videoPath,string? audioPath,string? subtitlePath,
        string outputPath,CancellationToken ct,Action<double>? progress=null,
        string? audioLanguage=null,string? subtitleLanguage=null){
        await Slots.WaitAsync(ct);
        try{
            var extension=Path.GetExtension(outputPath).ToLowerInvariant();
            if(extension is not (".mkv" or ".mp4"))throw new MediaError("Choose an MKV or MP4 video destination.");
            using var video=OpenRead(videoPath);
            using var audio=audioPath==null?null:OpenRead(audioPath);
            using var subtitle=subtitlePath==null?null:OpenRead(subtitlePath);
            using var pair=await OpenPair(Required(),ct);
            var tools=pair.Tools;
            var original=await ReadInfo(tools,video.Name,ct);
            if(original.Videos==0)throw new MediaError("The video stream is missing. Try another quality.");
            void VerifyAudioDuration(AudioTrack? track){
                if(track==null)throw new MediaError("The selected audio stream is missing.");
                if(original.Duration>0 && track.Duration>0 &&
                    Math.Abs(track.Duration-original.Duration)>Math.Clamp(original.Duration*.02,1,5))
                    throw new MediaError("Audio and video lengths do not match. Check for missing segments or choose another audio track.");
            }
            // For raw AAC the input duration is estimated from bitrate. Check its
            // actual packet timeline on the muxed output instead.
            if(audio!=null && !Path.GetExtension(audio.Name).Equals(".aac",StringComparison.OrdinalIgnoreCase)){
                var selected=await ReadInfo(tools,audio.Name,ct);
                VerifyAudioDuration(selected.Audio.FirstOrDefault());
            }
            var args=Encoder();
            args.AddRange(Input(video.Name));
            if(audio!=null)args.AddRange(Input(audio.Name));
            if(subtitle!=null)args.AddRange(Input(subtitle.Name));
            bool hasAudio=audio!=null || original.Audio.Length!=0;
            args.AddRange(["-map","0:V:0","-map",audio!=null?"1:a:0":"0:a:0?"]);
            if(subtitle!=null)args.AddRange(["-map",audio!=null?"2:s:0":"1:s:0"]);
            args.AddRange([..CleanTags,"-c:v","copy","-c:a","copy"]);
            if(subtitle!=null)args.AddRange(["-c:s",extension==".mkv"?"srt":"mov_text"]);
            if(hasAudio && Lang(audioLanguage) is string a)args.AddRange(["-metadata:s:a:0","language="+a]);
            if(subtitle!=null && Lang(subtitleLanguage) is string s)args.AddRange(["-metadata:s:s:0","language="+s]);
            await Publish(tools,outputPath,args,original.Duration,result=>{
                if(result.Videos!=1 || result.Audio.Length!=(hasAudio?1:0) || result.Subtitles!=(subtitle!=null?1:0))
                    throw new MediaError("A requested video, audio or subtitle track is missing from the output.");
                if(audio!=null)VerifyAudioDuration(result.Audio[0]);
            },ct,progress);
        }finally{Slots.Release();}
    }

    static async Task Publish(MediaInstall tools,string output,List<string> args,double expectedSeconds,
        Action<MediaInfo> validate,CancellationToken ct,Action<double>? progress){
        string final=LocalPath(output);
        if(Path.Exists(final))throw new MediaError("A file with this name already exists. Choose another name.");
        string temporary=Path.Combine(Path.GetDirectoryName(final)!,".korvi-"+Guid.NewGuid().ToString("N")+Path.GetExtension(final));
        args.Add(temporary);
        try{
            await Run(tools,Names[0],args,TimeSpan.FromHours(24),ct,time=>{
                if(expectedSeconds>0)progress?.Invoke(Math.Clamp(time/1e6/expectedSeconds,0,.99));
            });
            var info=await ReadInfo(tools,temporary,ct);
            validate(info);
            if(info.Duration<=0 || expectedSeconds>0 && Math.Abs(info.Duration-expectedSeconds)>Math.Max(1,expectedSeconds*.02))
                throw new MediaError("The output duration did not match the source. Check for missing segments.");
            Guard.Mark(temporary);
            ct.ThrowIfCancellationRequested();
            File.Move(temporary,final,false);
            progress?.Invoke(1);
        }finally{File.Delete(temporary);}
    }
}
