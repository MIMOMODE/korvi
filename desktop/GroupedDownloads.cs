using static Korvi.Ink;

namespace Korvi;

sealed partial class TransferList
{
    sealed class Bundle(Transfer[] files)
    {
        public readonly Transfer[] Files=files;
        public Transfer First=>Files[0];
        public override string ToString()=>First.Title+" · "+Files.Length+" files";
        public Frame Summary(){
            long bytes=0,size=0,speed=0;
            int done=0,running=0,failed=0,paused=0,queued=0,retrying=0;
            bool totalKnown=true,removing=false;
            double partial=0;
            foreach(var file in Files){
                var n=file.Bytes;
                bytes+=n;size+=file.Size;speed+=file.Speed;
                if(file.Size<=0)totalKnown=false;
                removing|=file.Removing;
                if(file.State=="Complete" && !file.ExtractionFailed)done++;
                else if(file.Busy)running++;
                else if(file.State=="Queued")queued++;
                else if(file.State is "Waiting" or "Refresh")retrying++;
                else if(file.State=="Paused")paused++;
                else failed++;
                if(file.Size>0)partial+=Math.Clamp((double)n/file.Size,0,1);
            }
            string state=running>0?speed>0?"Downloading":"Active":queued>0?"Queued":failed>0?"Attention":retrying>0?"Retrying":paused>0?"Paused":"Complete";
            string detail=$"{Files.Length} files  ·  {done} complete"+(failed>0?$"  ·  {failed} need attention":retrying>0?$"  ·  {retrying} retrying":running>0?$"  ·  {running} active":"");
            // Until all HTTP lengths are known, progress is measured per file.
            return new(state,detail,removing,bytes,totalKnown?size:0,speed,(int)(partial*100/Files.Length),false);
        }
    }

    readonly HashSet<string> expanded=[];
    readonly HashSet<Transfer> children=[];
    Transfer[] visibleFiles=[];
    static Transfer First(object row)=>row is Bundle group?group.First:(Transfer)row;
    public Transfer[] SelectedFiles()=>SelectedItems.Cast<object>()
        .SelectMany(row=>row is Bundle group?group.Files:[(Transfer)row]).Distinct().ToArray();
    public int IndexOfFile(Transfer file){
        int index=Items.IndexOf(file);
        if(index>=0)return index;
        for(int i=0;i<Items.Count;i++)if(Items[i] is Bundle group && group.Files.Contains(file))return i;
        return -1;
    }
    static Frame Current(object row)=>row is Bundle group?group.Summary():Snapshot((Transfer)row);
    static string GroupAction(Bundle group){
        if(group.Files.Any(t=>!t.Removing && Window.CanPause(t)))return "pause";
        if(group.Files.Any(t=>t.State=="Paused"))return "resume";
        if(group.Files.Any(t=>t.State is "Failed" or "Cancelled"))return "retry";
        return "toggle";
    }
    internal void Toggle(int index){
        if(index<0 || index>=Items.Count || Items[index] is not Bundle group)return;
        var id=group.First.Batch;
        if(!expanded.Add(id))expanded.Remove(id);
        Rebuild(visibleFiles,id);
    }

    void Rebuild(Transfer[] files,string? toggled=null){
        FinishDrag();
        var top=TopIndex;
        var anchor=top>=0 && top<Items.Count?First(Items[top]!):null;
        var selected=SelectedItems.OfType<Transfer>().ToHashSet();
        var groups=SelectedItems.OfType<Bundle>().Select(g=>g.First.Batch).ToHashSet();
        if(toggled!=null)groups.Remove(toggled);
        visibleFiles=files;
        children.Clear();
        var rows=new List<object>();
        foreach(var batch in files.GroupBy(t=>t.Batch)){
            var members=batch.ToArray();
            if(members.Length==1){rows.Add(members[0]);continue;}
            rows.Add(new Bundle(members));
            if(!expanded.Contains(batch.Key))continue;
            rows.AddRange(members);
            children.UnionWith(members);
        }
        BeginUpdate();
        try{
            Items.Clear();Items.AddRange(rows.ToArray());
            for(int i=0;i<rows.Count;i++){
                if(rows[i] is Bundle b?groups.Contains(b.First.Batch):selected.Contains((Transfer)rows[i]))SetSelected(i,true);
            }
            int keep=anchor==null?-1:IndexOfFile(anchor);
            if(anchor!=null && children.Contains(anchor) && keep>0 && rows[keep-1] is Bundle)keep--;
            if(rows.Count>0)TopIndex=keep>=0?keep:Math.Clamp(top,0,rows.Count-1);
            hot=slot=-1;painted.Clear();
        }finally{EndUpdate();}
        Invalidate();
    }

    // The native list box selects rows on mouse-down, including the last row
    // under empty space. Capture drags there and in the left gutter first.
    Point? origin;
    Point pointer;
    Rectangle emptyInk;
    HashSet<int> baseline=[];
    readonly System.Windows.Forms.Timer scroll=new(){Interval=70};
    int ContentY(int y)=>y+Math.Max(0,TopIndex)*ItemHeight;
    internal void BeginDrag(Point p,bool additive){
        Focus();
        baseline=additive?SelectedIndices.Cast<int>().ToHashSet():[];
        origin=new(p.X,ContentY(p.Y));pointer=p;
        if(!additive)ClearSelected();
        Capture=true;
    }
    internal void DragTo(Point p){
        if(origin is not Point start)return;
        pointer=p;
        scroll.Enabled=p.Y<0 || p.Y>=ClientSize.Height;
        int end=ContentY(p.Y);
        int lo=Math.Max(0,Math.Min(start.Y,end)/ItemHeight);
        int hi=Math.Min(Items.Count-1,Math.Max(start.Y,end)/ItemHeight);
        var wanted=new HashSet<int>(baseline);
        for(int i=lo;i<=hi;i++){
            // An expanded header must not select children outside the drag.
            if(Items[i] is Bundle group && expanded.Contains(group.First.Batch))continue;
            wanted.Add(i);
        }
        foreach(int i in SelectedIndices.Cast<int>().ToArray()){
            if(!wanted.Remove(i))SetSelected(i,false);
        }
        foreach(int i in wanted)SetSelected(i,true);
        Invalidate();
    }
    void ScrollDrag(){
        if(origin==null || Items.Count==0)return;
        int old=TopIndex;
        TopIndex=Math.Clamp(old+(pointer.Y<0?-1:1),0,Items.Count-1);
        if(TopIndex==old)scroll.Stop();
        else DragTo(pointer);
    }
    internal void FinishDrag(){
        if(origin==null)return;
        origin=null;scroll.Stop();baseline.Clear();
        if(Capture)Capture=false;
        if(!Disposing && IsHandleCreated){
            Invalidate();
            Update();
        }
    }
    protected override void OnMouseCaptureChanged(EventArgs e){
        if(!Capture)FinishDrag();
        base.OnMouseCaptureChanged(e);
    }
    protected override void Dispose(bool disposing){
        if(disposing){FinishDrag();scroll.Dispose();}
        base.Dispose(disposing);
    }
    Rectangle SelectionBox(){
        if(origin is not Point start)return Rectangle.Empty;
        int y=start.Y-ContentY(0);
        if(Math.Abs(y-pointer.Y)<3)return Rectangle.Empty;
        return Rectangle.FromLTRB(Math.Min(start.X,pointer.X),Math.Min(y,pointer.Y),
            Math.Max(start.X,pointer.X),Math.Max(y,pointer.Y));
    }
    static void DrawSelectionBox(Graphics g,Rectangle box){
        using var fill=new SolidBrush(Color.FromArgb(36,Lilac));
        using var edge=new Pen(Lilac);
        g.FillRectangle(fill,box);
        g.DrawRectangle(edge,box);
    }

    // Opaque, owner-drawn list boxes repaint the rows but can leave the
    // unused area untouched. Restore only the affected background pixels,
    // including the far edge of the outline, even after capture is lost.
    void PaintEmptySelection(){
        var box=SelectionBox();
        var blank=ClientRectangle;
        int bottom=Items.Count==0?0:GetItemRectangle(Items.Count-1).Bottom;
        blank=Rectangle.FromLTRB(0,Math.Clamp(bottom,0,blank.Height),blank.Width,blank.Height);
        var current=box.IsEmpty?Rectangle.Empty:Rectangle.Intersect(blank,Rectangle.Inflate(box,1,1));
        var previous=Rectangle.Intersect(emptyInk,blank);
        emptyInk=current;
        var dirty=previous.IsEmpty?current:current.IsEmpty?previous:Rectangle.Union(previous,current);
        if(dirty.Width<=0 || dirty.Height<=0)return;
        using var g=CreateGraphics();
        DrawEmptyArea(g,dirty,current.IsEmpty?Rectangle.Empty:box);
#if DEBUG
        if(SelectionSurface!=null){
            using var surface=Graphics.FromImage(SelectionSurface);
            DrawEmptyArea(surface,dirty,current.IsEmpty?Rectangle.Empty:box);
        }
#endif
    }
    void DrawEmptyArea(Graphics g,Rectangle dirty,Rectangle box){
        using var background=new SolidBrush(BackColor);
        g.SetClip(dirty);
        g.FillRectangle(background,dirty);
        if(!box.IsEmpty)DrawSelectionBox(g,box);
    }
    protected override void WndProc(ref Message m){
        const int Paint=0x0f,CancelMode=0x1f,Move=0x200,Down=0x201,Up=0x202,Double=0x203;
        if(m.Msg==CancelMode)FinishDrag();
        if(m.Msg is Down or Double or Move or Up){
            var p=new Point(unchecked((short)m.LParam.ToInt64()),unchecked((short)(m.LParam.ToInt64()>>16)));
            if(origin!=null){
                if(m.Msg==Up || m.Msg==Move && (m.WParam.ToInt64()&1)==0)FinishDrag();
                else if(m.Msg==Move)DragTo(p);
                return;
            }
            if(m.Msg is Down or Double){
                int i=IndexFromPoint(p);
                if(i<0 || p.X<10*DeviceDpi/96 || (Items[i] is Transfer file && children.Contains(file) && p.X<34*DeviceDpi/96)){
                    BeginDrag(p,(ModifierKeys&Keys.Control)!=0);
                    return;
                }
                if(Items[i] is Bundle && p.X<61*DeviceDpi/96){
                    if(m.Msg==Down){Focus();Toggle(i);}
                    return;
                }
            }
        }
        base.WndProc(ref m);
        if(m.Msg==Paint && (origin!=null || !emptyInk.IsEmpty))PaintEmptySelection();
    }
}
