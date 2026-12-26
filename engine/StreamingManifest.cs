using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Korvi;

// The browser receives labels and opaque indices only. Requests for media are
// reconstructed from the validated manifest instead of trusting a segment list.
sealed record StreamChoice(int Video=0,int Audio=0,int Subtitle=-1,string? Identity=null);
sealed record StreamOption(int Index,string Label,string? Language=null,int? Height=null,long? Bandwidth=null,string? Codecs=null,
    string? AudioGroup=null,string? TextGroup=null,double? Duration=null);
sealed record StreamCatalog(string Identity,StreamOption[] Videos,StreamOption[] Audio,StreamOption[] Subtitles);

sealed partial class VodManifest
{
    internal sealed record Part(Uri Url,long? Start=null,long? End=null);
    internal sealed record Track(string Extension,Part[] Parts,double? Duration=null);
    sealed record Item(StreamOption Option,Func<Track>? Build=null,Uri? Playlist=null,
        string? AudioGroup=null,string? TextGroup=null);
    internal sealed record Plan(string Identity,Track Video,Track? Audio,Track? Subtitle,
        string? AudioLanguage,string? SubtitleLanguage);
    const int MaxParts=20000,MaxOptions=128;
    const double MaxDuration=7*86400;
    internal const int MaxBytes=2*1024*1024;
    readonly string identity;
    readonly List<Item> videos=[],audio=[],subtitles=[];
    readonly Uri root;
    readonly string body;
    static void Budget(ref int total,Uri url){
        if((total+=url.AbsoluteUri.Length)>16*1024*1024)throw Unsupported();
    }
    internal static InvalidDataException Invalid()=>new("Invalid stream manifest");
    internal static InvalidDataException Unsupported()=>new("Unsupported stream");
    static string Digest(string input)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));

    internal VodManifest(Uri url,byte[] bytes,bool allowAudioOnly=false){
        root=Guard.Web(url.AbsoluteUri);
        if(bytes.Length is 0 or >MaxBytes)throw Invalid();
        try{
            body=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff').Trim();
            if(body.Length==0 || body.Contains('\0'))throw Invalid();
            identity=Digest(root.AbsoluteUri+"\n"+body);
            if(body.StartsWith("#EXTM3U",StringComparison.Ordinal))ReadHls();
            else if(body.StartsWith('<'))ReadDash();
            else throw Invalid();
            // Automatic audio exports can use an audio-only DASH adaptation
            // as the primary track. The existing manual video picker cannot.
            if(allowAudioOnly && videos.Count==0 && audio.Count>0){videos.AddRange(audio);audio.Clear();}
            if(videos.Count==0)throw Unsupported();
        }catch(Exception e) when(e is XmlException or FormatException or OverflowException or DecoderFallbackException){
            throw Invalid();
        }
    }
    static Uri Resolve(Uri parent,string? text){
        if(string.IsNullOrWhiteSpace(text) || text.Length>8192 || text.Any(char.IsControl) || text.Contains('\\') ||
            !Uri.TryCreate(parent,text,out var result) || result.Fragment.Length>0)throw Invalid();
        return Guard.Web(result.AbsoluteUri);
    }
    static string? Plain(string? s){
        if(string.IsNullOrWhiteSpace(s) || s.Length>96 || s.Contains("://") || s.IndexOfAny(['?', '#', '=', '&'])>=0 ||
            s.Any(c=>char.IsControl(c) || char.GetUnicodeCategory(c)==UnicodeCategory.Format))return null;
        return s.Trim();
    }
    static long Number(string? text,long fallback=-1,long min=1){
        if(text==null && fallback>=min)return fallback;
        if(!long.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out long n) || n<min)throw Invalid();
        return n;
    }
    static long? Optional(string? text)=>text==null?null:Number(text);
    void Add(List<Item> list,string? name,string? language,int? height,long? bitrate,string? codecs,
        Func<Track>? build=null,Uri? playlist=null,string? audioGroup=null,string? textGroup=null,double? duration=null){
        if(list.Count>=MaxOptions)throw Unsupported();
        language=Plain(language);
        if(language!=null && !Regex.IsMatch(language,@"^[a-zA-Z0-9-]{1,32}$"))language=null;
        codecs=Plain(codecs);
        string?[] parts=[Plain(name),height!=null?$"{height}p":null,language,bitrate!=null?$"{bitrate/1000} kb/s":null,codecs];
        string label=string.Join(" · ",parts.OfType<string>().Distinct());
        if(label=="")label=(list==videos?"Video ":list==audio?"Audio ":"Subtitles ")+(list.Count+1);
        // Rendition group IDs are arbitrary manifest strings. Keep them opaque
        // when publishing the chooser, even when an origin uses a URL as an ID.
        var ag=audioGroup==null?null:Digest(audioGroup);
        var tg=textGroup==null?null:Digest(textGroup);
        list.Add(new(new(list.Count,label,language,height,bitrate,codecs,ag,tg,duration),build,playlist,audioGroup,textGroup));
    }
    internal StreamCatalog Catalog=>new(identity,videos.Select(i=>i.Option).ToArray(),
        audio.Select(i=>i.Option).ToArray(),subtitles.Select(i=>i.Option).ToArray());

    internal async Task<Plan> Select(StreamChoice choice,Func<Uri,Task<VodManifest>> load){
        if(choice.Identity!=null && !identity.Equals(choice.Identity,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Stream changed");
        static InvalidDataException Unavailable()=>new("Stream selection unavailable");
        if(choice.Video<0 || choice.Video>=videos.Count || choice.Audio< -1 || choice.Subtitle< -1)throw Unavailable();
        var video=videos[choice.Video];
        var sound=choice.Audio==-1 || audio.Count==0 && choice.Audio==0 ? null :
            choice.Audio>=audio.Count?throw Unavailable():audio[choice.Audio];
        var text=choice.Subtitle==-1?null:choice.Subtitle>=subtitles.Count?throw Unavailable():subtitles[choice.Subtitle];
        if(sound!=null && sound.AudioGroup!=video.AudioGroup || text!=null && text.TextGroup!=video.TextGroup)
            throw Unavailable();
        var marker=new StringBuilder(identity).Append('/').Append(choice.Video).Append('/').Append(choice.Audio).Append('/').Append(choice.Subtitle);
        async Task<Track> Get(Item item,bool caption){
            var track=item;
            if(item.Playlist!=null){
                var media=await load(item.Playlist);
                marker.Append('/').Append(media.identity);
                if(media.videos.Count!=1 || media.videos[0].Playlist!=null || !media.body.StartsWith("#EXTM3U",StringComparison.Ordinal))
                    throw Unsupported();
                track=media.videos[0];
            }
            var resolved=track.Build?.Invoke()??throw Invalid();
            if(resolved.Parts.Length is 0 or >MaxParts || caption!=(resolved.Extension is "vtt" or "srt"))throw Unsupported();
            return resolved;
        }
        try{
            var image=await Get(video,false);
            var audioTrack=sound==null?null:await Get(sound,false);
            var subtitle=text==null?null:await Get(text,true);
            if(image.Duration is double v && audioTrack?.Duration is double a && Math.Abs(v-a)>Math.Max(3,Math.Min(10,v*.02)))
                throw new InvalidDataException("Stream duration mismatch");
            return new(Digest(marker.ToString()),image,audioTrack,subtitle,sound?.Option.Language,text?.Option.Language);
        }catch(Exception e) when(e is FormatException or OverflowException){throw Invalid();}
    }
}
