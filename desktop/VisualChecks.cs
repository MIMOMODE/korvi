#if DEBUG
using System.Drawing.Imaging;
namespace Korvi;

sealed partial class TransferList
{
    // Route pointer messages through the list itself so the test covers
    // hit testing and release over a command button, not just selection math.
    internal Bitmap? SelectionSurface;
    internal void EscapeSelection()=>OnKeyDown(new KeyEventArgs(Keys.Escape));
    internal void Pointer(int message,int x,int y){
        var input=Message.Create(Handle,message,(IntPtr)(message==0x202?0:1),(IntPtr)((y<<16)|(x&65535)));
        WndProc(ref input);
    }
}

sealed partial class Window
{
    bool preview;
    public static int TestView(string path){
        Directory.CreateDirectory(path);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        void Log(string step)=>File.AppendAllText(Path.Combine(path,"trace.txt"),step+"\n");
        Log("initializing");
        try{
            var viewPeer=new Checks.Peer();
            using var m=new Manager(Path.Combine(path,"db"),path,viewPeer);
            using var view=new Window(m,false){preview=true,StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)};
            Log("constructed");view.tray.Visible=false;
            view.Show();Application.DoEvents();Log("shown");view.Pump();view.Update();
            void Capture(Control control,string name){
                Log(name);control.Refresh();
                using var bitmap=new Bitmap(control.Width,control.Height);
                control.DrawToBitmap(bitmap,new Rectangle(Point.Empty,control.Size));
                bitmap.Save(Path.Combine(path,name+".png"),ImageFormat.Png);
            }
            void Require(bool ok,string what){if(!ok)throw new Exception(what);}
            view.CheckConnectionSheet(Capture,Require);
            foreach(var target in Enum.GetValues<SetupBrowser>()){
                SetupBrowser? installed=null,opened=null;
                string root=@"C:\Users\Alex\AppData\Local\Korvi";
                using var setup=new SetupWindow(root,b=>installed=b,(b,_)=>{opened=b;return Task.FromResult(true);}){
                    StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)};
                using var ready=new System.Windows.Forms.Timer{Interval=50};
                var picker=setup.Controls.OfType<ComboBox>().Single();
                var name=target.ToString().ToLowerInvariant();
                setup.Shown+=(_,_)=>setup.BeginInvoke(()=>{
                    Require(picker.Items.Cast<SetupBrowser>().SequenceEqual([SetupBrowser.Chrome,SetupBrowser.Opera,SetupBrowser.Firefox,SetupBrowser.Brave,SetupBrowser.Zen]) &&
                        picker.DropDownStyle==ComboBoxStyle.DropDownList,"Browser selector");
                    picker.SelectedItem=target;
                    Require(picker.Enabled && picker.Visible,"Choose a browser before installation");
                    Require(setup.Controls.OfType<Label>().Any(l=>l.Visible && l.Text.StartsWith(target+" ")),
                        "Setup summary names "+target);
                    // Let the native browser selector finish its first paint.
                    ready.Start();
                });
                ready.Tick+=(_,_)=>{
                    if(picker.Enabled && picker.Visible){
                        picker.Refresh();
                        Capture(setup,target==SetupBrowser.Chrome?"install":"install-"+name);
                        setup.Controls.OfType<ActionButton>().Single(b=>b.Text=="Install and open "+target).PerformClick();
                        Require(!picker.Enabled,"Selection locked while installing");
                        return;
                    }
                    if(!setup.Installed)return;
                    ready.Stop();
                    Require(installed==target && opened==target && !picker.Visible,"Selected browser only");
                    var selectedPath=setup.Controls.OfType<TextBox>().Single();
                    Require(selectedPath.Text==target.Selection(root) && selectedPath.AccessibleName==
                        (target.IsGecko()?$"{target} manifest file":"Extension folder"),"Path for selected browser");
                    Require(setup.Controls.OfType<Label>().Any(l=>l.Visible && l.Text=="Add Korvi to "+target),
                        "Instructions name selected browser");
                    Require(setup.Controls.OfType<ActionButton>().Any(b=>b.Visible && b.Text=="Copy path"),"Copy path control");
                    Require(setup.Controls.OfType<Label>().Any(l=>l.Visible && l.Text.Contains(target.Address())),"Selected browser URL");
                    Capture(setup,name);
                    setup.Close();
                };
                setup.ShowDialog();
                Require(setup.Installed,"Installer completed");
            }
            Checks.VerifyReloadWindow(path,Capture,Require);
            using(var fallback=new SetupWindow(@"C:\Users\Alex\AppData\Local\Korvi",_=>{},(_,_)=>Task.FromResult(false)){
                StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)})
            using(var ready=new System.Windows.Forms.Timer{Interval=60}){
                fallback.Shown+=(_,_)=>fallback.BeginInvoke(()=>{
                    fallback.Controls.OfType<ComboBox>().Single().SelectedItem=SetupBrowser.Firefox;
                    fallback.Controls.OfType<ActionButton>().Single(b=>b.Text=="Install and open Firefox").PerformClick();
                    ready.Start();
                });
                ready.Tick+=(_,_)=>{
                    if(!fallback.Installed)return;
                    ready.Stop();
                    Require(fallback.Controls.OfType<Label>().Any(l=>l.Visible && l.Text.Contains(SetupBrowser.Firefox.Address())),
                        "Manual instructions remain available without the selected browser");
                    Require(fallback.Controls.OfType<ActionButton>().Any(b=>b.Visible && b.Enabled && b.Text=="Open Firefox"),
                        "Browser launch can be retried");
                    fallback.Close();
                };
                fallback.ShowDialog();
            }
            int installs=0,launches=0;
            using(var opera=new SetupWindow(@"C:\Users\Alex\AppData\Local\Korvi",_=>installs++,async (target,ct)=>{
                await Task.Yield();
                if(++launches==1)throw new InvalidCastException("");
                return true;
            }){StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)})
            using(var ready=new System.Windows.Forms.Timer{Interval=50}){
                opera.Shown+=(_,_)=>opera.BeginInvoke(()=>{
                    opera.Controls.OfType<ComboBox>().Single().SelectedItem=SetupBrowser.Opera;
                    opera.Controls.OfType<ActionButton>().Single(b=>b.Text=="Install and open Opera").PerformClick();
                    ready.Start();
                });
                ready.Tick+=(_,_)=>{
                    if(!opera.Installed || launches==0)return;
                    var retry=opera.Controls.OfType<ActionButton>().Single(b=>b.Text=="Open Opera");
                    if(!retry.Enabled)return;
                    var status=opera.Controls.OfType<Label>().Single(l=>l.Visible && l.Text.Contains("opera://extensions/"));
                    Require(installs==1 && !opera.TopMost,"Opera launch must not reinstall or steal focus");
                    if(launches==1){
                        Require(status.Text.Contains("Korvi is installed.") &&
                            opera.Controls.OfType<ActionButton>().Any(b=>b.Visible && b.Enabled && b.Text=="Copy path"),
                            "Opera startup failure preserves usable copy and retry controls");
                        retry.PerformClick();
                        return;
                    }
                    Require(launches==2 && status.Text.Contains("Opera page") &&
                        !opera.Controls.OfType<Label>().Any(l=>l.Visible && l.Text.Contains("Ctrl+Shift+E")),
                        "Successful Opera retry shows the Extensions address without asking for a shortcut");
                    ready.Stop();
                    opera.Close();
                };
                opera.ShowDialog();
            }
            Require(!view.timer.Enabled,"No timer when idle");
            // Exercise the actual timer with no siblings and no manual Tick calls.
            using(var retryManager=new Manager(Path.Combine(path,"retry-ui"),path,new Checks.Peer{Content="data"u8.ToArray()}))
            using(var background=new Window(retryManager,true){preview=true,StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)}){
                background.tray.Visible=false;
                retryManager.Add(Guid.NewGuid().ToString(),"Retry fixture",[new("sample.rar",["https://flaky.test/file"],Notify:false)]);
                var retry=retryManager.List().Single();
                background.Show();
                bool waited=false;
                var end=DateTime.UtcNow.AddSeconds(9);
                while(DateTime.UtcNow<end && retry.State!="Complete"){
                    Application.DoEvents();
                    if(retry.State=="Waiting" && !retry.Busy && background.timer.Enabled &&
                        Bucket(retry)==2 && !background.Visible)waited=true;
                    Thread.Sleep(15);
                }
                Require(waited && retry.State=="Complete" && retry.Bytes==4,"Last file retries automatically in tray");
                background.exit=true;background.Close();
            }
            Capture(view,"empty");
            view.CheckAudioView(Capture,Require);
            view.CheckLinkViews(Capture,Require,viewPeer);
            void Rejected(string link,string name,string hash,ManualField expected){
                ManualField field=ManualField.Link;
                try{
                    ManualInput(link,name,"",hash,out field);
                    throw new Exception("Malformed input accepted");
                }catch(Exception error) when(error is EntryException or InvalidDataException){
                    Require(field==expected,"Manual validation points at the wrong field");
                }
            }
            Rejected("","","",ManualField.Link);
            Rejected("magnet:?dn=MissingHash","","",ManualField.Link);
            Rejected("http://host.test/file.rar","","",ManualField.Link);
            Rejected("https://host.test/token","","",ManualField.File);
            Rejected("https://host.test/download.php?id=12","","",ManualField.File);
            Rejected("https://host.test/","..\\wrong.zip","",ManualField.File);
            Rejected("https://host.test/","tool.exe.zip","",ManualField.File);
            Rejected("https://host.test/file.pdf","","wrong",ManualField.Hash);
            var magnet=ManualInput("magnet:?xt=urn:btih:"+new string('a',40)+"&dn=Sample","","","",out _);
            Require(magnet.File.Torrent && magnet.File.Name=="Magnet.torrent" && magnet.Title=="Sample",
                "Manual magnet uses the display name and needs no user-supplied filename");
            var metadata=ManualInput("https://host.test/Example%20file.torrent?x=123","","","",out _);
            Require(metadata.File.Torrent && metadata.File.Name=="Example file.torrent","Torrent name decoded from direct URL");
            Require(ManualInput("https://host.test/token","Example.torrent","","",out _).File.Torrent,
                "Name supplied for a link without a file extension");
            view.BeginInvoke(()=>{
                var form=Application.OpenForms.Cast<Form>().Single(f=>f.Text=="Add download");
                var link=form.Controls.OfType<TextBox>().Single(t=>t.AccessibleName=="HTTPS or magnet");
                link.Text="https://example.org/files/token";
                var submit=form.Controls.OfType<ActionButton>().Single(b=>b.Text=="Add download");
                var error=form.Controls.OfType<Label>().Single(l=>l.AccessibleRole==AccessibleRole.Alert);
                // Each failed attempt keeps the dialog and entries intact.
                for(int attempt=0;attempt<2;attempt++){
                    submit.PerformClick();
                    Require(form.ActiveControl?.AccessibleName=="File name" && form.DialogResult==DialogResult.None,
                        "Invalid input moves focus to File name without closing the form");
                    Require(error.Text.Contains("name") && link.Text.EndsWith("/token"),"Inline guidance retains the original URL");
                    Require(form.Controls.OfType<ActionButton>().Count(b=>b.Text=="Add download")==1,"Only one submit button");
                }
                Capture(form,"invalid-link");
                link.Text=magnet.File.Sources[0];
                Require(error.Text=="","Changing a field clears obsolete errors");
                Capture(form,"magnet");
                form.DialogResult=DialogResult.Cancel;
            });
            view.add.PerformClick();
            Require(m.List().Length==0,"Cancelled add leaves the queue empty");

            m.Add(Guid.NewGuid().ToString(),"Distant Shores · Deluxe Edition",
                [..Enumerable.Range(1,4).Select(i=>new Input($"Distant_Shores.part{i:000}.rar",["https://sample.test/file"]))]);
            m.Add(Guid.NewGuid().ToString(),"Orbital Drift", [new("Orbital_Drift.zip",["https://sample.test/file"])]);
            var items=m.List();
            for(int i=0;i<items.Length;i++){
                var item=items[i];
                item.Size=2400L*1024*1024;
                item.Bytes=(long)(item.Size*new double[]{0.687,0.325,0.114,0,1}[i]);
                item.State=new[]{"Downloading","Downloading","Paused","Queued","Complete"}[i];
                if(i<2){item.Speed=(i==0?19:11)*1024*1024;item.Streams=4;item.Stop=new();}
            }
            var random=new Random(977);
            for(int i=0;i<60;i++){
                double value=Math.Clamp(i*.075,.01,.78)+.15*Math.Sin(i*.41)+.09*Math.Cos(i*.16)+random.NextDouble()*.12;
                view.chart.Sample((long)(Math.Max(0,value)*36*1024*1024),2,8);
            }
            view.Render();Capture(view,"grouped");
            Require(view.list.Items.Count==2,"A four-file batch starts collapsed next to a single transfer");
            view.list.SetSelected(0,true);
            items[2].State="Failed";
            Require(view.list.DetailsTarget(items[0])==items[2],"Batch details show a failed item before a healthy one");
            Require(view.list.FolderTargets(items[0]).SequenceEqual([items[0]]),"A game batch has one folder");
            var originalRoots=items.Select(t=>t.DownloadRoot).ToArray();
            for(int i=0;i<4;i++){
                items[i].SharedMediaFolder=true;
                items[i].DownloadRoot=Path.Combine(path,i%2==0?"Music":"Videos");
            }
            Require(view.list.FolderTargets(items[0]).SequenceEqual(items.Take(2)),"A mixed playlist offers both folders once");
            for(int i=0;i<4;i++){items[i].SharedMediaFolder=false;items[i].DownloadRoot=originalRoots[i];}
            items[2].State="Paused";
            Require(view.list.SelectedFiles().SequenceEqual(items.Take(4)),"The selected batch includes every child exactly once");
            view.list.Pointer(0x201,21*view.DeviceDpi/96,view.list.ItemHeight/2);
            view.list.Pointer(0x202,21*view.DeviceDpi/96,view.list.ItemHeight/2);view.Render();
            Require(view.list.Items.Count==6 && view.list.SelectedFiles().Length==0,"Expand reveals the four files without leaving a bulk selection");
            view.list.SetSelected(0,true);view.list.SetSelected(1,true);
            Require(view.list.SelectedFiles().Length==4,"Header and file selections are deduplicated");
            view.list.ClearSelected();
            int row=view.list.ItemHeight;
            view.list.BeginDrag(new(4,3*row+10),false);
            view.list.DragTo(new(245,row+12));
            Require(view.list.SelectedFiles().SequenceEqual(items.Take(3)),"Drag up from the gutter selects just intersected children");
            view.list.DragTo(new(145,2*row+12));
            Require(view.list.SelectedFiles().SequenceEqual(items.Skip(1).Take(2)),"Reversing the drag drops files outside the rectangle");
            view.list.FinishDrag();
            view.list.BeginDrag(new(4,4*row+1),true);view.list.DragTo(new(172,4*row+15));view.list.FinishDrag();
            Require(view.list.SelectedFiles().SequenceEqual(items.Skip(1).Take(3)),"Ctrl drag adds to a previous selection");
            view.list.Toggle(0);
            view.list.Pointer(0x201,150,row*2+5);
            Require(view.list.Capture,"Mouse down on empty space captures selection");
            view.list.Pointer(0x200,24,row+2);
            view.list.Pointer(0x202,24,row+2);
            Require(!view.list.Capture,"Releasing an empty-space drag releases capture");
            Require(view.list.SelectedFiles().SequenceEqual(items.Skip(4)),"Drag upward from empty space selects a file");
            // Reuse a single surface across paint events. Starting fresh on
            // each paint would mask trails over the native list's blank area.
            using(var canvas=new Bitmap(view.list.ClientSize.Width,view.list.ClientSize.Height)){
                view.list.SelectionSurface=canvas;
                using(var g=Graphics.FromImage(canvas))g.Clear(view.list.BackColor);
                int emptyY=2*row+10,anchor=2*row+40,baseColor=view.list.BackColor.ToArgb();
                Require(anchor<canvas.Height,"Selection test needs space below the last row");
                foreach(var reason in new[]{"release","outside","capture","escape","cancel"}){
                    view.list.Pointer(0x201,180,anchor);
                    view.list.Pointer(0x200,22,row+3);
                    view.list.Update();
                    int tint=canvas.GetPixel(70,emptyY).ToArgb();
                    Require(tint!=baseColor && canvas.GetPixel(180,anchor).ToArgb()!=baseColor,"Drag draws a fill and border");
                    view.list.Refresh();
                    Require(canvas.GetPixel(70,emptyY).ToArgb()==tint,"Repainting the same selection cannot darken it");
                    view.list.Pointer(0x200,110,row+4);
                    view.list.Update();
                    Require(canvas.GetPixel(70,emptyY).ToArgb()==baseColor && canvas.GetPixel(120,emptyY).ToArgb()==tint,
                        "Shrinking the drag removes the previous rectangle");
                    switch(reason){
                        case "outside":view.list.Pointer(0x200,-12,-3);view.list.Update();view.list.Pointer(0x202,-12,-3);break;
                        case "capture":view.list.Capture=false;break;
                        case "escape":view.list.EscapeSelection();break;
                        case "cancel":view.list.Pointer(0x1f,0,0);break;
                        default:view.list.Pointer(0x202,110,row+4);break;
                    }
                    Require(!view.list.Capture && view.list.SelectedFiles().Contains(items[4]),"Files stay selected after "+reason);
                    for(int y=2*row;y<=anchor+1;y++)
                        for(int x=0;x<=181;x++)
                            Require(canvas.GetPixel(x,y).ToArgb()==baseColor,"No selection pixels left after "+reason);
                }
                view.list.SelectionSurface=null;
            }
            view.list.ClearSelected();
            Capture(view,"active");
            view.list.SetSelected(0,true);
            view.list.SetSelected(1,true);
            view.list.Update();
            int top=view.list.TopIndex;
            var dirty=new List<Rectangle>();
            void Track(object? sender,InvalidateEventArgs e)=>dirty.Add(e.InvalidRect);
            view.list.Invalidated+=Track;
            view.Render();view.list.Update();
            Require(dirty.Count==0,"An unchanged sample does not invalidate the list");
            var before=items[0].Speed;
            for(int i=0;i<12;i++){
                dirty.Clear();
                items[0].Speed=i%2==0?0:before;
                items[0].Bytes+=12345;
                view.Render();view.list.Update();
                Require(dirty.Count==1 && dirty[0].Left>view.list.Width*.4 && dirty[0].Height<=view.list.ItemHeight,
                    "Speed fluctuations repaint only the changed row statistics");
                Require(view.list.SelectedItems.Count==2 && view.list.TopIndex==top,"Sampling leaves selection and scroll untouched");
            }
            view.list.Invalidated-=Track;
            items[0].Torrent=true;items[0].State="Checking";items[0].Speed=0;items[0].CheckPercent=42;
            view.list.Toggle(0);view.Render();Capture(view,"scanning");
            items[0].State="Downloading";items[0].CheckPercent=-1;items[0].Speed=before;
            view.list.ClearSelected();view.Render();
            Require(items.All(t=>Allowed(t,"delete") && Allowed(t,"remove")),"Delete available for every state");
            view.BeginInvoke(()=>{
                var dialog=Application.OpenForms.Cast<Form>().Single(f=>f.Text=="Delete 5 downloads?");
                Require(dialog.AcceptButton?.DialogResult==DialogResult.Cancel,"Safe default for delete");
                Capture(dialog,"delete");
                dialog.DialogResult=DialogResult.Cancel;
            });
            Require(!view.ConfirmRemoval(items,true) && m.List().Length==5,"Cancel preserves selection");
            view.filters[3].PerformClick();
            Require(view.list.Items.Count==1,"Paused filter");
            view.filters[0].PerformClick();view.search.Text="orbital";
            Require(view.list.Items.Count==1,"Search by title");
            view.search.Clear();
            Require(view.list.Items.Count==6,"Expansion survives filtering and search");
            view.list.Toggle(0);
            view.Size=view.MinimumSize;view.Render();Capture(view,"compact");
            using(var prompt=view.CloseSheet(out var remember)){
                prompt.StartPosition=FormStartPosition.Manual;prompt.Location=new(-5000,-5000);prompt.Show();
                remember.Checked=true;Capture(prompt,"close");
                Require(ResolveClose(DialogResult.Yes)==CloseAction.Tray && ResolveClose(DialogResult.No)==CloseAction.Exit &&
                    ResolveClose(DialogResult.Cancel)==CloseAction.Ask,"Close actions");
            }
            foreach(var t in items){t.State="Paused";t.Stop?.Dispose();t.Stop=null;}
            view.modes[2].PerformClick();Require(m.Settings.Gaming,"Gaming mode");
            static SettingsPane SelectPage(Form form,string title){
                var item=form.Controls.OfType<SettingsSection>().Single(c=>c.Text==title);
                item.PerformClick();
                var current=form.Controls.OfType<SettingsPane>().Single(p=>p.Visible);
                if(current.AccessibleName!=title)throw new Exception("Selected wrong settings section");
                return current;
            }
            view.BeginInvoke(()=>{
                var form=Application.OpenForms.Cast<Form>().First(f=>f.Text=="Settings");
                var files=SelectPage(form,"Downloads");
                var target=files.Controls.OfType<TextBox>().Single(t=>t.AccessibleName=="Download location");
                Require(target.ReadOnly && target.Text==m.Downloads,"Current download location");
                target.Text=Path.Combine(path,"another root");
                files.Controls.OfType<ActionButton>().Single(b=>b.Text=="Default").PerformClick();
                Require(target.Text==m.DefaultDownloads,"Reset to default downloads folder");
                Require(files.Controls.OfType<ActionButton>().Any(b=>b.Text=="Choose"),"Folder picker");
                var checkbox=files.Controls.OfType<CheckBox>().Single(c=>c.Text.Contains("Online-Fix"));
                Require(!checkbox.Checked,"Online-Fix extraction is an independent opt-in");
                checkbox.Checked=true;
                // Use an example path for public screenshots. Cancel never writes this setting.
                target.Text=@"D:\Downloads\Korvi";
                checkbox.Checked=false;
                Capture(form,"settings");
                checkbox.Checked=true;
                var limits=SelectPage(form,"Speed limits");
                var numbers=limits.Controls.OfType<NumericUpDown>().ToArray();
                Require(numbers.Length==4,"All connection and speed limits are available");
                numbers.Single(c=>c.AccessibleName=="Speed limit in KiB/s  (0 = unlimited)").Value=512;
                Require(limits.Controls.OfType<Label>().Any(c=>c.Text.Contains("512 KiB/s")),"Gaming cap follows lower speed limit");
                Capture(form,"settings-speed");
                var hours=SelectPage(form,"Schedule");
                var first=hours.Controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="Start hour");
                var last=hours.Controls.OfType<ComboBox>().Single(c=>c.AccessibleName=="End hour");
                first.SelectedIndex=22;last.SelectedIndex=6;
                var strip=hours.Controls.OfType<ScheduleStrip>().Single();
                Require(strip.AccessibleDescription?.Contains("next day")==true,"Overnight schedule");
                Capture(form,"settings-schedule");
                hours.Controls.OfType<ActionButton>().Single(b=>b.Text=="All day").PerformClick();
                Require(first.SelectedIndex==last.SelectedIndex && strip.AccessibleDescription?.Contains("all day")==true,
                    "Reset schedule to all day");
                var app=SelectPage(form,"App behavior");
                var notify=app.Controls.OfType<CheckBox>().Single(c=>c.Text=="Desktop notifications");
                Require(notify.Checked,"Default alerts enabled");
                Capture(form,"settings-app");
                notify.Checked=false;
                Require(SelectPage(form,"Downloads")==files && checkbox.Checked,"Pending edits survive page switches");
                form.DialogResult=DialogResult.Cancel;
            });
            Log("settings click");view.settings.PerformClick();
            Require(!m.Settings.ExtractOnlineFix && m.Settings.Notify && m.Settings.LimitKiB==0,
                "Cancelling Settings keeps extraction disabled, notifications on and limits unchanged");
            var newRoot=Path.Combine(path,"New downloads");
            void SelectFolder(string folder,DialogResult result){
                view.BeginInvoke(()=>{
                    var form=Application.OpenForms.Cast<Form>().Single(f=>f.Text=="Settings");
                    var files=SelectPage(form,"Downloads");
                    files.Controls.OfType<TextBox>().Single(t=>t.AccessibleName=="Download location").Text=folder;
                    files.Controls.OfType<CheckBox>().Single(c=>c.Text.Contains("Online-Fix")).Checked=true;
                    SelectPage(form,"App behavior").Controls.OfType<CheckBox>().Single(c=>c.Text=="Desktop notifications").Checked=false;
                    form.DialogResult=result;
                });
                view.settings.PerformClick();
            }
            SelectFolder(newRoot,DialogResult.Cancel);
            Require(m.Downloads==path,"Cancel leaves the download location unchanged");
            SelectFolder(newRoot,DialogResult.OK);
            Require(m.Downloads==newRoot && Directory.Exists(newRoot),"Save settings applies new download location");
            Require(!m.Settings.Notify,"Mute desktop notifications independently of the download mode");
            Require(m.Settings.ExtractOnlineFix && !m.Settings.Extract,"Checkbox saves independently of ordinary extraction");
            Require(m.Folder(items[0])==Path.Combine(path,items[0].FolderName!),"Existing row keeps its folder");
            view.modes[1].PerformClick();Require(m.Settings.Mode==DownloadMode.FullSpeed,"Full speed");
            // Exercise the real multi-selection command, including its async continuation.
            view.Render();
            for(int i=0;i<view.list.Items.Count;i++)view.list.SetSelected(i,true);
            view.BeginInvoke(()=>{
                var dialog=Application.OpenForms.Cast<Form>().Single(f=>f.Text=="Delete 5 downloads?");
                dialog.Controls.OfType<ActionButton>().Single(b=>b.DialogResult==DialogResult.OK).PerformClick();
            });
            view.Execute(items[0],"delete");
            var deadline=DateTime.UtcNow.AddSeconds(5);
            while(view.list.Items.Count>0 && DateTime.UtcNow<deadline){
                Application.DoEvents();
                Thread.Sleep(10);
            }
            Require(m.List().Length==0 && view.list.Items.Count==0,"Confirmed batch disappears from queue and dashboard");
            m.Configure(m.Settings with{OnClose=CloseAction.Tray});
            view.Close();Require(!view.Visible && !view.IsDisposed,"Tray action");
            view.Reveal();
            m.Configure(m.Settings with{OnClose=CloseAction.Exit});
            view.Close();Require(view.IsDisposed,"Exit action");
            File.WriteAllText(Path.Combine(path,"visual.txt"),"PASS tray retry, Chrome, Opera, Firefox, Brave and Zen setup screens, missing browser fallback, failed Opera launch and retry, window layouts, collapsible groups, drag selection and pixel cleanup, stable progress refresh, search, filters, inline transfer validation, torrent input, settings navigation, schedule previews, notification toggles, extraction settings, modes, multi-select delete, close preference, tray and exit");
            return 0;
        }catch(Exception ex){File.WriteAllText(Path.Combine(path,"visual.txt"),ex.ToString());return 1;}
    }
}
#endif
