using static Korvi.Ink;

namespace Korvi;

sealed partial class Window
{
    readonly Queue<CaptureRequest> browserReviews=new();
    bool reviewingLink;

    // Post to the UI thread. A dialog must never hold the native messaging pipe.
    void QueueReview(CaptureRequest request){
        BeginInvoke(()=>{
            if(stopping)return;
            browserReviews.Enqueue(request);
            ReviewNext();
        });
    }
    void ReviewNext(){
        if(reviewingLink || stopping || !Enabled || !browserReviews.TryDequeue(out var request))return;
        reviewingLink=true;
        try{
            Reveal();
            if(MediaExport.From(request) is {} export){
                if(export.Ready || ConfigureMediaTools(export.Kind=="youtube",request))
                    manager.FinishMediaReview(request);
            }else if(FileCategories.IsStream(request.Source,request.Media))StreamPicker(request.Source,request);
            else ImportLinks(request.Source,request);
        }catch(Exception error){
            MessageBox.Show(this,ErrorAdvice.Explain(error),"Browser request",MessageBoxButtons.OK,MessageBoxIcon.Warning);
        }finally{
            reviewingLink=false;manager.EndReview(request.Batch);
            if(!stopping && browserReviews.Count>0)BeginInvoke(ReviewNext);
        }
    }

    void ShowMedia(){
        using var form=Sheet("Media",395,550);
        LabelAt(form,"Save a video",24,61,292,26,16,true);
        LabelAt(form,"Inspect an HLS or DASH playlist and choose tracks for a video on demand.",24,87,300,53,13);
        var video=Tool(form,"Video link","media",350,79,173,()=>form.DialogResult=DialogResult.Yes);
        LabelAt(form,"Extract audio",24,153,305,26,16,true);
        LabelAt(form,"Choose a local file, keep the original track or export another format.",24,178,300,54,13);
        Tool(form,"Audio tools","down",350,173,173,()=>form.DialogResult=DialogResult.No);
        LabelAt(form,"YouTube",24,245,305,26,16,true);
        LabelAt(form,MediaTools.YouTubeAvailable?"Tools selected. Open Korvi on the video and choose MP4 or MP3.":
            "Choose the local tools for MP4 video and MP3 audio from the extension.",24,270,300,54,13);
        Tool(form,"YouTube tools","settings",350,265,173,()=>form.DialogResult=DialogResult.Retry);
        var status=LinkStatus(form,24,332,492,46);
        status.Text=MediaTools.Available?"FFmpeg configured. Only save media you have permission to use.":
            "Choose FFmpeg and FFprobe in Audio tools. Direct MP4 and WebM files work without these tools.";
        form.AcceptButton=video;
        switch(form.ShowDialog(this)){
            case DialogResult.No:OpenAudio();break;
            case DialogResult.Yes:StreamPicker();break;
            case DialogResult.Retry:ConfigureMediaTools(true);break;
        }
    }

    sealed record TrackChoice(int Index,string Label){
        public override string ToString()=>Label;
    }
    bool StreamPicker(string link="",CaptureRequest? capture=null,Form? owner=null){
        using var form=Sheet("Save video",495,625);
        using var life=new CancellationTokenSource();
        var ct=life.Token;
        form.FormClosed+=(_,_)=>life.Cancel();
        LabelAt(form,"Direct HTTPS link to an unprotected HLS or DASH video",24,55,573,25,14,true);
        var source=LinkField(form,"Playlist URL","https://example.org/video/master.m3u8",24,87,427,34);
        source.Text=link;source.ReadOnly=capture!=null;
        var inspect=Tool(form,"Inspect","search",461,87,139,()=>{});
        LabelAt(form,"Save as",24,136,250,26,14,true);
        var file=LinkField(form,"Video name","Choose a name ending in .mkv",24,164,576,32);
        string DefaultName(){
            try{
                var url=Guard.Web(source.Text.Trim());
                string stem=Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(url.AbsolutePath));
                if(string.IsNullOrWhiteSpace(stem) || stem.Length>70 || stem.ToLowerInvariant() is "index" or "master" or "manifest")
                    stem=url.IdnHost+" video";
                return Guard.FileName(stem+".mkv");
            }catch{return "Video.mkv";}
        }
        file.MaxLength=200;
        bool named=false;file.TextChanged+=(_,_)=>{if(file.Focused)named=file.TextLength>0;};
        file.Text=DefaultName();
        LabelAt(form,"Video quality",24,205,430,25,14,true);
        var video=LinkMenu(form,"Video quality",24,233,576);
        LabelAt(form,"Audio",24,273,252,24,14,true);
        LabelAt(form,"Subtitles",321,273,267,24,14,true);
        var audio=LinkMenu(form,"Audio track",24,300,277);
        var subs=LinkMenu(form,"Subtitle track",321,300,279);
        var hint=LinkStatus(form,24,335,574,77);
        var spinner=new ProgressBar{Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=30,Visible=false};
        Place(spinner,24,419,576,4);form.Controls.Add(spinner);
        var tools=Choice(form,"Audio tools","settings",24,152,DialogResult.None);
        Choice(form,"Cancel","",284,110,DialogResult.Cancel);
        var addVideo=Choice(form,"Queue video","down",408,192,DialogResult.None,true);
        StreamCatalog? catalog=null;
        bool loading=false;
        void Status(string value,bool warning=false){hint.Text=value;hint.ForeColor=warning?Gold:Soft;}
        void Clear(){
            video.Items.Clear();audio.Items.Clear();subs.Items.Clear();
            catalog=null;video.Enabled=audio.Enabled=subs.Enabled=addVideo.Enabled=false;
            form.AcceptButton=inspect;
            Status("Inspect the link to see available tracks. For direct MP4 or WebM files, choose Add download.");
        }
        void Options(){
            if(catalog==null || video.SelectedItem is not TrackChoice track)return;
            var v=catalog.Videos[track.Index];
            audio.Items.Clear();subs.Items.Clear();
            foreach(var a in catalog.Audio.Where(a=>a.AudioGroup==v.AudioGroup))audio.Items.Add(new TrackChoice(a.Index,a.Label));
            audio.Items.Add(new TrackChoice(-1,audio.Items.Count==0?"Use video’s own audio":"No extra audio"));
            subs.Items.Add(new TrackChoice(-1,"None"));
            foreach(var s in catalog.Subtitles.Where(s=>s.TextGroup==v.TextGroup))subs.Items.Add(new TrackChoice(s.Index,s.Label));
            audio.Enabled=audio.Items.Count>1;subs.Enabled=subs.Items.Count>1;
            audio.SelectedIndex=subs.SelectedIndex=0;
            string size=v.Duration is >0 && v.Bandwidth is >0 && v.Duration*v.Bandwidth/8 < long.MaxValue?
                "Estimated video size "+Format.Bytes((long)(v.Duration.Value*v.Bandwidth.Value/8))+". ":"";
            addVideo.Enabled=MediaTools.Available;
            if(addVideo.Enabled){
                form.AcceptButton=addVideo;
                Status(size+(manager.Settings.Gaming?"Video downloads wait until you leave Gaming mode.":
                    "Saved as MKV in the Video category. Source quality is preserved."));
            }else Status(size+MediaTools.MissingMessage,true);
        }
        Clear();video.SelectedIndexChanged+=(_,_)=>Options();
        source.TextChanged+=(_,_)=>{Clear();if(!named)file.Text=DefaultName();};
        tools.Click+=(_,_)=>{
            if(audioWindow is {IsDisposed:false}){Status("Close the other Audio tools window first.",true);return;}
            using var audioForm=AudioSheet(null);
            audioForm.ShowDialog(form);
            Options();
        };
        inspect.Click+=async(_,_)=>{
            if(loading)return;
            Clear();
            loading=true;spinner.Visible=true;
            inspect.Enabled=tools.Enabled=source.Enabled=false;
            Status("Reading the manifest…");
            try{
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(25));
                var found=await manager.Inspect(source.Text.Trim(),timeout.Token);
                if(ct.IsCancellationRequested)return;
                if(found.Videos.Length==0)throw new InvalidDataException("Unsupported stream");
                catalog=found;
                foreach(var option in found.Videos.OrderByDescending(x=>x.Height).ThenByDescending(x=>x.Bandwidth))
                    video.Items.Add(new TrackChoice(option.Index,option.Label));
                video.Enabled=true;video.SelectedIndex=0;
            }catch(Exception error){
                if(!ct.IsCancellationRequested)Status(ErrorAdvice.Explain(error),true);
            }finally{
                if(!ct.IsCancellationRequested){
                    spinner.Visible=loading=false;
                    inspect.Enabled=tools.Enabled=source.Enabled=true;
                }
            }
        };
        addVideo.Click+=(_,_)=>{
            if(catalog==null || !MediaTools.Available || video.SelectedItem is not TrackChoice v ||
                audio.SelectedItem is not TrackChoice a || subs.SelectedItem is not TrackChoice s)return;
            try{
                var name=file.Text.Trim();
                if(!Path.HasExtension(name))name+=".mkv";
                if(!name.EndsWith(".mkv",StringComparison.OrdinalIgnoreCase) || name.Length<=4){
                    Status("Choose a video name ending in .mkv.",true);return;
                }
                Guard.Payload(name);
                manager.AddLinks(capture?.Batch??Guid.NewGuid().ToString(),Path.GetFileNameWithoutExtension(name),
                    [new(name,[source.Text.Trim()])],"Video",capture!=null,new(v.Index,a.Index,s.Index,catalog.Identity));
                form.DialogResult=DialogResult.OK;
            }catch(Exception error){Status(ErrorAdvice.Explain(error),true);}
        };
        if(link!="")form.Shown+=(_,_)=>inspect.PerformClick();
        if(form.ShowDialog(owner??this)!=DialogResult.OK)return false;
        if(owner==null)SelectNewest();
        return true;
    }
}
