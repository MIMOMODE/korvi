using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Korvi;

sealed class RateLimit
{
    readonly Lock gate=new();
    long next;
    int lastRate;
    public Task Wait(int count,int kib,CancellationToken ct){
        if(ct.IsCancellationRequested)return Task.FromCanceled(ct);
        if(kib<=0) return Task.CompletedTask;
        lock(gate){
            long now=Stopwatch.GetTimestamp();
            if(lastRate!=kib){lastRate=kib;next=now;}
            // Windows can round many sub-16 ms sleeps up to one timer tick.
            // Carry that oversleep across all streams, but never bank more
            // than 32 ms during an idle transfer. Batch tiny waits as well.
            long credit=Stopwatch.Frequency*32/1000;
            next=Math.Max(now-credit,next)+(long)count*Stopwatch.Frequency/(1024L*kib);
            long ahead=next-now;
            if(ahead<Stopwatch.Frequency*8/1000)return Task.CompletedTask;
            return Task.Delay((int)Math.Ceiling(ahead*1000.0/Stopwatch.Frequency),ct);
        }
    }
}

sealed partial class HttpTransfers : IDisposable
{
    readonly HttpClient client;
    readonly RateLimit limiter=new();
    readonly RangeTuning tuning=new();
    readonly Func<int> rate;
    public HttpTransfers(Func<int> rate, HttpMessageHandler? testHandler=null){
        this.rate=rate;
        client=new(new HttpBudget(testHandler ?? new SocketsHttpHandler {
            AllowAutoRedirect=false, UseCookies=false, UseProxy=false, MaxConnectionsPerServer=16,
            ConnectTimeout=TimeSpan.FromSeconds(15), PooledConnectionLifetime=TimeSpan.FromMinutes(4),
            ConnectCallback=async(ctx,ct)=>{
                // Resolve and pin the public endpoint on every new connection.
                foreach(var ip in await Dns.GetHostAddressesAsync(ctx.DnsEndPoint.Host,ct)){
                    if(!Guard.Public(ip)) continue;
                    var socket=new Socket(ip.AddressFamily,SocketType.Stream,ProtocolType.Tcp){NoDelay=true};
                    try {
                        await socket.ConnectAsync(ip,ctx.DnsEndPoint.Port,ct);
                        ConnectionInfo.Connected(ctx.InitialRequestMessage,ip,ctx.DnsEndPoint.Port);
                        return new NetworkStream(socket,true);
                    } catch(SocketException){socket.Dispose();}
                      catch {socket.Dispose();throw;}
                }
                throw new HttpRequestException("No public endpoint");
            }
        })){Timeout=Timeout.InfiniteTimeSpan};
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"Korvi/{typeof(HttpTransfers).Assembly.GetName().Version!.ToString(3)}");
    }
    public void Dispose()=>client.Dispose();

    async Task<HttpResponseMessage> Get(Uri uri,long? from,long? to,CancellationToken ct,bool allowRedirects=true,Func<Uri,bool>? redirectAllowed=null){
        for(int i=0;i<6;i++){
            using var request=new HttpRequestMessage(HttpMethod.Get,Guard.Web(uri.AbsoluteUri));
            if(from.HasValue) request.Headers.Range=new RangeHeaderValue(from,to);
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            HttpResponseMessage response;
            try{response=await client.SendAsync(request,HttpCompletionOption.ResponseHeadersRead,timeout.Token);}
            catch(IOException e){throw new HttpRequestException("Connection interrupted",e);}
            if((int)response.StatusCode is >=300 and <400 && response.Headers.Location is Uri redirect){
                response.Dispose();
                if(!allowRedirects)throw new InvalidDataException("Unexpected torrent redirect");
                uri=new Uri(uri,redirect);
                if(redirectAllowed!=null && !redirectAllowed(uri))throw new InvalidDataException("Unexpected mirror");
                continue;
            }
            try {
                if(response.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable &&
                   response.Headers.RetryAfter is {} retry){
                    var until=retry.Date?.UtcDateTime ?? DateTime.UtcNow.Add(retry.Delta!.Value);
                    throw new RetryAfterException(response.StatusCode,until);
                }
                response.EnsureSuccessStatusCode();
                if(response.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.PartialContent))
                    throw new InvalidDataException("Unexpected HTTP response");
                string? type=response.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
                if(type is "text/html" or "application/xhtml+xml")throw new HostPageException();
                if(type is "application/javascript" or "application/json"
                    or "application/x-msdownload" or "application/x-dosexec" or "application/x-executable" || response.Content.Headers.ContentEncoding.Count>0)
                    throw new InvalidDataException("The host returned a page or executable");
                return response;
            } catch {response.Dispose();throw;}
        }
        throw new InvalidDataException("Too many redirects");
    }

    public async Task<byte[]> Metadata(string source,CancellationToken ct){
        var page=Guard.Web(source);
        if(FileKeeperPage(page))return await FileKeeperMetadata(page,ct);
        using var res=await Get(page,null,null,ct);
        return await ReadBounded(res,8*1024*1024,ct);
    }

    static async Task<byte[]> ReadBounded(HttpResponseMessage res,int max,CancellationToken ct){
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(40));
        using var input=await res.Content.ReadAsStreamAsync(timeout.Token);
        using var output=new MemoryStream();
        var buffer=new byte[16384];
        while(await input.ReadAsync(buffer,timeout.Token) is int n && n>0){
            if(output.Length+n>max) throw new InvalidDataException("Metadata response too large");
            output.Write(buffer,0,n);
        }
        return output.ToArray();
    }
    static string? Tag(HttpResponseMessage response){
        var tag=response.Headers.ETag;
        return tag is {IsWeak:false} ? tag.Tag : response.Content.Headers.LastModified?.ToString("R");
    }

    static void CheckRange(HttpResponseMessage response,long from,long to,long? size){
        var r=response.Content.Headers.ContentRange;
        if(response.StatusCode!=HttpStatusCode.PartialContent || r?.Unit!="bytes" || r.From!=from ||
            r.To!=to || r.Length is not >0 || size.HasValue && size!=r.Length)
            throw new InvalidDataException("Host returned an inconsistent byte range");
    }

    // Start with useful bytes, including on hosts that ignore Range. Only a resume
    // needs a one-byte validator probe. Older partials have equally sized pieces.
    internal const int FirstBlock=24*1024*1024;
    static int Parts(long size,int maxStreams)=>
        maxStreams==1 || size<=FirstBlock ? 1 : (int)Math.Clamp(size/FirstBlock,2,maxStreams);

    // DataNodes serves some verified downloads through a rate-limited
    // tunnel. A browser-style GET is sufficient to start one of these.
    internal static bool DataNodesTunnel(Uri source)=>
        source.Scheme=="https" && source.IsDefaultPort && source.UserInfo=="" && source.Fragment=="" &&
        Regex.IsMatch(source.Host,@"^tunnel[0-9]{1,4}\.dlproxy\.uk\z") &&
        Regex.IsMatch(source.AbsolutePath,@"^/download/[a-zA-Z0-9_-]{32,4096}={0,2}\z") &&
        Regex.IsMatch(source.Query,@"^\?sig=[a-zA-Z0-9_-]{16,256}={0,2}\z");

    // Some archive servers reject a byte range or return different boundaries
    // after the first request. A fresh ordinary GET must never append to a range.
    static bool RangeRefused(Exception error)=>error is
        InvalidDataException{Message:"Host returned an inconsistent byte range"} or
        HttpRequestException{StatusCode:HttpStatusCode.RequestedRangeNotSatisfiable or
            HttpStatusCode.BadRequest or HttpStatusCode.MethodNotAllowed or HttpStatusCode.NotImplemented};
    public async Task Fetch(Transfer item,string dir,int streams,CancellationToken ct,bool fullSpeed=false){
        try{
            await FetchSource(item,dir,streams,ct,fullSpeed,false);
        }catch(Exception error) when(!ct.IsCancellationRequested && RangeRefused(error) &&
            !item.Captured && item.ExpectedFile==null && (item.Page!=null || item.FileKeeper!=null || item.DataNodes!=null)){
            ct.ThrowIfCancellationRequested();
            await FetchSource(item,dir,1,ct,false,false,plain:true);
        }
    }

    // Media conversion keeps the source in its private staging directory.
    // Its checksum and the user's final output checksum are different.
    async Task<string> FetchSource(Transfer item,string dir,int streams,CancellationToken ct,bool fullSpeed,bool forExport,bool plain=false){
        var source=Guard.Web(item.Sources[item.ActiveSource]);
        var output=Path.Combine(dir,forExport?"source.bin":item.Name);
        var expectedHash=forExport?null:item.Sha256;
        var part=Path.Combine(dir,".fg-"+item.Id);
        string Chunk(int i)=>part+"."+i;
        if(File.Exists(output)){
            if(forExport || item.Hash==null || !await VerifyFile(output,item.Hash,ct)) throw new InvalidDataException("Destination already exists");
            Guard.Mark(output);
            return item.Hash;
        }
        item.State="Connecting";
        bool checkSaved=!plain && item.PartCount is >=1 and <=16 && item.Size>0 && item.Validator!=null;
        if(!forExport && !item.Captured && item.ExpectedFile==null && DataNodesTunnel(source)){
            // Preserve saved boundaries and the normal validator checks for
            // a resume. Never open a fan-out of parallel requests here.
            streams=1;
            if(!checkSaved)plain=true;
        }
        long? requestedEnd=checkSaved ? 0 : streams==1 ? null : FirstBlock-1;
        using var prepared=Interlocked.Exchange(ref item.Prepared,null);
        var initial=prepared?.Claim(requestedEnd);
        using var first=initial??await Get(source,plain?null:0,requestedEnd,ct,allowRedirects:item.ExpectedFile==null);
        bool ranges=first.StatusCode==HttpStatusCode.PartialContent;
        long total=(ranges?first.Content.Headers.ContentRange?.Length:first.Content.Headers.ContentLength) ?? 0;
        if(ranges) CheckRange(first,0,Math.Min(total-1,requestedEnd??long.MaxValue),null);
        var tag=Tag(first);
        // After pause, restart or a mode change the held response may have
        // expired. Never substitute a different object for a browser receipt.
        if(item.ExpectedFile is {} expected && (expected.Length>0 && total!=expected.Length ||
           expected.Tag!=null && expected.Tag!=tag || expected.Name!=HeaderName(first)))
            throw new InvalidDataException("The remote file changed");
        var validator=expectedHash ?? (tag==null?null:source.Host+"|"+tag);
        bool resume=checkSaved && ranges && item.Validator==validator && total==item.Size;
        bool useFirst=!ranges || !checkSaved;
        int count=resume ? item.PartCount : ranges ? Parts(total,streams) : 1;
        // Preserve saved boundaries and explicit rate limits. Only compare
        // new, sustained transfers with similar sizes from the same host.
        using var sample=!checkSaved && count>=4 && rate()==0
            ? tuning.Start((first.RequestMessage?.RequestUri??source).IdnHost,count,fullSpeed,total) : null;
        if(sample!=null)count=sample.Count;
        long prefix=resume ? item.FirstPartSize : useFirst && count>1 ? FirstBlock : 0;
        if(prefix<0 || prefix>0 && (count<2 || prefix>=total))throw new InvalidDataException("Invalid partial layout");
        if(!useFirst)first.Dispose();
        string staging=part+".partial";
        // Never reinterpret old chunk files as a positional download on a mode change.
        bool direct=count>1 && (resume ? item.DirectRanges : fullSpeed);
        if(!resume){
            if(item.DirectRanges || File.Exists(staging)){
                RangeFile.ClearMap(staging);
                File.Delete(staging);
            }
            for(int i=0;i<Math.Min(item.PartCount,16);i++)File.Delete(Chunk(i));
        }
        item.DirectRanges=direct;
        item.Size=total;item.Validator=validator;item.PartCount=count;item.FirstPartSize=prefix;item.Bytes=0;
        item.State="Downloading";
        // The first block has a fixed length. Remaining boundaries must survive
        // a mode change and restart, even when the active stream limit changes.
        long Boundary(int i){
            if(i==0)return 0;
            long start=prefix;
            int pieces=count-(prefix>0?1:0), index=i-(prefix>0?1:0);
            long remaining=total-start;
            return start+remaining/pieces*index+remaining%pieces*index/pieces;
        }

        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        bool inline=count==1 && !resume;
        var header=inline ? new byte[512] : null;
        using var cancel=CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var slots=new SemaphoreSlim(streams);
        async Task DownloadPart(int index,RangeFile? target){
            var token=cancel.Token;
            await slots.WaitAsync(token);
            Interlocked.Increment(ref item.Streams);
            try{
                long start=Boundary(index),end=Boundary(index+1);
                using var file=target!=null?null:new FileStream(Chunk(index),resume?FileMode.OpenOrCreate:FileMode.Create,
                    FileAccess.Write,FileShare.Read,65536,true);
                if(file!=null){
                    if(file.Length>end-start)file.SetLength(0);
                    file.Position=file.Length;
                }
                long saved=target?.Saved(index)??file!.Length;
                long offset=start+saved;
                item.AddBytes(saved);
                if(total>0 && offset==end)return;
                using var res=index==0 && useFirst ? first : await Get(source,offset,end-1,token,allowRedirects:item.ExpectedFile==null);
                if(ranges){
                    CheckRange(res,offset,end-1,total);
                    if(tag!=null && tag!=Tag(res)) throw new InvalidDataException("The remote file changed");
                }
                using var connection=new ConnectionInfo(item,res,source);
                Stream body;
                try{body=await res.Content.ReadAsStreamAsync(token);}
                catch(IOException e){throw new HttpRequestException("Cannot open response stream",e);}
                using var input=body;
                int capacity=target==null?65536:131072;
                int pending=0;
                // Replay the probe bytes once, then continue the same response body.
                var preview=index==0 && initial!=null ? prepared!.Prefix : null;
                var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(capacity);
                try{
                    using var idle=CancellationTokenSource.CreateLinkedTokenSource(token);
                    while(true){
                        int limit=rate();
                        idle.CancelAfter(TimeSpan.FromSeconds(40));
                        int size=capacity-pending;
                        if(limit>0)size=Math.Min(size,Math.Clamp(limit*64,1024,65536));
                        int n;
                        // ResponseHeadersRead exposes socket failures as IOExceptions.
                        // Only translate the network read. Disk errors must stay terminal.
                        try{
                            if(preview!=null){
                                preview.CopyTo(buffer,pending);
                                n=preview.Length;
                                preview=null;
                            }else n=await input.ReadAsync(buffer.AsMemory(pending,size),idle.Token);
                        }
                        catch(IOException e){throw new HttpRequestException("Response interrupted",e);}
                        idle.CancelAfter(Timeout.Infinite);
                        if(n==0)break;
                        if(total>0 && n>end-offset-pending)throw new InvalidDataException("Oversized response");
                        if(limit>0)await limiter.Wait(n,limit,token);
                        if(inline){
                            if(offset<header!.Length)
                                buffer.AsSpan(0,Math.Min(n,header.Length-(int)offset)).CopyTo(header.AsSpan((int)offset));
                            hash.AppendData(buffer,0,n);
                        }
                        pending+=n;
                        if(target!=null){
                            if(pending<capacity && offset+pending<end)continue;
                            await target.Write(index,offset,buffer.AsMemory(0,pending),token);
                        }else await file!.WriteAsync(buffer.AsMemory(0,pending),token);
                        offset+=pending;
                        item.AddBytes(pending);
                        connection.Received(pending);
                        pending=0;
                    }
                    if(total>0 && offset!=end)throw new HttpRequestException("Incomplete response");
                    file?.Flush(true);
                }finally{System.Buffers.ArrayPool<byte>.Shared.Return(buffer);}
            } catch {cancel.Cancel();throw;}
            finally{slots.Release();Interlocked.Decrement(ref item.Streams);}
        }
        string joined=direct?staging:count==1?Chunk(0):part+".assembling";
        if(direct){
            // Hash consecutive, finished ranges while later ones are still arriving.
            // A single handle is shared, but no two tasks write the same offset.
            var bounds=Enumerable.Range(0,count+1).Select(Boundary).ToArray();
            using var target=new RangeFile(joined,item,bounds,resume);
            var jobs=Enumerable.Range(0,count).Select(i=>DownloadPart(i,target)).ToArray();
            var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(256*1024);
            try{
                for(int i=0;i<count;i++){
                    await jobs[i];
                    if(target.Saved(i)!=bounds[i+1]-bounds[i])throw new EndOfStreamException("Incomplete range");
                    if(i==count-1)item.State="Checking";
                    await target.AppendHash(hash,bounds[i],bounds[i+1],buffer,ct);
                }
                target.Flush();
            }catch{
                cancel.Cancel();
                // Settle every pending write before recording offsets or closing the handle.
                try{await Task.WhenAll(jobs);}catch(OperationCanceledException){}
                finally{target.Save();}
                throw;
            }finally{System.Buffers.ArrayPool<byte>.Shared.Return(buffer);}
        }else{
            if(count==1)await DownloadPart(0,null);
            else await Task.WhenAll(Enumerable.Range(0,count).Select(i=>DownloadPart(i,null)));
            ct.ThrowIfCancellationRequested();
            item.State="Checking";
        }
        if(inline){
            if(item.Bytes==0)throw new HttpRequestException("Empty response");
            CheckContent(header.AsSpan(0,(int)Math.Min(item.Bytes,512)));
            item.Size=item.Bytes;
        }else if(!direct){
            await using var dest=count==1?null:new FileStream(joined,FileMode.Create,FileAccess.Write,FileShare.None,1,true);
            long length=0;
            var buffer=System.Buffers.ArrayPool<byte>.Shared.Rent(131072);
            try{
                for(int i=0;i<count;i++){
                    await using var input=new FileStream(Chunk(i),FileMode.Open,FileAccess.Read,FileShare.Read,1,
                        FileOptions.Asynchronous|FileOptions.SequentialScan);
                    int n;
                    while((n=await input.ReadAsync(buffer,ct))>0){
                        if(length==0)CheckContent(buffer.AsSpan(0,n));
                        hash.AppendData(buffer,0,n);
                        if(dest!=null)await dest.WriteAsync(buffer.AsMemory(0,n),ct);
                        length+=n;
                    }
                }
            }finally{System.Buffers.ArrayPool<byte>.Shared.Return(buffer);}
            if(length==0 || length!=total)throw new InvalidDataException("Wrong file length");
            dest?.Flush(true);
        }
        string digest=Convert.ToHexStringLower(hash.GetHashAndReset());
        if(direct)RangeFile.ClearMap(joined);
        if(expectedHash!=null && !StringComparer.OrdinalIgnoreCase.Equals(digest,expectedHash)){
            item.Validator=null;File.Delete(joined);
            throw new InvalidDataException("SHA-256 mismatch");
        }
        if(!forExport)item.Hash=digest;
        Guard.Mark(joined);
        ct.ThrowIfCancellationRequested();
        File.Move(joined,output);
        if(count>1 && !direct)for(int i=0;i<count;i++)File.Delete(Chunk(i));
        if(sample!=null && rate()==0)sample.Completed=true;
        return digest;
    }
    public static void CheckContent(ReadOnlySpan<byte> bytes){
        if(bytes.StartsWith(Encoding.UTF8.Preamble))bytes=bytes[Encoding.UTF8.Preamble.Length..];
        var prefix=Encoding.ASCII.GetString(bytes[..Math.Min(512,bytes.Length)]).TrimStart();
        if(prefix.StartsWith("MZ",StringComparison.Ordinal) ||
            Regex.IsMatch(prefix,@"^(?:<!doctype\s+html|<html|<script|@echo off|#!)",RegexOptions.IgnoreCase))
            throw new InvalidDataException("Unexpected executable or web page");
    }
    public static async Task<bool> VerifyFile(string path,string expected,CancellationToken ct){
        using var input=File.OpenRead(path);
        var hash=Convert.ToHexString(await SHA256.HashDataAsync(input,ct));
        return hash.Equals(expected,StringComparison.OrdinalIgnoreCase);
    }
}
