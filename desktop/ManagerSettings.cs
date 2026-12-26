using static Korvi.Ink;

namespace Korvi;

sealed partial class Window
{
    // Keep native radio/check semantics for keyboard navigation and screen readers.
    sealed class SettingsSection : RadioButton
    {
        readonly string glyph;
        public SettingsSection(string icon){
            glyph=icon;
            Appearance=Appearance.Button;FlatStyle=FlatStyle.Flat;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            float scale=g.Prepare(this),w=Width/scale,h=Height/scale;
            g.Clear(BackColor);
            var color=Checked?Lilac:Soft;
            if(Checked || ClientRectangle.Contains(PointToClient(Cursor.Position)))
                g.Box(1,1,w-2,h-2,9,Checked?Blend(Back,Violet,.2f):Raised);
            if(glyph=="clock"){
                using var pen=new Pen(color,1.5f);
                g.DrawEllipse(pen,15,h/2-7.5f,15,15);
                g.Line(22.5f,h/2-4,22.5f,h/2,color,1.5f);
                g.Line(22.5f,h/2,26,h/2+2,color,1.5f);
            }else g.IconAt(glyph,13,(h-19)/2,19,color);
            g.TextAt(Text,41,0,w-45,h,14,Checked?Paper:color,true);
            if(Focused && ShowFocusCues)g.Box(2,2,w-4,h-4,8,Color.Transparent,Paper);
        }
    }

    sealed class SettingsSwitch : CheckBox
    {
        public SettingsSwitch(){
            Appearance=Appearance.Button;FlatStyle=FlatStyle.Flat;Cursor=Cursors.Hand;
            SetStyle(ControlStyles.UserPaint|ControlStyles.OptimizedDoubleBuffer,true);
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            float scale=g.Prepare(this),w=Width/scale,h=Height/scale;
            g.Clear(BackColor);
            g.TextAt(Text,1,3,w-58,23,14,Enabled?Paper:Muted,true);
            g.TextAt(AccessibleDescription??"",1,26,w-58,21,13,Soft);
            float x=w-44,y=(h-22)/2;
            bool hot=Enabled && ClientRectangle.Contains(PointToClient(Cursor.Position));
            g.Box(x,y,40,22,11,!Enabled?Ink.Panel:Checked?Violet:Raised,hot?Lilac:Checked?Violet:Muted);
            float knob=x+(Checked?21:3);
            g.Box(knob,y+3,16,16,8,!Enabled?Muted:Checked?Paper:Soft);
            if(Checked)g.IconAt("check",knob+2,y+5,12,Back);
            if(Focused && ShowFocusCues)g.Box(x-3,y-3,46,28,14,Color.Transparent,Paper);
        }
    }

    sealed class SettingsPane : System.Windows.Forms.Panel
    {
        readonly float scale;
        public SettingsPane(float scale){
            this.scale=scale;
            BackColor=Back;AutoScroll=true;DoubleBuffered=true;
        }
        public void Put(Control c,int x,int y,int w,int h){
            c.SetBounds(S(x),S(y),S(w),S(h));Controls.Add(c);
        }
        int S(int value)=>(int)Math.Round(value*scale);
        public Label Caption(string title,int y,int x=0,int width=466,bool heading=false){
            var label=new Label{Text=title,Font=Face(S(heading?17:13),heading),UseMnemonic=false,
                ForeColor=heading?Paper:Soft,TextAlign=ContentAlignment.MiddleLeft};
            Put(label,x,y,width,heading?28:23);
            return label;
        }
        public CheckBox Option(string title,string detail,int y,bool value){
            var field=new SettingsSwitch{Text=title,AccessibleName=title,AccessibleDescription=detail,Checked=value};
            Put(field,0,y,466,52);
            return field;
        }
        public ComboBox Menu(string title,int index,string[] items,int x,int y,int width){
            var field=new ComboBox{AccessibleName=title,BackColor=Raised,ForeColor=Paper,
                FlatStyle=FlatStyle.Flat,DropDownStyle=ComboBoxStyle.DropDownList,MaxDropDownItems=8,
                DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=S(29)};
            field.Items.AddRange(items);
            field.SelectedIndex=index;
            field.DrawItem+=(_,e)=>{
                if(e.Index<0)return;
                bool active=(e.State&(DrawItemState.Selected|DrawItemState.ComboBoxEdit))==DrawItemState.Selected;
                using var brush=new SolidBrush(active?Violet:Raised);
                e.Graphics.FillRectangle(brush,e.Bounds);
                TextRenderer.DrawText(e.Graphics,items[e.Index],field.Font,
                    Rectangle.Inflate(e.Bounds,-S(7),0),Paper,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
            };
            Put(field,x,y,width,35);return field;
        }
        public NumericUpDown Number(string title,int y,int value,int min,int max){
            Caption(title,y,0,292).Font=Font;
            var field=new NumericUpDown{Minimum=min,Maximum=max,Value=value,ThousandsSeparator=true,
                AccessibleName=title,TextAlign=HorizontalAlignment.Right,BorderStyle=BorderStyle.FixedSingle,
                BackColor=Raised,ForeColor=Paper};
            Put(field,329,y,137,28);
            return field;
        }
        public void Rule(int y)=>Put(new Control{BackColor=Edge,TabStop=false},2,y,461,1);
    }

    sealed class ScheduleStrip : Control
    {
        public int Start,End;
        public ScheduleStrip(){
            DoubleBuffered=true;
            AccessibleRole=AccessibleRole.Graphic;
            AccessibleName="Daily download hours";
        }
        protected override void OnPaint(PaintEventArgs e){
            var g=e.Graphics;
            float scale=g.Prepare(this),w=Width/scale,h=Height/scale;
            g.Box(1,1,w-2,h-2,12,Ink.Panel,Edge);
            float step=(w-34)/24;
            var hours=new Options{StartHour=Start,EndHour=End};
            for(int i=0;i<24;i++){
                g.Box(18+step*i,20,step-3,28,4,hours.CanRun(i)?Mint:Hex(0x414559));
            }
            for(int i=0;i<=24;i+=6){
                float x=i==0?15:i==24?w-59:17+step*i-22;
                g.TextAt($"{i:00}:00",x,52,44,24,12,Soft,false,
                    i==0?StringAlignment.Near:i==24?StringAlignment.Far:StringAlignment.Center);
            }
        }
    }

    void Settings(){
        var s=manager.Settings;
        const int width=710;
        int height=Math.Clamp((int)(Screen.FromControl(this).WorkingArea.Height/unit)-16,382,490);
        using var f=Sheet("Settings",height,width);
        if(f.CancelButton is Control dismiss)dismiss.TabIndex=22;
        var sections=new (string Title,string Icon)[]{
            ("Downloads","folder"),("Speed limits","balance"),("Schedule","clock"),("App behavior","settings")
        };
        var pages=new List<SettingsPane>();
        for(int i=0;i<sections.Length;i++){
            var (title,icon)=sections[i];
            var tab=new SettingsSection(icon){Text=title,AccessibleName=title,TabIndex=i};
            var page=new SettingsPane(unit){Visible=false,AccessibleName=title,TabIndex=10+i};
            Place(tab,16,79+50*i,158,44);
            Place(page,200,78,width-208,height-159);
            f.Controls.AddRange([tab,page]);
            pages.Add(page);
            tab.CheckedChanged+=(_,_)=>page.Visible=tab.Checked;
            tab.Checked=i==0;
        }
        f.Paint+=(_,e)=>{
            var g=e.Graphics; // Sheet has already applied the device scale.
            g.Line(1,64,width-1,64,Edge);
            g.Line(186,64,186,height-77,Edge);
            g.Line(1,height-77,width-1,height-77,Edge);
            var (glyph,mode,color)=s.Mode switch{
                DownloadMode.FullSpeed=>("bolt","Full speed",Gold),
                DownloadMode.Gaming=>("game","Gaming",Mint),
                _=>("balance","Balanced",Lilac)
            };
            g.IconAt(glyph,25,height-48,20,color);
            g.TextAt(mode+" mode",53,height-58,200,40,14,color,true);
        };

        var files=pages[0];
        files.Caption("Download location",0,heading:true);
        files.Caption("Changing this folder only affects new downloads.",29);
        var destination=new TextBox{ReadOnly=true,AccessibleName="Download location",Text=manager.Downloads,
            BackColor=Raised,ForeColor=Paper,BorderStyle=BorderStyle.FixedSingle};
        using var locationHint=new ToolTip();
        void ShowDestination(){
            locationHint.SetToolTip(destination,destination.Text);
            destination.SelectionStart=destination.TextLength;
            destination.ScrollToCaret();
        }
        f.Shown+=(_,_)=>ShowDestination();
        destination.TextChanged+=(_,_)=>ShowDestination();
        var browse=new ActionButton("Choose","folder",()=>{
            using var picker=new FolderBrowserDialog{
                Description="Choose where to save new downloads",UseDescriptionForTitle=true,
                SelectedPath=destination.Text,ShowNewFolderButton=true
            };
            if(picker.ShowDialog(f)==DialogResult.OK)destination.Text=picker.SelectedPath;
        });
        var reset=new ActionButton("Default","",()=>destination.Text=manager.DefaultDownloads){
            AccessibleDescription="Use the default Korvi downloads folder"};
        files.Put(destination,3,69,268,26);files.Put(browse,280,64,103,35);files.Put(reset,391,64,75,35);
        files.Rule(121);
        files.Caption("After a download finishes",141,heading:true);
        files.Caption("Gaming mode waits to unpack until you switch modes.",169);
        var extract=files.Option("Extract other archives","Unpack ZIP, RAR and 7z archives into a separate folder.",205,s.Extract);
        var online=files.Option("Extract Online-Fix games and apply Fix Repair",
            "Replace matching files only in the newly extracted Game folder.",268,s.ExtractOnlineFix);

        var limits=pages[1];
        limits.Caption("Balanced mode",0,heading:true);
        var jobs=limits.Number("Simultaneous files",40,s.Simultaneous,1,12);
        var streams=limits.Number("Connections per file",78,s.Connections,1,16);
        var cap=limits.Number("Speed limit in KiB/s  (0 = unlimited)",116,s.LimitKiB,0,1000000);
        limits.Rule(156);
        limits.Caption("Gaming mode",166,heading:true);
        var game=limits.Number("Speed limit in KiB/s",202,s.GamingKiB,16,1000000);
        var gamingHint=limits.Caption("",230);
        void ShowLimit(){
            var value=(s with{Mode=DownloadMode.Gaming,LimitKiB=(int)cap.Value,GamingKiB=(int)game.Value}).Rate;
            gamingHint.Text=$"One connection. The lower limit applies ({value:N0} KiB/s).";
        }
        cap.ValueChanged+=(_,_)=>ShowLimit();
        game.ValueChanged+=(_,_)=>ShowLimit();
        ShowLimit();
        limits.Rule(261);
        limits.Caption("Full speed mode",271,heading:true);
        limits.Caption("Up to 16 connections per file with no speed limit.",298);

        var schedule=pages[2];
        schedule.Caption("Daily download window",0,heading:true);
        schedule.Caption("Highlighted hours use this PC’s local time. Keep Manager running.",29);
        var strip=new ScheduleStrip();
        schedule.Put(strip,1,65,465,88);
        schedule.Caption("Start at",164,0,160);
        schedule.Caption("Stop at",164,164,160);
        var hours=Enumerable.Range(0,24).Select(h=>$"{h:00}:00").ToArray();
        var start=schedule.Menu("Start hour",s.StartHour,hours,3,193,148);
        var end=schedule.Menu("End hour",s.EndHour,hours,167,193,148);
        var allDay=new ActionButton("All day","",()=>{start.SelectedIndex=0;end.SelectedIndex=0;});
        schedule.Put(allDay,332,192,134,35);
        var summary=schedule.Caption("",247);
        summary.ForeColor=Mint;summary.Font=Face(Px(15),true);
        schedule.Caption("Manager pauses transfers outside these hours. Equal times allow all day.",282);
        void ShowHours(){
            int from=start.SelectedIndex,to=end.SelectedIndex;
            strip.Start=from;strip.End=to;
            summary.Text=from==to?"Downloads can run all day.":
                $"Downloads run from {hours[from]} to {hours[to]}"+(from>to?" the next day.":".");
            strip.AccessibleDescription=summary.Text;
            strip.Invalidate();
        }
        start.SelectedIndexChanged+=(_,_)=>ShowHours();
        end.SelectedIndexChanged+=(_,_)=>ShowHours();
        ShowHours();

        var app=pages[3];
        app.Caption("Startup and closing",0,heading:true);
        var boot=app.Option("Start at Windows sign-in","Open Manager in the system tray when you sign in.",41,false);
        boot.Enabled=Bridge.IsInstalled;
        if(boot.Enabled){
            try{boot.Checked=Bridge.AutoLaunch;}
            catch(Exception ex) when(ex is System.Security.SecurityException or UnauthorizedAccessException){boot.Enabled=false;}
        }
        if(!boot.Enabled)boot.AccessibleDescription=Bridge.IsInstalled?"Restricted by Windows.":"Available in the installed app.";
        app.Caption("When closing the window",115,0,240).Font=Face(Px(14),true);
        var closeMode=app.Menu("When closing the window",(int)s.OnClose,["Ask every time","Minimize to tray","Exit the app"],254,110,212);
        app.Caption("Minimizing keeps transfers running. Exiting saves your queue.",151);
        app.Rule(196);
        app.Caption("Notifications",219,heading:true);
        var alert=app.Option("Desktop notifications","Gaming mode always mutes Manager alerts.",262,s.Notify);

        var cancel=Choice(f,"Cancel","",width-312,107,DialogResult.Cancel);
        cancel.TabIndex=21;
        var save=Choice(f,"Save settings","check",width-193,169,DialogResult.OK,true);
        save.TabIndex=20;f.AcceptButton=save;
        f.FormClosing+=(_,e)=>{
            if(f.DialogResult!=DialogResult.OK)return;
            try{
                manager.Configure(s with{
                    DownloadRoot=destination.Text,Simultaneous=(int)jobs.Value,Connections=(int)streams.Value,
                    LimitKiB=(int)cap.Value,GamingKiB=(int)game.Value,StartHour=start.SelectedIndex,EndHour=end.SelectedIndex,
                    Extract=extract.Checked,ExtractOnlineFix=online.Checked,Notify=alert.Checked,OnClose=(CloseAction)closeMode.SelectedIndex
                });
            }catch(Exception ex){
                e.Cancel=true;
                MessageBox.Show(f,ErrorAdvice.Explain(ex),"Could not save settings",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        };
        if(f.ShowDialog(this)!=DialogResult.OK)return;
        nextSpace=0;
        if(boot.Enabled && Bridge.AutoLaunch!=boot.Checked)Bridge.AutoLaunch=boot.Checked;
        ApplyMode();Pump();
    }
}
