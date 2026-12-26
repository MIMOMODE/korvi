using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;

namespace Korvi;

// Isolate the media tool selection, queue, partial and final files from a real installation.
static class Bridge
{
    public static readonly string Root=Directory.CreateTempSubdirectory("korvi-bench-").FullName;
}

static class Program
{
    const int MiB=1024*1024;
    const string Server="https://bench.test/";
    static readonly Dictionary<string,byte[]> segments=new();
    static readonly Dictionary<long,string> expectedHashes=new();
    static readonly DownloadMode[] modes=Enum.GetValues<DownloadMode>();
    sealed record Sample(string Case,DownloadMode Mode,int Trial,long Useful,long Extra,int Requests,
        double FirstMs,double TotalMs,double CPUms,double PeakMiB,int PeakStreams)
    {
        internal double Speed=>Useful/TotalMs*1000/MiB;
        internal double CPU=>CPUms/TotalMs*100/Environment.ProcessorCount;
    }

    // No sockets or DNS. The real downloader still has to validate ranges, persist,
    // throttle, hash, merge and atomically publish files on disk.
    sealed class Origin(long bytes):HttpMessageHandler
    {
        internal long First,Read;
        internal int Requests;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            var uri=request.RequestUri!;
            if(uri.Host!="bench.test" || uri.Scheme!="https" || request.Method!=HttpMethod.Get)
                throw new InvalidOperationException("Unexpected request");
            Interlocked.Increment(ref Requests);
            await Task.Delay(8,ct);
            var path=uri.AbsolutePath.TrimStart('/');
            var data=bytes==0?segments[path]:null;
            long size=data?.LongLength??bytes;
            var range=request.Headers.Range?.Ranges.Single();
            long start=range?.From??0,end=Math.Min(range?.To??(size-1),size-1);
            if(start<0 || start>end)throw new InvalidDataException("Invalid range");
            var stream=new Source(this,data,start,end,!path.EndsWith(".m3u8"));
            var content=new StreamContent(stream);
            content.Headers.ContentLength=end-start+1;
            if(range!=null)content.Headers.ContentRange=new(start,end,size);
            var result=new HttpResponseMessage(range==null?HttpStatusCode.OK:HttpStatusCode.PartialContent){
                Content=content,RequestMessage=request
            };
            result.Headers.ETag=new("\"fixture-v1\"");
            return result;
        }
    }

    sealed class Source(Origin origin,byte[]? data,long offset,long end,bool payload):Stream
    {
        public override bool CanRead=>true;
        public override bool CanSeek=>false;
        public override bool CanWrite=>false;
        public override long Length=>throw new NotSupportedException();
        public override long Position {get=>throw new NotSupportedException();set=>throw new NotSupportedException();}
        public override long Seek(long pos,SeekOrigin from)=>throw new NotSupportedException();
        public override void SetLength(long value)=>throw new NotSupportedException();
        public override void Flush(){}
        public override void Write(byte[] data,int pos,int count)=>throw new NotSupportedException();
        public override int Read(byte[] buffer,int index,int count)=>ReadAsync(buffer.AsMemory(index,count)).Result;
        public override Task<int> ReadAsync(byte[] buffer,int index,int count,CancellationToken ct)=>
            ReadAsync(buffer.AsMemory(index,count),ct).AsTask();
        public override ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken ct=default){
            ct.ThrowIfCancellationRequested();
            int n=(int)Math.Min(end+1-offset,buffer.Length);
            if(n>0){
                if(data==null)buffer.Span[..n].Fill(0x5a);
                else data.AsMemory((int)offset,n).CopyTo(buffer);
                if(payload){
                    Interlocked.CompareExchange(ref origin.First,Stopwatch.GetTimestamp(),0);
                    Interlocked.Add(ref origin.Read,n);
                }
                offset+=n;
            }
            return ValueTask.FromResult(n);
        }
    }

    static string Digest(long size){
        if(expectedHashes.TryGetValue(size,out string? known))return known;
        using var sha=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer=new byte[MiB];
        Array.Fill(buffer,(byte)0x5a);
        for(long pos=0;pos<size;pos+=MiB)sha.AppendData(buffer,0,(int)Math.Min(MiB,size-pos));
        return expectedHashes[size]=Convert.ToHexString(sha.GetHashAndReset());
    }

    static async Task CreateFixture(string folder){
        await MediaTools.Approve(await MediaTools.InspectTools(folder,default),default);
        var start=new ProcessStartInfo(Path.Combine(folder,"ffmpeg.exe")){
            WorkingDirectory=Bridge.Root,UseShellExecute=false,CreateNoWindow=true
        };
        foreach(var argument in new[]{"-nostdin","-n","-v","error","-f","lavfi","-i",
            "testsrc2=size=640x360:rate=24:duration=8","-f","lavfi","-i","anullsrc=cl=stereo:r=48000:d=8",
            "-c:v","libx264","-g","24","-threads","1","-preset","ultrafast","-c:a","aac",
            "-hls_time","1","-hls_list_size","0","-hls_playlist_type","vod","-f","hls","index.m3u8"})
            start.ArgumentList.Add(argument);
        using var fixture=Process.Start(start)!;
        await fixture.WaitForExitAsync();
        if(fixture.ExitCode!=0)throw new InvalidOperationException("FFmpeg could not generate HLS fixture");
        foreach(var name in Enumerable.Range(0,8).Select(i=>$"index{i}.ts").Append("index.m3u8"))
            segments[name]=await File.ReadAllBytesAsync(Path.Combine(Bridge.Root,name));
    }

    static async Task<Sample?> Measure(string directory,string name,DownloadMode mode,int trial,long size,int count,int streams,int cap){
        bool vod=size==0;
        long payload=vod?segments.Where(x=>x.Key.EndsWith(".ts")).Sum(x=>x.Value.LongLength):size*count;
        using var origin=new Origin(size);
        using var app=new Manager(Path.Combine(directory,"db"),Path.Combine(directory,"files"),origin);
        app.Configure(new Options{Mode=mode,Notify=false,Connections=streams,GamingKiB=cap});
        Input[] files=vod?[new("video.mkv",[Server+"index.m3u8"])]:
            Enumerable.Range(0,count).Select(i=>new Input($"file{i}.bin",[Server+$"file{i}.bin"],Digest(size))).ToArray();
        string batch=Guid.NewGuid().ToString();
        using var process=Process.GetCurrentProcess();
        long peak=process.WorkingSet64;
        var cpu=process.TotalProcessorTime;
        int peakStreams=0;
        long start=Stopwatch.GetTimestamp();
        app.AddLinks(batch,"Benchmark",files,vod?"Video":"General",choice:vod?new():null);
        while(true){
            app.Tick();
            var items=app.List();
            process.Refresh();
            peak=Math.Max(peak,process.WorkingSet64);
            peakStreams=Math.Max(peakStreams,items.Sum(t=>t.Streams));
            if(vod && mode==DownloadMode.Gaming){
                if(items.Single().State!="Queued" || items.Single().Busy || origin.Requests!=0 ||
                    !items.Single().Detail.Contains("Gaming"))throw new InvalidDataException("VOD should wait");
                return null;
            }
            foreach(var t in items)
                if(t.State is "Failed" or "Waiting" or "Review" or "Refresh")
                    throw new InvalidDataException($"{name} / {mode}: {t.State} {t.Detail}");
            if(items.Length==count && items.All(t=>t.State=="Complete" && !t.Busy)){
                double elapsed=Stopwatch.GetElapsedTime(start).TotalMilliseconds;
                double used=(process.TotalProcessorTime-cpu).TotalMilliseconds;
                app.Closing=true;
                if(origin.Read!=payload || origin.First==0)throw new InvalidDataException("Missing or repeated source bytes");
                foreach(var item in items){
                    var path=Path.Combine(app.Folder(item),item.Name);
                    if(!File.Exists(path) || new FileInfo(path).Length<=0 || (!vod && new FileInfo(path).Length!=size))
                        throw new InvalidDataException("Final file missing or incomplete");
                }
                return new Sample(name,mode,trial,payload,origin.Read-payload,origin.Requests,
                    Stopwatch.GetElapsedTime(start,origin.First).TotalMilliseconds,elapsed,used,(double)peak/MiB,peakStreams);
            }
            if(Stopwatch.GetElapsedTime(start)>TimeSpan.FromMinutes(3))throw new TimeoutException(name);
            await Task.Delay(10);
        }
    }

    static async Task Main(string[] args){
        CultureInfo.CurrentCulture=CultureInfo.InvariantCulture;
        bool sweep=args.Contains("--sweep"),large=args.Contains("--gib"),single=args.Contains("--gib-once");
        bool AmpleSpace()=>new DriveInfo(Path.GetPathRoot(Bridge.Root)!).AvailableFreeSpace>8L*1024*MiB;
        if(large && !AmpleSpace())throw new IOException("The 2 GiB benchmark needs more than 8 GiB free.");
        Console.WriteLine($"Windows {Environment.OSVersion.Version} | .NET {Environment.Version} | {Environment.ProcessorCount} logical CPUs");
        var samples=new List<Sample>();
        async Task Run(string name,DownloadMode mode,int trial,long size,int count=1,int streams=4,int cap=1024){
            string directory=Path.Combine(Bridge.Root,Guid.NewGuid().ToString("N"));
            var sample=await Measure(directory,name,mode,trial,size,count,streams,cap);
            Directory.Delete(directory,true);
            if(sample!=null && trial!=0){
                if(size<=HttpTransfers.FirstBlock && size>0 && sample.Requests!=count)
                    throw new InvalidOperationException("Expected one request per small file");
                if(mode==DownloadMode.Gaming && sample.TotalMs+10<sample.Useful*1000.0/(cap*1024L))
                    throw new InvalidOperationException("Bandwidth limit exceeded");
                samples.Add(sample);
                Console.WriteLine($"{name},{mode},{trial},{sample.Useful},{sample.Extra},{sample.Requests},{sample.FirstMs:F2},{sample.TotalMs:F2},{sample.Speed:F4},{sample.CPUms:F2},{sample.CPU:F3},{sample.PeakMiB:F2},{sample.PeakStreams}");
            }
        }
        try{
            if(Environment.GetEnvironmentVariable("KORVI_TEST_FFMPEG") is string tools)
                await CreateFixture(tools);
            else Console.WriteLine("KORVI_TEST_FFMPEG unset. Skipping HLS.");
            Console.WriteLine("case,mode,trial,bytes,extra,requests,firstMs,totalMs,MiBs,cpuMs,cpuPercent,peakMiB,peakStreams");
            await Run("warmup",DownloadMode.Balanced,0,32*1024,3);
            await Run("warmup",DownloadMode.FullSpeed,0,48*MiB);
            if(segments.Count!=0)await Run("warmup",DownloadMode.Balanced,0,0);
            for(int i=0;i<5;i++){
                for(int j=0;j<modes.Length;j++){
                    var mode=modes[(j+i)%modes.Length];
                    await Run("small",mode,i+1,32*1024,24);
                    await Run("large",mode,i+1,large?2048L*MiB:96*MiB,cap:32768);
                    if(mode==DownloadMode.Gaming){
                        await Run("cap16",mode,i+1,16*1024,cap:16);
                        await Run("cap1024",mode,i+1,MiB);
                    }
                    if(segments.Count!=0)await Run("VOD",mode,i+1,0);
                }
                if(sweep)for(int j=0;j<5;j++){
                    int streams=1<<((i+j)%5);
                    await Run($"streams{streams}",DownloadMode.Balanced,i+1,384*MiB,streams:streams);
                }
            }
            if(segments.Count!=0)Console.WriteLine("Gaming deferral checked 5 times");
            Console.WriteLine("case,mode,firstMedian/95ms,totalMedian/95ms,MiBsMedian/95,cpuMsMedian,cpuPercentMedian/95,maxMiB,maxStreams,totalExtra,totalRequests");
            foreach(var g in samples.GroupBy(s=>(s.Case,s.Mode))){
                double Median(Func<Sample,double> key)=>g.Select(key).Order().ElementAt(2);
                string Pair(Func<Sample,double> key,string precision="F1")=>
                    Median(key).ToString(precision)+"/"+g.Max(key).ToString(precision);
                Console.WriteLine($"{g.Key.Case},{g.Key.Mode},{Pair(s=>s.FirstMs)},{Pair(s=>s.TotalMs)},{Pair(s=>s.Speed,"F4")},{Median(s=>s.CPUms):F1},{Pair(s=>s.CPU,"F3")},{g.Max(s=>s.PeakMiB):F1},{g.Max(s=>s.PeakStreams)},{g.Sum(s=>s.Extra)},{g.Sum(s=>s.Requests)}");
            }
            if(single){
                Console.WriteLine("One-off 2 GiB checks. No percentile or median applies to these rows.");
                Console.WriteLine("case,mode,trial,bytes,extra,requests,firstMs,totalMs,MiBs,cpuMs,cpuPercent,peakMiB,peakStreams");
                foreach(var mode in new[]{DownloadMode.Balanced,DownloadMode.FullSpeed}){
                    if(!AmpleSpace()){Console.WriteLine("Skipped 2 GiB check. Less than 8 GiB available.");break;}
                    await Run("2GiB",mode,1,2048L*MiB);
                }
            }
        }finally{
            Directory.Delete(Bridge.Root,true);
        }
    }
}
