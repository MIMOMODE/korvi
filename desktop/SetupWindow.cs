using System.Diagnostics;
using static Korvi.Ink;

namespace Korvi;

internal sealed class SetupWindow:Form
{
    readonly Action<SetupBrowser> install;
    readonly Func<SetupBrowser,CancellationToken,Task<bool>> open;
    readonly CancellationTokenSource closing=new();
    readonly List<Control> welcome=[],guide=[];
    readonly ActionButton confirm,cancel,copy,launch,done;
    readonly TextBox path;
    readonly string root;
    readonly ComboBox browser;
    readonly Label status,summary,description,heading,note;
    readonly Label[] steps;
    readonly System.Windows.Forms.Timer copied=new(){Interval=2200};
    bool installing,opening;
    public bool Installed {get;private set;}
    SetupBrowser selected;
    int Px(int value)=>(int)Math.Round(value*DeviceDpi/96f);

    internal SetupWindow():this(Bridge.Root,SetupPackage.Install,(target,ct)=>BrowserSetup.Open(target,Bridge.Root,ct)){}
    internal SetupWindow(string root,Action<SetupBrowser> install,Func<SetupBrowser,CancellationToken,Task<bool>> open){
        this.root=root;this.install=install;this.open=open;
        Text="Korvi Setup";
        AutoScaleMode=AutoScaleMode.None;FormBorderStyle=FormBorderStyle.FixedDialog;
        StartPosition=FormStartPosition.CenterScreen;MaximizeBox=false;
        BackColor=Back;ForeColor=Paper;DoubleBuffered=true;Font=Face(Px(14));
        ClientSize=new(Px(556),Px(520));
        Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!)!;

        T(null,"Korvi",77,22,100,32,21,Paper,true);
        T(null,"v"+Application.ProductVersion,140,25,75,28,13,Soft);
        T(welcome,"Install Korvi",28,71,490,44,28,Paper,true);
        T(welcome,"One setup for your Windows account. No administrator access needed.",29,115,505,22,14,Soft);
        T(welcome,"Korvi Manager",82,158,421,26,16,Paper,true);
        T(welcome,"Manage downloads, speed limits and schedules on this PC.",82,184,424,22,14,Soft);
        summary=T(welcome,"",82,229,427,26,16,Paper,true);
        description=T(welcome,"",82,255,437,23,14,Soft);
        T(welcome,"Browser",29,306,160,34,16,Paper,true);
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
        T(welcome,"Install location",29,363,480,22,13,Soft,true);
        T(welcome,root,29,388,498,24,14,Paper);
        cancel=B(welcome,"Cancel","",Close,27,454,104);
        confirm=B(welcome,"","down",InstallNow,282,454,247,true);
        confirm.TabIndex=1;cancel.TabIndex=2;
        AcceptButton=confirm;CancelButton=cancel;

        T(guide,"Manager installed",336,24,192,28,14,Mint,true,ContentAlignment.MiddleRight);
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
        launch=B(guide,"","",OpenBrowser,27,413,147);
        B(guide,"Open folder","folder",OpenFolder,184,413,147);
        done=B(guide,"Done","check",Close,394,413,135,true);
        foreach(var c in guide)c.Visible=false;
        browser.SelectedIndexChanged+=(_,_)=>SelectTarget();
        browser.SelectedItem=Enum.GetValues<SetupBrowser>().FirstOrDefault(b=>BrowserSetup.Find(b)!=null);
    }

    void SelectTarget(){
        if(installing || Installed || browser.SelectedItem is not SetupBrowser target)return;
        selected=target;
        summary.Text=target.IsGecko()?$"{target} temporary add-on":target+" extension";
        description.Text=target switch {
            _ when target.IsGecko()=>$"You’ll need to load it again after restarting {target}.",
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
    ActionButton B(List<Control> group,string text,string glyph,Action click,int x,int y,int w,bool primary=false){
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
        try{
            var target=selected;
            await Task.Run(()=>install(target));
            Installed=true;
            foreach(var c in welcome)c.Visible=false;
            ClientSize=new(Px(556),Px(478));
            foreach(var c in guide)c.Visible=true;
            AcceptButton=copy;CancelButton=done;copy.Focus();
            Invalidate();
        }catch(Exception ex){
            MessageBox.Show(this,Program.ErrorText(ex,"Korvi setup could not finish. Please retry."),"Korvi Setup",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            confirm.Text=confirm.AccessibleName="Try again";cancel.Enabled=confirm.Enabled=browser.Enabled=true;
        }finally{installing=false;UseWaitCursor=false;}
        if(Installed)OpenBrowser();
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
        if(installing && e.CloseReason==CloseReason.UserClosing)e.Cancel=true;
        base.OnFormClosing(e);
    }
    protected override void Dispose(bool disposing){
        if(disposing && !IsDisposed){closing.Cancel();copied.Dispose();closing.Dispose();}
        base.Dispose(disposing);
    }
}
