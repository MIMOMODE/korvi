using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Korvi;

static class SetupPackage
{
    public static bool IsInstaller(string path)=>Regex.IsMatch(Path.GetFileName(path),
        @"-setup(?: \([0-9]+\))?\.exe$",RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    static Stream Embedded()=>typeof(SetupPackage).Assembly.GetManifestResourceStream("Korvi.Setup.zip")
        ??throw new InvalidDataException("Setup files are missing. Download the Korvi installer again.");

    public static bool Matches(string hash){
        using var stream=Embedded();
        return Convert.ToHexString(SHA256.HashData(stream)).Equals(hash,StringComparison.OrdinalIgnoreCase);
    }

    internal static Dictionary<string,byte[]> Read(Stream stream){
        using var zip=new ZipArchive(stream,ZipArchiveMode.Read,true);
        var files=new Dictionary<string,byte[]>(StringComparer.OrdinalIgnoreCase);
        long left=12*1024*1024;
        if(zip.Entries.Count is 0 or >200)throw new InvalidDataException("Invalid setup contents.");
        foreach(var e in zip.Entries){
            string name=e.FullName;
            if(name.Contains('\\') || name.Length>200 || e.Length>left ||
                !(name.StartsWith("extension/",StringComparison.Ordinal) || name.StartsWith("firefox/",StringComparison.Ordinal) ||
                  name.StartsWith("notices/",StringComparison.Ordinal) || name is "README.txt" or "LIS-MOI.txt"))
                throw new InvalidDataException("Invalid setup entry.");
            foreach(string part in name.Split('/'))Guard.FileName(part);
            left-=e.Length;
            var bytes=new byte[(int)e.Length];
            using var input=e.Open();
            input.ReadExactly(bytes);
            if(input.ReadByte()!=-1 || !files.TryAdd(name,bytes))throw new InvalidDataException("Invalid or duplicate file.");
        }
        Validate(files,SetupBrowser.Chrome);
        Validate(files,SetupBrowser.Firefox);
        return files;
    }

    static void Validate(Dictionary<string,byte[]> files,SetupBrowser target){
        string prefix=target.Folder()+"/",inventory=prefix+"release-files.json";
        using var catalog=JsonDocument.Parse(files[inventory]);
        using var manifest=JsonDocument.Parse(files[prefix+"manifest.json"]);
        CheckIdentity(manifest.RootElement,target);
        foreach(var doc in new[]{manifest,catalog}){
            var root=doc.RootElement;
            if(root.GetProperty("name").GetString()!="Korvi" || root.GetProperty("version").GetString()!=Application.ProductVersion)
                throw new InvalidDataException("The extension version does not match this installer.");
        }
        var verified=new HashSet<string>(StringComparer.OrdinalIgnoreCase){inventory};
        foreach(var entry in catalog.RootElement.GetProperty("files").EnumerateObject()){
            string path=prefix+entry.Name;
            if(!verified.Add(path) || !files.TryGetValue(path,out var bytes) ||
                !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)),entry.Value.GetString(),StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The extension integrity check failed.");
        }
        if(files.Keys.Any(p=>p.StartsWith(prefix,StringComparison.Ordinal) && !verified.Contains(p))
            || !files.ContainsKey(prefix+"index.html") || !files.ContainsKey(prefix+"src/launch.js"))
            throw new InvalidDataException("Incomplete extension package.");
    }

    static void CheckIdentity(JsonElement manifest,SetupBrowser target){
        if(manifest.GetProperty("manifest_version").GetInt32()!=3)
            throw new InvalidDataException("Expected a Manifest V3 extension.");
        if(target.IsGecko()){
            if(manifest.GetProperty("browser_specific_settings").GetProperty("gecko").GetProperty("id").GetString()!=Bridge.FirefoxId ||
               manifest.GetProperty("background").GetProperty("scripts")[0].GetString()!="src/launch.js")
                throw new InvalidDataException($"This folder contains a different {target} add-on.");
            return;
        }
        var hash=SHA256.HashData(manifest.GetProperty("key").GetBytesFromBase64());
        var id=new string(Convert.ToHexString(hash.AsSpan(0,16)).Select(c=>(char)('a'+Convert.ToInt32(c.ToString(),16))).ToArray());
        if("chrome-extension://"+id+"/"!=Bridge.Origin)
            throw new InvalidDataException("This folder contains a different browser extension.");
    }

    internal static bool ReadyToReload(string root,SetupBrowser target){
        if(!target.IsGecko())return false;
        string folder=Path.Combine(root,target.Folder());
        return File.Exists(target.Selection(root)) && File.Exists(Path.Combine(folder,"src","launch.js")) &&
            File.Exists(Path.Combine(folder,"index.html")) && File.Exists(Path.Combine(root,"bin",Bridge.FirefoxManifest));
    }

    // Silent upgrades refresh any existing browser family. A fresh install
    // defaults to Chromium. Registration never overrides browser consent.
    internal static SetupBrowser[] SilentTargets(string root,string? selected){
        var all=Enum.GetValues<SetupBrowser>();
        if(selected!=null)return all.Where(t=>t.ToString().Equals(selected,StringComparison.OrdinalIgnoreCase)).ToArray();
        var existing=all.Where(t=>File.Exists(Path.Combine(root,t.Guide()))).ToList();
        foreach(var family in new[]{SetupBrowser.Chrome,SetupBrowser.Firefox})
            if(existing.All(t=>t.Folder()!=family.Folder()) && File.Exists(Path.Combine(root,family.Folder(),"manifest.json")))
                existing.Add(family);
        return existing.Count==0?[SetupBrowser.Chrome]:existing.ToArray();
    }

    internal static string DefaultDownloads=>Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","Korvi");

    const string LibraryFile="data/library.v2";
    static Library SavedLibrary(string root){
        CheckPath(root,LibraryFile);
        CheckPath(root,LibraryFile+".bak");
        return Store.Load(Path.Combine(root,LibraryFile));
    }

    internal static string DownloadLocation(string root)=>
        SavedLibrary(root).Settings.DownloadRoot??DefaultDownloads;

    public static bool Install(SetupBrowser target,string? downloads=null){
        using var mutex=new Mutex(true,@"Local\"+Bridge.Pipe+".Install",out bool first);
        if(!first)throw new IOException("Another Korvi installer is already running.");
        // A browser-only repair never needs to open the library for writing.
        // When changing the location, exclude Manager for the entire transaction.
        using var owner=downloads==null?null:LockManager(Bridge.Pipe);
        InstallInto(Bridge.Root,Environment.ProcessPath!,()=>Bridge.Register(target),target,downloads);
        // Start menu policy may block shortcuts even when installation succeeded.
        return SetupShortcuts.Create(SetupShortcuts.Programs,Bridge.Root,target);
    }

    internal static Mutex LockManager(string pipe){
        var owner=new Mutex(false,@"Local\"+pipe,out bool first);
        if(first)return owner;
        owner.Dispose();
        throw new IOException("Exit Korvi Manager from the system tray before changing the download folder. Then try again.");
    }

    static void CheckPath(string root,string relative){
        var current=root;
        foreach(var part in relative.Split('/')){
            current=Path.Combine(current,part);
            try{
                if(File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                    throw new InvalidDataException("A linked setup path was found. Choose a normal installation folder.");
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }

    internal static void InstallInto(string root,string source,Action register,SetupBrowser target=SetupBrowser.Chrome,
            string? downloads=null){
        using var stream=Embedded();
        var files=Read(stream);
        string folder=target.Folder();
        string other=target.IsGecko()?"extension/":"firefox/";
        foreach(var name in files.Keys.Where(n=>n.StartsWith(other,StringComparison.Ordinal)).ToArray())files.Remove(name);
        Guard.SafeDirectory(root);
        string exe="bin/Korvi.Manager.exe";
        string installed=Path.Combine(root,"bin","Korvi.Manager.exe");
        string manifest=Path.Combine(root,folder,"manifest.json");
        files.Add("bin/"+Bridge.HostName(target),Bridge.HostFile(installed,target));
        files.Add(target.Guide(),BrowserSetup.GuideContent(target,root));
        foreach(var path in files.Keys.Append(exe))CheckPath(root,path);
        if(File.Exists(manifest)){
            using var previous=JsonDocument.Parse(File.ReadAllBytes(manifest));
            CheckIdentity(previous.RootElement,target);
            var existing=Version.Parse(previous.RootElement.GetProperty("version").GetString()!);
            if(existing>Version.Parse(Application.ProductVersion!))
                throw new InvalidOperationException("A newer Korvi extension is installed. Download the latest installer.");
        }
        string stage=Path.Combine(root,".setup-"+Guid.NewGuid().ToString("N"));
        var installedFiles=new Stack<(string destination,string? backup)>();
        bool removeStage=true;
        try{
            Guard.SafeDirectory(stage);
            var paths=new List<string>();
            // Change the executable first so a running older manager blocks the upgrade before any other change.
            if(!File.Exists(installed) || !SameFile(installed,source)){
                File.Copy(source,Path.Combine(stage,"manager.new"));
                paths.Add(exe);
            }
            foreach(var (path,data) in files.OrderBy(item=>item.Key==folder+"/manifest.json")){
                string destination=Path.Combine(root,path);
                if(File.Exists(destination) && new FileInfo(destination).Length==data.Length &&
                   File.ReadAllBytes(destination).AsSpan().SequenceEqual(data))continue;
                string staged=Path.Combine(stage,path);
                Directory.CreateDirectory(Path.GetDirectoryName(staged)!);
                File.WriteAllBytes(staged,data);
                paths.Add(path);
            }
            if(downloads!=null){
                var destination=DownloadFolders.Normalize(downloads);
                var library=SavedLibrary(root);
                if(!StringComparer.OrdinalIgnoreCase.Equals(destination,library.Settings.DownloadRoot??DefaultDownloads)){
                    DownloadFolders.EnsureRoot(destination,true);
                    // Preserve every transfer's saved root. Stage the encrypted preference
                    // with the binaries so failed registration rolls back both changes.
                    library.Settings.DownloadRoot=StringComparer.OrdinalIgnoreCase.Equals(destination,DefaultDownloads)
                        ?null:destination;
                    Guard.SafeDirectory(Path.Combine(stage,"data"));
                    Store.Save(Path.Combine(stage,LibraryFile),library);
                    paths.Add(LibraryFile);
                }
            }
            foreach(var path in paths){
                CheckPath(root,path);
                string destination=Path.Combine(root,path);
                string staged=Path.Combine(stage,path==exe?"manager.new":path);
                Guard.SafeDirectory(Path.GetDirectoryName(destination)!);
                string? backup=null;
                try{
                    if(File.Exists(destination)){
                        backup=Path.Combine(stage,"old-"+installedFiles.Count);
                        File.Replace(staged,destination,backup);
                    }else File.Move(staged,destination);
                }catch(Exception ex) when(path==exe && ex is IOException or UnauthorizedAccessException){
                    throw new IOException("Exit Korvi Manager from the system tray, then try again.",ex);
                }
                installedFiles.Push((destination,backup));
            }
            register();
        }catch{
            while(installedFiles.TryPop(out var change)){
                try{
                    if(change.backup==null)File.Delete(change.destination);
                    else File.Move(change.backup,change.destination,true);
                }catch{removeStage=false;}
            }
            if(!removeStage)throw new IOException("Setup could not restore every file. Backups remain in "+stage);
            throw;
        }finally{
            if(removeStage){
                try{Directory.Delete(stage,true);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
        }
    }

    static bool SameFile(string left,string right){
        if(StringComparer.OrdinalIgnoreCase.Equals(left,right))return true;
        if(new FileInfo(left).Length!=new FileInfo(right).Length)return false;
        using var a=File.OpenRead(left);
        using var b=File.OpenRead(right);
        return SHA256.HashData(a).AsSpan().SequenceEqual(SHA256.HashData(b));
    }
}
