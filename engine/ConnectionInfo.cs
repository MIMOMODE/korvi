using System.Net;

namespace Korvi;

// Only these live fields can reach the connections view. No request, response,
// URL, credentials, file path or peer address is kept in a snapshot.
readonly record struct ConnectionSnapshot(long Id,string Host,string? Endpoint,string Protocol,
    int Status,long? From,long? To,long? Length,long Bytes);

sealed class ConnectionInfo : IDisposable
{
    static readonly HttpRequestOptionsKey<string> Remote=new("Korvi.RemoteEndpoint");
    static long serial;
    readonly List<ConnectionInfo> active;
    readonly ConnectionSnapshot info;
    long bytes;

    // SocketsHttpHandler identifies the request which opened the socket. A
    // later request on a pooled socket may not carry the IP. Do not look up
    // the host again or attribute a different CDN connection's IP to it.
    internal static void Connected(HttpRequestMessage request,IPAddress ip,int port){
        if(Guard.Public(ip))request.Options.Set(Remote,new IPEndPoint(ip,port).ToString());
    }

    internal ConnectionInfo(Transfer file,HttpResponseMessage response,Uri fallback){
        var request=response.RequestMessage;
        var host=(request?.RequestUri??fallback).IdnHost;
        string? endpoint=null;
        request?.Options.TryGetValue(Remote,out endpoint);
        var range=response.Content.Headers.ContentRange;
        info=new(Interlocked.Increment(ref serial),host,endpoint,"HTTP/"+response.Version.ToString(2),
            (int)response.StatusCode,range?.From,range?.To,response.Content.Headers.ContentLength,0);
        active=LazyInitializer.EnsureInitialized(ref file.LiveConnections);
        lock(active)active.Add(this);
    }

    internal void Received(int count)=>Interlocked.Add(ref bytes,count);
    public void Dispose(){lock(active)active.Remove(this);}

    internal static ConnectionSnapshot[] Snapshot(Transfer file){
        var active=Volatile.Read(ref file.LiveConnections);
        if(active==null)return [];
        lock(active){
            var rows=new ConnectionSnapshot[active.Count];
            for(int i=0;i<rows.Length;i++){
                var entry=active[i];
                rows[i]=entry.info with{Bytes=Interlocked.Read(ref entry.bytes)};
            }
            return rows;
        }
    }
}
