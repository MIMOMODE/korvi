using static Korvi.Ink;

namespace Korvi;

sealed partial class Window
{
    Form? audioWindow;

    void OpenAudio(string? source=null){
        if(audioWindow is {IsDisposed:false}){audioWindow.Activate();return;}
        var sheet=AudioSheet(source);
        audioWindow=sheet;
        sheet.FormClosed+=(_,_)=>audioWindow=null;
        sheet.Show(this);
    }

    Form AudioSheet(string? source,bool fixture=false){
        const int width=624,height=490;
        var sheet=Sheet("Audio tools",height,width);
        var dismiss=(ActionButton)sheet.CancelButton!;
        dismiss.Click+=(_,_)=>sheet.Close();
        dismiss.TabIndex=20;
        var hints=new ToolTip();
        CancellationTokenSource? task=null;
        bool paired=!fixture && MediaTools.Available;
        string? file=source;
        var provider=Label("Media engine",24,71,286,26,true);
        var path=Label("",24,141,408,29,true);
        var caption=Label("",24,169,560,23);
        Label("Audio track",24,211,320,27);
        Label("Export format",367,211,222,27);
        var track=List("Audio track",24,240,327);
        var format=List("Export format",366,240,233);
        format.Items.AddRange(AudioProfile.Choices);
        format.SelectedIndex=0;
        var overview=Label("",24,294,572,24,true);
        var note=Label("",24,319,572,39);
        var status=Label("",24,367,570,38);
        status.AccessibleRole=AccessibleRole.StatusBar;
        var progress=new ProgressBar{AccessibleName="Export progress",Maximum=1000,Style=ProgressBarStyle.Continuous,Visible=false};
        Place(progress,24,408,575,5);sheet.Controls.Add(progress);

        var choose=new ActionButton("Choose tools","settings",()=>{}){TabIndex=0};
        var remove=new ActionButton("Disable","",()=>{}){TabIndex=1};
        var select=new ActionButton("Open media","folder",()=>{}){TabIndex=2};
        var cancel=new ActionButton("Close","",()=>{if(task==null)sheet.Close();else task.Cancel();}){TabIndex=5};
        var save=new ActionButton("Export audio","down",()=>{},true){TabIndex=6};
        void Bind(Button button,Action action){
            button.Click+=(_,_)=>{
                try{action();}
                catch(Exception e){Status(e is MediaError?e.Message:ErrorAdvice.Explain(e),Red);}
            };
        }
        Bind(choose,ChooseTools);Bind(remove,Disable);Bind(select,SelectFile);Bind(save,Export);
        track.TabIndex=3;format.TabIndex=4;
        Place(choose,450,68,149,35);Place(remove,353,68,86,35);Place(select,450,139,149,35);
        Place(cancel,298,429,119,39);Place(save,429,429,170,39);
        sheet.Controls.AddRange([choose,remove,select,cancel,save]);
        sheet.AcceptButton=save;
        sheet.Paint+=(_,e)=>{
            var g=e.Graphics;
            g.Line(24,60,width-25,60,Edge);
            g.Line(24,112,width-25,112,Edge);
            g.Line(24,201,width-25,201,Edge);
        };
        track.SelectedIndexChanged+=(_,_)=>Preview();
        format.SelectedIndexChanged+=(_,_)=>Preview();
        sheet.FormClosed+=(_,_)=>{task?.Cancel();hints.Dispose();};
        sheet.Shown+=(_,_)=>{if(!fixture && paired && source!=null)Scan(source);};
        RefreshTools();
        if(fixture){
            file=@"D:\Media\Coastline.mkv";
            paired=true;
            ShowFile(file,new(154,1,0,[new(1,"aac","eng",2,48000,256000,154),new(2,"aac","fra",2,48000,192000,154)]));
            Sync();
            Status("Choose a track and a format, then select an output file.",Soft);
        }
        return sheet;

        Label Label(string text,int x,int y,int w,int h,bool bold=false){
            var label=new Label{Text=text,Font=Face(Px(bold?15:13),bold),ForeColor=bold?Paper:Soft,
                UseMnemonic=false,AutoEllipsis=true,TextAlign=ContentAlignment.MiddleLeft};
            Place(label,x,y,w,h);sheet.Controls.Add(label);
            return label;
        }
        ComboBox List(string name,int x,int y,int w){
            var box=new ComboBox{AccessibleName=name,BackColor=Raised,ForeColor=Paper,
                DrawMode=DrawMode.OwnerDrawFixed,FlatStyle=FlatStyle.Flat,
                DropDownStyle=ComboBoxStyle.DropDownList,ItemHeight=Px(30)};
            box.DrawItem+=(_,e)=>{
                if(e.Index<0)return;
                bool selected=(e.State&(DrawItemState.Selected|DrawItemState.ComboBoxEdit))==DrawItemState.Selected;
                using var brush=new SolidBrush(selected?Violet:Raised);
                e.Graphics.FillRectangle(brush,e.Bounds);
                string? label=box.Items[e.Index] is AudioTrack stream?$"{e.Index+1}.  {stream}":box.Items[e.Index]!.ToString();
                TextRenderer.DrawText(e.Graphics,label,box.Font,
                    Rectangle.Inflate(e.Bounds,-Px(6),0),Paper,TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter);
            };
            Place(box,x,y,w,36);sheet.Controls.Add(box);
            return box;
        }
        void Status(string message,Color color){
            if(sheet.IsDisposed)return;
            status.Text=message;status.ForeColor=color;hints.SetToolTip(status,message);
        }
        void Sync(){
            bool idle=task==null;
            provider.Text=paired?"FFmpeg enabled":"FFmpeg not configured";
            provider.ForeColor=paired?Mint:Gold;
            choose.Enabled=idle;remove.Visible=paired;remove.Enabled=idle;
            select.Enabled=paired && idle;
            save.Enabled=track.Enabled=format.Enabled=track.SelectedIndex>=0 && paired && idle;
            cancel.Text=cancel.AccessibleName=idle?"Close":"Cancel";
            progress.Visible=!idle;
        }
        void RefreshTools(){
            track.Items.Clear();
            path.Text=file==null?"Select a video or audio file":Path.GetFileName(file);
            caption.Text=paired?"Local files only. Your source stays unchanged.":"Choose a trusted folder containing ffmpeg.exe and ffprobe.exe.";
            overview.Text="Keep the original quality";
            note.Text="Original copies a compressed audio track directly. Converting to a larger file cannot restore lost sound detail.";
            Status(paired?"Open a file to see its tracks.":"The optional tools also join video segments for Manager.",Soft);
            Sync();
        }
        void Preview(){
            if(track.SelectedItem is not AudioTrack stream || format.SelectedIndex<0)return;
            if(format.SelectedItem is not AudioProfile profile)return;
            var mode=profile.Format;
            var suffix=MediaTools.Extension(mode,stream);
            int rate=mode switch{
                AudioFormat.Original=>stream.BitRate,AudioFormat.WAV=>stream.Channels*stream.SampleRate*24,
                _=>profile.Kbps*1000
            };
            var estimate=stream.Duration>0 && rate>0?"   ·   About "+Format.Bytes((long)(stream.Duration*rate/8)):"";
            overview.Text="Audio only   ·   "+suffix+estimate;
            note.Text=mode switch{
                AudioFormat.Original=>"Copies the selected track directly. No re-encoding or additional quality loss.",
                AudioFormat.FLAC or AudioFormat.WAV=>"For editing or archiving. Lossless output cannot recover detail lost in the source.",
                AudioFormat.MP3 when stream.Channels>2=>"MP3 will mix this surround track down to stereo and re-encode the audio.",
                _=>"Re-encodes the selected track. Choose Original if preserving the source quality is more important than compatibility."
            };
            hints.SetToolTip(track,stream.ToString());
        }
        void ShowFile(string name,MediaInfo info){
            track.Items.Clear();
            path.Text=Path.GetFileName(name);hints.SetToolTip(path,name);
            var length=info.Duration>0?TimeSpan.FromSeconds(info.Duration).ToString(@"hh\:mm\:ss")+"   ·   ":"";
            caption.Text=length+$"{info.Audio.Length} audio track"+(info.Audio.Length==1?"":"s");
            track.Items.AddRange(info.Audio);
            if(info.Audio.Length>0)track.SelectedIndex=0;
            else throw new MediaError("This file has no readable audio tracks. Choose another file.");
        }
        async void Work(string message,Func<CancellationToken,Task> perform){
            if(task!=null || sheet.IsDisposed)return;
            using var operation=CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
            task=operation;
            progress.Style=ProgressBarStyle.Marquee;progress.Value=0;
            Sync();Status(message,Lilac);
            try{await perform(operation.Token);}
            catch(OperationCanceledException){Status("Cancelled. The original file was preserved.",Soft);}
            catch(Exception e){Status(e is MediaError?e.Message:ErrorAdvice.Explain(e),Red);}
            finally{
                task=null;
                if(!sheet.IsDisposed)Sync();
            }
        }
        void Disable(){
            MediaTools.Disconnect();
            paired=false;RefreshTools();
        }
        void ChooseTools(){
            using var picker=new FolderBrowserDialog{
                Description="Select a trusted folder with ffmpeg.exe and ffprobe.exe",
                UseDescriptionForTitle=true,SelectedPath=MediaTools.SuggestedDirectory()??"",ShowNewFolderButton=false
            };
            if(picker.ShowDialog(sheet)!=DialogResult.OK)return;
            string folder=picker.SelectedPath;
            Work("Reading the two program hashes…",async ct=>{
                var candidate=await MediaTools.InspectTools(folder,ct);
                ct.ThrowIfCancellationRequested();
                if(MessageBox.Show(sheet,
                    "Only run programs from a trusted build. Check these SHA-256 values before continuing.\n\n"+
                    candidate.Directory+"\n\nffmpeg.exe\n"+candidate.EncoderHash+"\n\nffprobe.exe\n"+candidate.ProbeHash+
                    "\n\nRun this pair and remember it for this Windows account?",
                    "Confirm media tools",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)
                    throw new OperationCanceledException();
                Status("Checking FFmpeg and FFprobe…",Lilac);
                await MediaTools.Approve(candidate,ct);
                ct.ThrowIfCancellationRequested();
                paired=true;
                RefreshTools();
                if(file!=null)await Load(file,ct);
            });
        }
        async Task Load(string value,CancellationToken ct){
            file=value;
            RefreshTools();
            Status("Reading audio tracks…",Lilac);
            var info=await MediaTools.InspectAsync(value,ct);
            ct.ThrowIfCancellationRequested();
            ShowFile(value,info);
            Status("Choose a track and a format, then select an output file.",Soft);
        }
        void Scan(string value)=>Work("Reading audio tracks…",ct=>Load(value,ct));
        void SelectFile(){
            using var picker=new OpenFileDialog{Title="Open a local media file",
                Filter="Media files|*.mkv;*.mp4;*.mov;*.webm;*.avi;*.ts;*.mpeg;*.mpg;*.flac;*.mp3;*.m4a;*.aac;*.opus;*.wav;*.ogg;*.mka|All files|*.*"};
            if(picker.ShowDialog(sheet)==DialogResult.OK)Scan(picker.FileName);
        }
        void Export(){
            if(file==null || track.SelectedItem is not AudioTrack stream)return;
            if(format.SelectedItem is not AudioProfile profile)return;
            var mode=profile.Format;
            string suffix=MediaTools.Extension(mode,stream),input=file;
            using var picker=new SaveFileDialog{Title="Save audio as a new file",
                InitialDirectory=Path.GetDirectoryName(input),Filter=$"Audio (*{suffix})|*{suffix}",
                FileName=Path.GetFileNameWithoutExtension(input)+" - audio"+suffix,
                DefaultExt=suffix[1..],OverwritePrompt=false,AddExtension=true};
            if(picker.ShowDialog(sheet)!=DialogResult.OK)return;
            string target=picker.FileName;
            if(Path.Exists(target)){Status("This file exists. Choose another name to preserve both files.",Gold);return;}
            Work("Preparing audio export…",async ct=>{
                while(true){
                    while(manager.Settings.Gaming){
                        Status("Waiting for Gaming mode to end. Switch modes in Manager to start.",Gold);
                        await Task.Delay(800,ct);
                    }
                    using var pause=CancellationTokenSource.CreateLinkedTokenSource(ct);
                    var report=new Progress<double>(fraction=>{
                        if(sheet.IsDisposed || ct.IsCancellationRequested || task==null)return;
                        progress.Style=ProgressBarStyle.Continuous;
                        progress.Value=(int)(1000*fraction);
                        Status($"Exporting audio  ·  {fraction:P0}",Lilac);
                    });
                    var export=MediaTools.ConvertAsync(input,target,stream,profile,pause.Token,((IProgress<double>)report).Report);
                    bool interrupted=false;
                    while(!export.IsCompleted){
                        await Task.WhenAny(export,Task.Delay(600));
                        if(manager.Settings.Gaming && !export.IsCompleted){interrupted=true;pause.Cancel();}
                    }
                    try{await export;}
                    catch(OperationCanceledException) when(interrupted && !ct.IsCancellationRequested){continue;}
                    Status("Saved  ·  "+target,Mint);
                    break;
                }
            });
        }
    }

#if DEBUG
    internal void CheckAudioView(Action<Control,string> capture,Action<bool,string> require){
        using var f=AudioSheet(null,true);
        f.StartPosition=FormStartPosition.Manual;f.Location=new(-5000,-5000);f.Show(this);
        var fields=f.Controls.OfType<ComboBox>().ToArray();
        require(fields.Length==2 && fields[0].Items.Count==2 && fields[1].Items.Count==AudioProfile.Choices.Length,"Audio tracks and export formats");
        fields[0].SelectedIndex=1;
        fields[1].SelectedItem=new AudioProfile(AudioFormat.MP3,320);
        require(f.Controls.OfType<Label>().Any(label=>label.Text.Contains(".mp3") && label.Text.Contains("About")),
            "Audio output extension and size preview");
        capture(f,"audio-tools");
        f.Close();
    }
#endif
}
