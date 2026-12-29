using System.Text;
using System.Text.RegularExpressions;

namespace Korvi;

// A batch ID is an internal key. The visible name is allocated once and persisted
// with the queue, so editing preferences or restarting cannot strand partial files.
static class DownloadFolders
{
    static readonly char[] Invalid=Path.GetInvalidFileNameChars();
    public static string Normalize(string path){
        if(string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
           path.Length<3 || path[1]!=':' || !char.IsAsciiLetter(path[0]) ||
           path.AsSpan(2).Contains(':'))
            throw new InvalidDataException("Choose a folder on a local drive.");
        return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    }

    public static void EnsureRoot(string path,bool checkWrite=false){
        var folder=new DirectoryInfo(Normalize(path));
        for(var parent=folder;parent!=null;parent=parent.Parent){
            if(parent.Exists && parent.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Choose a folder without directory links.");
        }
        Guard.SafeDirectory(folder.FullName);
        if(!checkWrite)return;
        // Check both write access and support for the Windows download security mark.
        var probe=Path.Combine(folder.FullName,".fg-write-"+Guid.NewGuid().ToString("N"));
        using(var file=new FileStream(probe,FileMode.CreateNew,FileAccess.Write,FileShare.None)){}
        try{Guard.Mark(probe);}
        finally{File.Delete(probe);}
    }

    public static string Title(string title,string file){
        string raw=title.Trim();
        if(raw=="" || raw.Equals(file,StringComparison.OrdinalIgnoreCase) ||
           Regex.IsMatch(raw,@"(?:FuckingFast|FileKeeper|DataNodes|fitgirl-repacks\.site)(?: list)?$",RegexOptions.IgnoreCase)){
            raw=Regex.Replace(file,@"\.(?:rar|zip|7z|bin|torrent|iso|[0-9]{3})$","",RegexOptions.IgnoreCase);
            raw=Regex.Replace(raw,@"[._ -]*part[._ -]*\d+$","",RegexOptions.IgnoreCase);
            raw=Regex.Replace(raw,@"[._ -]*fitgirl-repacks\.site[._ -]*$","",RegexOptions.IgnoreCase);
            raw=raw.Replace('_',' ');
        }
        raw=Regex.Replace(raw,@"\s+[-–—|]\s*(?:FitGirl Repacks|DODI Repacks|Online-Fix\.me)\s*$","",RegexOptions.IgnoreCase);
        var name=new StringBuilder();
        foreach(var r in raw.EnumerateRunes()){
            if(name.Length+r.Utf16SequenceLength>100)break;
            if(r.Value is >=0x202a and <=0x202e or >=0x2066 and <=0x2069 || Rune.IsControl(r))name.Append(' ');
            else if(r.IsAscii && Invalid.Contains((char)r.Value))name.Append(' ');
            else name.Append(r.ToString());
        }
        string clean=Regex.Replace(name.ToString().Normalize(),@"\s+"," ").Trim(' ','.','-');
        if(clean.Length==0)return "Download";
        try{return Guard.FileName(clean);}
        catch(InvalidDataException){return Guard.FileName("_"+clean);}
    }

    public static string Allocate(string root,IEnumerable<Transfer> existing,Transfer first){
        string stem=Title(first.Title,first.Name);
        var reserved=existing.Select(t=>t.FolderName??t.Batch).ToHashSet(StringComparer.OrdinalIgnoreCase);
        for(int n=1;n<=10000;n++){
            var name=n==1?stem:$"{stem} ({n})";
            if(!reserved.Contains(name) && !Path.Exists(Path.Combine(root,name)))return name;
        }
        throw new IOException("No free folder name");
    }

    // Include queued files in the reservation even before they exist on disk.
    // Actual publication still refuses to replace a file created after enqueue.
    internal static string MediaName(string folder,string original,HashSet<string> reserved){
        var extension=Path.GetExtension(original);
        var stem=Path.GetFileNameWithoutExtension(original);
        for(int i=1;i<=10000;i++){
            var suffix=i==1?"":$" ({i})";
            int length=Math.Min(stem.Length,200-extension.Length-suffix.Length);
            if(length>0 && char.IsHighSurrogate(stem[length-1]))length--;
            var name=stem[..length]+suffix+extension;
            if(reserved.Contains(name) || Path.Exists(Path.Combine(folder,name)))continue;
            Guard.Payload(name);
            reserved.Add(name);
            return name;
        }
        throw new IOException("No free media file name");
    }
}
