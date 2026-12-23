using System.Net;

namespace Korvi;

// Keep HTTP response failures distinct from local file and validation errors.
sealed class RetryAfterException(HttpStatusCode status,DateTime until)
    : HttpRequestException(null,null,status)
{
    public DateTime Until {get;}=until;
}
sealed class HostPageException() : HttpRequestException("The host returned a web page");

sealed partial class Manager
{
    static readonly int[] RetrySeconds=[3,10,30,60,120,300];

    // One attempt covers every source at most once. An exhausted mirror must
    // not reset the budget, even after a browser renewal or a process restart.
    async Task<Exception?> FetchHttp(Transfer t,string folder,CancellationToken ct){
        Exception? failure=null;
        int first=t.ActiveSource;
        for(int offset=0;offset<t.Sources.Length;offset++){
            ct.ThrowIfCancellationRequested();
            t.ActiveSource=(first+offset)%t.Sources.Length;
            var options=Settings;
            try{
                await http.Fetch(t,folder,options.Streams,ct,options.Mode==DownloadMode.FullSpeed);
                return null;
            }catch(Exception error) when(!ct.IsCancellationRequested &&
                error is HttpRequestException or OperationCanceledException or InvalidDataException){
                // A permanent failure on the last mirror must not hide a
                // temporary failure on a previous one or shorten Retry-After.
                if(failure==null || Classify(error)>Classify(failure) ||
                   error is RetryAfterException a && failure is RetryAfterException b && a.Until>b.Until)
                    failure=error;
            }
        }
        t.ActiveSource=0;
        return failure ?? throw new InvalidDataException("Missing source");
    }

    // Ordered by what can still recover after the entire set of mirrors failed.
    enum Recovery { Stop, RenewLink, Retry, RespectDelay }
    static Recovery Classify(Exception error)=>error switch{
        RetryAfterException=>Recovery.RespectDelay,
        HostPageException=>Recovery.RenewLink,
        HttpRequestException {StatusCode:HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized
            or HttpStatusCode.Gone or HttpStatusCode.NotFound}=>Recovery.RenewLink,
        OperationCanceledException or HttpRequestException {StatusCode:null or HttpStatusCode.RequestTimeout
            or HttpStatusCode.TooManyRequests or (HttpStatusCode)425}=>Recovery.Retry,
        HttpRequestException {StatusCode:{} code} when (int)code>=500=>Recovery.Retry,
        _=>Recovery.Stop
    };

    static string HttpDetail(Exception error)=>error switch{
        OperationCanceledException=>"Transfer timed out",
        HostPageException=>"The host returned a web page",
        HttpRequestException {StatusCode:{} status}=>"HTTP "+(int)status,
        HttpRequestException=>"Connection failed",
        InvalidDataException e when e.Message.Length<160=>e.Message,
        _=>"Invalid data"
    };

    // Called under the queue lock after all streams have closed. No worker,
    // network connection or download slot is held while the file waits.
    static void RecoverHttp(Transfer t,Exception error,DateTime now){
        var kind=Classify(error);
        // Try the saved link first on ordinary outages. Ask the browser for a
        // fresh source on the third and fifth retry, or immediately on expiry.
        bool renew=t.NeedsRenewal() && (kind==Recovery.RenewLink ||
            kind==Recovery.Retry && t.RetryCount is 2 or 4);
        if(t.RetryCount>=RetrySeconds.Length || kind==Recovery.Stop || kind==Recovery.RenewLink && !renew){
            t.State="Failed";t.Detail=HttpDetail(error);
            return;
        }
        t.RetryCount++;
        if(renew){
            t.State="Refresh";t.RetryAt=now;t.Detail="Waiting for browser link renewal";
        }else{
            WaitForRetry(t,now,error is RetryAfterException limited?limited.Until:default);
        }
    }

    static void WaitForRetry(Transfer t,DateTime now,DateTime earliest){
        var due=now.AddSeconds(RetrySeconds[t.RetryCount-1]);
        t.RetryAt=due>earliest?due:earliest;
        t.State="Waiting";
        t.Detail=$"Retry {t.RetryCount}/{RetrySeconds.Length} at {t.RetryAt.ToLocalTime():HH:mm:ss}";
    }

    static void Renew(Transfer t,string? replacement,DateTime now){
        if(replacement!=null)Guard.Web(replacement);
        t.Renewals++;
        if(replacement!=null && !t.Sources.Contains(replacement)){
            t.Sources=[replacement];t.ActiveSource=0;t.State="Queued";t.Detail="";t.RetryAt=default;
        }else{
            // A resolver may fail temporarily or issue the same expired token.
            // Keep existing sources and give the host time to recover.
            WaitForRetry(t,now,now.AddSeconds(45));
        }
    }
}
