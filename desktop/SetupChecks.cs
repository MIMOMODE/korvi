#if DEBUG
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Korvi;

static partial class Checks
{
    // Called on the Windows Forms test thread, with a fixture root and a fake browser.
    internal static void VerifyReloadWindow(string parent,Action<Control,string> capture,Action<bool,string> require){
        VerifyMediaWindow(capture,require);
        var sample=Path.Combine(parent,"setup-picker");
        var custom=Path.Combine(parent,"chosen downloads");
        var db=Path.Combine(sample,"data","library.v2");
        Directory.CreateDirectory(Path.GetDirectoryName(db)!);
        Store.Save(db,new Library{Settings=new Options{DownloadRoot=custom}});
        var original=File.ReadAllBytes(db);
        int picks=0;
        using(var edit=new SetupWindow(sample,_=>throw new Exception("Unexpected install"),
            (_,_)=>Task.FromResult(false),chooseFolder:current=>{
                if(++picks==1)return null;
                return Path.Combine(parent,"new location");
            }){StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)}){
            edit.Shown+=(_,_)=>edit.BeginInvoke(()=>{
                ActionButton Button(string text)=>edit.Controls.OfType<ActionButton>().Single(b=>b.Text==text);
                var label=edit.Controls.OfType<Label>().Single(l=>l.AccessibleName=="Download location");
                require(label.Visible && label.Text==custom && edit.DownloadChange==null,"Setup shows the saved folder");
                Button("Choose").PerformClick();
                require(picks==1 && edit.DownloadChange==null,"Cancelling the picker preserves the current folder");
                Button("Choose").PerformClick();
                edit.Controls.OfType<ComboBox>().Single().SelectedItem=SetupBrowser.Zen;
                require(edit.DownloadChange==Path.Combine(parent,"new location") && label.Text==edit.DownloadChange,
                    "Switching browsers keeps the chosen folder");
                Button("Default").PerformClick();
                require(edit.DownloadChange==SetupPackage.DefaultDownloads && !Button("Default").Enabled,
                    "Default resets the location on an existing installation");
                Button("Cancel").PerformClick();
            });
            edit.ShowDialog();
            require(File.ReadAllBytes(db).SequenceEqual(original),"Cancelling setup preserves the original queue");
        }
        var root=Path.Combine(parent,"reload");
        string source=Path.Combine(parent,"reload-fixture.bin");
        File.WriteAllText(source,"non-executable fixture");
        foreach(var target in new[]{SetupBrowser.Zen,SetupBrowser.Firefox}){
            SetupPackage.InstallInto(root,source,()=>{},target);
            string manifest=target.Selection(root);
            var stamp=File.GetLastWriteTimeUtc(manifest);
            int installs=0,opens=0;
            using var window=new SetupWindow(root,_=>installs++,(b,_)=>{
                require(b==target,"Reload opened the wrong browser");
                opens++;return Task.FromResult(true);
            },target,(_,_)=>throw new Exception("Reload must not download media tools")){
                StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)};
            window.Shown+=(_,_)=>window.BeginInvoke(()=>{
                require(installs==0 && opens==1 && window.Installed,"Reload uses saved files without reinstalling");
                require(!window.Controls.OfType<ComboBox>().Single().Visible &&
                    window.Controls.OfType<TextBox>().Single().Text==manifest &&
                    window.Controls.OfType<ActionButton>().Any(b=>b.Visible && b.Text=="Open Manager") &&
                    window.Controls.OfType<ActionButton>().Any(b=>b.Visible && b.Text=="Copy path"),
                    "The reload shortcut opens the correct guide and offers the manager");
                require(File.GetLastWriteTimeUtc(manifest)==stamp,"Reload must not overwrite the temporary extension");
                capture(window,"reload-"+target.ToString().ToLowerInvariant());
                window.Close();
            });
            window.ShowDialog();
        }
        File.Delete(SetupBrowser.Zen.Selection(root));
        using var missing=new SetupWindow(root,_=>throw new Exception("Unexpected repair"),
            (_,_)=>throw new Exception("Browser opened with missing files"),SetupBrowser.Zen){
            StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)};
        missing.Shown+=(_,_)=>missing.BeginInvoke(()=>{
            var picker=missing.Controls.OfType<ComboBox>().Single();
            require(!missing.Installed && picker.Visible && picker.SelectedItem is SetupBrowser.Zen,
                "Missing manifest offers repair in the correct browser without reinstalling automatically");
            missing.Close();
        });
        missing.ShowDialog();
    }

    static async Task CheckSetupDownloads(string parent,string source){
        string root=Path.Combine(parent,"custom setup"),db=Path.Combine(root,"data","library.v2");
        string first=Path.Combine(parent,"game files é"),second=Path.Combine(parent,"new files");
        Expect(SetupPackage.DownloadLocation(root)==SetupPackage.DefaultDownloads && !File.Exists(db),
            "Setup previews the default location without creating a library");
        SetupPackage.InstallInto(root,source,()=>{},downloads:first+Path.DirectorySeparatorChar);
        Expect(Directory.Exists(first) && SetupPackage.DownloadLocation(root)==first,
            "First installation saves a writable, normalized download location");
        var library=Store.Load(db);
        library.Settings.Mode=DownloadMode.Gaming;
        var partial=new Transfer{Name="sample.bin",Title="Sample",FolderName="Sample",
            DownloadRoot=first,State="Paused",Bytes=4,PartCount=1,Size=10};
        library.Items.Add(partial);
        Directory.CreateDirectory(Path.Combine(first,"Sample"));
        string part=Path.Combine(first,"Sample",".fg-"+partial.Id+".0");
        File.WriteAllText(part,"data");
        Store.Save(db,library);
        var before=File.ReadAllBytes(db);
        SetupPackage.InstallInto(root,source,()=>{},SetupBrowser.Firefox);
        Expect(File.ReadAllBytes(db).SequenceEqual(before),"Adding a browser leaves saved download settings untouched");
        await Reject(()=>Task.Run(()=>SetupPackage.InstallInto(root,source,()=>{},downloads:source)),
            "Setup refuses a file as the download destination");
        await Reject(()=>Task.Run(()=>SetupPackage.InstallInto(root,source,()=>throw new IOException("failed"),downloads:second)),
            "Setup reports registration failure when also changing the download location");
        Expect(File.ReadAllBytes(db).SequenceEqual(before),"Failed setup restores the encrypted library byte for byte");
        SetupPackage.InstallInto(root,source,()=>{},downloads:second);
        using(var manager=new Manager(Path.GetDirectoryName(db)!,SetupPackage.DefaultDownloads,new Peer())){
            var job=manager.List().Single();
            Expect(manager.Downloads==second && manager.Settings.Mode==DownloadMode.Gaming &&
                job.State=="Paused" && job.Bytes==4 && manager.Folder(job)==Path.Combine(first,"Sample") &&
                File.ReadAllText(part)=="data","Changing the setup folder keeps existing settings, partial data and transfer paths");
        }
        string pipe="Korvi.setup-check."+Guid.NewGuid().ToString("N");
        using(var running=new Mutex(false,@"Local\"+pipe)){
            await Reject(()=>Task.Run(()=>{using var blocked=SetupPackage.LockManager(pipe);}),
                "Folder changes require exclusive access to the Manager library");
        }
        using var accepted=SetupPackage.LockManager(pipe);
    }

    static async Task CheckSetup(string parent){
        var root=Path.Combine(parent,"Korvi setup é & tests","Korvi");
        var source=Path.Combine(parent,"Korvi-Manager-v1.3.1-setup (2).exe");
        var folder=Path.Combine(root,"extension");
        var manifest=Path.Combine(folder,"manifest.json");
        var exe=Path.Combine(root,"bin","Korvi.Manager.exe");
        var native=Path.Combine(root,"bin","native.json");
        var saved=Path.Combine(root,"data","library.v2");
        var marker=Path.Combine(folder,"user.txt");
        File.WriteAllText(source,"manager fixture");
        await CheckSetupDownloads(parent,source);
        Expect(SetupPackage.IsInstaller(source) && SetupPackage.IsInstaller("Korvi-Manager-v1.3.1-setup.exe") &&
            SetupPackage.IsInstaller("Korvi-Manager-v1.3-setup.exe") && SetupPackage.IsInstaller("Korvi-Manager-v1.2-setup.exe") &&
            !SetupPackage.IsInstaller("Korvi.Manager.exe") && !SetupPackage.IsInstaller("other-setup.exe.txt"),"Installer detects duplicate download filenames");
        int registrations=0;
        SetupPackage.InstallInto(root,source,()=>registrations++);
        Expect(registrations==1 && File.ReadAllText(exe)=="manager fixture","Single EXE installs the manager and registers the host");
        using(var json=JsonDocument.Parse(File.ReadAllBytes(native))){
            var bridge=json.RootElement;
            Expect(bridge.GetProperty("path").GetString()==exe && bridge.GetProperty("name").GetString()==Bridge.Host &&
                bridge.GetProperty("allowed_origins")[0].GetString()==Bridge.Origin,"Installed native manifest targets the installed manager and the pinned extension");
        }
        using(var catalog=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder,"release-files.json")))){
            var files=catalog.RootElement.GetProperty("files").EnumerateObject().ToArray();
            Expect(files.Length>20 && files.All(p=>Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(folder,p.Name))))
                .Equals(p.Value.GetString(),StringComparison.OrdinalIgnoreCase)),"All installed extension files match the embedded catalog");
        }
        var html=File.ReadAllText(Path.Combine(root,SetupBrowser.Chrome.Guide()));
        Expect(html.Contains("&amp;") && html.Contains("Load unpacked") && html.Contains(SetupBrowser.Chrome.Address()) &&
            File.Exists(Path.Combine(root,"LIS-MOI.txt")) && File.Exists(Path.Combine(root,"notices","dotnet.txt")),"Setup includes escaped offline instructions, guides and notices");
        string address="file:///C:/Korvi/Chrome%20setup.html#abc";
        Expect(BrowserSetup.SameAddress("C:/Korvi/Chrome%20setup.html#abc",address) &&
            BrowserSetup.SameAddress("file:///C:/Korvi/Chrome setup.html#abc",address) &&
            !BrowserSetup.SameAddress("C:/Korvi/Chrome%20setup.html#def",address) &&
            !BrowserSetup.SameAddress("https://example.org",address),"Chrome navigation requires the unique setup page URL");

        var ffRoot=Path.Combine(parent,"Firefox install");
        SetupPackage.InstallInto(ffRoot,source,()=>{},SetupBrowser.Firefox);
        string fx=SetupBrowser.Firefox.Selection(ffRoot);
        using(var config=JsonDocument.Parse(File.ReadAllBytes(fx))){
            var m=config.RootElement;
            Expect(m.GetProperty("browser_specific_settings").GetProperty("gecko").GetProperty("id").GetString()==Bridge.FirefoxId &&
                m.GetProperty("background").GetProperty("scripts")[0].GetString()=="src/launch.js" &&
                !m.GetProperty("background").TryGetProperty("service_worker",out _) && !m.TryGetProperty("key",out _),"Firefox event page, version and pinned ID");
        }
        Expect(!File.Exists(Path.Combine(ffRoot,"extension","manifest.json")) && !File.Exists(Path.Combine(ffRoot,"bin","native.json")),
            "Firefox install skips the Chromium files");
        using(var config=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(ffRoot,"bin",Bridge.FirefoxManifest)))){
            var m=config.RootElement;
            Expect(m.GetProperty("allowed_extensions")[0].GetString()==Bridge.FirefoxId &&
                m.GetProperty("path").GetString()==Path.Combine(ffRoot,"bin","Korvi.Manager.exe") &&
                !m.TryGetProperty("allowed_origins",out _),"Firefox native manifest allows only Korvi");
        }
        string hostPath=Path.Combine(Bridge.Root,"bin",Bridge.FirefoxManifest);
        Expect(Bridge.IsFirefoxHost([hostPath,Bridge.FirefoxId]) &&
            !Bridge.IsFirefoxHost([hostPath,"other@example.com"]) && !Bridge.IsFirefoxHost([fx,Bridge.FirefoxId]) &&
            !Bridge.IsFirefoxHost([hostPath]),"Reject foreign Firefox host arguments");
        var firefoxHelp=File.ReadAllText(Path.Combine(ffRoot,SetupBrowser.Firefox.Guide()));
        Expect(firefoxHelp.Contains("Load Temporary Add-on") && firefoxHelp.Contains("manifest.json") &&
            firefoxHelp.Contains("about:debugging#/runtime/this-firefox") && firefoxHelp.Contains("restart"),"Firefox help identifies a temporary add-on");
        var prev=File.ReadAllBytes(fx);
        SetupPackage.InstallInto(ffRoot,source,()=>{},SetupBrowser.Opera);
        string operaPath=SetupBrowser.Opera.Selection(ffRoot);
        Expect(Directory.Exists(operaPath) && File.Exists(Path.Combine(operaPath,"manifest.json")) &&
            File.ReadAllBytes(fx).AsSpan().SequenceEqual(prev),"Opera and Firefox have separate folders");
        var operaHelp=File.ReadAllText(Path.Combine(ffRoot,SetupBrowser.Opera.Guide()));
        Expect(operaHelp.Contains("opera://extensions/") && operaHelp.Contains("Load unpacked") &&
            !operaHelp.Contains("Ctrl+Shift+E") && !operaHelp.Contains("chrome://"),"Opera guide explains the address fallback without requiring a shortcut");
        string operaExe=Path.Combine(parent,"Opera GX","opera.exe");
        var launches=new List<System.Diagnostics.ProcessStartInfo>();
        Expect(!await BrowserSetup.Launch(SetupBrowser.Opera,root,operaExe,default,info=>{
            launches.Add(info);return false;
        }),"Missing Opera process leaves manual instructions available");
        var info=launches.Single();
        var guideUrl=new Uri(info.ArgumentList.Last());
        Expect(info.FileName==operaExe && !info.UseShellExecute && info.ArgumentList.Count==2 &&
            info.ArgumentList[0]=="--new-window" && guideUrl.IsFile && Guid.TryParseExact(guideUrl.Fragment[1..],"N",out _) &&
            guideUrl.LocalPath==Path.Combine(root,"Opera setup.html"),"Start Opera GX in its own window with a unique local URL");
        using var closed=new CancellationTokenSource();
        await Reject(()=>BrowserSetup.Launch(SetupBrowser.Opera,root,operaExe,closed.Token,info=>{
            launches.Add(info);closed.Cancel();return true;
        }),"Closing the installer during Opera startup stops navigation");
        var retryUrl=launches.Last().ArgumentList.Last();
        Expect(BrowserSetup.SameAddress(Uri.UnescapeDataString(retryUrl),retryUrl) &&
            !BrowserSetup.SameAddress(guideUrl.AbsoluteUri,retryUrl) &&
            !BrowserSetup.SameAddress(retryUrl+"x",retryUrl),"Never navigate a previous or edited Opera guide");
        foreach(var browser in new[]{SetupBrowser.Opera,SetupBrowser.Brave,SetupBrowser.Chrome}){
            Expect(browser.IsExtensionsAddress(browser.Address()) && browser.IsExtensionsAddress(browser.Address()[..^1]) &&
                browser.IsExtensionsAddress("chrome://extensions/") && browser.IsExtensionsAddress("chrome://extensions"),
                $"Recognize {browser} Extensions with either display format");
            Expect(!browser.IsExtensionsAddress(null) && !browser.IsExtensionsAddress(retryUrl) &&
                !browser.IsExtensionsAddress("https://extensions/") &&
                !browser.IsExtensionsAddress(browser.Address()[..^1]+".example.org/") &&
                !browser.IsExtensionsAddress("chrome://extensions/other"),$"Reject unrelated {browser} tabs");
        }
        Expect(!SetupBrowser.Brave.IsExtensionsAddress("opera://extensions/") &&
            !SetupBrowser.Zen.IsExtensionsAddress("chrome://extensions/"),"Do not mix browser addresses");
        await Reject(()=>BrowserSetup.Launch(SetupBrowser.Opera,root,operaExe,new CancellationToken(true),
            info=>{launches.Add(info);return true;}),"Cancelled setup prevents opening Opera");
        Expect(launches.Count==2,"Cancelled launch created no additional browser window");
        const string recovery="Reopen the installer.";
        Expect(Program.ErrorText(new Exception(" \t"),recovery).Contains(recovery) &&
            Program.ErrorText(new Exception("\0"),recovery).Contains("0x") &&
            Program.ErrorText(new IOException("Check the folder"),recovery)=="Check the folder",
            "Empty errors have a readable fallback and a diagnostic code");
        Expect(Bridge.Registrations(SetupBrowser.Opera).SequenceEqual([@"Software\Google\Chrome"]) &&
            Bridge.Registrations(SetupBrowser.Firefox).SequenceEqual([@"Software\Mozilla"]),"Browser-specific native registration");
        SetupPackage.InstallInto(ffRoot,source,()=>{},SetupBrowser.Firefox);
        Expect(File.Exists(Path.Combine(operaPath,"manifest.json")) && File.Exists(Path.Combine(ffRoot,"bin","native.json")) &&
            File.Exists(fx),"Returning to Firefox preserves Chromium setup");

        // A clean installation must use exactly one family. Switching families must
        // preserve both manifests and keep the same manager and add-on identities.
        foreach(var target in new[]{SetupBrowser.Brave,SetupBrowser.Zen}){
            bool zen=target==SetupBrowser.Zen;
            var fresh=Path.Combine(parent,target+" fresh & local");
            int calls=0;
            SetupPackage.InstallInto(fresh,source,()=>calls++,target);
            string selected=target.Selection(fresh);
            string expected=zen?Path.Combine(fresh,"firefox","manifest.json"):Path.Combine(fresh,"extension");
            string nativeFile=Path.Combine(fresh,"bin",zen?Bridge.FirefoxManifest:"native.json");
            string other=zen?"extension":"firefox";
            Expect(calls==1 && selected==expected && File.Exists(nativeFile) &&
                !Directory.Exists(Path.Combine(fresh,other)) &&
                !File.Exists(Path.Combine(fresh,"bin",zen?"native.json":Bridge.FirefoxManifest)),
                $"{target} installs only the correct browser family");
            string browserManifest=zen?selected:Path.Combine(selected,"manifest.json");
            Expect(File.ReadAllBytes(browserManifest).AsSpan().SequenceEqual(File.ReadAllBytes(zen?fx:manifest)),
                $"{target} uses the pinned extension with the correct background script");
            using var config=JsonDocument.Parse(File.ReadAllBytes(nativeFile));
            var host=config.RootElement;
            var allowed=host.GetProperty(zen?"allowed_extensions":"allowed_origins");
            Expect(allowed.GetArrayLength()==1 && allowed[0].GetString()==(zen?Bridge.FirefoxId:Bridge.Origin) &&
                !host.TryGetProperty(zen?"allowed_origins":"allowed_extensions",out _) &&
                host.GetProperty("path").GetString()==Path.Combine(fresh,"bin","Korvi.Manager.exe") &&
                Bridge.Registrations(target).SequenceEqual([zen?@"Software\Mozilla":@"Software\Google\Chrome"]),
                $"{target} native manifest pins only Korvi and uses the correct Windows registration");
            string guide=File.ReadAllText(Path.Combine(fresh,target.Guide()));
            Expect(guide.Contains("Add Korvi to "+target) && guide.Contains(zen?"about:debugging#/runtime/this-firefox":"brave://extensions/") &&
                guide.Contains(zen?"Load Temporary Add-on":"Load unpacked") && guide.Contains("manifest.json")==zen &&
                guide.Contains(System.Net.WebUtility.HtmlEncode(selected)) && guide.Contains("restart")==zen,
                $"{target} guide explains the correct page, path and lifetime");
            string program=Path.Combine(parent,zen?"zen.exe":"brave.exe");
            var attempts=new List<System.Diagnostics.ProcessStartInfo>();
            Expect(!await BrowserSetup.Launch(target,fresh,program,default,psi=>{attempts.Add(psi);return false;}),
                $"{target} launch failure leaves manual setup available");
            var start=attempts.Single();
            Expect(start.FileName==program && !start.UseShellExecute && start.ArgumentList.Count==2 &&
                start.ArgumentList[0]==(zen?"-new-window":"--new-window"),$"{target} opens only its own executable");
            if(zen){
                Expect(start.ArgumentList[1]=="about:debugging#/runtime/this-firefox" &&
                    await BrowserSetup.Launch(target,fresh,program,default,_=>true),"Zen opens the temporary add-on page directly");
            }else{
                var guideUri=new Uri(start.ArgumentList[1]);
                Expect(guideUri.IsFile && guideUri.LocalPath==Path.Combine(fresh,"Brave setup.html") &&
                    Guid.TryParseExact(guideUri.Fragment[1..],"N",out _),"Brave starts with a unique local guide URL");
            }
            await Reject(()=>BrowserSetup.Launch(target,fresh,program,new CancellationToken(true),
                psi=>{attempts.Add(psi);return true;}),$"Cancel {target} launch before creating a window");
            Expect(attempts.Count==1,$"Cancelled {target} launch does not start a process");
            var same=zen?SetupBrowser.Firefox:SetupBrowser.Chrome;
            var alternate=zen?SetupBrowser.Brave:SetupBrowser.Zen;
            SetupPackage.InstallInto(fresh,source,()=>{},same);
            SetupPackage.InstallInto(fresh,source,()=>{},alternate);
            SetupPackage.InstallInto(fresh,source,()=>{},target);
            Expect(target.Selection(fresh)==same.Selection(fresh) &&
                File.Exists(Path.Combine(fresh,other,"manifest.json")) &&
                File.Exists(Path.Combine(fresh,"bin",zen?"native.json":Bridge.FirefoxManifest)) &&
                File.Exists(nativeFile) && File.Exists(browserManifest),$"Reinstalling {target} preserves the other browser family");
        }

        var menu=Path.Combine(parent,"isolated Programs");
        var group=Path.Combine(menu,"Korvi");
        string Shortcut(string title)=>Path.Combine(group,title+".lnk");
        string manager=Shortcut("Korvi Manager"),setup=Shortcut("Korvi Setup"),
            zenLink=Shortcut("Reload Korvi in Zen"),firefoxLink=Shortcut("Reload Korvi in Firefox");
        Expect(new[]{SetupShortcuts.AppId(false,null),SetupShortcuts.AppId(true,null),
            SetupShortcuts.AppId(true,SetupBrowser.Zen),SetupShortcuts.AppId(true,SetupBrowser.Firefox)}
            .Distinct().Count()==4,"Manager, setup and browser shortcuts have independent Windows identities");
        Expect(await Task.Run(()=>SetupShortcuts.Create(menu,root,SetupBrowser.Chrome)) &&
            SetupShortcuts.PointsTo(manager,exe,"") && SetupShortcuts.PointsTo(setup,exe,"--install") &&
            !File.Exists(zenLink) && !File.Exists(firefoxLink),"Start entries open the installed manager or setup independently");
        SetupPackage.InstallInto(root,source,()=>{},SetupBrowser.Zen);
        Expect(SetupPackage.ReadyToReload(root,SetupBrowser.Zen) && !SetupPackage.ReadyToReload(root,SetupBrowser.Chrome) &&
            SetupShortcuts.Create(menu,root,SetupBrowser.Zen) && SetupShortcuts.PointsTo(zenLink,exe,"--reload-zen") &&
            !File.Exists(firefoxLink),"Zen gets a dedicated reload shortcut without adding Firefox");
        var zenBefore=File.GetLastWriteTimeUtc(zenLink);
        SetupPackage.InstallInto(root,source,()=>{},SetupBrowser.Firefox);
        Expect(SetupShortcuts.Create(menu,root,SetupBrowser.Firefox) &&
            SetupShortcuts.PointsTo(firefoxLink,exe,"--reload-firefox") &&
            File.GetLastWriteTimeUtc(zenLink)==zenBefore,"Browser changes keep working shortcuts intact");
        File.Delete(zenLink);
        Expect(SetupShortcuts.Create(menu,root,SetupBrowser.Chrome) && SetupShortcuts.PointsTo(zenLink,exe,"--reload-zen"),
            "Setup repairs missing shortcuts for previously installed browsers");
        Expect(SetupShortcuts.ReloadTarget(["--reload-zen"])==SetupBrowser.Zen &&
            SetupShortcuts.ReloadTarget(["--reload-firefox"])==SetupBrowser.Firefox &&
            SetupShortcuts.ReloadTarget(["--reload-zen","--install"])==null &&
            SetupShortcuts.ReloadTarget(["--install"])==null && SetupShortcuts.ReloadTarget([])==null,
            "Only exact reload commands open the installed add-on guide");
        File.Copy(manager,zenLink,true);
        File.WriteAllText(Path.Combine(group,"keep.txt"),"mine");
        Expect(!SetupShortcuts.Create(menu,root,SetupBrowser.Zen) && SetupShortcuts.PointsTo(zenLink,exe,"") &&
            !SetupShortcuts.Create("",root,SetupBrowser.Zen),"A conflicting shortcut or unavailable menu leaves the installed files usable");
        SetupShortcuts.Remove(menu,root);
        Expect(!File.Exists(manager) && !File.Exists(setup) && !File.Exists(firefoxLink) &&
            SetupShortcuts.PointsTo(zenLink,exe,"") && File.Exists(Path.Combine(group,"keep.txt")) && File.Exists(exe),
            "Unregister removes only Korvi shortcuts with matching targets and arguments");
        File.Delete(Path.Combine(root,"firefox","src","launch.js"));
        Expect(!SetupPackage.ReadyToReload(root,SetupBrowser.Zen),"Missing add-on files offer repair instead of a broken reload");

        Directory.CreateDirectory(Path.GetDirectoryName(saved)!);
        File.WriteAllText(saved,"user settings and queue");
        File.WriteAllText(marker,"custom");
        string worker=Path.Combine(folder,"src","launch.js");
        File.Delete(worker);
        File.WriteAllText(Path.Combine(folder,"index.html"),"damaged");
        SetupPackage.InstallInto(root,source,()=>registrations++);
        Expect(File.Exists(worker) && File.ReadAllText(Path.Combine(folder,"index.html"))!="damaged" &&
            File.ReadAllText(saved)=="user settings and queue" && File.ReadAllText(marker)=="custom",
            "Repeat setup repairs files and preserves the library and unrelated files");
        var before=File.GetLastWriteTimeUtc(worker);
        SetupPackage.InstallInto(root,source,()=>registrations++);
        Expect(File.GetLastWriteTimeUtc(worker)==before && registrations==3,"Identical installation refreshes registration without rewriting extension files");
        File.WriteAllText(source,"replacement");
        File.WriteAllText(worker,"original");
        await Reject(()=>Task.Run(()=>SetupPackage.InstallInto(root,source,()=>throw new IOException("registration failed"))),
            "Setup propagates host registration errors");
        Expect(File.ReadAllText(exe)=="manager fixture" && File.ReadAllText(worker)=="original" &&
            File.ReadAllText(saved)=="user settings and queue" && !Directory.EnumerateDirectories(root,".setup-*").Any(),
            "Failed setup rolls back both products and removes staging");
        using(var locked=new FileStream(exe,FileMode.Open,FileAccess.Read,FileShare.Read)){
            await Reject(()=>Task.Run(()=>SetupPackage.InstallInto(root,source,()=>registrations++)),"Locked manager blocks upgrade");
        }
        Expect(File.ReadAllText(worker)=="original" && registrations==3,"Locked upgrade leaves extension untouched");
        var current=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifest))!;
        current["version"]="99.0";
        File.WriteAllText(manifest,current.ToJsonString());
        await Reject(()=>Task.Run(()=>SetupPackage.InstallInto(root,source,()=>registrations++)),"Setup does not downgrade a newer extension");

        using var embedded=typeof(SetupPackage).Assembly.GetManifestResourceStream("Korvi.Setup.zip")!;
        var payload=SetupPackage.Read(embedded);
        async Task Refuse(string name,byte[] value,string reason){
            using var stream=new MemoryStream();
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Create,true)){
                foreach(var (key,data) in payload.Where(kv=>kv.Key!=name).Append(new KeyValuePair<string,byte[]>(name,value))){
                    using var output=archive.CreateEntry(key).Open();output.Write(data);
                }
            }
            stream.Position=0;
            await Reject(()=>Task.Run(()=>SetupPackage.Read(stream)),reason);
        }
        await Refuse("extension/../other",[],"No traversal from embedded ZIP");
        await Refuse("extension/src/launch.js",Encoding.UTF8.GetBytes("edited"),"No mismatched extension script");
        await Refuse("firefox/src/launch.js",Encoding.UTF8.GetBytes("changed"),"Reject damaged Firefox script");
        await Refuse("extension/unlisted.js",[],"No unlisted extension file");
        await Refuse("data/library.v2",[],"Package cannot target the library");
    }
}
#endif
