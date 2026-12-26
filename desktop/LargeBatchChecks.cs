#if DEBUG
using System.Net;
using System.Text.Json;

namespace Korvi;

static partial class Checks
{
    static async Task FitGirlSelectionTest(string root){
        var batch=Guid.NewGuid().ToString();
        const string title="Call of Duty: Modern Warfare (2019)";
        string[] languages=["brazilian","french","german","italian","japanese","korean","mexican","polish","russian","spanish"];
        var files=Enumerable.Range(1,145).Select(n=>$"Call_of_Duty_MW_2019_--_fitgirl-repacks.site_--_.part{n:000}.rar")
            .Append("fg-optional-chinese-and-arabic.bin")
            .Concat(languages.SelectMany(lang=>Enumerable.Range(1,lang is "korean" or "russian"?5:4).Select(n=>$"fg-optional-{lang}.part{n}.rar")))
            .Concat(Enumerable.Range(1,52).Select(n=>$"fg-optional-multiplayer-files.part{n:00}.rar"))
            .Append("fg-optional-bonus-content.bin")
            .Select((name,i)=>new Input(name,[$"https://host.test/dl/{i}"],Page:$"https://fuckingfast.co/test{i}#{name}"))
            .ToArray();
        var peer=new RetryPeer((_,_)=>new(HttpStatusCode.OK){Content=new ByteArrayContent("fake part"u8.ToArray())});
        using var app=new Manager(Path.Combine(root,"fg-selection-data"),Path.Combine(root,"fg-selection-files"),peer);
        void Submit(Input[] selection)=>Bridge.TestDispatch(app,JsonSerializer.SerializeToElement(
            new {type="add",batch,title,files=selection},Store.Json));
        try{
            Submit([..files,new Input("setup-non-campaign-files-only.exe",["https://host.test/dl/setup"])]);
            throw new Exception("The native bridge accepted a standalone executable");
        }catch(InvalidDataException e){
            using var reply=JsonDocument.Parse(Bridge.Rejected(e));
            Expect(reply.RootElement.GetProperty("reason").GetString()=="FileType" &&
                reply.RootElement.GetProperty("index").GetInt32()==242 && app.List().Length==0 && peer.Requests==0,
                "FitGirl file 242 is an executable and rejects the unfiltered batch before any request");
        }
        Submit(files);
        var rows=app.List();
        Expect(rows.Length==241 && rows.All(t=>t.Batch==batch && t.Title==title) &&
            rows.Select(app.Folder).Distinct().Count()==1 && rows.Zip(files).All(pair=>
                pair.First.Name==pair.Second.Name && pair.First.Sources.SequenceEqual(pair.Second.Sources) && pair.First.Page==pair.Second.Page),
            "FitGirl selection reaches one Manager batch with 145 game, 43 language, 52 multiplayer and one bonus file");
        // One scheduler tick suffices to prove a real transfer without writing hundreds of temporary files.
        app.Tick();await Wait(app);
        var progress=JsonSerializer.SerializeToElement(Bridge.TestDispatch(app,
            JsonSerializer.SerializeToElement(new{type="poll"})),Store.Json).GetProperty("progress");
        Expect(peer.Requests==app.Settings.FileSlots && progress.GetArrayLength()==1 &&
            progress[0].GetProperty("count").GetInt32()==241 && progress[0].GetProperty("finished").GetInt32()==peer.Requests &&
            progress[0].GetProperty("loaded").GetInt64()==9L*peer.Requests && progress[0].GetProperty("failed").GetInt32()==0,
            "Manager starts the 241-file group with injected offline responses and reports received bytes");
    }

    static async Task LargeBatchTests(string root){
        await FitGirlSelectionTest(root);
        var data=Path.Combine(root,"batch-data");
        var files=Path.Combine(root,"batch-files");
        var batch=Guid.NewGuid().ToString();
        var requests=Enumerable.Range(1,150).Select(n=>new Input($"Archive.part{n:000}.rar",
            [$"https://host.test/parts/{n}?key=secret"])).ToArray();
        var alerts=new List<string>();
        var peer=new RetryPeer((request,n)=>request.RequestUri!.AbsolutePath.EndsWith("/150")?
            new(HttpStatusCode.OK){Content=new ByteArrayContent("good data"u8.ToArray())}:new(HttpStatusCode.NotFound));
        using var app=new Manager(data,files,peer);
        app.Notify+=(title,_)=>alerts.Add(title);
        JsonElement Status()=>JsonSerializer.SerializeToElement(Bridge.TestDispatch(app,
            JsonSerializer.SerializeToElement(new{type="poll"})),Store.Json).GetProperty("progress")[0];
        void Submit(Input[] selection)=>Bridge.TestDispatch(app,JsonSerializer.SerializeToElement(
            new {type="add",batch,title="Archive",files=selection},Store.Json));
        void BadFile(Input bad,string key){
            var copy=requests.ToArray();copy[136]=bad;
            try{Submit(copy);throw new Exception("Invalid selection accepted");}
            catch(InvalidDataException e){
                using var response=JsonDocument.Parse(Bridge.Rejected(e));
                var entry=response.RootElement;
                Expect(entry.GetProperty("index").GetInt32()==137 && entry.GetProperty("reason").GetString()==key &&
                    entry.GetProperty("error").GetString()=="Rejected" && !entry.GetRawText().Contains("secret") &&
                    app.List().Length==0,$"Native {key} identifies file 137/150, with no partial import or URL exposure");
            }
        }
        BadFile(requests[136] with{Name=""},"FileName");
        BadFile(requests[136] with{Name="NUL.rar"},"FileName");
        BadFile(requests[136] with{Name="game.exe.zip"},"FileType");
        BadFile(requests[136] with{Name=requests[0].Name.ToUpperInvariant()},"Duplicate");
        BadFile(requests[136] with{Sources=[]},"MissingSource");
        BadFile(requests[136] with{Sources=["http://host.test/secret"]},"InvalidLink");
        BadFile(requests[136] with{Sources=["magnet:?dn=secret"],Torrent=true},"InvalidTorrent");

        var hour=DateTime.Now.Hour;
        app.Configure(new(){StartHour=(hour+2)%24,EndHour=(hour+4)%24});
        Submit(requests);Submit(requests);app.Tick();
        var pending=Status();
        Expect(pending.GetProperty("count").GetInt32()==150 && pending.GetProperty("issueCode").GetString()=="Schedule" &&
            peer.Requests==0,"Native schedule explains why all 150 files are queued without submitting twice");
        app.Configure(new(){Simultaneous=12});
        for(int round=0;round<14 && app.List().Any(t=>t.State=="Queued");round++){
            app.Tick();await Wait(app);
        }
        var stopped=Status();
        Expect(stopped.GetProperty("total").GetInt64()==0,"Unknown sizes never make a failed batch look 100% complete");
        Bridge.TestDispatch(app,JsonSerializer.SerializeToElement(new{type="pause",batch}));
        Expect(Status().GetProperty("failed").GetInt32()==149,"Pausing the batch preserves files already marked failed");
        Expect(peer.Requests==150 && stopped.GetProperty("finished").GetInt32()==1 &&
            stopped.GetProperty("failed").GetInt32()==149 && stopped.GetProperty("state").GetString()=="Failed",
            "149 unavailable files cannot prevent the last working file from completing");
        Expect(stopped.GetProperty("issueCode").GetString()=="Host" && stopped.GetProperty("issueIndex").GetInt32()==1 &&
            stopped.GetProperty("issueName").GetString()==requests[0].Name &&
            stopped.GetProperty("issue").GetString()!.Contains("404"),"Native progress names the first failed file and cause");
        Expect(alerts.Count==2 && alerts[0]=="Download started" && alerts[1].Contains("149 of 150"),
            "A 150-part batch emits one start and one issue summary without per-file notifications");
        app.Configure(new(){Notify=false,Simultaneous=12});
        app.ControlMany(app.List().Take(5),"retry");app.Tick();await Wait(app);
        Expect(alerts.Count==2,"Quiet batch retries respect the notification switch");
        var badTorrent=Path.Combine(root,"bad-metadata.torrent");
        File.WriteAllText(badTorrent,"<html>unavailable</html>");
        try{app.ImportTorrent(badTorrent);throw new Exception("Imported a web page");}
        catch(InvalidDataException e){Expect(ErrorAdvice.Code(e)=="InvalidTorrent" && ErrorAdvice.Explain(e).Contains(".torrent"),
            "A page saved as a torrent gets a specific explanation");}
        Expect(ErrorAdvice.Code(new InvalidDataException("Unsafe torrent path"))=="UnsafeTorrent" &&
            ErrorAdvice.Explain(new InvalidDataException("Unsafe tracker")).Contains("private network") &&
            ErrorAdvice.Explain(new InvalidDataException("Duplicate torrent member")).Contains("overwrite"),
            "Blocked torrent paths, trackers and duplicate members have distinct explanations");
    }
}
#endif
