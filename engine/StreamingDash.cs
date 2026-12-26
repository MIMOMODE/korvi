using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Korvi;

sealed partial class VodManifest
{
    static IEnumerable<XElement> Elements(XElement node,string key)=>node.Elements().Where(x=>x.Name.LocalName==key);
    static XElement? One(XElement node,string key){
        var items=Elements(node,key).Take(2).ToArray();
        return items.Length>1?throw Unsupported():items.FirstOrDefault();
    }
    static string? Field(XElement node,string key)=>(string?)node.Attribute(key);
    static Uri DashBase(Uri parent,XElement element)=>Elements(element,"BaseURL").FirstOrDefault() is {} source?
        Resolve(parent,source.Value.Trim()):parent;

    void ReadDash(){
        using var reader=XmlReader.Create(new StringReader(body),new XmlReaderSettings{
            DtdProcessing=DtdProcessing.Prohibit,XmlResolver=null,MaxCharactersInDocument=MaxBytes,
            IgnoreComments=true,IgnoreProcessingInstructions=true
        });
        var mpd=XElement.Load(reader);
        if(mpd.Name.LocalName!="MPD")throw Invalid();
        if(Field(mpd,"type") is not (null or "static"))throw new InvalidDataException("Live stream");
        foreach(var node in mpd.DescendantsAndSelf()){
            if(node.Name.LocalName is "ContentProtection" or "pssh" or "pro" ||
                node.Attributes().Any(a=>a.Name.LocalName=="default_KID"))throw new InvalidDataException("Protected stream");
            if(node.Name.LocalName is "SegmentBase" or "SegmentURLIndex" || node.Attributes().Any(a=>a.Name.LocalName=="href"))
                throw Unsupported();
        }
        var period=One(mpd,"Period")??throw Invalid();
        string? length=Field(period,"duration")??Field(mpd,"mediaPresentationDuration");
        double? duration=length==null?null:XmlConvert.ToTimeSpan(length).TotalSeconds;
        if(duration is <=0 or >MaxDuration)throw Invalid();
        var periodBase=DashBase(DashBase(root,mpd),period);
        foreach(var adaptation in Elements(period,"AdaptationSet")){
            var parent=DashBase(periodBase,adaptation);
            foreach(var rep in Elements(adaptation,"Representation")){
                string? Get(string key)=>Field(rep,key)??Field(adaptation,key);
                var mime=Get("mimeType");
                var kind=Get("contentType")??mime?.Split('/')[0];
                if(kind is not ("video" or "audio" or "text"))continue;
                if(kind=="text" && mime!="text/vtt")continue;
                var extension=mime switch{
                    "audio/mp4" or "video/mp4" or null=>"mp4",
                    "audio/webm" or "video/webm"=>"webm",
                    "text/vtt"=>"vtt",
                    _=>null
                };
                if(extension==null)continue;
                var basis=DashBase(parent,rep);
                var templates=new[]{period,adaptation,rep}.Select(n=>One(n,"SegmentTemplate")).OfType<XElement>().ToArray();
                var list=One(rep,"SegmentList")??One(adaptation,"SegmentList")??One(period,"SegmentList");
                if(list!=null && templates.Length>0)throw Unsupported();
                var id=Field(rep,"id");
                long? bandwidth=Optional(Get("bandwidth"));
                int? height=checked((int?)Optional(Get("height")));
                Track Build(){
                    var parts=new List<Part>();
                    if(templates.Length>0)DashTemplate(parts,basis,templates,id,bandwidth,duration);
                    else if(list!=null)DashList(parts,basis,list);
                    else if(basis!=root && !basis.AbsolutePath.EndsWith('/'))parts.Add(new(basis));
                    else throw Unsupported();
                    return new(extension,parts.ToArray(),duration);
                }
                Add(kind=="video"?videos:kind=="audio"?audio:subtitles,null,Get("lang"),height,bandwidth,Get("codecs"),Build,duration:duration);
            }
        }
    }

    static void DashList(List<Part> parts,Uri basis,XElement list){
        int combined=0;
        void AddRange(XElement item,string uriKey,string rangeKey){
            var url=Field(item,uriKey) is {} relative?Resolve(basis,relative):basis;
            Budget(ref combined,url);
            if(parts.Count>=MaxParts)throw Unsupported();
            if(Field(item,rangeKey) is {} r){
                var bounds=r.Split('-');
                if(bounds.Length!=2)throw Invalid();
                var start=Number(bounds[0],min:0);
                parts.Add(new(url,start,Number(bounds[1],min:start)));
            }else parts.Add(new(url));
        }
        if(One(list,"Initialization") is {} init)AddRange(init,"sourceURL","range");
        if(!Elements(list,"SegmentURL").Any())throw Invalid();
        foreach(var item in Elements(list,"SegmentURL"))AddRange(item,"media","mediaRange");
    }

    static readonly Regex DashVariable=new(@"\$(?:\$|(?<field>Number|RepresentationID|Bandwidth|Time)(?:%0(?<pad>[1-9][0-9]?)d)?\$)",
        RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    static void DashTemplate(List<Part> parts,Uri basis,XElement[] templates,string? id,long? bandwidth,double? seconds){
        string? Get(string key)=>templates.Select(t=>Field(t,key)).LastOrDefault(x=>x!=null);
        var pattern=Get("media")??throw Invalid();
        var scale=Number(Get("timescale"),1);
        var offset=Number(Get("presentationTimeOffset"),0,0);
        var index=Number(Get("startNumber"),1,0);
        var total=seconds==null?0:checked((long)Math.Ceiling(seconds.Value*scale));
        var end=checked(offset+total);
        long time=0;
        int combined=0;
        void Insert(string template){
            if(template.Length>8192 || parts.Count>=MaxParts || id?.Length>128)throw Unsupported();
            int fields=0;
            var relative=DashVariable.Replace(template,m=>{
                if(++fields>24)throw Invalid();
                string key=m.Groups["field"].Value;
                if(key=="")return "$";
                if(key=="RepresentationID")return id??throw Invalid();
                long n=key switch{"Number"=>index,"Bandwidth"=>bandwidth??throw Invalid(),"Time"=>time,_=>throw Invalid()};
                int pad=m.Groups["pad"].Success?(int)Number(m.Groups["pad"].Value):0;
                if(pad>20)throw Unsupported();
                return n.ToString("D"+pad,CultureInfo.InvariantCulture);
            });
            if(relative.Contains('$') && !template.Contains("$$"))throw Invalid();
            var url=Resolve(basis,relative);
            Budget(ref combined,url);
            parts.Add(new(url));
        }
        if(Get("initialization") is {} init)Insert(init);
        var timeline=templates.Select(t=>One(t,"SegmentTimeline")).LastOrDefault(t=>t!=null);
        void Emit(long duration,long count){
            if(count<=0 || count>MaxParts-parts.Count)throw Unsupported();
            for(long j=0;j<count;j++){
                Insert(pattern);index=checked(index+1);time=checked(time+duration);
            }
        }
        if(timeline==null){
            if(total<=0)throw Unsupported();
            long duration=Number(Get("duration"));
            Emit(duration,1+(total-1)/duration);
        }else{
            var entries=Elements(timeline,"S").ToArray();
            if(entries.Length is 0 or >MaxParts)throw Invalid();
            for(int i=0;i<entries.Length;i++){
                var step=entries[i];
                long duration=Number(Field(step,"d"));
                if(Field(step,"t") is {} t){
                    long start=Number(t,min:0);
                    if(start<time)throw Unsupported();
                    time=start;
                }
                long count;
                if(Field(step,"r")=="-1"){
                    long until=i+1<entries.Length?Number(Field(entries[i+1],"t"),min:0):end;
                    if(until<=time || i+1==entries.Length && total==0)throw Unsupported();
                    count=1+(until-time-1)/duration;
                }else count=checked(Number(Field(step,"r"),0,0)+1);
                Emit(duration,count);
            }
        }
    }
}
