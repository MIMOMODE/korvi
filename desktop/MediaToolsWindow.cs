using System.Diagnostics;
using static Korvi.Ink;

namespace Korvi;

sealed partial class Window
{
    // Suggest known local installs only. The user reviews the paths and hashes
    // before anything runs, including a version check.
    static string SuggestedRuntime(){
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string programs=Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string[] common=[Path.Combine(profile,".deno","bin","deno.exe"),Path.Combine(programs,"nodejs","node.exe")];
        if(common.FirstOrDefault(File.Exists) is string installed)return installed;
        string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string winget=Path.Combine(local,"Microsoft","WinGet","Packages","OpenJS.NodeJS.LTS_Microsoft.Winget.Source_8wekyb3d8bbwe");
        try{
            if(Directory.Exists(winget) && !File.GetAttributes(winget).HasFlag(FileAttributes.ReparsePoint)){
                foreach(var dir in Directory.EnumerateDirectories(winget,"node-v*-win-x64").Take(12)){
                    var path=Path.Combine(dir,"node.exe");
                    if(File.Exists(path))return path;
                }
            }
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException){}
        return "";
    }

    internal bool ConfigureMediaTools(bool youtube,CaptureRequest? queued=null){
        int offset=youtube?164:0;
        using var form=Sheet(youtube?"YouTube tools":"Media tools",314+offset,658);
        using var life=CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        var ct=life.Token;
        var current=youtube?MediaTools.ConfiguredYouTube():null;
        bool pending=queued!=null;
        var status=LinkStatus(form,24,165+offset,610,62);
        LabelAt(form,"Select trusted Windows builds. Korvi remembers your choices for this account.",24,53,610,24,14);
        TextBox? downloader=null,runtime=null;
        var folder=LinkField(form,"FFmpeg folder","Select the folder with ffmpeg.exe and ffprobe.exe",24,119+offset,493,34);
        if(youtube){
            LabelAt(form,"1.   YouTube downloader   ·   yt-dlp.exe",24,89,330,26,15,true);
            WebLink("Get yt-dlp","https://github.com/yt-dlp/yt-dlp/releases/latest",507,89,126);
            downloader=LinkField(form,"YouTube downloader","Select yt-dlp.exe",24,119,493,34);
            LabelAt(form,"2.   Deno 2.3+ or Node.js 22+",24,171,316,26,15,true);
            WebLink("Get Deno","https://docs.deno.com/runtime/getting_started/installation/",391,171,106);
            WebLink("Get Node.js","https://nodejs.org/en/download/",507,171,126);
            runtime=LinkField(form,"JavaScript runtime","Select deno.exe (2.3+) or node.exe (22+)",24,201,493,34);
            Tool(form,"Browse","",527,120,106,()=>Browse(downloader,"yt-dlp.exe"));
            Tool(form,"Browse","",527,202,106,()=>Browse(runtime,"deno.exe;node.exe"));
        }
        LabelAt(form,(youtube?"3.   ":"")+"Folder with ffmpeg.exe and ffprobe.exe",24,89+offset,465,26,15,true);
        WebLink("Get FFmpeg","https://ffmpeg.org/download.html#build-windows",507,89+offset,126);
        Tool(form,"Browse","",527,120+offset,106,()=>{
            using var picker=new FolderBrowserDialog{
                Description="Choose the folder containing ffmpeg.exe and ffprobe.exe",
                UseDescriptionForTitle=true,ShowNewFolderButton=false,SelectedPath=folder.Text
            };
            if(picker.ShowDialog(form)==DialogResult.OK)folder.Text=picker.SelectedPath;
        });
        status.AccessibleRole=AccessibleRole.StatusBar;
        status.Text=queued!=null?$"After approval Korvi will queue this file from {new Uri(queued.Source).IdnHost}\n{queued.Name}":
            "Browse to yt-dlp.exe to detect other tools in the same folder. Audio exports and video imports share the FFmpeg folder.";
        var progress=new ProgressBar{Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=30,Visible=false};
        Place(progress,24,233+offset,610,4);form.Controls.Add(progress);

        var disable=Choice(form,"Disable YouTube","",24,162,DialogResult.None);
        disable.Visible=current!=null;
        disable.Click+=(_,_)=>{
            try{
                MediaTools.DisconnectYouTube();
                form.DialogResult=DialogResult.Cancel;
            }catch(Exception e){Error(e);}
        };
        var cancel=Choice(form,"Cancel","",333,112,DialogResult.Cancel);
        var save=Choice(form,pending?"Save and queue":"Save tools","check",456,177,DialogResult.None,true);
        form.AcceptButton=save;
        var original=new HashSet<Control>();
        save.Click+=(_,_)=>SaveTools();
        form.FormClosing+=(_,_)=>life.Cancel();

        string local=Path.Combine(Bridge.Root,"tools","yt-dlp.exe");
        folder.Text=MediaTools.SuggestedDirectory()??"";
        if(downloader!=null && runtime!=null){
            downloader.Text=current?.Downloader??(File.Exists(local)?local:"");
            runtime.Text=current?.Runtime??"";
            if(downloader.TextLength>0)SuggestCompanions(downloader.Text);
            if(runtime.TextLength==0)runtime.Text=SuggestedRuntime();
        }
        return form.ShowDialog(this)==DialogResult.OK;

        void WebLink(string title,string url,int x,int y,int w){
            var link=new LinkLabel{Text=title+"  ↗",AccessibleName=title+" (opens browser)",TextAlign=ContentAlignment.MiddleRight,
                LinkColor=Lilac,ActiveLinkColor=Mint,VisitedLinkColor=Lilac,LinkBehavior=LinkBehavior.HoverUnderline};
            link.LinkClicked+=(_,_)=>{
                try{Process.Start(new ProcessStartInfo(url){UseShellExecute=true})?.Dispose();}
                catch(Exception e){Error(e);}
            };
            Place(link,x,y,w,26);form.Controls.Add(link);
        }
        void Browse(TextBox field,string names){
            using var picker=new OpenFileDialog{Title="Choose "+field.AccessibleName,CheckFileExists=true,
                Filter=$"Windows program ({names})|{names}",RestoreDirectory=true};
            if(picker.ShowDialog(form)!=DialogResult.OK)return;
            field.Text=picker.FileName;
            if(field==downloader)SuggestCompanions(picker.FileName);
        }
        void SuggestCompanions(string path){
            if(Path.GetDirectoryName(path) is not string dir)return;
            if(runtime?.TextLength==0)
                runtime.Text=new[]{"deno.exe","node.exe"}.Select(name=>Path.Combine(dir,name)).FirstOrDefault(File.Exists)??"";
            if(folder.TextLength==0)
                folder.Text=new[]{dir,Path.Combine(dir,"bin")}.FirstOrDefault(p=>
                    File.Exists(Path.Combine(p,"ffmpeg.exe")) && File.Exists(Path.Combine(p,"ffprobe.exe")))??"";
        }
        void Error(Exception error){
            if(ct.IsCancellationRequested)return;
            status.Text=error is MediaError or InvalidDataException?error.Message:ErrorAdvice.Explain(error);
            status.ForeColor=Red;
        }
        async void SaveTools(){
            if(progress.Visible || ct.IsCancellationRequested)return;
            foreach(Control control in form.Controls){
                if(control==cancel || control==form.CancelButton || control==status || control==progress || !control.Enabled)continue;
                original.Add(control);control.Enabled=false;
            }
            progress.Visible=true;status.ForeColor=Lilac;
            status.Text="Reading program hashes…";
            try{
                static string PathText(TextBox field)=>field.Text.Trim().Trim('"');
                var tools=youtube?await MediaTools.InspectYouTubeTools(PathText(downloader!),PathText(runtime!),ct):null;
                ct.ThrowIfCancellationRequested();
                if(PathText(folder).Length==0)throw new MediaError("Choose the folder containing ffmpeg.exe and ffprobe.exe.");
                var media=await MediaTools.InspectTools(PathText(folder),ct);
                ct.ThrowIfCancellationRequested();
                string text="Check these paths and SHA-256 values against your trusted downloads.\n\n"+
                    (tools==null?"":tools.Downloader+"\n"+tools.DownloaderHash+"\n\n"+tools.Runtime+"\n"+tools.RuntimeHash+"\n\n")+
                    media.Directory+"\nffmpeg.exe\n"+media.EncoderHash+"\nffprobe.exe\n"+media.ProbeHash+
                    "\n\nRun and remember these programs for this Windows account?";
                if(MessageBox.Show(form,text,youtube?"Confirm YouTube tools":"Confirm media tools",MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes){
                    status.Text="No programs were started. Check your choices and try again.";return;
                }
                status.Text="Checking local tool versions…";
                if(tools!=null)await MediaTools.ApproveYouTubeTools(tools,media,ct);
                else await MediaTools.Approve(media,ct);
                if(!ct.IsCancellationRequested)form.DialogResult=DialogResult.OK;
            }catch(Exception error){Error(error);}
            finally{
                if(!ct.IsCancellationRequested){
                    progress.Visible=false;
                    foreach(var control in original)control.Enabled=true;
                    original.Clear();
                }
            }
        }
    }
}
