using System.Text;
namespace Korvi;

sealed class ImportEntry(int line,string source,string name)
{
    public int Line {get;}=line;
    public string Source {get;}=source;
    public string Name {get;set;}=name;
    public string Host {get;private set;}="";
    public string? Problem {get;private set;}
    public string? Advice {get;private set;}
    public long? Size {get;set;}
    public bool Ready=>Problem==null;
    public bool NamedByUser;
    public override string ToString()=>$"{Line}. {Host}";

    public static List<ImportEntry> Parse(string text){
        if(text.Length>4*1024*1024)throw new InvalidDataException("Invalid batch");
        var items=new List<ImportEntry>();
        using var reader=new StringReader(text);
        for(int i=1;reader.ReadLine() is string raw;i++){
            raw=raw.Trim();
            if(raw=="" || raw.StartsWith('#'))continue;
            if(items.Count==3000)throw new InvalidDataException("Invalid batch");
            int sep=raw.IndexOf('|');
            string url=(sep<0?raw:raw[..sep]).Trim();
            string name=sep<0?"":raw[(sep+1)..].Trim();
            var row=new ImportEntry(i,url,name){NamedByUser=name.Length>0};
            try{
                var uri=Guard.Web(url);
                row.Host=uri.IdnHost;
                if(!row.NamedByUser)row.Name=FileCategories.FileFrom(uri)??"";
            }catch(Exception e) when(e is InvalidDataException or UriFormatException or ArgumentException){}
            items.Add(row);
        }
        Validate(items);
        return items;
    }
    public static void Validate(IEnumerable<ImportEntry> items){
        var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var urls=new HashSet<string>();
        foreach(var row in items){
            row.Problem=row.Advice=null;
            void Issue(string title,string advice){row.Problem=title;row.Advice=advice;}
            if(row.Host.Length==0)Issue("Invalid link","Use a public HTTPS link without credentials or a custom port.");
            else if(FileCategories.IsStream(row.Source))Issue("Use Media","Choose Media on the dashboard to inspect HLS or DASH.");
            else if(row.Name.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase))
                Issue("Use Add download","Add torrent links separately to review their file lists.");
            else if(string.IsNullOrWhiteSpace(row.Name))
                Issue("Name needed","Choose Check headers or edit the File name cell. Include the file extension.");
            else{
                try{Guard.Payload(row.Name);}
                catch(InvalidDataException e){Issue("Check name",ErrorAdvice.Explain(e));}
                if(!row.Ready)continue;
                if(urls.Contains(row.Source))Issue("Repeated URL","The same address already appears in this selection.");
                else if(names.Contains(row.Name))Issue("Name in use","Edit the File name cell to choose a unique name.");
                else{urls.Add(row.Source);names.Add(row.Name);}
            }
        }
    }
    public static string Read(string path){
        if(!path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase) || !Path.IsPathFullyQualified(path) ||
            path.StartsWith(@"\\") || path.AsSpan(2).Contains(':') ||
            (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Invalid batch");
        using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(file.Length is 0 or >4*1024*1024)throw new InvalidDataException("Invalid batch");
        using var reader=new StreamReader(file,new UTF8Encoding(false,true));
        return reader.ReadToEnd();
    }
}

// Check only on request. Do not send a list to a third-party metadata service.
sealed partial class HttpTransfers
{
    internal async Task<(string? Name,long? Size)> LinkInfo(string url,CancellationToken ct){
        using var response=await Get(Guard.Web(url),0,0,ct);
        var length=response.Content.Headers.ContentRange?.Length??response.Content.Headers.ContentLength;
        return (HeaderName(response)??FileCategories.FileFrom(response.RequestMessage?.RequestUri??Guard.Web(url)),
            length>0?length:null);
    }
}
