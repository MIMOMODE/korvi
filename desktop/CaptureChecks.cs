#if DEBUG
using System.Net;
using System.Text.Json;
namespace Korvi;

static partial class Checks
{
    // Run the extension coordinator against the actual message framing and
    // Manager in an isolated process. The HTTP fixture never contacts a host.
    internal static async Task<int> CapturePipe(string root){
        var data=Enumerable.Range(0,262147).Select(i=>(byte)(i%239)).ToArray();
        var peer=new RetryPeer((r,_)=>new(HttpStatusCode.OK){Content=new ByteArrayContent(
            r.RequestUri!.AbsolutePath=="/login.pdf"?"<html>Sign in</html>"u8.ToArray():data)});
        using var m=new Manager(Path.Combine(root,"pipe-data"),Path.Combine(root,"pipe-downloads"),peer);
        using var input=Console.OpenStandardInput();
        using var output=Console.OpenStandardOutput();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try{
            while(true){
                using var json=JsonDocument.Parse(await Bridge.Read(input,timeout.Token));
                if(json.RootElement.GetProperty("type").GetString() is not ("capture" or "captureStatus" or
                    "captureCommit" or "captureAbort" or "poll"))return 4;
                var result=Bridge.TestDispatch(m,json.RootElement);
                m.Tick();
                await Bridge.Write(output,JsonSerializer.SerializeToUtf8Bytes(new{ok=true,result},Store.Json),timeout.Token);
            }
        }catch(EndOfStreamException){
            await Wait(m);
            return m.List().Length==1 && m.List().Single().State=="Complete" && peer.Requests==2?0:5;
        }
    }

    static async Task CaptureTests(string root){
        var payload=Enumerable.Range(0,12583).Select(i=>(byte)(i%239)).ToArray();
        string Id()=>Guid.NewGuid().ToString();
        var peer=new RetryPeer((request,_)=>{
            var path=request.RequestUri!.AbsolutePath;
            if(path=="/redirect.zip"){
                var hop=new HttpResponseMessage(HttpStatusCode.Redirect);
                hop.Headers.Location=new("https://127.0.0.1/secret.zip");return hop;
            }
            var reply=new HttpResponseMessage(path=="/accepted.zip"?HttpStatusCode.Accepted:HttpStatusCode.OK){Content=new ByteArrayContent(path switch{
                "/page.pdf"=>"<!doctype html><html>Sign in</html>"u8.ToArray(),
                "/bom.pdf"=>"\uFEFF<html>Sign in</html>"u8.ToArray(),
                "/wrong.pdf"=>"MZfake"u8.ToArray(),_=>payload
            })};
            if(path=="/mime.pdf")reply.Content.Headers.ContentType=new("Text/Html");
            if(path is "/named" or "/name.zip")
                reply.Content.Headers.ContentDisposition=new("attachment"){FileNameStar="named.pdf"};
            return reply;
        });
        var data=Path.Combine(root,"capture-data");
        var documents=Directory.CreateDirectory(Path.Combine(root,"capture-pdf")).FullName;
        var batch=Id();
        const string source="https://cdn.test/manual.pdf";
        using(var app=new Manager(data,root,peer)){
            app.Configure(new(){CategoryFolders=new(){{"Documents",documents}}});
            string Dispatch(object request)=>((CaptureReceipt)Bridge.TestDispatch(app,JsonSerializer.SerializeToElement(request))).State;
            async Task<string> Ready(string key){
                for(int i=0;i<250;i++){
                    var current=Dispatch(new{type="captureStatus",batch=key});
                    if(current!="pending")return current;
                    await Task.Delay(12);
                }
                throw new TimeoutException("Probe stalled");
            }
            var command=new{type="capture",batch,source,provisional=true,size=payload.Length};
            Expect(Dispatch(command)=="pending" && await Ready(batch)=="started" && app.List().Length==0 &&
                !Directory.EnumerateFileSystemEntries(documents).Any(),"Probe receives bytes without publishing or creating a file");
            Expect(Dispatch(command)=="started" && peer.Requests==1,"Provisional replay reuses its response");
            await Reject(()=>Task.Run(()=>app.Capture(new(batch,"https://cdn.test/wrong.zip",Provisional:true))),"A pending UUID cannot acknowledge a different object");
            var commit=new{type="captureCommit",batch};
            Expect(Dispatch(commit)=="committed" && Dispatch(commit)=="committed" &&
                Dispatch(new{type="captureAbort",batch})=="committed" && Dispatch(command)=="committed" &&
                app.List().Length==1,"Lost receipt, late abort and duplicate request keep one saved transfer");
            app.Tick();await Wait(app);
            var item=app.List().Single();
            Expect(item.State=="Complete" && peer.Requests==1 && item.DownloadRoot==documents &&
                File.ReadAllBytes(Path.Combine(app.Folder(item),item.Name)).SequenceEqual(payload),
                "Committed response is reused with exactly one prefix and the local category directory");
            await Reject(()=>Task.Run(()=>app.Capture(new(Id(),source))),"Repeated URL with a second request ID is rejected");
            await Reject(()=>Task.Run(()=>app.Capture(new(batch,"https://cdn.test/wrong.zip"))),"A committed UUID cannot acknowledge a different object");
            var aborted=Id();
            app.Capture(new(aborted,"https://cdn.test/other.zip",Provisional:true));
            Expect(await Ready(aborted)=="started" && app.CaptureStatus(aborted,"captureAbort").State=="aborted" &&
                app.CaptureStatus(aborted,"captureCommit").State=="missing" && app.List().Length==1,"Aborting a prepared request leaves the browser in charge");
            foreach(var name in new[]{"page.pdf","wrong.pdf","name.zip","redirect.zip","mismatch.zip","bom.pdf","mime.pdf","accepted.zip"}){
                var key=Id();
                app.Capture(new(key,"https://cdn.test/"+name,Provisional:true,Size:name=="mismatch.zip"?42:null));
                Expect(await Ready(key)=="missing" && app.List().Length==1,"Rejected browser takeover for "+name);
            }
            var info=await app.Suggest("https://cdn.test/named",default);
            Expect(info.Name=="named.pdf" && info.Size==payload.Length,"Header lookup prefers Content-Disposition and finds file length");
            foreach(var path in new[]{"no-name","movie.m3u8","movie.mpd"}){
                var req=new CaptureRequest(Id(),"https://cdn.test/"+path,Provisional:true);
                Expect(app.Capture(req).State=="aborted","Browser keeps an unconfirmed "+path);
            }
            CaptureRequest? review=null;
            app.ReviewCapture+=r=>review=r;
            foreach(var link in new[]{"watch.mpd","playlist.m3u8","missing"}){
                var key=Id();
                Expect(app.Capture(new(key,"https://cdn.test/"+link)).State=="review" &&
                    review?.Batch==key && app.CaptureStatus(key).State=="review","Explicit "+link+" routed to the appropriate review");
                app.EndReview(key);
                Expect(app.CaptureStatus(key).State=="missing","Closing review leaves no pending ticket");
            }
            int hour=DateTime.Now.Hour;
            app.Configure(app.Settings with{StartHour=(hour+5)%24,EndHour=(hour+6)%24});
            Expect(app.Capture(new(Id(),"https://cdn.test/auto.zip",Provisional:true)).State=="aborted",
                "Outside the schedule a browser download stays with the browser");
            Expect(app.Capture(new(Id(),"https://cdn.test/explicit.zip")).State=="committed" && app.List().Length==2,
                "Explicit context-menu action can queue a scheduled item");
            foreach(var link in new[]{"https://127.0.0.1/file.pdf","https://user:pass@cdn.test/a.pdf","https://cdn.test/x.zip|x.pdf","http://cdn.test/file.pdf"})
                await Reject(()=>Task.Run(()=>app.Capture(new(Id(),link))),"Refuse invalid capture URL");
            await Reject(()=>Task.Run(()=>app.Capture(new(Id(),"https://cdn.test/get","../secret.zip"))),"Refuse browser path traversal");
        }
        using(var reopened=new Manager(data,root,new RetryPeer((_,_)=>throw new Exception("Unexpected network access")))){
            Expect(reopened.CaptureStatus(batch).State=="committed" && reopened.Settings.CategoryFolders["Documents"]==documents,
                "Captured receipt and category survive a manager restart");
            var expected=reopened.List().Single(t=>t.Batch==batch).ExpectedFile;
            Expect(expected?.Length==payload.Length,"A captured file keeps its confirmed length across restart");
            using var changed=new HttpTransfers(()=>0,new RetryPeer((_,_)=>new(HttpStatusCode.OK){Content=new ByteArrayContent([1,2,3])}));
            await Reject(()=>changed.Fetch(new Transfer{Name="new.pdf",Sources=[source],ExpectedFile=expected},root,1,default),
                "A new connection rejects a changed file before writing");
            Expect(!File.Exists(Path.Combine(root,"new.pdf")),"Changed body is never published");
        }
        var txt=Path.Combine(root,"file-list.txt");
        File.WriteAllText(txt,"# group\nhttps://a.test/get | Notes.pdf\nhttps://b.test/notes.pdf\nhttps://a.test/get | again.pdf\nhttps://a.test/get2\nhttps://a.test/b.mpd\nhttps://a.test/b.torrent\nhttps://127.0.0.1/b.zip");
        var rows=ImportEntry.Parse(ImportEntry.Read(txt));
        Expect(rows.Select(r=>r.Problem).SequenceEqual([null,"Name in use","Repeated URL","Name needed","Use Media","Use Add download","Invalid link"]) &&
            rows[0].Line==2,"TXT identifies missing names, case collisions, duplicates, non-file links and private destinations");
        rows[1].Name="unique.pdf";rows[3].Name="track.opus";ImportEntry.Validate(rows);
        Expect(rows.Count(r=>r.Ready)==3 && FileCategories.For(rows[3].Name)=="Audio","User edits revalidate the list and file category");
        var lines=string.Join('\n',Enumerable.Range(1,3000).Select(i=>"https://cdn.test/file"+i+".zip"));
        Expect(ImportEntry.Parse(lines).All(r=>r.Ready),"3,000 distinct direct links are supported");
        await Reject(()=>Task.Run(()=>ImportEntry.Parse(lines+"\nhttps://a.test/file.zip")),"A list over 3,000 items is never silently truncated");
        File.WriteAllBytes(txt,[0xc0,0x80]);
        await Reject(()=>Task.Run(()=>ImportEntry.Read(txt)),"Reject invalid UTF-8 instead of changing filenames silently");
    }
}

sealed partial class Window
{
    void CheckLinkViews(Action<Control,string> capture,Action<bool,string> require,Checks.Peer peer){
        BeginInvoke(()=>{
            var f=Application.OpenForms.Cast<Form>().Single(x=>x.Text=="Import links");
            var grid=f.Controls.OfType<DataGridView>().Single();
            var valid=f.Controls.OfType<CheckBox>().Single();
            var add=f.Controls.OfType<ActionButton>().Single(x=>x.Text.StartsWith("Queue"));
            require(grid.Rows.Count==4 && !add.Enabled && valid.Visible,"Mixed import waits for explicit confirmation");
            valid.Checked=true;
            require(add.Enabled && add.Text=="Queue 2 files","Import only queues valid rows on explicit request");
            foreach(var l in f.Controls.OfType<Label>().Where(l=>l.Text==manager.Downloads))l.Text=@"D:\Downloads";
            capture(f,"import-links");f.CancelButton!.PerformClick();
        });
        ImportLinks("https://example.org/field-recording.wav\r\nhttps://example.org/notes.pdf\r\nhttps://example.org/notes.pdf\r\nhttps://example.org/download");
        BeginInvoke(()=>{
            var f=Application.OpenForms.Cast<Form>().Single(x=>x.Text=="Save video");
            require(!f.Controls.OfType<ActionButton>().Single(x=>x.Text=="Queue video").Enabled,"Cannot queue an uninspected manifest");
            capture(f,"save-video");f.CancelButton!.PerformClick();
        });
        require(!StreamPicker() && manager.List().Length==0,"Cancelled import and media dialogs leave the queue unchanged");

        var original=peer.Content;
        peer.Content="""
            #EXTM3U
            #EXT-X-MEDIA:TYPE=AUDIO,GROUP-ID="A",NAME="French",LANGUAGE="fr",URI="audio.m3u8"
            #EXT-X-MEDIA:TYPE=SUBTITLES,GROUP-ID="T",NAME="Arabic",LANGUAGE="ar",URI="subs.m3u8"
            #EXT-X-STREAM-INF:BANDWIDTH=780000,RESOLUTION=640x360,AUDIO="A"
            low.m3u8
            #EXT-X-STREAM-INF:BANDWIDTH=4200000,RESOLUTION=1920x1080,CODECS="avc1.640028,mp4a.40.2",AUDIO="A",SUBTITLES="T"
            high.m3u8
            """u8.ToArray();
        using var ready=new System.Windows.Forms.Timer{Interval=50};
        var deadline=DateTime.UtcNow.AddSeconds(5);
        ready.Tick+=(_,_)=>{
            var f=Application.OpenForms.Cast<Form>().Single(x=>x.Text=="Save video");
            ComboBox Menu(string name)=>f.Controls.OfType<ComboBox>().Single(c=>c.AccessibleName==name);
            var video=Menu("Video quality");var audio=Menu("Audio track");var subtitles=Menu("Subtitle track");
            if(video.Items.Count==0 && DateTime.UtcNow<deadline)return;
            ready.Stop();
            require(video.Items.Count==2 && video.Text.StartsWith("1080p") && audio.Items.Count==2 && subtitles.Items.Count==2,
                "Manifest inspection offers the highest quality and matching tracks first");
            subtitles.SelectedIndex=1;
            capture(f,"video-quality");
            video.SelectedIndex=1;
            require(!subtitles.Enabled && subtitles.Items.Count==1 && subtitles.SelectedIndex==0,
                "Changing quality clears a subtitle group absent from that rendition");
            f.CancelButton!.PerformClick();
        };
        ready.Start();
        try{require(!StreamPicker("https://media.example.org/Coastline.m3u8"),"Video quality test does not start a transfer");}
        finally{peer.Content=original;}
    }
}
#endif
