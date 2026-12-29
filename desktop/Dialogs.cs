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
                case "folder":
                    if(list.FolderTargets(item).Length>1)ShowActions(item,foldersOnly:true);
                    else OpenFolder(manager.Folder(item));
                    return;
                case "mediaFolder":OpenFolder(manager.Folder(item));return;
                case "audio":OpenAudio(Path.Combine(manager.Folder(item),item.Name));return;
                case "details":Details(list.DetailsTarget(item));return;
                case "connections":ShowConnections(this,list.ConnectionTarget(item));return;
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
        }catch(Exception ex){MessageBox.Show(this,ErrorAdvice.Explain(ex),"Korvi Manager",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }
    void ShowActions(Transfer item,bool foldersOnly=false){
        while(menu.Items.Count>0){var last=menu.Items[0];menu.Items.RemoveAt(0);last.Dispose();}
        menu.ShowImageMargin=false;menu.Font=Face(Px(14));
        menu.BackColor=Raised;menu.ForeColor=Paper;
        menu.Renderer=new DarkMenu();
        var selection=list.SelectedFiles();
        if(!selection.Contains(item))selection=[item];
        void Option(string name,string command,bool group=false,Transfer? target=null){
            var many=selection.Count(t=>Allowed(t,command));
            if((group?many==0:!Allowed(item,command)))return;
            var title=group && selection.Length>1?name+" ("+many+")":name;
            var entry=menu.Items.Add(title,null,(_,_)=>Execute(target??item,command));
            entry.Padding=new Padding(10,6,14,6);
        }
        var folders=list.FolderTargets(item);
        if(folders.Length>1){
            foreach(var file in folders)
                Option("Open "+FileCategories.For(file.Name).ToLowerInvariant()+" folder","mediaFolder",target:file);
            if(foldersOnly){menu.Show(Cursor.Position);return;}
        }else Option("Open folder","folder");
        if(manager.Settings.ExtractOnlineFix)Option("Retry extraction","extract");
        Option("Review torrent","review");Option("Details","details");
        Option("Connections","connections");
        if(item.State=="Complete" && !item.Torrent && FileCategories.For(item.Name) is "Audio" or "Video")
            Option("Extract audio…","audio");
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
    ActionButton Choice(Form f,string label,string glyph,int x,int width,DialogResult result,bool primary=false){
        var b=new ActionButton(label,glyph,()=>{},primary){DialogResult=result};
        Place(b,x,f.ClientSize.Height/unit-62,width,39);
        f.Controls.Add(b);
        return b;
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
    sealed class EntryException(string message):Exception(message);
    enum ManualField { Link, File, Folder, Hash }
    static bool IsMagnet(string link)=>link.StartsWith("magnet:?",StringComparison.OrdinalIgnoreCase);
    static string SourceFile(Uri url)=>Uri.UnescapeDataString(Path.GetFileName(url.AbsolutePath));
    static bool TorrentName(string name)=>name.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase);
    static bool HasFileName(string name)=>Path.HasExtension(name) && Path.GetExtension(name).ToLowerInvariant()
        is not (".php" or ".asp" or ".aspx" or ".ashx" or ".jsp" or ".cgi" or ".html" or ".htm");

    // Validate before adding a row. Keep the user's entries when a field needs correcting.
    static (Input File,string Title) ManualInput(string link,string file,string folder,string sha,out ManualField field){
        link=link.Trim();file=file.Trim();folder=folder.Trim();sha=sha.Trim();
        field=ManualField.Link;
        if(link.Length==0)throw new EntryException("Paste a direct HTTPS link or a magnet link. For a file on this PC, choose Open torrent.");
        if(link.Length>8192)throw new EntryException("This link exceeds 8,192 characters. Use a shorter link or open a local .torrent file.");
        bool magnet=IsMagnet(link);
        string baseName="";
        if(magnet){
            if(!MonoTorrent.MagnetLink.TryParse(link,out var parsed))
                throw new EntryException("The magnet link is incomplete. Copy the full magnet link, including its xt identifier.");
            if(folder=="" && !string.IsNullOrWhiteSpace(parsed.Name))folder=DownloadFolders.Title(parsed.Name,"");
        }else{
            if(link.StartsWith("magnet:",StringComparison.OrdinalIgnoreCase))
                throw new EntryException("Copy the full magnet link. It should start with magnet:? and include an xt identifier.");
            baseName=SourceFile(Guard.Web(link));
        }

        field=ManualField.File;
        bool torrent=magnet || TorrentName(baseName) || TorrentName(file);
        if(file.Length==0){
            if(magnet)file="Magnet.torrent";
            else if(!HasFileName(baseName))
                throw new EntryException("Korvi could not find the file name in this link. Enter the original name, such as archive.zip or sample.torrent.");
            else file=baseName;
        }
        if(torrent && !TorrentName(file)){
            if(Path.HasExtension(file))throw new EntryException("Use a name ending in .torrent for torrent metadata, or leave File name blank.");
            file+=".torrent";
        }
        Guard.Payload(file);
        field=ManualField.Folder;
        if(folder.Length>350)throw new EntryException("Shorten the game folder name to 350 characters or fewer.");
        field=ManualField.Hash;
        if(sha.Length>0 && (sha.Length!=64 || !sha.All(char.IsAsciiHexDigit)))
            throw new EntryException("Enter a 64-character SHA-256 checksum using 0–9 and A–F, or leave this field blank.");
        return (new Input(file,[link],sha.Length==0?null:sha,Torrent:torrent),folder==""?file:folder);
    }

    void Add(){
        using var f=Sheet("Add download",421,588);
        if(f.CancelButton is Control dismiss)dismiss.TabIndex=8;
        TextBox? invalid=null;
        TextBox Entry(string name,string placeholder,int y,int index){
            LabelAt(f,name,24,y,139,30,14,true);
            var box=new TextBox{AccessibleName=name,PlaceholderText=placeholder,TabIndex=index,
                BackColor=Raised,ForeColor=Paper,BorderStyle=BorderStyle.None};
            var area=new Rectangle(Px(166),Px(y-4),Px(399),Px(38));
            box.GotFocus+=(_,_)=>f.Invalidate(area);
            box.LostFocus+=(_,_)=>f.Invalidate(area);
            f.Paint+=(_,e)=>e.Graphics.Box(167,y-3,397,36,8,Raised,invalid==box?Red:box.Focused?Lilac:Edge);
            Place(box,177,y+6,377,23);f.Controls.Add(box);return box;
        }
        var link=Entry("HTTPS or magnet","Paste a direct link or magnet link",71,0);
        var file=Entry("File name","Use the name in the link",118,1);
        var game=Entry("Game folder","Use the file name",165,2);
        var sha=Entry("SHA-256 (optional)","Optional checksum",212,3);
        TextBox[] fields=[link,file,game,sha];
        var hint=new Label{UseMnemonic=false,ForeColor=Soft,Font=Face(Px(13)),TextAlign=ContentAlignment.MiddleLeft};
        Place(hint,24,261,540,65);f.Controls.Add(hint);
        var problem=new Label{UseMnemonic=false,ForeColor=Red,Font=Face(Px(14)),
            TextAlign=ContentAlignment.MiddleLeft,AccessibleRole=AccessibleRole.Alert};
        Place(problem,24,258,540,76);f.Controls.Add(problem);
        void ShowInputHint(){
            if(invalid!=null){invalid=null;f.Invalidate();}
            problem.Text="";hint.Visible=true;problem.Visible=false;
            var raw=link.Text.Trim();
            bool magnet=IsMagnet(raw);
            string candidate="";
            if(!magnet && raw.Length<=8192 && Uri.TryCreate(raw,UriKind.Absolute,out var uri) && uri.Scheme=="https")
                candidate=SourceFile(uri);
            bool torrent=magnet || TorrentName(candidate) || TorrentName(file.Text.Trim());
            file.PlaceholderText=magnet?"Magnet.torrent":HasFileName(candidate)?candidate:
                raw.Length==0?"Use the name in the link":"Enter the original name and extension";
            var category=FileCategories.For(file.Text.Trim().Length>0?file.Text.Trim():candidate);
            game.PlaceholderText=magnet?"Use the magnet title when available":
                !torrent && FileCategories.IsMedia(category)?manager.CategoryFolder(category):"Use the file name";
            sha.PlaceholderText=torrent?"Optional SHA-256 of the .torrent file":"Optional checksum";
            hint.Text=Path.GetExtension(candidate).ToLowerInvariant() is ".m3u8" or ".mpd"?
                "This is a playlist. Choose Add download to inspect available qualities and tracks.":magnet
                ?"Choose Review torrent in the queue to allow peer contact, then review the files. Peers can see your IP."
                :torrent?"After Korvi reads the metadata, choose Review torrent in the queue to confirm the files before downloading."
                :"For a link without a file name, enter the original name and extension. Use Open torrent for a .torrent file already on this PC.";
        }
        foreach(var box in fields)box.TextChanged+=(_,_)=>ShowInputHint();
        ShowInputHint();
        var local=Choice(f,"Open torrent","torrent",24,155,DialogResult.None);
        local.TabIndex=6;
        local.Click+=(_,_)=>{if(TryImportTorrent(f))f.DialogResult=DialogResult.OK;};
        Choice(f,"Cancel","",268,105,DialogResult.Cancel).TabIndex=5;
        var addFile=Choice(f,"Add download","add",383,181,DialogResult.None,true);
        addFile.TabIndex=4;f.AcceptButton=addFile;
        f.ActiveControl=link;
        addFile.Click+=(_,_)=>{
            ManualField field=ManualField.Link;
            bool ready=false;
            try{
                var url=link.Text.Trim();
                if(Uri.TryCreate(url,UriKind.Absolute,out var media) && media.Scheme=="https" && FileCategories.IsStream(url)){
                    if(StreamPicker(url,null,f))f.DialogResult=DialogResult.OK;
                    return;
                }
                var input=ManualInput(link.Text,file.Text,game.Text,sha.Text,out field);
                ready=true;
                var category=FileCategories.For(input.File.Name);
                var batch=Guid.NewGuid().ToString();
                if(!input.File.Torrent && string.IsNullOrWhiteSpace(game.Text) && FileCategories.IsMedia(category))
                    manager.AddLinks(batch,input.Title,[input.File],category);
                else manager.Add(batch,input.Title,[input.File]);
                f.DialogResult=DialogResult.OK;
            }catch(Exception ex){
                problem.Text=ex is EntryException?ex.Message:ErrorAdvice.Explain(ex);
                hint.Visible=false;problem.Visible=true;
                if(!ready){
                    invalid=fields[(int)field];
                    invalid.Focus();invalid.SelectAll();f.Invalidate();
                }
                problem.AccessibilityObject.RaiseAutomationNotification(
                    System.Windows.Forms.Automation.AutomationNotificationKind.ActionAborted,
                    System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent,problem.Text);
            }
        };
        if(f.ShowDialog(this)==DialogResult.OK)SelectNewest();
    }
    void SelectNewest(){
        search.Clear();filter=0;Pump();
        if(list.Items.Count==0)return;
        list.ClearSelected();list.SelectedIndex=list.Items.Count-1;
    }
    void ImportTorrent(){
        if(TryImportTorrent(this))SelectNewest();
    }
    bool TryImportTorrent(Form owner){
        using var picker=new OpenFileDialog{
            Title="Open a torrent to review its files",Filter="BitTorrent metadata (*.torrent)|*.torrent",
            CheckFileExists=true,Multiselect=false
        };
        if(picker.ShowDialog(owner)!=DialogResult.OK)return false;
        try{
            manager.ImportTorrent(picker.FileName);
            return true;
        }catch(Exception ex){
            string tip=ErrorAdvice.Code(ex)=="InvalidTorrent"?"\n\nFor a magnet link, use Add download.":"";
            MessageBox.Show(owner,ErrorAdvice.Explain(ex)+tip,
                "Could not open torrent",MessageBoxButtons.OK,MessageBoxIcon.Warning);
            return false;
        }
    }
    void Details(Transfer t){
        using var f=Sheet("Transfer details",414,600);
        var text=new TextBox{ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,
            BorderStyle=BorderStyle.None,BackColor=Back,ForeColor=Soft,
            Text=string.Join(Environment.NewLine,[t.Title,t.Name,"",t.State+"  "+t.Detail,
                Format.Bytes(t.Bytes)+" / "+Format.Bytes(t.Size)+"     "+t.Streams+" connections",
                manager.Folder(t),"",t.TorrentSummary?.Replace("\n",Environment.NewLine)??t.Hash??""])};
        Place(text,26,70,548,250);f.Controls.Add(text);
        Choice(f,"Open folder","folder",24,142,DialogResult.Yes);
        Choice(f,"Connections","links",175,151,DialogResult.None).Click+=(_,_)=>ShowConnections(f,t);
        Choice(f,"Diagnostics","info",335,140,DialogResult.None).Click+=(_,_)=>ShowDiagnostics(f,t);
        f.AcceptButton=Choice(f,"Done","",484,92,DialogResult.OK,true);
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

// A batch menu should explain the file that needs attention. An individual
// child still opens its own details, including when the header is expanded.
sealed partial class TransferList
{
    internal Transfer[] FolderTargets(Transfer item){
        if(!item.SharedMediaFolder || SelectedItems.Contains(item))return [item];
        var batch=SelectedItems.OfType<Bundle>().FirstOrDefault(b=>b.First==item);
        return batch?.Files.DistinctBy(file=>file.DownloadRoot,StringComparer.OrdinalIgnoreCase).ToArray()??[item];
    }

    internal Transfer DetailsTarget(Transfer item){
        if(SelectedItems.Contains(item))return item;
        var batch=SelectedItems.OfType<Bundle>().FirstOrDefault(b=>b.First==item);
        return batch?.Files.FirstOrDefault(f=>f.State=="Failed" || f.ExtractionFailed)??item;
    }
}
