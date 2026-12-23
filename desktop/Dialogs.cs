using System.Diagnostics;
using static Korvi.Ink;

namespace Korvi;

sealed partial class Window
{
    internal static bool CanPause(Transfer t)=>t.State is "Queued" or "Waiting" or "Connecting" or "Downloading" or "Checking" or "Refresh" or "Metadata";
    static bool Allowed(Transfer t,string cmd)=>!t.Removing && cmd switch{
        "pause"=>CanPause(t),"resume"=>t.State=="Paused","retry"=>t.State is "Failed" or "Cancelled" or "Waiting" or "Refresh",
        "remove" or "delete"=>true,
        "extract"=>t.ExtractionFailed && !t.RepairCheckFailed && t.FromOnlineFix && !t.Busy,
        "review"=>t.State=="Review" && !t.Busy,
        "cancel"=>t.State is not ("Complete" or "Cancelled" or "Extracting"),_=>true
    };
    static void OpenFolder(string path){
        Guard.SafeDirectory(path);
        Process.Start(new ProcessStartInfo(path){UseShellExecute=true});
    }
    void PauseAll(){
        var all=manager.List();
        var cmd=all.Any(CanPause)?"pause":"resume";
        manager.ControlMany(all.Where(t=>Allowed(t,cmd)),cmd);
        Pump();
    }
    async void Execute(Transfer item,string command){
        try{
            switch(command){
                case "folder":OpenFolder(manager.Folder(item));return;
                case "details":Details(item);return;
                case "review":Review(item);return;
                case "menu":ShowActions(item);return;
            }
            var selected=list.SelectedFiles();
            if(!selected.Contains(item))selected=[item];
            selected=selected.Where(t=>Allowed(t,command)).ToArray();
            if(selected.Length==0)return;
            if(command=="cancel" && !ConfirmStop(selected.Length))return;
            if(command is "delete" or "remove"){
                bool delete=command=="delete";
                if(!ConfirmRemoval(selected,delete))return;
                await manager.RemoveAsync(selected,delete);
            }else manager.ControlMany(selected,command);
            Pump();
        }catch(Exception ex){MessageBox.Show(this,ex.Message,"Korvi Manager",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    void ShowActions(Transfer item){
        while(menu.Items.Count>0){var last=menu.Items[0];menu.Items.RemoveAt(0);last.Dispose();}
        menu.ShowImageMargin=false;menu.Font=Face(Px(14));
        menu.BackColor=Raised;menu.ForeColor=Paper;
        menu.Renderer=new DarkMenu();
        var selection=list.SelectedFiles();
        if(!selection.Contains(item))selection=[item];
        void Option(string name,string command,bool group=false){
            var many=selection.Count(t=>Allowed(t,command));
            if((group?many==0:!Allowed(item,command)))return;
            var title=group && selection.Length>1?name+" ("+many+")":name;
            var entry=menu.Items.Add(title,null,(_,_)=>Execute(item,command));
            entry.Padding=new Padding(10,6,14,6);
        }
        if(manager.Settings.ExtractOnlineFix)Option("Retry extraction","extract");
        Option("Review torrent","review");Option("Open game folder","folder");Option("Details","details");
        menu.Items.Add(new ToolStripSeparator());
        Option("Pause","pause",true);Option("Resume","resume",true);Option("Retry","retry",true);
        Option("Cancel download","cancel",true);
        Option("Remove from list…","remove",true);
        Option("Delete download and files…","delete",true);
        var location=Cursor.Position;
        if(!list.RectangleToScreen(list.ClientRectangle).Contains(location))
            location=list.PointToScreen(new Point(list.Width-150,list.GetItemRectangle(list.IndexOfFile(item)).Top+10));
        menu.Show(location);
    }
    sealed class DarkMenu:ToolStripProfessionalRenderer{
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
            if(e.Item.Selected)e.Graphics.Box(3,1,e.Item.Width-6,e.Item.Height-2,6,Hex(0x43415c));
        }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
            e.TextColor=Paper;base.OnRenderItemText(e);
        }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){}
    }
    Form Sheet(string title,int height,int width=520){
        var f=new Form{
            Text=title,Font=Face(Px(14)),AutoScaleMode=AutoScaleMode.None,BackColor=Back,ForeColor=Paper,
            ClientSize=new(Px(width),Px(height)),FormBorderStyle=FormBorderStyle.None,
            ShowInTaskbar=false,StartPosition=FormStartPosition.CenterParent,KeyPreview=true
        };
        f.Paint+=(_,e)=>{
            var g=e.Graphics;g.Prepare(f);
            g.Box(.5f,.5f,width-1,height-1,0,Color.Transparent,Hex(0x45485f));
            g.TextAt(title,23,14,width-78,40,22,Paper,true);
        };
        var dismiss=new ActionButton("","close",()=>f.DialogResult=DialogResult.Cancel){AccessibleName="Cancel",DialogResult=DialogResult.Cancel};
        Place(dismiss,width-53,16,34,34);f.Controls.Add(dismiss);f.CancelButton=dismiss;
        return f;
    }
    void LabelAt(Form f,string text,float x,float y,float w,float h,int size=14,bool strong=false){
        var label=new Label{Text=text,ForeColor=strong?Paper:Soft,Font=Face(Px(size),strong),TextAlign=ContentAlignment.MiddleLeft,UseMnemonic=false};
        Place(label,x,y,w,h);f.Controls.Add(label);
    }
    void Field(Form f,string label,int y,Control field,int start=252){
        LabelAt(f,label,25,y,start-35,30);
        field.BackColor=Raised;field.ForeColor=Paper;field.AccessibleName=label;
        Place(field,start,y+3,520-start-26,30);f.Controls.Add(field);
    }
    ActionButton Choice(Form f,string label,string glyph,int x,int width,DialogResult result,bool primary=false){
        var b=new ActionButton(label,glyph,()=>{},primary){DialogResult=result};
        Place(b,x,f.ClientSize.Height/unit-62,width,39);
        f.Controls.Add(b);
        return b;
    }
    bool Confirm(Form f,string label){
        int w=(int)Math.Round(f.ClientSize.Width/unit);
        Choice(f,"Cancel","",24,103,DialogResult.Cancel);
        f.AcceptButton=Choice(f,label,"",w-199,175,DialogResult.OK,true);
        return f.ShowDialog(this)==DialogResult.OK;
    }
    bool ConfirmRemoval(Transfer[] selected,bool delete){
        string subject=selected.Length==1?"download":selected.Length+" downloads";
        using var f=Sheet((delete?"Delete ":"Remove ")+subject+"?",244);
        var first=selected[0];
        string note=selected.Length==1?first.Name:
            selected.Select(t=>t.Title).Distinct().Count()+" packages selected";
        LabelAt(f,note.Length>96?note[..93]+"…":note,25,55,466,46,14,true);
        LabelAt(f,delete
            ?"Stops selected transfers and permanently deletes their downloaded and partial files. Extracted copies stay on disk."
            :"Stops selected transfers and removes them from the list. All files stay on disk. You won’t be able to resume from this list.",
            25,100,466,71);
        f.AcceptButton=Choice(f,"Cancel","",24,115,DialogResult.Cancel);
        Choice(f,delete?"Delete files":"Remove from list","",292,204,DialogResult.OK,true);
        return f.ShowDialog(this)==DialogResult.OK;
    }
    bool ConfirmStop(int count){
        using var f=Sheet("Cancel downloads?",208);
        LabelAt(f,$"Stop {count} selected file"+(count==1?"":"s")+"? Partial data stays on disk so you can retry later.",25,58,466,60);
        Choice(f,"Keep downloading","",24,188,DialogResult.Cancel);
        Choice(f,"Cancel download","",304,192,DialogResult.OK,true);
        return f.ShowDialog(this)==DialogResult.OK;
    }
    Form CloseSheet(out CheckBox remember){
        var f=Sheet("Close Korvi Manager?",258);
        LabelAt(f,"Minimize to the system tray to keep downloading. Exit stops transfers and saves your queue for the next launch.",25,55,464,61);
        remember=new CheckBox{Text="Don’t ask again",ForeColor=Paper,BackColor=Back};
        Place(remember,25,119,440,26);f.Controls.Add(remember);
        LabelAt(f,"You can change this later in Settings.",46,144,433,24,13);
        Choice(f,"Exit app","close",24,145,DialogResult.No);
        f.AcceptButton=Choice(f,"Minimize to tray","tray",299,197,DialogResult.Yes,true);
        return f;
    }
    static CloseAction ResolveClose(DialogResult result)=>result switch{
        DialogResult.Yes=>CloseAction.Tray,DialogResult.No=>CloseAction.Exit,_=>CloseAction.Ask
    };
    CloseAction AskClose(){
        using var f=CloseSheet(out var remember);
        var action=ResolveClose(f.ShowDialog(this));
        if(remember.Checked && action!=CloseAction.Ask){
            try{manager.Configure(manager.Settings with{OnClose=action});}
            catch(Exception ex){MessageBox.Show(this,ex.Message,"Could not remember close action");return CloseAction.Ask;}
        }
        return action;
    }
    void Settings(){
        var s=manager.Settings;
        using var f=Sheet("Settings",657);
        LabelAt(f,"Download location",25,53,179,26,15,true);
        LabelAt(f,"Applies to new downloads only",208,54,288,24,13);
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
        var reset=new ActionButton("Default","",()=>destination.Text=manager.DefaultDownloads);
        Place(destination,25,88,276,26);Place(browse,309,82,103,34);Place(reset,419,82,76,34);
        f.Controls.AddRange([destination,browse,reset]);
        LabelAt(f,"Balanced mode",25,125,460,25,15,true);
        NumericUpDown Number(int y,string label,int value,int min,int max){
            var n=new NumericUpDown{Minimum=min,Maximum=max,Value=value,ThousandsSeparator=true};
            Field(f,label,y,n);return n;
        }
        var jobs=Number(152,"Simultaneous files",s.Simultaneous,1,12);
        var streams=Number(185,"Connections per file",s.Connections,1,16);
        var cap=Number(218,"KiB/s limit (0 = unlimited)",s.LimitKiB,0,1000000);
        LabelAt(f,"Gaming mode",25,255,460,25,15,true);
        var game=Number(282,"KiB/s limit",s.GamingKiB,16,1000000);
        LabelAt(f,"One new stream at a time. Alerts muted. Extraction deferred.",25,315,470,22,13);
        LabelAt(f,"Schedule and behavior",25,345,460,25,15,true);
        var start=Number(373,"Start hour (local)",s.StartHour,0,23);
        var end=Number(407,"End hour (same = all day)",s.EndHour,0,23);
        var closeMode=new ComboBox{DropDownStyle=ComboBoxStyle.DropDownList,FlatStyle=FlatStyle.Flat};
        closeMode.Items.AddRange(["Ask every time","Minimize to tray","Exit the app"]);
        closeMode.SelectedIndex=(int)s.OnClose;
        Field(f,"When closing the window",441,closeMode);
        CheckBox Option(string title,bool value,int x,int y,int width){
            var field=new CheckBox{Text=title,Checked=value,ForeColor=Paper};
            Place(field,x,y,width,24);f.Controls.Add(field);return field;
        }
        var extract=Option("Extract other archives",s.Extract,25,481,225);
        var online=Option("Extract Online-Fix games and apply Fix Repair",s.ExtractOnlineFix,25,541,470);
        online.AccessibleName="Extract Online-Fix games and apply Fix Repair";
        LabelAt(f,"Replaces matching files only in the newly extracted Game folder.",45,565,455,21,12);
        var alert=Option("Desktop notifications",s.Notify,252,481,242);
        var boot=Option("Start at Windows sign-in",false,25,513,230);
        boot.Enabled=Bridge.IsInstalled;
        if(boot.Enabled){
            try{boot.Checked=Bridge.AutoLaunch;}
            catch(Exception ex) when(ex is System.Security.SecurityException or UnauthorizedAccessException){boot.Enabled=false;}
        }
        if(!boot.Enabled)LabelAt(f,Bridge.IsInstalled?"Restricted by Windows":"Available in the installed app",252,512,246,24,12);
        f.FormClosing+=(_,e)=>{
            if(f.DialogResult!=DialogResult.OK)return;
            try{
                manager.Configure(s with{
                    DownloadRoot=destination.Text,Simultaneous=(int)jobs.Value,Connections=(int)streams.Value,
                    LimitKiB=(int)cap.Value,GamingKiB=(int)game.Value,StartHour=(int)start.Value,EndHour=(int)end.Value,
                    Extract=extract.Checked,ExtractOnlineFix=online.Checked,Notify=alert.Checked,OnClose=(CloseAction)closeMode.SelectedIndex
                });
            }catch(Exception ex){
                e.Cancel=true;
                MessageBox.Show(f,ex.Message,"Could not save settings",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            }
        };
        if(!Confirm(f,"Save settings"))return;
        nextSpace=0;
        if(boot.Enabled && Bridge.AutoLaunch!=boot.Checked)Bridge.AutoLaunch=boot.Checked;
        ApplyMode();Pump();
    }
    void Add(){
        using var f=Sheet("Add download",346);
        TextBox link=new(),file=new(),sha=new(),game=new();
        link.PlaceholderText="https://…";file.PlaceholderText="Derive from URL";
        game.PlaceholderText="Derive from file name";sha.PlaceholderText="Optional";
        Field(f,"HTTPS or magnet",70,link,168);Field(f,"File name",117,file,168);
        Field(f,"Game folder",164,game,168);Field(f,"SHA-256",211,sha,168);
        while(Confirm(f,"Add download")){
            try{
                var url=link.Text.Trim();
                bool magnet=url.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase);
                var name=file.Text.Trim();
                if(name=="")name=magnet?"Magnet.torrent":Uri.UnescapeDataString(Path.GetFileName(Guard.Web(url).AbsolutePath));
                var title=game.Text.Trim();
                if(title=="" && magnet)title=MonoTorrent.MagnetLink.Parse(url).Name??"";
                manager.Add(Guid.NewGuid().ToString(),title==""?name:title,[new(name,[url],sha.Text==""?null:sha.Text.Trim(),Torrent:magnet||name.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase))]);
                SelectNewest();return;
            }catch(Exception ex){MessageBox.Show(this,ex.Message,"Check the transfer");}
        }
    }
    void SelectNewest(){
        search.Clear();filter=0;Pump();
        if(list.Items.Count==0)return;
        list.ClearSelected();list.SelectedIndex=list.Items.Count-1;
    }
    void ImportTorrent(){
        using var picker=new OpenFileDialog{Filter="BitTorrent metadata (*.torrent)|*.torrent",CheckFileExists=true};
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        manager.ImportTorrent(picker.FileName);SelectNewest();
    }
    void Details(Transfer t){
        using var f=Sheet("Transfer details",414,600);
        var text=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
            BorderStyle=BorderStyle.None,BackColor=Back,ForeColor=Soft,
            Text=string.Join(Environment.NewLine,[t.Title,t.Name,"",t.State+"  "+t.Detail,
                Format.Bytes(t.Bytes)+" / "+Format.Bytes(t.Size)+"     "+t.Streams+" connections",
                manager.Folder(t),"",t.TorrentSummary?.Replace("\n",Environment.NewLine)??t.Hash??""])};
        Place(text,26,70,548,250);f.Controls.Add(text);
        Choice(f,"Open game folder","folder",24,197,DialogResult.Yes);
        f.AcceptButton=Choice(f,"Done","",458,118,DialogResult.OK,true);
        if(f.ShowDialog(this)==DialogResult.Yes)OpenFolder(manager.Folder(t));
    }
    void Review(Transfer t){
        if(!Allowed(t,"review"))return;
        if(t.MetadataReview){
            if(MessageBox.Show(this,t.TorrentSummary+"\n\nAllow peer contact to fetch file names and sizes? This exposes your IP. You will be asked again before downloading files.",
                "Confirm peer contact",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)
                manager.Control(t.Id,"approve");
            return;
        }
        using var dialog=Sheet("Review torrent",540,580);
        var title=new TextBox{ReadOnly=true,Multiline=true,BackColor=Back,ForeColor=Paper,BorderStyle=BorderStyle.None,
            Text=string.Join(Environment.NewLine,(t.TorrentSummary ?? "").Split('\n').Take(3)),ScrollBars=ScrollBars.Vertical};
        Place(title,24,63,532,86);
        var files=new ListBox{BackColor=Ink.Panel,ForeColor=Paper,HorizontalScrollbar=true,BorderStyle=BorderStyle.None};
        Place(files,24,155,532,219);
        files.Items.AddRange(manager.Members(t));
        LabelAt(dialog,"Verify the file list and hash independently. Hashes cannot prove safety. Peers can see your IP and the client may upload pieces. Scan downloaded files before opening them.",24,377,530,80);
        dialog.Controls.AddRange([title,files]);
        var back=Choice(dialog,"Back","",24,115,DialogResult.Cancel);dialog.AcceptButton=back;
        Choice(dialog,"Start download","",384,172,DialogResult.Yes,true);
        if(dialog.ShowDialog(this)==DialogResult.Yes)manager.Control(t.Id,"approve");
    }
}
