using System.Diagnostics;
using static Korvi.Ink;

namespace Korvi;

internal sealed class SetupWindow:Form
{
    readonly Action<SetupBrowser>? install;
    readonly Func<string,string?> chooseFolder;
    readonly Func<SetupBrowser,CancellationToken,Task<bool>> open;
    readonly Func<IProgress<string>,CancellationToken,Task>? bootstrap;
    readonly CancellationTokenSource closing=new();
    readonly List<Control> welcome=[],guide=[];
    readonly ActionButton confirm,cancel,copy,launch,done,retryTools;
    readonly ActionButton? existingManager;
    readonly TextBox path;
    readonly string root;
    readonly ComboBox browser;
    readonly Label status,summary,description,heading,note;
    readonly Label browserCaption,location,folder,toolStatus,installedLabel;
    readonly Label downloadCaption,destination;
    readonly ActionButton browse,reset;
    readonly ToolTip destinationHint=new();
    readonly string? savedDestination;
    string? selectedDestination;
    internal string? DownloadChange=>StringComparer.OrdinalIgnoreCase.Equals(savedDestination,selectedDestination)
        ?null:selectedDestination;
    readonly ProgressBar toolProgress;
    readonly Label[] steps;
    readonly System.Windows.Forms.Timer copied=new(){Interval=2200};
    bool installing,preparingTools,opening,menuAvailable=true;
    public bool Installed {get;private set;}
    SetupBrowser selected;
    int Px(int value)=>(int)Math.Round(value*DeviceDpi/96f);

    internal SetupWindow(SetupBrowser? reload=null)
        :this(Bridge.Root,null,(target,ct)=>BrowserSetup.Open(target,Bridge.Root,ct),reload,MediaBootstrap.EnsureAsync){}
    internal SetupWindow(string root,Action<SetupBrowser>? install,Func<SetupBrowser,CancellationToken,Task<bool>> open,
            SetupBrowser? reload=null,Func<IProgress<string>,CancellationToken,Task>? bootstrap=null,
            Func<string,string?>? chooseFolder=null){
        this.root=root;this.install=install;this.open=open;
        this.chooseFolder=chooseFolder??PickFolder;
        this.bootstrap=bootstrap;
        Text="Korvi Setup";
        AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedDialog;
        StartPosition=FormStartPosition.CenterScreen;MaximizeBox=false;
        BackColor=Back;ForeColor=Paper;DoubleBuffered=true;Font=Face(Px(14));
        ClientSize=new(Px(556),Px(520));
        Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!)!;

        T(null,"Korvi",77,22,100,32,21,Paper,true);
        T(null,"v"+Application.ProductVersion,140,25,75,28,13,Soft);
        bool installed=File.Exists(Path.Combine(root,"bin","Korvi.Manager.exe"));
        T(welcome,installed?"Set up your browser":"Install Korvi",28,71,490,44,28,Paper,true);
        T(welcome,reload!=null?"Restore missing browser files here. Keep your Korvi folder in AppData.":
            installed?"Add a browser or update Korvi. Your downloads and settings stay in place.":
            "One setup for your Windows account. No administrator access needed.",29,115,505,22,14,Soft);
        T(welcome,"Korvi Manager and media tools",82,158,421,26,16,Paper,true);
        T(welcome,"Setup downloads and verifies the MP4 and MP3 tools.",82,184,424,22,14,Soft);
        summary=T(welcome,"",82,229,427,26,16,Paper,true);
        description=T(welcome,"",82,255,437,23,14,Soft);
        browserCaption=T(welcome,"Browser",29,306,160,34,16,Paper,true);
        browser=new ComboBox{
            DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat,
            DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(29),Font=Face(Px(15),true),
            BackColor=Ink.Panel,ForeColor=Paper,AccessibleName="Browser",TabIndex=0
        };
        browser.Items.AddRange(Enum.GetValues<SetupBrowser>().Cast<object>().ToArray());
        browser.DrawItem+=(_,e)=>{
            if(e.Index<0)return;
            using var brush=new SolidBrush(e.State.HasFlag(DrawItemState.Selected)?Hex(0x403765):Ink.Panel);
            e.Graphics.FillRectangle(brush,e.Bounds);
            var bounds=e.Bounds;
            bounds.Inflate(-Px(10),0);
            TextRenderer.DrawText(e.Graphics,browser.Items[e.Index]!.ToString(),browser.Font,bounds,Paper,
                TextFormatFlags.VerticalCenter|TextFormatFlags.Left|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix);
            e.DrawFocusRectangle();
        };
        Place(welcome,browser,207,304,320,36);
        downloadCaption=T(welcome,"Folder for new downloads",29,349,294,23,15,Paper,true);
        destination=T(welcome,"",29,373,294,24,14,Lilac);
        destination.AccessibleName="Download location";
        browse=B(welcome,"Choose","folder",BrowseDownloads,335,353,103);
        reset=B(welcome,"Default","",()=>SelectDownloads(SetupPackage.DefaultDownloads),446,353,81);
        browse.TabIndex=1;reset.TabIndex=2;
        browse.AccessibleDescription="Choose where to save new downloads";
        reset.AccessibleDescription="Use the default Korvi downloads folder";
        location=T(welcome,"Install location",29,405,109,23,13,Soft,true);
        folder=T(welcome,root,144,405,383,23,13,Soft);
        toolStatus=T(null,"",29,354,498,53,14,Lilac);
        toolStatus.Visible=false;
        toolStatus.AccessibleRole=AccessibleRole.StatusBar;
        toolProgress=new ProgressBar{Visible=false,AccessibleName="Media setup",Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=24};
        Place(null,toolProgress,29,415,498,5);
        retryTools=B(null,"Retry tools","down",RetryTools,394,480,135,true);
        retryTools.Visible=false;
        cancel=B(welcome,"Cancel","",Close,27,454,104);
        confirm=B(welcome,"","down",InstallNow,282,454,247,true);
        if(installed){
            existingManager=B(welcome,"Open Manager","",OpenManager,141,454,131);
            existingManager.TabIndex=4;
        }
        confirm.TabIndex=3;cancel.TabIndex=5;
        AcceptButton=confirm;CancelButton=cancel;

        installedLabel=T(guide,"Manager installed",262,24,266,28,14,Mint,true,ContentAlignment.MiddleRight);
        heading=T(guide,"",28,76,492,40,27,Paper,true);
        T(guide,"1",34,131,27,27,14,Lilac,true,ContentAlignment.MiddleCenter);
        T(guide,"2",34,173,27,27,14,Lilac,true,ContentAlignment.MiddleCenter);
        T(guide,"3",34,276,27,27,14,Lilac,true,ContentAlignment.MiddleCenter);
        steps=[T(guide,"",75,130,452,29,15,Paper),T(guide,"",75,172,456,29,15,Paper),T(guide,"",75,275,452,29,15,Paper)];
        path=new TextBox{ReadOnly=true,BorderStyle=BorderStyle.None,
            BackColor=Ink.Panel,ForeColor=Paper,Font=Face(Px(14))};
        Place(guide,path,44,225,342,23);
        copy=B(guide,"Copy path","",CopyPath,396,213,120,true);
        copied.Tick+=(_,_)=>{copied.Stop();copy.Text="Copy path";};
        note=T(guide,"",29,319,505,25,14,Soft);
        status=T(guide,"",29,353,502,43,14,Lilac);
        launch=B(guide,"","",OpenBrowser,27,413,118);
        B(guide,"Open folder","",OpenFolder,155,413,110);
        B(guide,"Open Manager","resume",OpenManager,275,413,139);
        done=B(guide,"Done","check",Close,424,413,105,true);
        foreach(var c in guide)c.Visible=false;
        browser.SelectedIndexChanged+=(_,_)=>SelectTarget();
        var browsers=Enum.GetValues<SetupBrowser>();
        browser.SelectedItem=reload??browsers.FirstOrDefault(b=>File.Exists(Path.Combine(root,b.Guide())),
            browsers.FirstOrDefault(b=>BrowserSetup.Find(b)!=null));
        if(reload is {} target && SetupPackage.ReadyToReload(root,target)){
            // Open an existing installation without running setup, touching the queue or rewriting files.
            Text=heading.Text="Reload Korvi in "+target;
            ShowGuide();
            Shown+=(_,_)=>OpenBrowser();
        }else{
            try{savedDestination=SetupPackage.DownloadLocation(root);}
            catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException){
                // An unreadable library must never be replaced with an empty one.
                // Leave the folder untouched unless the user explicitly selects one.
                savedDestination=null;
            }
            SelectDownloads(savedDestination);
        }
    }

    string? PickFolder(string current){
        using var picker=new FolderBrowserDialog{
            Description="Choose where to save new downloads",UseDescriptionForTitle=true,
            SelectedPath=current,ShowNewFolderButton=true
        };
        return picker.ShowDialog(this)==DialogResult.OK?picker.SelectedPath:null;
    }

    void BrowseDownloads(){
        if(chooseFolder(selectedDestination??SetupPackage.DefaultDownloads) is {} path)
            SelectDownloads(DownloadFolders.Normalize(path));
    }

    void SelectDownloads(string? path){
        selectedDestination=path;
        bool standard=StringComparer.OrdinalIgnoreCase.Equals(path,SetupPackage.DefaultDownloads);
        destination.Text=standard?@"Downloads\Korvi":path??"Saved location unavailable";
        destination.AccessibleDescription=path;
        destinationHint.SetToolTip(destination,path);
        reset.Enabled=!standard;
    }

    void ShowLocations(bool visible){
        location.Visible=folder.Visible=browser.Visible=visible;
        downloadCaption.Visible=destination.Visible=browse.Visible=reset.Visible=visible;
    }

    void SelectTarget(){
        if(installing || Installed || browser.SelectedItem is not SetupBrowser target)return;
        selected=target;
        summary.Text=target.IsGecko()?$"{target} temporary add-on":target+" extension";
        description.Text=target switch {
            _ when target.IsGecko()=>$"After restart, choose Reload Korvi in {target} from Start.",
            SetupBrowser.Opera=>"Works with Opera and Opera GX. You load the folder.",
            _=>$"Setup saves the files and opens {target}. You load the folder."
        };
        confirm.Text=confirm.AccessibleName=$"Install and open {target}";
        launch.Text=launch.AccessibleName="Open "+target;
        heading.Text="Add Korvi to "+target;
        path.Text=target.Selection(root);
        path.AccessibleName=target.IsGecko()?$"{target} manifest file":"Extension folder";
        var instructions=target.Steps();
        for(int i=0;i<steps.Length;i++)steps[i].Text=instructions[i];
        note.Text=target.Note();
    }

    void Place(List<Control>? group,Control control,int x,int y,int width,int height){
        control.SetBounds(Px(x),Px(y),Px(width),Px(height));
        Controls.Add(control);group?.Add(control);
    }
    Label T(List<Control>? group,string text,int x,int y,int width,int height,int size,Color color,
            bool strong=false,ContentAlignment align=ContentAlignment.MiddleLeft){
        var label=new Label{Text=text,AutoSize=false,AutoEllipsis=true,BackColor=Color.Transparent,
            ForeColor=color,TextAlign=align,UseMnemonic=false,Font=Face(Px(size),strong)};
        Place(group,label,x,y,width,height);
        return label;
    }
    ActionButton B(List<Control>? group,string text,string glyph,Action click,int x,int y,int w,bool primary=false){
        var button=new ActionButton(text,glyph,click,primary);
        Place(group,button,x,y,w,42);
        return button;
    }

    protected override void OnPaint(PaintEventArgs e){
        base.OnPaint(e);
        var g=e.Graphics;g.Prepare(this);
        g.DrawIcon(Icon!,new Rectangle(29,20,36,36));
        if(!Installed){
            g.Box(28,149,500,139,13,Ink.Panel,Edge);
            g.Line(47,218,507,218,Edge);
            g.IconAt("down",45,172,22,Lilac);
            g.IconAt("folder",45,245,22,Lilac);
            g.Line(28,440,528,440,Edge);
        }else{
            g.Line(28,408,528,408,Edge);
            foreach(int y in new[]{131,173,276})g.Box(34,y,27,27,13,Hex(0x30284f));
            g.Box(29,209,498,50,10,Ink.Panel,Edge);
        }
    }

    async void InstallNow(){
        if(installing || Installed || browser.SelectedIndex<0)return;
        installing=true;UseWaitCursor=true;
        cancel.Enabled=confirm.Enabled=browser.Enabled=false;confirm.Text="Installing…";
        browse.Enabled=reset.Enabled=false;
        if(existingManager!=null)existingManager.Enabled=false;
        try{
            var target=selected;
            var downloads=DownloadChange;
            await Task.Run(()=>{
                if(install!=null)install(target);
                else menuAvailable=SetupPackage.Install(target,downloads);
            });
            if(IsDisposed || Disposing)return;
            // The Manager and extension are committed. Do not repeat installation
            // or registration if an optional media download needs to be retried.
            UseWaitCursor=false;
            cancel.Enabled=true;
            ShowLocations(false);
            browserCaption.Width=Px(498);
            browserCaption.Text=$"Setting up media for {target}";
            confirm.Text="Setting up media…";
            var failure=await PrepareMedia();
            if(IsDisposed || Disposing || closing.IsCancellationRequested)return;
            ShowGuide();
            MediaResult(failure);
        }catch(Exception ex){
            if(IsDisposed || Disposing)return;
            ShowLocations(true);
            browse.Enabled=true;SelectDownloads(selectedDestination);
            browserCaption.Text="Browser";browserCaption.Width=Px(160);
            MessageBox.Show(this,Program.ErrorText(ex,"Korvi setup could not finish. Please retry."),"Korvi Setup",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            confirm.Text=confirm.AccessibleName="Try again";cancel.Enabled=confirm.Enabled=browser.Enabled=true;
        }finally{
            installing=false;
            if(!IsDisposed && !Disposing){
                UseWaitCursor=false;
                if(existingManager!=null)existingManager.Enabled=true;
                if(closing.IsCancellationRequested)Close();
            }
        }
        if(Installed)OpenBrowser();
    }

    async Task<string?> PrepareMedia(){
        if(bootstrap==null)return null;
        preparingTools=true;
        var ct=closing.Token;
        toolStatus.ForeColor=Lilac;
        toolStatus.Text="Checking the media tools…";
        toolStatus.Visible=toolProgress.Visible=true;
        retryTools.Enabled=false;
        var progress=new Progress<string>(message=>{
            if(preparingTools && !ct.IsCancellationRequested && !IsDisposed && !Disposing)
                toolStatus.Text=message;
        });
        try{
            await Task.Run(()=>bootstrap(progress,ct),ct);
            return null;
        }catch(OperationCanceledException) when(ct.IsCancellationRequested){
            return null;
        }catch(Exception ex) when(ex is not OutOfMemoryException){
            return ex is MediaError && !string.IsNullOrWhiteSpace(ex.Message)?ex.Message:
                "Media setup failed. Check your connection and free disk space, then retry.";
        }finally{
            preparingTools=false;
            if(!IsDisposed && !Disposing)toolProgress.Visible=false;
        }
    }

    void MediaResult(string? failure){
        if(failure==null){
            toolStatus.Visible=retryTools.Visible=false;
            if(bootstrap!=null)installedLabel.Text="Manager and media tools ready";
            ClientSize=new(Px(556),Px(478));
            return;
        }
        ClientSize=new(Px(556),Px(556));
        toolStatus.SetBounds(Px(29),Px(463),Px(351),Px(72));
        toolProgress.Top=Px(536);
        toolStatus.Text=failure;
        toolStatus.ForeColor=Gold;
        retryTools.Enabled=retryTools.Visible=true;
    }

    async void RetryTools(){
        if(!Installed || preparingTools || closing.IsCancellationRequested)return;
        var failure=await PrepareMedia();
        if(IsDisposed || Disposing)return;
        if(closing.IsCancellationRequested){Close();return;}
        MediaResult(failure);
    }

    void ShowGuide(){
        Installed=true;
        foreach(var c in welcome)c.Visible=false;
        ClientSize=new(Px(556),Px(478));
        if(!menuAvailable)note.Text=selected.IsGecko()
            ? $"No Start shortcut. Reuse this path after restarting {selected}."
            : "No Start shortcut. Open bin → Korvi.Manager.exe from the Korvi folder.";
        foreach(var c in guide)c.Visible=true;
        AcceptButton=copy;CancelButton=done;ActiveControl=copy;
        // Keep manifest.json visible even for a long Windows user profile path.
        path.SelectionStart=path.TextLength;path.ScrollToCaret();
        Invalidate();
    }

    void OpenManager(){
        var exe=Path.Combine(root,"bin","Korvi.Manager.exe");
        if(!File.Exists(exe))throw new FileNotFoundException("Run Korvi Setup to restore the missing Manager app.");
        Process.Start(new ProcessStartInfo(exe){UseShellExecute=false})?.Dispose();
    }

    async void OpenBrowser(){
        if(opening || !Installed || IsDisposed)return;
        opening=true;launch.Enabled=false;
        status.Text=$"Opening {selected}…";
        bool opened=false;
        try{
            // Launching a browser is optional. The installation has already committed.
            if(selected is SetupBrowser.Chrome or SetupBrowser.Brave)TopMost=true;
            opened=await open(selected,closing.Token);
        }catch(OperationCanceledException) when(closing.IsCancellationRequested){
            return;
        }catch(Exception ex) when(ex is not OutOfMemoryException){
            Debug.WriteLine($"Opening {selected} failed: {ex.GetType().Name} (0x{ex.HResult:X8})");
        }finally{
            if(!IsDisposed && !Disposing){
                if(TopMost)TopMost=false;
                launch.Enabled=true;opening=false;
            }
        }
        if(IsDisposed || Disposing)return;
        status.Text=!opened
            ? $"Korvi is installed. Open {selected} and enter {selected.Address()} in the address bar."
            : $"{selected} page   ·   {selected.Address()}";
    }
    void CopyPath(){
        try{
            Clipboard.SetText(path.Text);copy.Text="Copied";
            copied.Stop();copied.Start();
        }catch(System.Runtime.InteropServices.ExternalException){
            path.Focus();path.SelectAll();
            status.Text="Press Ctrl+C to copy the selected path.";
        }
    }
    void OpenFolder(){
        Process.Start(new ProcessStartInfo(Path.Combine(root,selected.Folder())){UseShellExecute=true})?.Dispose();
    }
    protected override void OnFormClosing(FormClosingEventArgs e){
        if((installing || preparingTools) && e.CloseReason==CloseReason.UserClosing){
            e.Cancel=true;
            if(preparingTools){
                cancel.Enabled=done.Enabled=false;
                toolStatus.Text="Stopping media setup…";
                closing.Cancel();
            }
        }
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing){
        if(disposing && !IsDisposed){closing.Cancel();copied.Dispose();closing.Dispose();destinationHint.Dispose();}
        base.Dispose(disposing);
    }
}
