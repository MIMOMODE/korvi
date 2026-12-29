#if DEBUG
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace Korvi;

static partial class Checks
{
    sealed class HeldRange : MemoryStream
    {
        internal readonly TaskCompletionSource Waiting=new(TaskCreationOptions.RunContinuationsAsynchronously);
        bool sent;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer,CancellationToken token=default){
            if(!sent){
                sent=true;
                buffer.Span[..128].Fill(42);
                return 128;
            }
            Waiting.TrySetResult();
            await Task.Delay(Timeout.Infinite,token);
            return 0;
        }
    }

    sealed class ConnectionPeer(HeldRange body):HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){
            // A response from the last hop must describe the final server.
            if(request.RequestUri!.Host=="entry.test"){
                var redirect=new HttpResponseMessage(HttpStatusCode.Redirect);
                redirect.Headers.Location=new("https://cdn.test/private-name?key=private-token");
                return Task.FromResult(redirect);
            }
            ConnectionInfo.Connected(request,IPAddress.Parse("203.0.113.7"),443);
            var reply=new HttpResponseMessage(HttpStatusCode.PartialContent){
                RequestMessage=request,Content=new StreamContent(body)
            };
            reply.Content.Headers.ContentRange=new ContentRangeHeaderValue(0,8191,8192);
            reply.Content.Headers.ContentLength=8192;
            return Task.FromResult(reply);
        }
    }

    static async Task ConnectionTests(string root){
        using var body=new HeldRange();
        using var http=new HttpTransfers(()=>0,new ConnectionPeer(body));
        using var stop=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var item=new Transfer{Name="live.bin",Sources=["https://entry.test/object"]};
        Expect(ConnectionInfo.Snapshot(item).Length==0 && item.LiveConnections==null,
            "An idle transfer needs no connection list");
        var task=http.Fetch(item,root,1,stop.Token);
        try{
            await body.Waiting.Task.WaitAsync(stop.Token);
            var row=ConnectionInfo.Snapshot(item).Single();
            Expect(row.Host=="cdn.test" && row.Endpoint=="203.0.113.7:443" && row.Status==206 &&
                   row.From==0 && row.To==8191 && row.Length==8192 && row.Bytes==128,
                "Live connection reports the final HTTPS response, range and bytes received");
            Expect(!row.ToString().Contains("private-") && !row.ToString().Contains('?') &&
                   !JsonSerializer.Serialize(item,Store.Json).Contains("203.0.113.7") &&
                   !TransferDiagnostics.Report(item,new Options()).Contains("203.0.113.7"),
                "No signed paths in live rows or remote IP addresses in saved queues and diagnostics");

            using var request=new HttpRequestMessage(HttpMethod.Get,"https://pooled.test/sensitive");
            using var response=new HttpResponseMessage(HttpStatusCode.OK){RequestMessage=request};
            ConnectionInfo.Connected(request,IPAddress.Loopback,443);
            using(var second=new ConnectionInfo(item,response,request.RequestUri!)){
                second.Received(37);
                var both=ConnectionInfo.Snapshot(item);
                Expect(both.Length==2 && both[0]==row && both[1].Endpoint==null &&
                    both[1].Host=="pooled.test" && both[1].Bytes==37 && both[1].Id!=row.Id,
                    "Parallel connections have independent counters and no guessed or private IP");
            }
            Expect(ConnectionInfo.Snapshot(item).Single()==row,"Closed streams leave only active rows");
        }finally{
            stop.Cancel();
            try{await task;}catch(OperationCanceledException){}
        }
        Expect(item.Streams==0 && ConnectionInfo.Snapshot(item).Length==0,
            "Cancelling an interrupted body clears its live connection");
    }
}

sealed partial class Window
{
    void CheckConnectionSheet(Action<Control,string> capture,Action<bool,string> require){
        var item=new Transfer{Name="Archive.part01.rar",State="Downloading",Speed=4*1024*1024,Streams=2};
        using var request=new HttpRequestMessage(HttpMethod.Get,"https://files.example.org/object?token=hidden");
        using var response=new HttpResponseMessage(HttpStatusCode.PartialContent){RequestMessage=request};
        ConnectionInfo.Connected(request,IPAddress.Parse("203.0.113.7"),443);
        response.Content.Headers.ContentLength=8388608;
        response.Content.Headers.ContentRange=new ContentRangeHeaderValue(0,8388607,16777216);
        using var first=new ConnectionInfo(item,response,request.RequestUri!);
        first.Received(4194304);
        response.Content.Headers.ContentRange=new ContentRangeHeaderValue(8388608,16777215,16777216);
        using var second=new ConnectionInfo(item,response,request.RequestUri!);
        second.Received(1572864);
        using var dialog=ConnectionSheet(item);
        dialog.StartPosition=FormStartPosition.Manual;
        dialog.Location=new(-5000,-5000);
        dialog.Show();
        Application.DoEvents();
        var table=dialog.Controls.OfType<ConnectionTable>().Single();
        require(table.Visible && table.Rows.Count==2 && table.Rows[0].Cells[0].Value?.ToString()=="files.example.org",
            "Active connections appear without paths or tokens");
        capture(dialog,"connections");
        second.Dispose();
        table.UpdateRows(ConnectionInfo.Snapshot(item));
        require(table.Rows.Count==1,"Connection table removes a closed stream");
        first.Dispose();
        table.UpdateRows(ConnectionInfo.Snapshot(item));
        require(table.Rows.Count==0,"Connection table clears when the file finishes");
        dialog.Close();
    }
}
#endif
