using System.Diagnostics;
using System.Runtime.InteropServices;
using static Korvi.Ink;

namespace Korvi;

sealed partial class Window:Form
{
    readonly Manager manager;
    readonly bool hidden;
    readonly CancellationTokenSource closing=new();
    readonly System.Windows.Forms.Timer timer=new();
    readonly NotifyIcon tray;
    readonly System.Windows.Forms.Timer notices=new();
    long? lastNotice;
    int noticeCount;
    string noticeTitle="",noticeText="";
    readonly ToolTip hints=new();
    readonly SpeedChart chart=new();
    readonly TransferList list=new();
    readonly EmptyLibrary empty=new();
    readonly TextBox search=new(){BorderStyle=BorderStyle.None,BackColor=Ink.Panel,ForeColor=Paper,
        PlaceholderText="Search files",AccessibleName="Search downloads",Font=Face(14)};
    readonly ActionButton[] filters=new ActionButton[6],modes=new ActionButton[3];
    readonly ActionButton folder,settings,add,torrent,pause,mini,max,close,imports,media;
    readonly ContextMenuStrip menu=new();
    bool exit,stopping,started,shown,compact,minimized;
    int filter;
    int active,ready,paused;
    long lastFrame;
    long nextSpace;
    string space="",hint="";
    float unit=>DeviceDpi/96f;
    int Px(float value)=>(int)Math.Round(unit*value);
    public Window(Manager service,bool background){
        manager=service;hidden=background;
        EnabledChanged+=(_,_)=>{if(Enabled && browserReviews.Count>0 && !stopping)BeginInvoke(ReviewNext);};
        Text="Korvi Manager  •  "+Application.ProductVersion;
        AutoScaleMode=AutoScaleMode.None;
        Font=Face(14);BackColor=Back;ForeColor=Paper;
        FormBorderStyle=FormBorderStyle.None;DoubleBuffered=true;ResizeRedraw=true;
        StartPosition=FormStartPosition.CenterScreen;KeyPreview=true;
        Icon=Icon.ExtractAssociatedIcon(Environment.ProcessPath!)!;
        ActionButton Make(string text,string glyph,Action handler,string description="",bool primary=false){
            var b=new ActionButton(text,glyph,handler,primary);
            if(description!=""){b.AccessibleName=description;hints.SetToolTip(b,description);}
            Controls.Add(b);return b;
        }
        folder=Make("","folder",()=>OpenFolder(manager.Downloads),"Open downloads folder");
        settings=Make("","settings",Settings,"Settings");
        mini=Make("","min",()=>WindowState=FormWindowState.Minimized,"Minimize");
        max=Make("","max",Maximize,"Maximize or restore");
        close=Make("","close",Close,"Close");
        torrent=Make("Open torrent","torrent",ImportTorrent);
        add=Make("Add download","add",Add,primary:true);
        imports=Make("Import links","links",()=>ImportLinks(),"Import links from text or a TXT file  •  Ctrl+I");
        media=Make("Media","media",ShowMedia,"Save a video stream or extract audio  •  Ctrl+M");
        AllowDrop=true;
        DragEnter+=DragLinks;
        DragDrop+=DropLinks;
        pause=Make("Pause all","pause",PauseAll);
        var tabs=new[]{"All","Active","Queued","Paused","Finished","Attention"};
        for(int i=0;i<filters.Length;i++){
            int index=i;
            filters[i]=Make(tabs[i],"",()=>{filter=index;Render();});
            filters[i].TabStyle=true;
        }
        search.Font=Face(Px(14));
        string[] preset=["Balanced","Full speed","Gaming"],icons=["balance","bolt","game"];
        for(int i=0;i<modes.Length;i++){
            var mode=(DownloadMode)i;
            var b=Make(preset[i],icons[i],()=>SetMode(mode));
            modes[i]=b;b.BackColor=Ink.Panel;
        }
        Controls.AddRange([chart,list,empty,search]);
        list.Command+=Execute;
        search.TextChanged+=(_,_)=>Render();
        hints.SetToolTip(search,"Search by file or game name  •  Ctrl+F");
        hints.AutoPopDelay=14000;
        list.MouseMove+=(_,e)=>{
            var message=list.AdviceAt(e.Location);
            if(message!=hints.GetToolTip(list))hints.SetToolTip(list,message);
        };
        tray=new(){Icon=Icon,Text="Korvi Manager",Visible=true,ContextMenuStrip=new()};
        tray.DoubleClick+=(_,_)=>Reveal();
        tray.ContextMenuStrip.Items.Add("Show manager",null,(_,_)=>Reveal());
        tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        for(int i=0;i<modes.Length;i++){
            int index=i;
            tray.ContextMenuStrip.Items.Add(preset[i],null,(_,_)=>SetMode((DownloadMode)index));
        }
        tray.ContextMenuStrip.Items.Add(new ToolStripSeparator());
        tray.ContextMenuStrip.Items.Add("Exit manager",null,(_,_)=>{exit=true;Close();});
        timer.Tick+=(_,_)=>Pump();
        notices.Tick+=(_,_)=>ShowNotice();
        MinimumSize=new(Px(890),Px(575));
        var area=Screen.FromPoint(Cursor.Position).WorkingArea;
        ClientSize=new(Math.Min(Px(1100),area.Width-20),Math.Min(Px(803),area.Height-25));
        started=true;
        ApplyMode();
        Arrange();
    }
    void Place(Control c,float x,float y,float w,float h)=>c.SetBounds(Px(x),Px(y),Px(w),Px(h));
    int DashboardHeight=>compact?181:222;
    int ChartTop=>compact?118:132;
    int TabsTop=>ChartTop+DashboardHeight+(compact?9:17);
    void Arrange(){
        if(!started || WindowState==FormWindowState.Minimized)return;
        float w=ClientSize.Width/unit,h=ClientSize.Height/unit;
        compact=h<685;
        SuspendLayout();
        Place(close,w-46,6,38,34);Place(max,w-86,6,38,34);Place(mini,w-126,6,38,34);
        Place(settings,w-187,6,38,34);Place(folder,w-227,6,38,34);
        max.Glyph=WindowState==FormWindowState.Maximized?"restore":"max";
        Place(add,w-176,ChartTop-56,148,38);
        Place(torrent,w-328,ChartTop-56,142,38);
        Place(imports,w-474,ChartTop-56,136,38);
        Place(media,w-587,ChartTop-56,103,38);
        float mw=Math.Clamp(w*.32f,303,396),left=w-mw-28;
        Place(chart,28,ChartTop,left-44,DashboardHeight);
        float mh=(DashboardHeight-46)/3f;
        for(int i=0;i<modes.Length;i++)Place(modes[i],left+10,ChartTop+36+mh*i,mw-20,mh-2);
        float x=28;
        for(int i=0;i<filters.Length;i++){
            var tab=filters[i];
            var width=new int[]{61,80,88,85,94,103}[i]+TabExtra(tab.Count);
            Place(tab,x,TabsTop,width,48);x+=width+7;
        }
        Place(pause,w-151,TabsTop+6,123,34);
        Place(search,Math.Max(w-295,x+33),TabsTop+14,Math.Max(46,Math.Min(119,w-210-x)),24);
        if(list.ItemHeight!=Px(68))list.ItemHeight=Px(68);
        foreach(Control c in new Control[]{list,empty})Place(c,28,TabsTop+50,w-56,Math.Max(55,h-TabsTop-91));
        ResumeLayout(false);Invalidate();
    }
    protected override void OnResize(EventArgs e){
        base.OnResize(e);Arrange();
        bool now=WindowState==FormWindowState.Minimized;
        if(now!=minimized){minimized=now;Wake();}
    }
    protected override void OnDpiChanged(DpiChangedEventArgs e){
        base.OnDpiChanged(e);
        MinimumSize=new(Px(890),Px(575));search.Font=Face(Px(14));Arrange();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        float scale=g.Prepare(this),w=ClientSize.Width/scale,h=ClientSize.Height/scale;
        g.Clear(Back);
        g.DrawIcon(Icon!,new Rectangle(28,11,26,26));
        g.TextAt("Korvi Manager",62,5,165,36,16,Paper,true);
        g.Line(w-139,14,w-139,32,Edge);g.Line(0,47,w,47,Edge);
        g.TextAt("Downloads",25,ChartTop-67,250,54,30,Paper,true);
        var mw=Math.Clamp(w*.32f,303,396);var left=w-mw-28;
        g.Box(left,ChartTop+.5f,mw,DashboardHeight-1,16,Ink.Panel,Edge);
        g.TextAt("Download mode",left+21,ChartTop+6,mw-42,30,14,Paper,true);
        float sx=search.Left/scale-33;
        g.Box(sx,TabsTop+6,w-162-sx,34,8,Ink.Panel,Edge);
        g.IconAt("search",sx+10,TabsTop+14,17,Muted);
        g.Line(28,TabsTop+48,w-28,TabsTop+48,Edge);
        g.Line(0,h-41,w,h-41,Edge);
        g.Box(30,h-24,7,7,4,manager.Settings.Gaming?Lilac:Mint);
        g.TextAt(hint,45,h-37,w-300,33,12,Soft);
        g.TextAt(space,w-276,h-37,249,33,12,Muted,false,StringAlignment.Far);
        if(WindowState!=FormWindowState.Maximized)g.Box(.5f,.5f,w-1,h-1,0,Color.Transparent,Edge);
    }

    // Keep native window move and resize gestures, including a double click to maximize.
    const int WM_NCHITTEST=0x84;
    protected override void WndProc(ref Message m){
        base.WndProc(ref m);
        if(m.Msg!=WM_NCHITTEST || !started || (int)m.Result!=1)return;
        var p=PointToClient(new Point((short)(long)m.LParam,(short)((long)m.LParam>>16)));
        int x=p.X,y=p.Y,b=Px(6);
        if(WindowState==FormWindowState.Normal){
            int zone=y<b?x<b?13:x>=Width-b?14:12:y>=Height-b?x<b?16:x>=Width-b?17:15:x<b?10:x>=Width-b?11:0;
            if(zone>0){m.Result=zone;return;}
        }
        if(y<Px(47) && x<Width-Px(229))m.Result=2;
    }
    void Maximize(){
        if(WindowState==FormWindowState.Maximized){WindowState=FormWindowState.Normal;return;}
        var screen=Screen.FromControl(this);
        var area=screen.WorkingArea;
        MaximizedBounds=new(area.Left-screen.Bounds.Left,area.Top-screen.Bounds.Top,area.Width,area.Height);
        WindowState=FormWindowState.Maximized;
    }
    protected override bool ProcessCmdKey(ref Message msg,Keys keys){
        if(keys==(Keys.Control|Keys.F)){search.Focus();search.SelectAll();return true;}
        if(keys==Keys.Escape && search.Focused){search.Clear();list.Focus();return true;}
        if(keys==(Keys.Control|Keys.N)){add.PerformClick();return true;}
        if(keys==(Keys.Control|Keys.I)){imports.PerformClick();return true;}
        if(keys==(Keys.Control|Keys.M)){media.PerformClick();return true;}
        return base.ProcessCmdKey(ref msg,keys);
    }
    public void Reveal(){
        if(stopping)return;
        Show();if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();Pump();
    }
    protected override void OnShown(EventArgs e){
        base.OnShown(e);
        if(hidden)Hide();
        shown=true;
        manager.ReviewCapture+=QueueReview;
        manager.Notify+=Notify;
        manager.Changed+=Wake;
#if DEBUG
        if(!preview)
#endif
        _=Task.Run(()=>Bridge.Serve(manager,()=>BeginInvoke(Reveal),closing.Token));
        Pump();
#if DEBUG
        if(Environment.GetEnvironmentVariable("KORVI_TEST_HOME") is string test){
            tray.Visible=false;
            var testTimer=new System.Windows.Forms.Timer{Interval=500};
            testTimer.Tick+=(_,_)=>{
                if(File.Exists(Path.Combine(test,"stop"))){testTimer.Dispose();exit=true;Close();}
            };
            testTimer.Start();
        }
#endif
    }
    void Notify(string title,string text){
        if(closing.IsCancellationRequested || manager.Settings.Gaming || !manager.Settings.Notify)return;
        try{BeginInvoke(()=>{
            if(stopping || !tray.Visible || manager.Settings.Gaming || !manager.Settings.Notify)return;
            noticeTitle=title;noticeText=text;
            if(++noticeCount!=1)return;
            // Combine short bursts, even from unrelated jobs. No timer while idle.
            long delay=lastNotice is long last?10000-(Environment.TickCount64-last):0;
            notices.Interval=(int)Math.Max(900,delay);
            notices.Start();
        });}
        catch(InvalidOperationException) when(closing.IsCancellationRequested){}
    }
    void ShowNotice(){
        notices.Stop();
        int count=noticeCount;noticeCount=0;
        if(count==0 || stopping || !tray.Visible || manager.Settings.Gaming || !manager.Settings.Notify)return;
        lastNotice=Environment.TickCount64;
        if(count==1)tray.ShowBalloonTip(4000,noticeTitle,noticeText,ToolTipIcon.Info);
        else tray.ShowBalloonTip(4000,"Korvi Manager",$"{count} updates. Latest: {noticeTitle} — {noticeText}",ToolTipIcon.Info);
    }
    int pending;
    void Wake(){
        if(!shown || stopping || Interlocked.Exchange(ref pending,1)!=0)return;
        try{BeginInvoke(()=>{Interlocked.Exchange(ref pending,0);Pump();});}
        catch(InvalidOperationException) when(closing.IsCancellationRequested){}
    }
    protected override void OnVisibleChanged(EventArgs e){base.OnVisibleChanged(e);if(shown)Wake();}
    protected override void OnFormClosing(FormClosingEventArgs e){
        if(stopping){base.OnFormClosing(e);return;}
        if(!exit && e.CloseReason==CloseReason.UserClosing){
            var action=manager.Settings.OnClose;
            if(action==CloseAction.Ask)action=AskClose();
            if(action!=CloseAction.Exit){e.Cancel=true;if(action==CloseAction.Tray)Hide();return;}
        }
        stopping=true;timer.Stop();closing.Cancel();
        manager.ReviewCapture-=QueueReview;
        manager.Changed-=Wake;manager.Notify-=Notify;manager.Closing=true;
        manager.Tick();tray.Visible=false;
        if(e.CloseReason==CloseReason.UserClosing && manager.List().Any(t=>t.Busy || t.Removing)){
            e.Cancel=true;Hide();FinishExit();return;
        }
        base.OnFormClosing(e);
    }
    async void FinishExit(){
        for(int i=0;manager.List().Any(t=>t.Removing || (i<100 && t.Busy));i++)await Task.Delay(75);
        if(!IsDisposed)Close();
    }
    protected override void Dispose(bool disposing){
        if(disposing){
            timer.Dispose();notices.Dispose();hints.Dispose();menu.Dispose();
            tray.ContextMenuStrip?.Dispose();tray.Dispose();closing.Dispose();
        }
        base.Dispose(disposing);
    }

    void Pump(){
        if(!shown || stopping)return;
        timer.Stop();
        manager.Tick();
        var all=manager.List();
        bool live=all.Any(t=>t.Busy);
        bool foreground=Visible && WindowState!=FormWindowState.Minimized;
        if(foreground)Render(all,true);
        // A native command or a completed worker posts Wake. No idle polling.
        int delay=live?(!foreground?3000:manager.Settings.Gaming?2000:1000):int.MaxValue;
        var now=DateTime.UtcNow;
        foreach(var t in all){
            if(t.State=="Queued")delay=Math.Min(delay,15000);
            if(t.State is "Waiting" or "Refresh"){
                // Wake on the next retry even if this is the only file left.
                var remaining=(t.RetryDue-now).TotalMilliseconds;
                int wait=remaining<=0?15000:(int)Math.Clamp(Math.Ceiling(remaining),100,60000);
                delay=Math.Min(delay,wait);
            }
        }
        if(delay!=int.MaxValue){timer.Interval=delay;timer.Start();}
    }
    static int Bucket(Transfer t)=>t.Busy?1:t.ExtractionFailed?5:t.State switch{
        "Queued" or "Waiting" or "Refresh"=>2,"Paused"=>3,"Complete"=>4,_=>5
    };
    static int TabExtra(int count)=>count>99?12:count>9?6:0;
    void Render(Transfer[]? all=null,bool sample=false){
        if(!started)return;
        all??=manager.List();
        int[] counts=new int[filters.Length];counts[0]=all.Length;
        var result=new List<Transfer>();
        var query=search.Text.Trim();
        long speed=0;int connections=0;
        foreach(var t in all){
            int category=Bucket(t);counts[category]++;
            speed+=t.Speed;connections+=t.Streams;
            if(filter!=0 && filter!=category)continue;
            if(query!="" && !t.Name.Contains(query,StringComparison.OrdinalIgnoreCase) &&
               !t.Title.Contains(query,StringComparison.OrdinalIgnoreCase) &&
               !(t.FolderName??"").Contains(query,StringComparison.OrdinalIgnoreCase))continue;
            result.Add(t);
        }
        active=counts[1];ready=counts[2];paused=counts[3];
        var now=Stopwatch.GetTimestamp();
        var advance=sample && Stopwatch.GetElapsedTime(lastFrame,now).TotalMilliseconds>750;
        if(advance){
            int gap=lastFrame==0?1:(int)Math.Clamp(Math.Round(Stopwatch.GetElapsedTime(lastFrame,now).TotalSeconds),1,61);
            if(gap>1)chart.FillGap(gap-1);
            lastFrame=now;
        }
        chart.Sample(speed,active,connections,advance);
        bool arrange=false;
        for(int i=0;i<filters.Length;i++){
            var tab=filters[i];bool selected=filter==i;
            if(tab.Count!=counts[i] || tab.Highlighted!=selected){
                arrange|=TabExtra(tab.Count)!=TabExtra(counts[i]);
                tab.Count=counts[i];tab.Highlighted=selected;tab.Invalidate();
            }
        }
        if(arrange)Arrange();
        bool resume=!all.Any(CanPause);
        pause.Text=resume && paused>0?"Resume all":"Pause all";
        pause.Glyph=resume && paused>0?"resume":"pause";
        pause.Enabled=!resume || paused>0;
        list.Visible=result.Count>0;empty.Visible=!list.Visible;
        empty.Filtered=filter!=0 || query!="";
        if(result.Count==0)empty.Invalidate();
        list.Sync(result.ToArray());
        string previousSpace=space,previousHint=hint;
        if(nextSpace<Environment.TickCount64){
            try{space=Format.Bytes(new DriveInfo(Path.GetPathRoot(manager.Downloads)!).AvailableFreeSpace)+" free on "+Path.GetPathRoot(manager.Downloads)!.TrimEnd('\\');}
            catch(IOException){space="";}
            nextSpace=Environment.TickCount64+30000;
        }
        var opts=manager.Settings;
        string state=active>0?$"{active} active":ready>0?"Waiting":paused>0?"Paused":"Ready";
        if(active==0 && ready==0 && counts[5]>0)state="Check Attention";
        if(!opts.CanRun(DateTime.Now.Hour))state=$"Scheduled from {opts.StartHour:00}:00";
        hint=state+"     ·     "+ready+" queued     ·     "+(opts.Rate==0?"No speed limit":Format.Bytes(opts.Rate*1024L)+"/s limit")+
            (opts.Gaming?"     ·     Notifications muted":"");
        if(hint!=previousHint || space!=previousSpace)
            Invalidate(new Rectangle(0,Height-Px(42),Width,Px(42)));
    }

    void SetMode(DownloadMode mode){
        if(stopping)return;
        try{manager.Configure(manager.Settings with{Mode=mode});ApplyMode();Pump();}
        catch(Exception ex){MessageBox.Show(this,ex.Message,Text);}
    }
    void ApplyMode(){
        var s=manager.Settings;
        try{
            using var process=Process.GetCurrentProcess();
            process.PriorityClass=s.Gaming?ProcessPriorityClass.BelowNormal:ProcessPriorityClass.Normal;
        }catch(System.ComponentModel.Win32Exception){}
        for(int i=0;i<modes.Length;i++){
            var mode=(DownloadMode)i;
            var rule=s with{Mode=mode};
            var b=modes[i];b.Highlighted=mode==s.Mode;
            b.Note=mode switch{
                DownloadMode.Balanced=>$"{rule.FileSlots} files · up to {rule.Streams} streams",
                DownloadMode.FullSpeed=>$"{rule.Streams} streams · {Torrents.Connections(mode).PerFile} peers max",
                _=>Format.Bytes(rule.Rate*1024L)+"/s · Quiet downloads"
            };
            b.AccessibleDescription=b.Note+(b.Highlighted?", selected":"");
            ((ToolStripMenuItem)tray.ContextMenuStrip!.Items[i+2]).Checked=b.Highlighted;
            b.Invalidate();
        }
    }
}
