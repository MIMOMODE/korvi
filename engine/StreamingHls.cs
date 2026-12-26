using System.Globalization;

namespace Korvi;

sealed partial class VodManifest
{
    // Quoted attribute values (notably CODECS and URIs) can contain commas.
    static Dictionary<string,string> Attributes(string data){
        var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        for(int i=0;i<data.Length;){
            int equals=data.IndexOf('=',i);
            if(equals<=i || equals>=data.Length-1 || result.Count>=64)throw Invalid();
            var key=data[i..equals].Trim();
            if(!key.All(c=>char.IsAsciiLetterOrDigit(c) || c=='-'))throw Invalid();
            i=equals+1;
            bool quoted=data[i]=='"';
            if(quoted)i++;
            int end=data.IndexOf(quoted?'"':',',i);
            if(end<0 && quoted)throw Invalid();
            if(end<0)end=data.Length;
            if(!result.TryAdd(key,data[i..end].Trim()))throw Invalid();
            i=end+(quoted?1:0);
            while(i<data.Length && data[i]==' ')i++;
            if(i<data.Length && data[i++]!=',')throw Invalid();
        }
        return result;
    }

    static Part HlsRange(Uri url,string? range,Part? previous){
        if(range==null)return new(url);
        var fields=range.Split('@');
        if(fields.Length>2)throw Invalid();
        long length=Number(fields[0]);
        long start=fields.Length==2?Number(fields[1],min:0):
            previous?.Url==url && previous.End.HasValue?checked(previous.End.Value+1):throw Invalid();
        return new(url,start,checked(start+length-1));
    }

    void ReadHls(){
        var lines=new StringReader(body);
        if(lines.ReadLine()!="#EXTM3U")throw Invalid();
        var parts=new List<Part>();
        var renditions=new List<Dictionary<string,string>>();
        Dictionary<string,string>? variant=null;
        string? range=null;
        double duration=0;
        int combined=0;
        bool end=false,pending=false,init=false;
        while(lines.ReadLine() is {} raw){
            string line=raw.Trim();
            if(line.Length==0)continue;
            if(line.Length>16384 || line.Contains("{$"))throw Unsupported();
            if(line[0]!='#'){
                var url=Resolve(root,line);
                Budget(ref combined,url);
                if(variant!=null){
                    if(parts.Count!=0 || pending || end)throw Invalid();
                    int? height=null;
                    if(variant.TryGetValue("RESOLUTION",out string? dimensions)){
                        var fields=dimensions.Split('x');
                        if(fields.Length!=2)throw Invalid();
                        height=checked((int)Number(fields[1]));
                    }
                    Add(videos,variant.GetValueOrDefault("NAME"),null,height,
                        Optional(variant.GetValueOrDefault("BANDWIDTH")),variant.GetValueOrDefault("CODECS"),
                        playlist:url,audioGroup:variant.GetValueOrDefault("AUDIO"),textGroup:variant.GetValueOrDefault("SUBTITLES"));
                    variant=null;
                }else{
                    if(videos.Count>0 || !pending || end || parts.Count>=MaxParts)throw Invalid();
                    parts.Add(HlsRange(url,range,parts.LastOrDefault()));
                    pending=false;range=null;
                }
                continue;
            }
            var tag=line.Split(':',2);
            string data=tag.Length==2?tag[1]:"";
            switch(tag[0].ToUpperInvariant()){
                case "#EXT-X-KEY":
                    if(Attributes(data).GetValueOrDefault("METHOD")!="NONE")throw new InvalidDataException("Protected stream");
                    break;
                case "#EXT-X-SESSION-KEY":throw new InvalidDataException("Protected stream");
                case "#EXT-X-I-FRAMES-ONLY":case "#EXT-X-DISCONTINUITY":case "#EXT-X-GAP":
                case "#EXT-X-DEFINE":case "#EXT-X-PART":case "#EXT-X-SKIP":throw Unsupported();
                case "#EXT-X-STREAM-INF":
                    if(variant!=null || parts.Count>0 || pending)throw Invalid();
                    variant=Attributes(data);
                    break;
                case "#EXT-X-MEDIA":
                    if(renditions.Count>=MaxOptions*2)throw Unsupported();
                    renditions.Add(Attributes(data));break;
                case "#EXT-X-MAP":
                    if(parts.Count!=0 || end)throw Unsupported();
                    var map=Attributes(data);
                    parts.Add(HlsRange(Resolve(root,map.GetValueOrDefault("URI")),map.GetValueOrDefault("BYTERANGE"),null));
                    init=true;break;
                case "#EXT-X-BYTERANGE":
                    if(range!=null)throw Invalid();
                    range=data;break;
                case "#EXTINF":
                    if(pending || end || !double.TryParse(data.Split(',',2)[0],NumberStyles.AllowDecimalPoint,
                        CultureInfo.InvariantCulture,out double seconds) || !double.IsFinite(seconds) ||
                        seconds<=0 || (duration+=seconds)>MaxDuration)throw Invalid();
                    pending=true;break;
                case "#EXT-X-ENDLIST":end=true;break;
            }
        }
        if(variant!=null || pending || range!=null)throw Invalid();
        if(videos.Count>0){
            if(parts.Count!=0 || end)throw Invalid();
            foreach(var medium in renditions.OrderByDescending(m=>m.GetValueOrDefault("DEFAULT")=="YES")){
                var type=medium.GetValueOrDefault("TYPE");
                if(type is not ("AUDIO" or "SUBTITLES") || !medium.TryGetValue("URI",out string? location))continue;
                if(!medium.TryGetValue("GROUP-ID",out string? group))throw Invalid();
                bool sound=type=="AUDIO";
                if(!videos.Any(v=>(sound?v.AudioGroup:v.TextGroup)==group))continue;
                Add(sound?audio:subtitles,medium.GetValueOrDefault("NAME"),medium.GetValueOrDefault("LANGUAGE"),null,null,null,
                    playlist:Resolve(root,location),audioGroup:sound?group:null,textGroup:sound?null:group);
            }
            return;
        }
        if(!end)throw new InvalidDataException("Live stream");
        if(parts.Count<=(init?1:0))throw Invalid();
        string extension=init?"mp4":Path.GetExtension(parts[0].Url.AbsolutePath).ToLowerInvariant() switch{
            ".vtt" or ".webvtt"=>"vtt",".aac"=>"aac",".mp4" or ".m4s"=>"mp4",".srt"=>"srt",_=>"ts"
        };
        Add(videos,"HLS",null,null,null,null,()=>new(extension,parts.ToArray(),duration),duration:duration);
    }
}
