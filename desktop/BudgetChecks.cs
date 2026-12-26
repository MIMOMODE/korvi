#if DEBUG
using System.Net;
namespace Korvi;
static partial class Checks
{
    static async Task BudgetTests(){
        long ticks=0;
        var tuning=new RangeTuning(()=>ticks);
        const long gib=1024L*1024*1024;
        int Run(string host,int seconds,bool success=true,bool full=true,long size=gib){
            using var sample=tuning.Start(host,16,full,size)!;
            ticks+=seconds*1000;
            sample.Completed=success;
            return sample.Count;
        }
        Expect(Run("fast",20)==16 && Run("fast",20)==16 && Run("fast",20)==8 && Run("fast",20)==8,
            "A stable pair of sustained transfers permits a lower-cost range layout on later files");
        Expect(Run("fast",20,full:false)==16 && Run("other",20)==16 && Run("fast",20,size:gib*3)==16,
            "Tuning is isolated by mode, host and file size");
        Expect(Run("slow",20)==16 && Run("slow",20)==16 && Run("slow",30)==8 && Run("slow",20)==16,
            "A slower trial restores the previous concurrency for the following file");
        Expect(Run("short",1)==16 && Run("short",1)==16 && Run("short",1)==16,
            "Fast cache reads never train the controller");
        Run("interrupted",20);Run("interrupted",20);
        Expect(Run("interrupted",20,false)==8 && Run("interrupted",20)==16,
            "A failed or cancelled trial falls back to the configured limit");
        using(var simultaneous=tuning.Start("overlap",16,true,gib)!){
            simultaneous.Completed=true;Run("overlap",20);
        }
        Expect(Run("overlap",20)==16 && Run("overlap",20)==16,"Overlapping files never establish a throughput baseline");
        ticks+=301000;
        Expect(Run("fast",20)==16,"An idle host returns to the configured range count");
        DateTime now=DateTime.UtcNow;
        var target=new RetryPeer((request,num)=>{
            var response=new HttpResponseMessage(num==1?HttpStatusCode.TooManyRequests:HttpStatusCode.OK){Content=new ByteArrayContent([7])};
            if(num==1)response.Headers.RetryAfter=new(TimeSpan.FromSeconds(61));
            return response;
        });
        using var http=new HttpClient(new HttpBudget(target,()=>now));
        Task<HttpResponseMessage> Get(string host,CancellationToken ct=default)=>
            http.GetAsync("https://"+host+".test/file",HttpCompletionOption.ResponseHeadersRead,ct);
        using(var limited=await Get("cdn"))Expect(limited.StatusCode==HttpStatusCode.TooManyRequests,"First HTTP throttle reaches the transfer policy");
        try{
            using var unexpected=await Get("cdn");
            throw new Exception("A throttled host was contacted");
        }catch(RetryAfterException ex){
            Expect(ex.Until==now.AddSeconds(61) && target.Requests==1,"A second file respects the host-wide retry delay");
        }
        using(var alternate=await Get("other"))Expect(alternate.IsSuccessStatusCode,"Another mirror stays available");
        now=now.AddSeconds(62);
        async Task Blocked(string host){
            using var timeout=new CancellationTokenSource(80);
            try{using var unexpected=await Get(host,timeout.Token);throw new Exception("Exceeded the connection budget");}
            catch(OperationCanceledException) when(timeout.IsCancellationRequested){}
        }
        using(var x=await Get("cdn"))
        using(var y=await Get("cdn")){
            await Blocked("cdn");
            Expect(target.Requests==4,"After a throttle, two connections share a temporary recovery window");
        }
        now=now.AddMinutes(1);
        // Distinct hash buckets keep the test independent of per-process hash seeding.
        var names=Enumerable.Range(0,256).Select(i=>"host"+i).Prepend("cdn")
            .DistinctBy(s=>StringComparer.OrdinalIgnoreCase.GetHashCode(s+".test")&127).Take(3).ToArray();
        var opened=new List<HttpResponseMessage>();
        try{
            for(int i=0;i<16;i++)opened.Add(await Get(names[0]));
            await Blocked(names[0]);
            for(int i=0;i<16;i++)opened.Add(await Get(names[1]));
            await Blocked(names[2]);
            Expect(target.Requests==36,"Concurrent bodies enforce 16 per host and 32 total after cooldown");
            opened[0].Dispose();opened[0].Dispose();
            opened.Add(await Get(names[2]));
            await Blocked(names[2]);
            Expect(target.Requests==37,"Cancel and repeated Dispose neither leak nor duplicate a slot");
        }finally{foreach(var item in opened)item.Dispose();}
    }
}
#endif
