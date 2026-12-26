using System.Net;
namespace Korvi;

// Keep the lease until the response body closes, including a paused browser
// probe. Waiting on a single busy host never holds a global slot.
sealed class HttpBudget(HttpMessageHandler inner,Func<DateTime>? clock=null):DelegatingHandler(inner)
{
    readonly SemaphoreSlim total=new(32,32);
    // Fixed buckets bound memory even for long-lived queues with many CDNs.
    readonly SemaphoreSlim[] hosts=Enumerable.Range(0,128).Select(_=>new SemaphoreSlim(16,16)).ToArray();
    sealed record Backoff(DateTime Until,HttpStatusCode Status,SemaphoreSlim Reduced);
    readonly Dictionary<string,Backoff> slow=new(StringComparer.OrdinalIgnoreCase);
    readonly Lock sync=new();
    DateTime Now=>clock?.Invoke()??DateTime.UtcNow;

    Backoff? Policy(string host){
        lock(sync){
            if(!slow.TryGetValue(host,out var policy))return null;
            var now=Now;
            if(policy.Until>now)throw new RetryAfterException(policy.Status,policy.Until);
            if(now-policy.Until<TimeSpan.FromMinutes(1))return policy;
            slow.Remove(host);
            return null;
        }
    }
    void Observe(string host,HttpResponseMessage response){
        if(response.StatusCode is not (HttpStatusCode.TooManyRequests or HttpStatusCode.ServiceUnavailable))return;
        var retry=response.Headers.RetryAfter;
        if(retry==null && response.StatusCode==HttpStatusCode.ServiceUnavailable)return;
        var now=Now;
        DateTime until=retry?.Date?.UtcDateTime??now.Add(retry?.Delta??TimeSpan.Zero);
        if(until<now)until=now;
        lock(sync){
            var current=slow.GetValueOrDefault(host);
            if(current!=null && current.Until>until)return;
            if(current==null && slow.Count>=512)
                slow.Remove(slow.MinBy(p=>p.Value.Until).Key);
            slow[host]=new(until,response.StatusCode,current?.Reduced??new(2,2));
        }
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
        var host=request.RequestUri!.IdnHost;
        var local=hosts[StringComparer.OrdinalIgnoreCase.GetHashCode(host)&127];
        SemaphoreSlim? reduced=null;
        bool ownTotal=false,ownLocal=false,ownReduced=false;
        void Release(){
            if(ownTotal)total.Release();
            if(ownLocal)local.Release();
            if(ownReduced)reduced!.Release();
        }
        try{
            reduced=Policy(host)?.Reduced;
            if(reduced!=null){await reduced.WaitAsync(ct).ConfigureAwait(false);ownReduced=true;}
            await local.WaitAsync(ct).ConfigureAwait(false);ownLocal=true;
            await total.WaitAsync(ct).ConfigureAwait(false);ownTotal=true;
            Policy(host); // another transfer may have received Retry-After while this one waited
            var response=await base.SendAsync(request,ct).ConfigureAwait(false);
            try{
                Observe(host,response);
                response.Content=new LeasedContent(response.Content,Release);
                return response;
            }catch{response.Dispose();throw;}
        }catch{Release();throw;}
    }

    sealed class LeasedContent:HttpContent
    {
        readonly HttpContent body;
        Action? release;
        internal LeasedContent(HttpContent inner,Action done){
            body=inner;release=done;
            foreach(var header in inner.Headers.NonValidated)Headers.TryAddWithoutValidation(header.Key,header.Value);
        }
        protected override bool TryComputeLength(out long length){
            length=body.Headers.ContentLength??-1;return length>=0;
        }
        protected override Task<Stream> CreateContentReadStreamAsync()=>body.ReadAsStreamAsync();
        protected override Task<Stream> CreateContentReadStreamAsync(CancellationToken ct)=>body.ReadAsStreamAsync(ct);
        protected override Task SerializeToStreamAsync(Stream stream,TransportContext? context)=>body.CopyToAsync(stream,context);
        protected override Task SerializeToStreamAsync(Stream stream,TransportContext? context,CancellationToken ct)=>body.CopyToAsync(stream,context,ct);
        protected override void Dispose(bool disposing){
            if(disposing && Interlocked.Exchange(ref release,null) is {} done){
                try{body.Dispose();}finally{done();}
            }
            base.Dispose(disposing);
        }
    }
}
