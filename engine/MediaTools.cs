using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Korvi;

sealed class MediaError(string message):Exception(message);
sealed record MediaInstall(string Directory,string EncoderHash,string ProbeHash);

// Use installer-pinned tools or the user's explicitly approved local builds.
// A PATH search or a browser message cannot choose a tool.
static partial class MediaTools
{
    internal const string MissingMessage="Run Korvi Setup again to repair media tools, or choose FFmpeg in Audio tools.";
    static string Configuration=>Path.Combine(Bridge.Root,"tools.json");
    static readonly string[] Names=["ffmpeg.exe","ffprobe.exe"];

#if DEBUG
    internal static MediaInstall? TestInstall;
#endif
    static MediaInstall? Configured(){
#if DEBUG
        if(TestInstall!=null || Environment.GetEnvironmentVariable("KORVI_TEST_HOME")!=null)return TestInstall;
#endif
        var pair=LoadApproval<MediaInstall>(Configuration)??ManagedSelection()?.Media;
        return pair?.Directory is {Length:>0} && pair.EncoderHash?.Length==64 && pair.ProbeHash?.Length==64?pair:null;
    }
    static T? LoadApproval<T>(string configuration) where T:class{
        try{
            var file=new FileInfo(configuration);
            if(!file.Exists || file.Length is <=0 or >65536 || file.Attributes.HasFlag(FileAttributes.ReparsePoint))return null;
            var data=ProtectedData.Unprotect(File.ReadAllBytes(file.FullName),null,DataProtectionScope.CurrentUser);
            return JsonSerializer.Deserialize<T>(data);
        }catch(Exception e) when(e is JsonException or CryptographicException or IOException or UnauthorizedAccessException){
            return null;
        }
    }
    static MediaInstall Required()=>Configured()??throw new MediaError(MissingMessage);
    internal static bool Available=>Configured()!=null;
    internal static string? ConfiguredDirectory=>Configured()?.Directory;
    internal static void Disconnect(){
#if DEBUG
        if(TestInstall!=null || Environment.GetEnvironmentVariable("KORVI_TEST_HOME")!=null){TestInstall=null;return;}
#endif
        DisableManaged(false);
        if(File.Exists(Configuration))File.Delete(Configuration);
    }

    internal static string? SuggestedDirectory(){
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string program=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] options=[ConfiguredDirectory??"",Path.Combine(local,"Korvi","tools","ffmpeg"),
            Path.Combine(program,"ffmpeg","bin"),Path.Combine(local,"Programs","ffmpeg","bin"),@"C:\ffmpeg\bin"];
        return options.FirstOrDefault(folder=>folder!="" && Names.All(name=>File.Exists(Path.Combine(folder,name))));
    }
    static string LocalFolder(string directory){
        string path=DownloadFolders.Normalize(directory);
        if(new DriveInfo(Path.GetPathRoot(path)!).DriveType is not (DriveType.Fixed or DriveType.Removable))
            throw new MediaError("Use a folder on a local drive.");
        for(var p=new DirectoryInfo(path);p!=null;p=p.Parent){
            if(!p.Exists || p.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new MediaError("Use an existing folder without directory links.");
        }
        return path;
    }
    static string LocalPath(string input){
        var path=DownloadFolders.Normalize(input);
        LocalFolder(Path.GetDirectoryName(path)??"");
        Guard.FileName(Path.GetFileName(path));
        if(File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))
            throw new MediaError("File links cannot be used. Choose the original local file.");
        return path;
    }
    static FileStream OpenRead(string path)=>new(LocalPath(path),FileMode.Open,FileAccess.Read,FileShare.Read,
        65536,FileOptions.Asynchronous|FileOptions.SequentialScan);
    static async Task<string> Digest(FileStream file,CancellationToken ct,string error="Choose the Windows builds of ffmpeg.exe and ffprobe.exe."){
        if(file.Length is <4096 or >1073741824 || file.ReadByte()!='M' || file.ReadByte()!='Z')
            throw new MediaError(error);
        file.Position=0;
        return Convert.ToHexString(await SHA256.HashDataAsync(file,ct));
    }
    internal static async Task<MediaInstall> InspectTools(string folder,CancellationToken ct){
        folder=LocalFolder(folder);
        if(Names.Any(name=>!File.Exists(Path.Combine(folder,name))))throw new MediaError(MissingMessage);
        using var a=OpenRead(Path.Combine(folder,Names[0]));
        using var b=OpenRead(Path.Combine(folder,Names[1]));
        return new(folder,await Digest(a,ct),await Digest(b,ct));
    }
    static async Task CheckEncoder(MediaInstall selected,CancellationToken ct){
        using var pair=await OpenPair(selected,ct);
        foreach(var exe in Names){
            string version=await Run(selected,exe,["-version"],TimeSpan.FromSeconds(10),ct);
            if(!version.StartsWith(Path.GetFileNameWithoutExtension(exe)+" version ",StringComparison.Ordinal))
                throw new MediaError("The selected binaries did not identify themselves as FFmpeg and FFprobe.");
        }
        ct.ThrowIfCancellationRequested();
    }
    internal static async Task Approve(MediaInstall selected,CancellationToken ct){
        await CheckEncoder(selected,ct);
#if DEBUG
        if(TestInstall!=null || Environment.GetEnvironmentVariable("KORVI_TEST_HOME")!=null){
            TestInstall=selected;return;
        }
#endif
        await SaveApproval(Configuration,selected,ct);
    }
    static async Task SaveApproval<T>(string configuration,T selected,CancellationToken ct){
        Guard.SafeDirectory(Path.GetDirectoryName(configuration)!);
        var data=ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(selected),null,DataProtectionScope.CurrentUser);
        string stage=configuration+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            await File.WriteAllBytesAsync(stage,data,ct);
            ct.ThrowIfCancellationRequested();
            File.Move(stage,configuration,true);
        }finally{File.Delete(stage);}
    }

    // Hold both binaries open without write/delete sharing until the process exits.
    sealed record ToolLock(MediaInstall Tools,FileStream Encoder,FileStream Probe):IDisposable
    {
        public void Dispose(){Encoder.Dispose();Probe.Dispose();}
    }
    static async Task<ToolLock> OpenPair(MediaInstall selected,CancellationToken ct){
        FileStream? encoder=null,probe=null;
        try{
            encoder=OpenRead(Path.Combine(selected.Directory,Names[0]));
            probe=OpenRead(Path.Combine(selected.Directory,Names[1]));
            if(await Digest(encoder,ct)!=selected.EncoderHash || await Digest(probe,ct)!=selected.ProbeHash)
                throw new MediaError("FFmpeg changed since approval. Check the source and choose the tools folder again.");
            return new(selected,encoder,probe);
        }catch(Exception ex){
            encoder?.Dispose();probe?.Dispose();
            if(ex is FileNotFoundException or DirectoryNotFoundException)throw new MediaError(MissingMessage);
            throw;
        }
    }

    // Exclude playlist, concat, subtitle-script, device and network demuxers.
    const string Formats="mov,mp4,m4a,3gp,3g2,mj2,matroska,webm,mpegts,mpeg,avi,ogg,wav,flac,aac,mp3,ac3,eac3,webvtt,srt";
    static string[] Input(string path)=>["-protocol_whitelist","file","-format_whitelist",Formats,
        "-probesize","16000000","-analyzeduration","10000000","-threads","2","-i",path];
    static List<string> Encoder()=>["-hide_banner","-v","error","-nostdin","-nostats","-progress","pipe:1",
        "-max_alloc","268435456","-xerror","-n","-abort_on","empty_output_stream","-filter_threads","2"];
    static readonly string[] CleanTags=["-map_metadata","-1","-map_metadata:s","-1","-map_chapters","-1"];

    static Task<string> Run(MediaInstall selected,string exe,IEnumerable<string> arguments,
        TimeSpan timeout,CancellationToken ct,Action<long>? time=null){
        ct.ThrowIfCancellationRequested();
        var start=new ProcessStartInfo(Path.Combine(selected.Directory,exe)){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,RedirectStandardOutput=true,
            RedirectStandardError=true,StandardOutputEncoding=Encoding.UTF8,StandardErrorEncoding=Encoding.UTF8,
            WorkingDirectory=selected.Directory
        };
        foreach(var arg in arguments)start.ArgumentList.Add(arg);
        start.Environment.Remove("FFREPORT");
        start.Environment["PATH"]=Environment.SystemDirectory;
        return RunTool(start,timeout,ct,time,exe=="ffprobe.exe"?
            "Cannot read this local file. It may be incomplete, protected or unsupported.":
            "FFmpeg could not finish. Check the codec, source and available disk space.");
    }

    static async Task<string> RunTool(ProcessStartInfo start,TimeSpan timeout,CancellationToken ct,Action<long>? time,string failure){
        ct.ThrowIfCancellationRequested();
        using var process=new Process{StartInfo=start};
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        try{
            if(!process.Start())throw new MediaError(failure);
        }catch(System.ComponentModel.Win32Exception){throw new MediaError("Windows could not run the media tools. Check the installation.");}
        process.StandardInput.Close();
        void Stop(){
            try{if(!process.HasExited)process.Kill(true);}
            catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
        }
        using var stop=deadline.Token.Register(Stop);
        try{
            try{process.PriorityClass=ProcessPriorityClass.BelowNormal;}
            catch(Exception e)when(e is InvalidOperationException or System.ComponentModel.Win32Exception){}
            // Drain both pipes concurrently. Do not echo file paths or untrusted tags.
            var errors=process.StandardError.BaseStream.CopyToAsync(Stream.Null,deadline.Token);
            try{
                string text=await ReadOutput(process.StandardOutput,time,deadline.Token);
                await errors;
                await process.WaitForExitAsync(deadline.Token);
                deadline.Token.ThrowIfCancellationRequested();
                if(process.ExitCode!=0)throw new MediaError(failure);
                return text;
            }finally{
                Stop();
                await process.WaitForExitAsync();
                try{await errors;}catch(OperationCanceledException) when(deadline.IsCancellationRequested){}
            }
        }catch(OperationCanceledException) when(!ct.IsCancellationRequested){
            throw new MediaError("The media process timed out. Check the input file and tools.");
        }
    }
    static async Task<string> ReadOutput(StreamReader reader,Action<long>? time,CancellationToken ct){
        var text=new StringBuilder();
        char[] chars=new char[4096];
        while(true){
            int count=await reader.ReadAsync(chars.AsMemory(),ct);
            if(count==0)break;
            text.Append(chars,0,count);
            if(text.Length>512*1024)throw new MediaError("The media stream contains too much metadata.");
            if(time==null)continue;
            int line=0;
            for(int i=0;i<text.Length;i++){
                if(text[i]!='\n')continue;
                var current=text.ToString(line,i-line);
                if(current.StartsWith("out_time_us=",StringComparison.Ordinal) &&
                   long.TryParse(current.AsSpan(12),NumberStyles.Integer,CultureInfo.InvariantCulture,out var microseconds))
                    time(microseconds);
                line=i+1;
            }
            if(line>0)text.Remove(0,line);
        }
        return text.ToString();
    }
}
