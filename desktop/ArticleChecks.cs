#if DEBUG
using MonoTorrent;
using MonoTorrent.Client;
using System.Net;
using System.Net.Sockets;

namespace Korvi;

static partial class Checks
{
    static async Task ArticleTests(string root,byte[] metadata){
        await KeeperTests(root);
        const string match="Resident Evil 4 (2023): Gold Edition – v1.5.0.0 + 26 DLCs";
        Expect(Torrents.FitGirlTitleMatches(match,"Resident Evil 4 (2023) [FitGirl Repack]"),"FitGirl release preserves the game year");
        Expect(!Torrents.FitGirlTitleMatches(match,"Resident Evil 4 [FitGirl Repack]") &&
            !Torrents.FitGirlTitleMatches(match,"Resident Evil 5 (2023) [FitGirl Repack]") &&
            !Torrents.FitGirlTitleMatches(match,"Resident Evil 4 (2023) [Unrelated]"),"Reject wrong FitGirl year, sequel or repack group");
        const string online="https://online-fix.me/games/demo/123-demo.html";
        const string dodi="https://dodi-repacks.site/123-demo/";
        const string index="https://uploads.online-fix.me:2053/torrents/Demo/demo.torrent";
        Input input=new("demo.torrent",[index],Torrent:true,AutomaticArticle:online);
        string Batch()=>Guid.NewGuid().ToString();
        Transfer Validate(Input job)=>Manager.Validate(job,Batch(),"Demo");
        Expect(Validate(input).AutomaticArticle==online,"Online-Fix torrent endpoint and article accepted");
        await Reject(()=>Task.Run(()=>Validate(input with{AutomaticArticle="https://wrong.test/demo/"})),"Foreign articles cannot auto-start torrents");
        await Reject(()=>Task.Run(()=>Validate(input with{Torrent=false})),"No automatic flag on non-torrent jobs");
        await Reject(()=>Task.Run(()=>Validate(input with{Sources=[index.Replace("2053","2054")]})),"Reject other directory ports");
        await Reject(()=>Task.Run(()=>Validate(input with{Sources=[index.Replace("/torrents/","/uploads/")]})),"Never use a fix folder as a torrent");
        await Reject(()=>Task.Run(()=>Validate(input with{Sources=[index.Replace("/Demo/","/Demo%2FSub/")]})),"Reject encoded torrent directory traversal");
        var torrent=Torrent.Load(metadata);
        await Reject(()=>Task.Run(()=>Torrents.CheckAutomaticContent(torrent,Validate(input with{
            Sources=[index.Replace("/Demo/","/Wrong/")]}))),"Reject a torrent for the wrong game");
        var hash=torrent.InfoHashes.V1OrV2.ToHex();
        var fit=new Input("Demo [FitGirl Repack].torrent",["magnet:?xt=urn:btih:"+hash],
            Torrent:true,InfoHash:hash,AutomaticArticle:"https://fitgirl-repacks.site/demo/");
        Expect(Validate(fit).InfoHash==hash,"FitGirl alternative uses the article info hash");
        await Reject(()=>Task.Run(()=>Validate(fit with{InfoHash=new string('f',40)})),"Refuse conflicting FitGirl magnet and hash");
        await Reject(()=>Task.Run(()=>Validate(fit with{Sources=[fit.Sources[0]+"&tr=https://untrusted.test"]})),"Refuse arbitrary FitGirl trackers");
        await Reject(()=>Task.Run(()=>Torrents.CheckAutomaticContent(torrent,Validate(fit))),"Reject unrelated torrent data");
        var catalog=new Input("demo.bin.torrent",["magnet:?xt=urn:btih:"+hash],
            Torrent:true,InfoHash:hash,AutomaticArticle:dodi,CatalogBytes:torrent.Size);
        var trusted=Validate(catalog);
        await Reject(()=>Task.Run(()=>Validate(catalog with{InfoHash=new string('0',40)})),"Catalog magnet and advertised hash must agree");
        await Reject(()=>Task.Run(()=>Validate(catalog with{AutomaticArticle=online})),"Catalog lookup limited to DODI");
        await Reject(()=>Task.Run(()=>Torrents.CatalogEnvelope(metadata,Validate(catalog with{CatalogBytes=555}),[])),"Reject mismatched catalog size");
        await Reject(()=>Task.Run(()=>Torrents.CatalogEnvelope(metadata,Validate(catalog with{Name="wrong.torrent"}),[])),"Reject mismatched catalog name");
        var envelope=Torrents.CatalogEnvelope(metadata,trusted,["udp://tracker.example:1337/announce"]);
        var clean=Torrent.Load(envelope);
        Expect(Torrents.Identity(clean,hash)==hash.ToLowerInvariant() && clean.AnnounceUrls.Count==1,"Catalog tracker replacement preserves torrent identity");
        var dd=System.Text.Encoding.Latin1.GetString(metadata).Replace("8:demo.bin","8:data1.dd");
        var dodiData=Torrent.Load(System.Text.Encoding.Latin1.GetBytes(dd));
        var testData=Validate(catalog with{CatalogBytes=null});
        testData.Title="data1";
        Torrents.CheckAutomaticContent(dodiData,testData);
        await Reject(()=>Task.Run(()=>Torrents.CheckAutomaticContent(dodiData,Validate(input))),"DODI data archives are not general Online-Fix payloads");
        await Reject(()=>Task.Run(()=>Torrents.CheckAutomaticContent(Torrent.Load(System.Text.Encoding.Latin1.GetBytes(
            dd.Replace("8:data1.dd","8:other.dd"))),testData)),"Unrelated DD file does not qualify as DODI data");
        var doi=Torrent.Load(System.Text.Encoding.Latin1.GetBytes(dd.Replace("8:data1.dd","9:data1.doi")));
        Torrents.CheckAutomaticContent(doi,testData);
        Expect(Torrents.DodiTitleMatches("987- Need For Speed: Carbon – Remastered [DODI Repack]","Need For Speed Carbon Remastered - [DODI Repack]"),"DODI preserves remastered subtitles");
        Expect(Torrents.DodiTitleMatches("398- Need for Speed: Rivals – Complete Edition (v1.4) [DODI Repack]","Need for Speed Rivals - [DODI Repack]"),"DODI host may omit a trailing edition label");
        foreach(var pair in new[]{("Watch Dogs 2","Watch Dogs"),("Watch Dogs","Watch Dogs 2"),("Game – Remastered","Game"),
            ("Game (v1.0) - Remastered","Game"),("Game (2026)","Game (2024)"),("Game - Part Two","Game - Part One"),("Game (v1.2)","Game (v1.3)"),
            ("Game – Gold Edition","Game – Deluxe Edition"),("Game (Build 10101)","Game (Build 10102)")})
            Expect(!Torrents.DodiTitleMatches(pair.Item1,pair.Item2+" [DODI Repack]"),"Reject DODI mismatch: "+pair.Item1+" / "+pair.Item2);
        Expect(SparseParts.IsDataFile("Demo.v1.03-OFME.part3.rar",1L<<32,true) &&
            SparseParts.IsDataFile("Demo.v1.03-OFME.rar",9<<20,true),"Online-Fix single and multipart data files can be sparse");
        Expect(!SparseParts.IsDataFile(@"Fix Repair\Demo-OFME.rar",1L<<32,true) &&
            !SparseParts.IsDataFile("Demo-OFME.rar",1024,true) &&
            !SparseParts.IsDataFile("Setup.exe",9<<20,true),"Small, nested and executable files are excluded from sparse preparation");
        Expect(SparseParts.IsDataFile("data1.doi",8<<20,false) &&
            !SparseParts.IsDataFile("data1.dd",9<<20,true) &&
            !SparseParts.IsDataFile("Demo-OFME.rar",9<<20,false),"Sparse data types stay specific to the source");
        var sparseDir=Path.Combine(root,"sparse");
        Directory.CreateDirectory(sparseDir);
        var part=Path.Combine(sparseDir,"data1.dd.!mt");
        if(new DriveInfo(Path.GetPathRoot(sparseDir)!).DriveFormat=="NTFS"){
            Expect(SparseParts.Prepare(sparseDir,part) && File.GetAttributes(part).HasFlag(FileAttributes.SparseFile),
                "New torrent data uses sparse allocation");
            using(var fs=File.OpenWrite(part)){fs.Position=8<<20;fs.WriteByte(42);}
            Expect(!SparseParts.Prepare(sparseDir,part) && new FileInfo(part).Length==(8<<20)+1,
                "A resumed partial is never truncated");
        }
        Expect(!SparseParts.Prepare(sparseDir,Path.Combine(root,"foreign.dd.!mt")) &&
            !SparseParts.Prepare(sparseDir,Path.Combine(sparseDir,"Setup.exe")),"Sparse preparation stays in the torrent folder");
        var selection=new RepackSelection(4L<<30,10L<<30,["english.doi","french.doi","bonus.doi"]);
        selection.Validate(6L<<30);
        (string Path,long Length)[] selectiveFiles=[("data1.doi",(3L<<30)-1024),("Setup.exe",1024),
            ("English.doi",1L<<30),("French.doi",1L<<30),("Bonus.doi",512)];
        selection.Check(selectiveFiles);
        Expect(true,"Selective article matches mandatory files and one language");
        await Reject(()=>Task.Run(()=>selection.Validate(null)),"Selective sizes need a catalog identity");
        await Reject(()=>Task.Run(()=>selection.Check(selectiveFiles.SkipLast(1))),"Reject missing advertised pack");
        await Reject(()=>Task.Run(()=>selection.Check(selectiveFiles.Append(("Patch.exe",2048L)))),"Reject unlisted payload");
        await Reject(()=>Task.Run(()=>(selection with {MinimumBytes=3L<<30}).Check(selectiveFiles)),"Reject wrong selective minimum");
        var host=Path.Combine(root,"article-seed");
        Directory.CreateDirectory(host);
        File.WriteAllBytes(Path.Combine(host,"demo.bin"),"test"u8.ToArray());
        int port;
        using(var probe=new TcpListener(IPAddress.Loopback,0)){
            probe.Start();
            port=((IPEndPoint)probe.LocalEndpoint).Port;
        }
        using var seedEngine=new ClientEngine(Torrents.OfflineSettings(Path.Combine(root,"seed-cache"),port));
        var seed=await seedEngine.AddAsync(torrent,host);
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(45));
            await seed.StartAsync();
            while(seed.State!=TorrentState.Seeding)await Task.Delay(40,timeout.Token);
            Torrents.LocalSeed=new PeerInfo(new Uri($"ipv4://127.0.0.1:{port}"));
            await OnlineTests(root,seedEngine,timeout.Token);
            await SplitRarTests(root,seedEngine,timeout.Token);
            using(var pending=new Manager(Path.Combine(root,"pending-handoff"),root,new Peer{Content=metadata})){
                var urlInput=new Input("demo.bin.torrent",["https://mirror.test/demo.bin.torrent"],Torrent:true);
                pending.Add(Batch(),"Demo",[urlInput]);
                pending.Tick();
                await Wait(pending);
                var before=pending.List().Single();
                Expect(before.State=="Review" && before.Bytes==0 && before.Hash!=null,"Manual URL fixture pending with verified metadata");
                await Reject(()=>Task.Run(()=>pending.Add(Batch(),"Demo",[catalog with{CatalogBytes=123}])),
                    "Wrong size cannot take over pending transfer");
                Expect(pending.List().Single()==before && before.State=="Review","Failed match leaves pending entry intact");
                var newBatch=Batch();
                pending.Add(newBatch,"Demo",[catalog]);
                pending.Add(newBatch,"Demo",[catalog]);
                var next=pending.List().Single();
                Expect(next.Id==before.Id && next.Batch==newBatch && next.State=="Queued" &&
                    pending.Folder(next)==pending.Folder(before),"Automatic handoff reuses one pending row and its destination");
                pending.Tick();
                await Wait(pending);
                Expect(next.State=="Complete" && next.Bytes==4 && next.ReviewedHash==before.Hash,
                    "Pending URL resumed automatically through the catalog and received verified data");
            }
            foreach(var job in new[]{input,input with{AutomaticArticle=dodi,Sources=["https://mirror.test/demo.torrent"]},catalog}){
                var label=job==input?"Online-Fix":job==catalog?"Catalog magnet":"DODI";
                var db=Path.Combine(root,"automatic-"+label);
                using var app=new Manager(db,root,new Peer{Content=metadata});
                if(label=="DODI"){
                    using var message=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"handoff.json")));
                    Bridge.TestDispatch(app,message.RootElement);
                    Bridge.TestDispatch(app,message.RootElement);
                    var transfer=app.List().Single();
                    Expect(transfer.AutomaticArticle==dodi && transfer.Sources.SequenceEqual(job.Sources),
                        "The extension's native handoff queues one real torrent URL even after duplicate delivery");
                }else app.Add(Batch(),"Demo",[job]);
                var item=app.List().Single();
                app.Tick();
                try{
                    await Wait(app);
                    if(item.State!="Complete")throw new Exception(label+" stopped at "+item.State+" "+item.Detail);
                    Expect(item.ReviewedHash==Torrents.Identity(torrent,null) && item.Bytes==4,label+" auto-started a verified torrent without a review step");
                    var final=Path.Combine(app.Folder(item),item.TorrentDirectory,"demo.bin");
                    Expect(File.ReadAllText(final)=="test" && File.Exists(final+":Zone.Identifier"),label+" downloaded all bytes from a real loopback peer and marked the file");
                }finally{
                    if(item.Busy){app.Control(item.Id,"cancel");await Wait(app);}
                }
            }
            var browserRoot=Path.Combine(root,"browser-fixtures");
            Directory.CreateDirectory(browserRoot);
            var original=Path.Combine(browserRoot,"demo.torrent");
            File.WriteAllBytes(original,metadata);
            using var payload=System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(root,"handoff.json.attachment")));
            var request=System.Text.Json.JsonSerializer.Deserialize<BrowserTorrent>(payload.RootElement,Store.Json)!;
            File.SetLastWriteTimeUtc(original,DateTimeOffset.FromUnixTimeMilliseconds(request.Finished).UtcDateTime);
            var browserDb=Path.Combine(root,"browser-torrent-data");
            using(var browser=new Manager(browserDb,root,new Peer())){
                await Reject(()=>Task.Run(()=>browser.AddBrowserTorrent(request with{Name=@"..\demo.torrent"})),"Reject browser paths");
                await Reject(()=>Task.Run(()=>browser.AddBrowserTorrent(request with{Size=1})),"Reject changed browser attachment size");
                await Reject(()=>Task.Run(()=>browser.AddBrowserTorrent(request with{Finished=request.Finished-60000})),"Reject stale browser attachment");
                await Reject(()=>Task.Run(()=>browser.AddBrowserTorrent(request with{Article="https://unrelated.test/demo/"})),"Reject unrecognized article");
                await Reject(()=>Task.Run(()=>browser.AddBrowserTorrent(request with{Title="Unrelated",Article="https://dodi-repacks.site/unrelated/"})),"Reject different game in browser torrent");
                Expect(browser.List().Length==0,"Mismatched attachments leave the manager queue unchanged");
                Bridge.TestDispatch(browser,payload.RootElement);
                Bridge.TestDispatch(browser,payload.RootElement);
                var saved=browser.List().Single();
                Expect(saved.Sources.Length==0 && saved.InfoHash==Torrents.Identity(torrent,null),"One browser attachment accepted and cached without a signed URL");
            }
            using(var reopened=new Manager(browserDb,root,new Peer())){
                var saved=reopened.List().Single();
                reopened.Tick();
                await Wait(reopened);
                Expect(saved.State=="Complete" && saved.Bytes==4,"Browser attachment resumed from metadata and downloaded from a local peer without review");
                Expect(File.ReadAllBytes(original).SequenceEqual(metadata),"Original browser torrent preserved");
            }
            // The seed and client share one piece. Even the bytes overlapping
            // the last file must never create a web shortcut in Downloads.
            var prefix="d4:infod5:filesld6:lengthi4e4:pathl8:data1.ddeed6:lengthi4e4:pathl9:Setup.exeeed6:lengthi1e4:pathl9:extra.urleee4:name18:Demo [DODI Repack]12:piece lengthi16384e6:pieces20:";
            var sample=System.Text.Encoding.ASCII.GetBytes(prefix)
                .Concat(System.Security.Cryptography.SHA1.HashData("teststubx"u8)).Concat("ee"u8.ToArray()).ToArray();
            var legacy=Torrent.Load(sample);
            await Reject(()=>Task.Run(()=>Torrents.Identity(legacy,null)),"Shortcuts are rejected for ordinary torrents");
            var legacyHash=legacy.InfoHashes.V1OrV2.ToHex().ToLowerInvariant();
            var oldPack=catalog with{Name=legacy.Name+".torrent",Sources=["magnet:?xt=urn:btih:"+legacyHash],
                InfoHash=legacyHash,CatalogBytes=legacy.Size};
            var source=Path.Combine(host,legacy.Name);
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source,"data1.dd"),"test");
            File.WriteAllText(Path.Combine(source,"Setup.exe"),"stub");
            File.WriteAllText(Path.Combine(source,"extra.url"),"x");
            var sampleSeed=await seedEngine.AddAsync(legacy,host);
            await sampleSeed.StartAsync();
            try{
                while(sampleSeed.State!=TorrentState.Seeding)await Task.Delay(40,timeout.Token);
                using var client=new Manager(Path.Combine(root,"legacy-db"),root,new Peer{Content=sample});
                client.Add(Batch(),"Demo [DODI Repack]",[oldPack]);
                var item=client.List().Single();
                client.Tick();
                await Wait(client);
                if(item.State!="Complete")throw new Exception("Isolation test stopped at "+item.State+" "+item.Detail);
                var files=Directory.GetFiles(client.Folder(item),"*",SearchOption.AllDirectories);
                Expect(files.Length==2 && files.All(f=>!f.Contains(".url",StringComparison.OrdinalIgnoreCase)) &&
                    item.TorrentSummary?.Contains("Web shortcut excluded")==true &&
                    File.ReadAllText(files.Single(f=>f.EndsWith("Setup.exe")))=="stub" &&
                    File.ReadAllText(files.Single(f=>f.EndsWith("data1.dd")))=="test","Overlapping shortcut excluded before writing game files");
            }finally{
                await sampleSeed.StopAsync(TimeSpan.FromSeconds(1));
                await seedEngine.RemoveAsync(sampleSeed);
            }
        }finally{
            Torrents.LocalSeed=null;
            await seed.StopAsync(TimeSpan.FromSeconds(1));
            await seedEngine.RemoveAsync(seed);
        }
    }
}
#endif
