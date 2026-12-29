using System.Buffers.Binary;
using System.IO.Pipes;
using System.Diagnostics;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;
using System.Runtime.InteropServices;

namespace Korvi;

static class Bridge
{
    public const string Host="com.mimomode.korvi";
    public const string Origin="chrome-extension://dnibkfmeiinplijgbpdinhdippkhefli/";
    public static readonly string Pipe="Korvi.v2."+WindowsIdentity.GetCurrent().User!.Value;
    internal static readonly string Root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Korvi");
    static readonly string Home=Path.Combine(Root,"bin");
    internal static string Installed=>Path.Combine(Home,"Korvi.Manager.exe");
    public static bool IsInstalled=>StringComparer.OrdinalIgnoreCase.Equals(Environment.ProcessPath,Installed);

    public const string FirefoxId="korvi@mimomode.github.io";
    public const string FirefoxManifest=Host+".json";
    internal static string HostName(SetupBrowser target)=>target.IsGecko()?FirefoxManifest:"native.json";
    static string Manifest(SetupBrowser target)=>Path.Combine(Home,HostName(target));

    // Opera and Brave use Chrome's Windows registration. Zen uses Mozilla's.
    // Preserve the existing Edge and Chromium registrations for Chrome installs.
    internal static string[] Registrations(SetupBrowser target)=>target switch{
        SetupBrowser.Chrome=>[@"Software\Google\Chrome",@"Software\Microsoft\Edge",@"Software\Chromium"],
        SetupBrowser.Opera or SetupBrowser.Brave=>[@"Software\Google\Chrome"],
        SetupBrowser.Firefox or SetupBrowser.Zen=>[@"Software\Mozilla"],
        _=>throw new ArgumentOutOfRangeException(nameof(target))
    };

    // Gecko passes the native manifest path and add-on ID. Chromium passes an origin.
    internal static bool IsFirefoxHost(string[] args)=>args.Length==2 &&
        string.Equals(args[0],Manifest(SetupBrowser.Firefox),StringComparison.OrdinalIgnoreCase) && args[1]==FirefoxId;

    public static void Unregister(){
        foreach(var target in new[]{SetupBrowser.Chrome,SetupBrowser.Firefox})
        foreach(var browser in Registrations(target)){
            using var parent=Registry.CurrentUser.OpenSubKey(browser+@"\NativeMessagingHosts",true);
            if(parent==null)continue;
            using var entry=parent.OpenSubKey(Host);
            if(!StringComparer.OrdinalIgnoreCase.Equals(entry?.GetValue("") as string,Manifest(target)))continue;
            parent.DeleteSubKey(Host,false);
        }
        if(AutoLaunch) AutoLaunch=false;
    }

    internal static byte[] HostFile(string executable,SetupBrowser target)=>target.IsGecko()
        ?JsonSerializer.SerializeToUtf8Bytes(new {
            name=Host,description="Korvi Manager",path=executable,type="stdio",allowed_extensions=new[]{FirefoxId}
        })
        :JsonSerializer.SerializeToUtf8Bytes(new {
            name=Host,description="Korvi Manager",path=executable,type="stdio",allowed_origins=new[]{Origin}
        });
    internal static void Register(SetupBrowser target){
        var previous=new Dictionary<string,string?>();
        try {
            foreach(string browser in Registrations(target)){
                string path=browser+@"\NativeMessagingHosts\"+Host;
                using var key=Registry.CurrentUser.CreateSubKey(path);
                previous[path]=key.GetValue("") as string;
                key.SetValue("",Manifest(target));
            }
        }catch{
            foreach(var (path,old) in previous){
                using var key=Registry.CurrentUser.OpenSubKey(path,true);
                if(old==null) key?.DeleteValue("",false); else key?.SetValue("",old);
            }
            throw;
        }
    }
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool AutoLaunch {
        get{
            using var reg=Registry.CurrentUser.OpenSubKey(Run);
            return StringComparer.OrdinalIgnoreCase.Equals(reg?.GetValue("Korvi") as string,'"'+Installed+'"'+ " --background");
        }
        set{
            using var reg=Registry.CurrentUser.CreateSubKey(Run);
            if(value && IsInstalled) reg.SetValue("Korvi","\""+Installed+"\" --background");
            else if(AutoLaunch) reg.DeleteValue("Korvi",false);
        }
    }

    internal static async Task<byte[]> Read(Stream s,CancellationToken ct){
        var header=new byte[4];
        await s.ReadExactlyAsync(header,ct);
        int n=BinaryPrimitives.ReadInt32LittleEndian(header);
        if(n is <=0 or >8*1024*1024) throw new InvalidDataException();
        byte[] data=new byte[n];
        await s.ReadExactlyAsync(data,ct);
        return data;
    }
    internal static async Task Write(Stream s,byte[] data,CancellationToken ct){
        await s.WriteAsync(BitConverter.GetBytes(data.Length),ct);
        await s.WriteAsync(data,ct);await s.FlushAsync(ct);
    }

    // Chrome owns the short-lived stdio host. Start a separate tray process
    // so the worker and downloads can outlive that messaging port.
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo { public IntPtr Process, Thread; public uint PID,TID; }
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct StartupInfo { public int Size; public IntPtr Reserved,Desktop,Title;
        public uint X,Y,W,H,CX,CY,Attr,Flags;public ushort Show,Reserved2;
        public IntPtr Reserved3, In, Out, Err; }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string app,System.Text.StringBuilder args,IntPtr pa,IntPtr ta,bool inherit,
        uint flags,IntPtr env,string? cwd,ref StartupInfo start,out ProcessInfo info);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    static void Start(){
        var exe=Environment.ProcessPath!;
        var startup=new StartupInfo{Size=Marshal.SizeOf<StartupInfo>()};
        if(CreateProcess(exe,new("\""+exe+"\" --background"),0,0,false,0x01000000,0,
                Path.GetDirectoryName(exe),ref startup,out var p)){
            CloseHandle(p.Process);CloseHandle(p.Thread);
        } else Process.Start(new ProcessStartInfo(exe,"--background"){UseShellExecute=true});
    }
    public static async Task<byte[]> Call(byte[] message,bool launch=true){
        using var client=new NamedPipeClientStream(".",Pipe,PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly,TokenImpersonationLevel.Identification);
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(20));
        try{await client.ConnectAsync(300,timeout.Token);}
        catch(TimeoutException) when(launch){
            Start();
            await client.ConnectAsync(15000,timeout.Token);
        }
        await Write(client,message,timeout.Token);
        return await Read(client,timeout.Token);
    }
    // Resolve before submission in the short-lived host. The manager's
    // progress pipe remains responsive during the external countdown.
    static async Task<byte[]> ResolveOnline(JsonElement command){
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(55));
        using var http=new HttpTransfers(()=>0);
        try{
            var input=command.Deserialize<OnlineRequest>(Store.Json)??throw new InvalidDataException();
            var cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Korvi","data","metadata");
            var result=await http.ResolveOnline(input,cache,timeout.Token);
            return JsonSerializer.SerializeToUtf8Bytes(new {ok=true,result},Store.Json);
        }catch(Exception){
            return "{\"ok\":false,\"error\":\"OnlineSource\"}"u8.ToArray();
        }
    }

    public static async Task HostLoop(){
        using var stdin=Console.OpenStandardInput();
        using var stdout=Console.OpenStandardOutput();
        while(true){
            try {
                byte[] message=await Read(stdin,default);
                using var request=JsonDocument.Parse(message);
                // Passive progress checks respect an explicit Exit from the tray.
                bool launch=request.RootElement.GetProperty("type").GetString() is not ("poll" or "captureAbort" or "captureStatus" or "captureCommit");
                var reply=request.RootElement.GetProperty("type").GetString()=="resolveOnline"?
                    await ResolveOnline(request.RootElement):await Call(message,launch);
                await Write(stdout,reply,default);
            } catch(EndOfStreamException){return;}
              catch(Exception){
                try {await Write(stdout,"{\"ok\":false,\"error\":\"Unavailable\"}"u8.ToArray(),default);} catch{}
                return;
            }
        }
    }
    public static async Task Serve(Manager app,Action show,CancellationToken ct){
        while(!ct.IsCancellationRequested){
            using var pipe=new NamedPipeServerStream(Pipe,PipeDirection.InOut,1,
                PipeTransmissionMode.Byte,PipeOptions.Asynchronous|PipeOptions.CurrentUserOnly);
            try{
                await pipe.WaitForConnectionAsync(ct);
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(20));
                byte[] reply;
                try{
                    using var request=JsonDocument.Parse(await Read(pipe,timeout.Token));
                    var result=Dispatch(app,request.RootElement,show);
                    reply=JsonSerializer.SerializeToUtf8Bytes(new {ok=true,result},Store.Json);
                    if(reply.Length>970000) throw new InvalidDataException();
                }catch(Exception ex){reply=Rejected(ex);}
                await Write(pipe,reply,timeout.Token);
            } catch(Exception ex) when(ex is IOException or OperationCanceledException){}
        }
    }

    internal static byte[] Rejected(Exception error)=>JsonSerializer.SerializeToUtf8Bytes(new {
        ok=false,error="Rejected",reason=ErrorAdvice.Code(error),
        index=error.Data[ErrorAdvice.FileIndex] as int?
    },Store.Json);

#if DEBUG
    internal static object TestDispatch(Manager app,JsonElement command)=>
        Dispatch(app,command,()=>throw new Exception("Unexpected manager approval prompt"));
#endif
    // Do not include signed URLs, query strings or arbitrary origins in a status.
    static string? Provider(Transfer? file){
        if(file==null || file.Torrent || !Uri.TryCreate(file.Sources.FirstOrDefault(),UriKind.Absolute,out var uri))return null;
        var host=uri.Host;
        if(host=="fuckingfast.co" || host.EndsWith(".fuckingfast.co",StringComparison.Ordinal))return "FuckingFast";
        if(HttpTransfers.DataNodesTunnel(uri) || host.EndsWith(".datanodes.to",StringComparison.Ordinal) ||
            host.EndsWith(".datanodes.net",StringComparison.Ordinal))return "DataNodes";
        return host.EndsWith(".fetchio.cc",StringComparison.Ordinal)?"Fetchio":null;
    }
    static object Dispatch(Manager m,JsonElement cmd,Action show){
        string Get(string key)=>cmd.GetProperty(key).GetString()!;
        switch(Get("type")){
            case "show":show();return true;
            case "capture" or "captureYouTube" or "captureMediaFile":{
                var capture=cmd.Deserialize<CaptureRequest>(Store.Json)??throw new InvalidDataException("Invalid batch");
                var expected=MediaExport.From(capture)?.Kind switch{null=>"capture","youtube"=>"captureYouTube",_=>"captureMediaFile"};
                if(Get("type")!=expected)
                    throw new InvalidDataException("Invalid batch");
                return m.Capture(capture);
            }
            case "captureStatus" or "captureCommit" or "captureAbort":
                return m.CaptureStatus(Get("batch"),Get("type"));
            case "addBrowserTorrent":
                m.AddBrowserTorrent(cmd.Deserialize<BrowserTorrent>(Store.Json)!);
                return true;
            case "add":
                var files=cmd.GetProperty("files").Deserialize<Input[]>(Store.Json)!;
                m.Add(Get("batch"),Get("title"),files);
                if(!m.Settings.Gaming && files.Any(f=>f.Torrent && f.AutomaticArticle==null)) show();
                return true;
            case "status" or "poll":{
                var all=m.List();
                var settings=m.Settings;
                bool scheduled=!settings.CanRun(DateTime.Now.Hour);
                var progress=all.GroupBy(t=>t.Batch).Reverse().Take(80).Select(g=>{
                    var problem=g.FirstOrDefault(t=>t.State=="Failed" || t.ExtractionFailed) ??
                        g.FirstOrDefault(t=>t.IssueCode=="NoPeers" && t.Busy);
                    var current=g.FirstOrDefault(t=>t.Busy)?.State ??
                        g.FirstOrDefault(t=>t.State is "Waiting" or "Refresh" or "Queued")?.State ??
                        g.FirstOrDefault(t=>t.State is "Failed" or "Review")?.State ??
                        (g.Any(t=>t.ExtractionFailed)?"Failed":g.Any(t=>t.State=="Paused")?"Paused":
                         g.Any(t=>t.State=="Cancelled")?"Cancelled":"Complete");
                    bool blocked=scheduled && current is "Queued" or "Waiting" or "Refresh";
                    return new {
                    batch=g.Key, title=g.First().Title, total=g.All(t=>t.Size>0)?g.Sum(t=>t.Size):0,loaded=g.Sum(t=>t.Bytes),
                    speed=g.Sum(t=>t.Speed),count=g.Count(),finished=g.Count(t=>t.State=="Complete"),
                    peers=g.Where(t=>t.Torrent).Sum(t=>t.Streams),mirror=g.Any(t=>t.UsingMirror),
                    failed=g.Count(t=>t.State=="Failed" || t.ExtractionFailed),
                    issueIndex=problem==null?(int?)null:g.TakeWhile(t=>t!=problem).Count()+1,
                    issueName=problem?.Name,
                    // Blocked torrent member names stay in the local details dialog.
                    issue=problem?.IssueCode=="UnsafeTorrent"?null:problem?.Detail ?? (blocked?$"Scheduled from {settings.StartHour:00}:00":null),
                    issueHost=Provider(problem),
                    issueCode=problem?.IssueCode ?? (problem==null && blocked?"Schedule":null),
                    state=current
                    };
                }).ToArray();
                var renew=m.BrowserRenewals()
                    .Select(t=>new{t.Id,t.Name,t.Page,t.DataNodes,t.FileKeeper,t.Renewals,failedHost=Provider(t)}).ToArray();
                return new {fitGirlMagnet=true,onlineShare=true,browserTorrent=true,catalogMagnet=true,selectiveRepack=true,fileKeeperTorrent=true,audioPacks=true,youTube=true,mediaFile=true,progress,renew,batches=all.Select(t=>t.Batch).Distinct().ToArray(),gaming=m.Settings.Gaming,busy=all.Any(t=>t.Busy),pending=all.Any(t=>t.Busy || t.State is "Queued" or "Waiting" or "Refresh")};
            }
            case "renew":
                m.Control(Get("id"),"renew",cmd.GetProperty("source").GetString());
                return true;
            case "pause" or "resume" or "cancel" or "retry":{
                var batch=Get("batch");var command=Get("type");
                m.ControlMany(m.List().Where(t=>t.Batch==batch && command switch{
                    "retry"=>t.State is "Failed" or "Cancelled",
                    "resume"=>t.State=="Paused",
                    _=>true
                }),command);
                return true;
            }
            default: throw new InvalidDataException();
        }
    }
}
