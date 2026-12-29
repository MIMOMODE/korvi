using static Korvi.Ink;

namespace Korvi;

sealed partial class Window
{
    static bool DragInput(IDataObject? data,out string? path){
        path=null;
        if(data==null)return false;
        if(!data.GetDataPresent(DataFormats.FileDrop))return data.GetDataPresent(DataFormats.UnicodeText);
        if(data.GetData(DataFormats.FileDrop) is not string[] {Length:1} files)return false;
        path=files[0];
        return Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\") &&
            (Path.GetExtension(path).ToLowerInvariant() is ".txt" or ".torrent" ||
                FileCategories.For(path) is "Audio" or "Video");
    }
    void DragLinks(object? sender,DragEventArgs args){
        args.Effect=args.AllowedEffect.HasFlag(DragDropEffects.Copy) && DragInput(args.Data,out _)
            ?DragDropEffects.Copy:DragDropEffects.None;
    }
    void DropLinks(object? sender,DragEventArgs args){
        try{
            if(!DragInput(args.Data,out var path))return;
            if(path==null){
                if(args.Data!.GetData(DataFormats.UnicodeText) is not string text)return;
                if(!text.Contains('\n') && Uri.TryCreate(text.Trim(),UriKind.Absolute,out var uri) &&
                    uri.Scheme=="https" && FileCategories.IsStream(uri.AbsoluteUri))StreamPicker(uri.AbsoluteUri);
                else ImportLinks(text);
            }else if(path.EndsWith(".txt",StringComparison.OrdinalIgnoreCase))ImportLinks(ImportEntry.Read(path));
            else if(path.EndsWith(".torrent",StringComparison.OrdinalIgnoreCase)){manager.ImportTorrent(path);SelectNewest();}
            else OpenAudio(path);
        }catch(Exception ex){MessageBox.Show(this,ErrorAdvice.Explain(ex),"Could not import",MessageBoxButtons.OK,MessageBoxIcon.Warning);}
    }

    TextBox LinkField(Form form,string label,string hint,int x,int y,int w,int h=31,bool multi=false){
        var box=new TextBox{Font=Face(Px(14)),AccessibleName=label,PlaceholderText=hint,BorderStyle=BorderStyle.None,
            BackColor=Raised,ForeColor=Paper,Multiline=multi,WordWrap=false,MaxLength=multi?4*1024*1024:8192,
            ScrollBars=multi?ScrollBars.Vertical:ScrollBars.None};
        form.Paint+=(_,e)=>{e.Graphics.Prepare(form);e.Graphics.Box(x,y,w,h,7,Raised,box.Focused?Lilac:Edge);};
        box.Enter+=(_,_)=>form.Invalidate();box.Leave+=(_,_)=>form.Invalidate();
        Place(box,x+10,y+6,w-20,h-10);form.Controls.Add(box);
        return box;
    }
    ComboBox LinkMenu(Form form,string label,int x,int y,int w){
        var box=new ComboBox{AccessibleName=label,DropDownStyle=ComboBoxStyle.DropDownList,
            FlatStyle=FlatStyle.Flat,BackColor=Raised,ForeColor=Paper,Font=Face(Px(14)),DropDownWidth=Px(Math.Max(242,w)),
            DrawMode=DrawMode.OwnerDrawFixed,ItemHeight=Px(27)};
        box.DrawItem+=(_,e)=>{
            bool selected=(e.State&(DrawItemState.Selected|DrawItemState.ComboBoxEdit))==DrawItemState.Selected;
            using var brush=new SolidBrush(selected?Violet:Raised);
            e.Graphics.FillRectangle(brush,e.Bounds);
            if(e.Index<0 || e.Index>=box.Items.Count)return;
            TextRenderer.DrawText(e.Graphics,box.Items[e.Index]?.ToString(),box.Font,
                Rectangle.Inflate(e.Bounds,-Px(6),0),box.Enabled?Paper:Soft,
                TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.VerticalCenter);
        };
        Place(box,x,y,w,33);form.Controls.Add(box);
        return box;
    }
    Label LinkStatus(Form form,int x,int y,int w,int h){
        var label=new Label{UseMnemonic=false,ForeColor=Soft,Font=Face(Px(13)),TextAlign=ContentAlignment.MiddleLeft};
        Place(label,x,y,w,h);form.Controls.Add(label);
        return label;
    }
    ActionButton Tool(Form form,string text,string glyph,int x,int y,int w,Action act){
        var button=new ActionButton(text,glyph,act);
        Place(button,x,y,w,32);form.Controls.Add(button);return button;
    }

    void CategoryFolders(Form owner){
        using var form=Sheet("Category folders",458,624);
        LabelAt(form,"For imported links and browser captures. Existing downloads stay in place.",24,52,575,30,13);
        var paths=new Dictionary<string,string>(manager.Settings.CategoryFolders);
        for(int i=0;i<FileCategories.All.Length;i++){
            var category=FileCategories.All[i];
            int y=97+i*46;
            LabelAt(form,category,24,y,94,33,14,true);
            var current=LinkStatus(form,120,y,322,33);
            string DefaultPath()=>FileCategories.IsMedia(category)
                ?FileCategories.DefaultFolder(manager.Downloads,category):"Default download folder";
            current.AutoEllipsis=true;current.Text=paths.GetValueOrDefault(category)??DefaultPath();
            Tool(form,"Choose","",450,y,76,()=>{
                using var picker=new FolderBrowserDialog{Description="Folder for "+category,
                    UseDescriptionForTitle=true,InitialDirectory=paths.GetValueOrDefault(category)??manager.Downloads};
                if(picker.ShowDialog(form)!=DialogResult.OK)return;
                DownloadFolders.EnsureRoot(picker.SelectedPath,true);
                current.Text=paths[category]=DownloadFolders.Normalize(picker.SelectedPath);
            });
            Tool(form,"Reset","",534,y,65,()=>{paths.Remove(category);current.Text=DefaultPath();});
        }
        Choice(form,"Cancel","",328,110,DialogResult.Cancel);
        var save=Choice(form,"Save folders","check",449,150,DialogResult.None,true);
        save.Click+=(_,_)=>{
            try{manager.Configure(manager.Settings with{CategoryFolders=paths});form.DialogResult=DialogResult.OK;}
            catch(Exception e){MessageBox.Show(form,ErrorAdvice.Explain(e),"Could not save folders");}
        };
        form.ShowDialog(owner);
    }

    void ImportLinks(string seed="",CaptureRequest? capture=null){
        using var form=Sheet(capture==null?"Import links":"Name this download",558,748);
        using var life=new CancellationTokenSource();
        using var debounce=new System.Windows.Forms.Timer{Interval=210};
        using var chooser=new OpenFileDialog{Filter="Link list (*.txt)|*.txt",CheckFileExists=true};
        LabelAt(form,capture==null?"One HTTPS link per line. Edit file names in the list below.":"Check the source and enter a file name with its extension.",24,52,692,23,13);
        var input=LinkField(form,"HTTPS links","https://example.org/file.zip",24,85,capture==null?542:700,68,true);
        if(capture!=null)input.ReadOnly=true;
        var grid=new DataGridView{
            RowHeadersVisible=false,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,
            BackgroundColor=Ink.Panel,BorderStyle=BorderStyle.None,GridColor=Edge,AccessibleName="Imported links",
            SelectionMode=DataGridViewSelectionMode.FullRowSelect,MultiSelect=false,EditMode=DataGridViewEditMode.EditOnEnter,
            EnableHeadersVisualStyles=false,ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight=Px(32),ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,
            CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,AutoGenerateColumns=false,
            DefaultCellStyle=new(){BackColor=Ink.Panel,ForeColor=Paper,SelectionBackColor=Hex(0x34304d),
                SelectionForeColor=Paper,Font=Face(Px(13)),Padding=new Padding(Px(6),0,0,0)},
            ColumnHeadersDefaultCellStyle=new(){BackColor=Raised,ForeColor=Soft,SelectionBackColor=Raised,Font=Face(Px(13),true)}
        };
        grid.RowTemplate.Height=Px(30);
        void Column(string title,int width,bool read=true)=>grid.Columns.Add(new DataGridViewTextBoxColumn{
            HeaderText=title,Width=Px(width),SortMode=DataGridViewColumnSortMode.NotSortable,ReadOnly=read,
            MinimumWidth=Px(38),AutoSizeMode=read?DataGridViewAutoSizeColumnMode.None:DataGridViewAutoSizeColumnMode.Fill});
        Column("Line",53);Column("Host",141);Column("File name",273,false);Column("Size",90);Column("Status",121);
        Place(grid,24,175,700,168);form.Controls.Add(grid);
        var note=LinkStatus(form,24,344,700,42);
        var validOnly=new CheckBox{Text="Queue valid links only",ForeColor=Soft,Font=Face(Px(13)),Visible=false};
        Place(validOnly,24,483,230,48);form.Controls.Add(validOnly);
        var titleLabel=LinkStatus(form,24,393,300,22);
        titleLabel.Font=Face(Px(13),true);
        var title=LinkField(form,"Folder name","Imported files",24,420,309);
        title.MaxLength=100;
        LabelAt(form,"Category",351,393,160,22,13,true);
        var category=LinkMenu(form,"Category",351,424,181);category.Items.AddRange(FileCategories.All);
        category.SelectedIndex=0;
        var location=LinkStatus(form,24,452,696,25);location.AutoEllipsis=true;
        var links=new List<ImportEntry>();
        void ShowPath(){
            var names=links.Where(l=>l.Ready).Select(l=>l.Name).ToArray();
            bool shared=names.Length>0 && FileCategories.SharedMedia(category.Text,names);
            title.AccessibleName=titleLabel.Text=shared?"Batch name":"Folder name";
            location.Text=shared?string.Join("  ·  ",names.Select(FileCategories.For).Distinct()
                .Select(manager.CategoryFolder).Distinct(StringComparer.OrdinalIgnoreCase)):
                manager.Settings.CategoryFolders.GetValueOrDefault(category.Text)??manager.Downloads;
        }
        category.SelectedIndexChanged+=(_,_)=>ShowPath();
        Tool(form,"Set folders","folder",545,420,179,()=>{CategoryFolders(form);ShowPath();});
        ShowPath();
        Choice(form,"Cancel","",423,106,DialogResult.Cancel);
        var go=Choice(form,"Queue files","down",539,185,DialogResult.None,true);
        var probe=Choice(form,"Check headers","search",236,164,DialogResult.None);
        bool busy=false,refreshing=false;
        CancellationTokenSource? checking=null;
        void RefreshRows(){
            if(refreshing)return;
            refreshing=true;
            try{
                ImportEntry.Validate(links);
                ShowPath();
                int ok=0;
                for(int i=0;i<links.Count;i++){
                    var row=links[i];
                    if(row.Ready)ok++;
                    var cells=grid.Rows[i].Cells;
                    cells[2].Value=row.Name;
                    cells[3].Value=row.Size is long length?Format.Bytes(length):"—";
                    cells[4].Value=row.Problem??"Ready";
                    cells[4].Style.ForeColor=row.Ready?Mint:Gold;
                    cells[4].ToolTipText=row.Advice??"";
                }
                var error=links.FirstOrDefault(row=>!row.Ready);
                if(grid.CurrentRow is {} selected && selected.Index<links.Count && !links[selected.Index].Ready)
                    error=links[selected.Index];
                note.ForeColor=error==null?Soft:Gold;
                note.Text=error==null?ok==0?"Paste links, drop a text file or open a TXT list.":$"{ok} files ready. Check headers asks each host for file names and sizes.":
                    $"Line {error.Line} · {error.Advice}";
                validOnly.Visible=ok>0 && ok<links.Count;
                go.Enabled=!busy && !debounce.Enabled && ok>0 && (ok==links.Count || validOnly.Checked);
                go.Text=ok==0?"Queue files":$"Queue {ok} file"+(ok>1?"s":"");
                probe.Enabled=busy || !debounce.Enabled && links.Count>0;
            }finally{refreshing=false;}
        }
        void Parse(){
            debounce.Stop();
            refreshing=true;
            validOnly.Checked=false;
            grid.Rows.Clear();links.Clear();
            try{
                links=ImportEntry.Parse(input.Text);
                if(links.Count>0){
                    grid.Rows.AddRange(links.Select(row=>{
                        var r=new DataGridViewRow();
                        r.CreateCells(grid,row.Line,row.Host,row.Name,"—","");r.Height=Px(30);return r;
                    }).ToArray());
                    string kind=FileCategories.For(links[0].Name);
                    category.SelectedItem=links.All(x=>FileCategories.For(x.Name)==kind)?kind:"General";
                    title.PlaceholderText=links.Count==1?Path.GetFileNameWithoutExtension(links[0].Name):"Imported files";
                }
            }catch(InvalidDataException){
                note.ForeColor=Gold;note.Text="Choose a list up to 4 MiB with at most 3,000 links.";go.Enabled=probe.Enabled=false;return;
            }finally{refreshing=false;}
            RefreshRows();
        }
        if(capture==null){
            Tool(form,"Paste links","links",580,85,144,()=>input.Text=Clipboard.GetText());
            Tool(form,"Open TXT","folder",580,122,144,()=>{
                if(chooser.ShowDialog(form)!=DialogResult.OK)return;
                try{input.Text=ImportEntry.Read(chooser.FileName);}
                catch(Exception){note.Text="Choose a readable local TXT list up to 4 MiB.";}
            });
        }
        grid.CellEndEdit+=(_,e)=>{
            if(refreshing || e.RowIndex<0 || e.RowIndex>=links.Count)return;
            var row=links[e.RowIndex];
            row.Name=grid.Rows[e.RowIndex].Cells[2].Value?.ToString()?.Trim()??"";
            row.NamedByUser=row.Name!="";
            RefreshRows();
        };
        grid.SelectionChanged+=(_,_)=>{
            if(!refreshing && !busy && grid.CurrentRow is {} selected && selected.Index<links.Count &&
               links[selected.Index].Advice is string tip)note.Text=$"Line {links[selected.Index].Line} · {tip}";
        };
        validOnly.CheckedChanged+=(_,_)=>RefreshRows();
        input.TextChanged+=(_,_)=>{debounce.Stop();go.Enabled=probe.Enabled=false;debounce.Start();};
        debounce.Tick+=(_,_)=>Parse();
        input.Text=seed;Parse();
        using var progress=new ProgressBar{Style=ProgressBarStyle.Marquee,MarqueeAnimationSpeed=30,Visible=false};
        Place(progress,24,160,700,4);form.Controls.Add(progress);
        form.FormClosed+=(_,_)=>{debounce.Stop();life.Cancel();};
        probe.Click+=async(_,_)=>{
            if(busy){checking?.Cancel();return;}
            if(debounce.Enabled)return;
            grid.EndEdit();
            using var batch=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
            checking=batch;
            busy=true;grid.Enabled=input.Enabled=go.Enabled=validOnly.Enabled=false;
            probe.Text="Stop checks";
            foreach(var b in form.Controls.OfType<ActionButton>().Where(b=>b.Text is "Paste links" or "Open TXT"))b.Enabled=false;
            progress.Visible=true;note.Text="Checking file names and sizes…";
            int missed=0;
            var groups=links.Where(r=>r.Host!="" && !FileCategories.IsStream(r.Source)).GroupBy(r=>r.Source).ToArray();
            async Task Check(IGrouping<string,ImportEntry> group){
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(batch.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                try{
                    var (name,size)=await manager.Suggest(group.Key,timeout.Token);
                    foreach(var row in group){
                        row.Size=size;
                        if(!row.NamedByUser && name!=null)row.Name=name;
                    }
                }catch(Exception){if(!batch.IsCancellationRequested)missed++;}
            }
            try{
                int done=0;
                foreach(var chunk in groups.Chunk(4)){
                    if(batch.IsCancellationRequested)break;
                    note.Text=$"Checking {done+1}–{done+chunk.Length} of {groups.Length} distinct links…";
                    await Task.WhenAll(chunk.Select(Check));
                    done+=chunk.Length;
                }
            }finally{
                checking=null;
                if(!life.IsCancellationRequested && !form.IsDisposed){
                    busy=false;grid.Enabled=input.Enabled=validOnly.Enabled=true;progress.Visible=false;
                    probe.Text="Check headers";
                    foreach(var b in form.Controls.OfType<ActionButton>().Where(b=>b.Text is "Paste links" or "Open TXT"))b.Enabled=true;
                    RefreshRows();
                    if(batch.IsCancellationRequested)note.Text="Header checks stopped. Review the file names before continuing.";
                    else if(missed>0)note.Text=$"{missed} links did not return usable headers. Check the names before continuing.";
                }
            }
        };
        go.Click+=(_,_)=>{
            if(busy || debounce.Enabled)return;
            grid.EndEdit();RefreshRows();
            if(!go.Enabled)return;
            var files=links.Where(l=>l.Ready).Select(l=>new Input(l.Name,[l.Source])).ToArray();
            string folder=title.Text.Trim();
            if(folder=="")folder=files.Length==1?Path.GetFileNameWithoutExtension(files[0].Name):"Imported files";
            try{
                manager.AddLinks(capture?.Batch??Guid.NewGuid().ToString(),folder,files,category.Text,capture!=null);
                form.DialogResult=DialogResult.OK;
            }catch(Exception e){note.ForeColor=Gold;note.Text=ErrorAdvice.Explain(e);}
        };
        if(capture!=null)form.Shown+=(_,_)=>probe.PerformClick();
        if(form.ShowDialog(this)==DialogResult.OK)SelectNewest();
    }
}
