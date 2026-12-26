namespace Korvi;

// Compare end-to-end useful throughput, including disk work and verification.
// There is no polling, per-buffer accounting or synthetic network traffic.
sealed class RangeTuning(Func<long>? clock=null)
{
    readonly Lock gate=new();
    readonly Dictionary<(string Host,int Max,bool Full,int Scale),History> history=new();
    long Now=>clock?.Invoke()??Environment.TickCount64;
    const long Lifetime=300_000;
    sealed class History
    {
        public int Active;
        public bool Overlap,Trial;
        public long Last,HoldUntil;
        public int Reduced;
        public double Baseline;
    }
    internal sealed class Sample(int count,Action<bool> finish):IDisposable
    {
        public int Count=>count;
        public bool Completed;
        public void Dispose()=>finish(Completed);
    }

    public Sample? Start(string host,int max,bool full,long bytes){
        var key=(host,max,full,System.Numerics.BitOperations.Log2((ulong)bytes));
        lock(gate){
            long start=Now;
            if(!history.TryGetValue(key,out var h)){
                if(history.Count>=128){
                    var oldest=history.Where(p=>p.Value.Active==0).OrderBy(p=>p.Value.Last).FirstOrDefault();
                    if(oldest.Value==null)return null;
                    history.Remove(oldest.Key);
                }
                history.Add(key,h=new());
            }
            if(h.Active==0 && (start-h.Last>=Lifetime || h.HoldUntil!=0 && start>=h.HoldUntil)){
                h.Trial=false;h.Baseline=0;h.Reduced=0;h.HoldUntil=0;
            }
            h.Overlap=h.Active++>0;
            bool trial=!h.Overlap && h.Trial;
            int count=trial?max/2:h.Reduced>0?h.Reduced:max;
            return new(count,success=>{
                lock(gate){
                    h.Active--;
                    long end=h.Last=Now;
                    if(h.Overlap){h.Trial=false;if(h.Reduced==0)h.Baseline=0;return;}
                    long elapsed=end-start;
                    if(!success || elapsed<8000){
                        h.Reduced=0;h.Baseline=0;h.Trial=false;
                        return;
                    }
                    double rate=(double)bytes/elapsed;
                    if(trial || h.Reduced!=0){
                        h.Trial=false;
                        // A failed comparison restores the full width instead of
                        // repeatedly testing the same bad layout on a large batch.
                        h.Reduced=rate>=h.Baseline*.95?count:0;
                        if(trial)h.HoldUntil=end+Lifetime;
                    }else if(h.HoldUntil==0){
                        h.Trial=h.Baseline>0 && Math.Abs(rate-h.Baseline)<=h.Baseline*.05;
                        h.Baseline=h.Trial?(h.Baseline+rate)/2:rate;
                    }
                }
            });
        }
    }
}
