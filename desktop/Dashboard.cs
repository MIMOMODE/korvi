using System.Drawing.Drawing2D;
using static Korvi.Ink;

namespace Korvi;

sealed class SpeedChart:Control
{
    readonly Queue<long> history=new(61);
    int active,streams;
    long speed;
    public SpeedChart(){
        DoubleBuffered=true;ResizeRedraw=true;BackColor=Back;
        AccessibleRole=AccessibleRole.Graphic;AccessibleName="Download speed over the last minute";
    }
    public void FillGap(int n){
        for(int i=0;i<n;i++){
            if(history.Count>=61)history.Dequeue();
            history.Enqueue(n<4?speed:0);
        }
    }
    public void Sample(long value,int jobs,int links,bool advance=true){
        if(!advance && speed==value && active==jobs && streams==links)return;
        speed=value;active=jobs;streams=links;
        if(advance){
            if(history.Count>=61)history.Dequeue();
            history.Enqueue(speed);
        }
        Invalidate();
    }
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        var scale=g.Prepare(this);
        float w=Width/scale,h=Height/scale;
        if(w<100||h<120)return;
        g.Box(.5f,.5f,w-1,h-1,16,Ink.Panel,Edge);
        g.IconAt("down",19,19,17,Lilac);
        g.TextAt("Download speed",41,15,150,24,13,Soft,true);
        g.TextAt(Korvi.Format.Bytes(speed)+"/s",17,36,w*.51f,50,32,Paper,true);
        float left=w*.54f;
        g.Line(left-16,25,left-16,75,Edge);
        g.TextAt("Active files",left,16,w*.21f,23,13,Soft);
        g.TextAt(active.ToString(),left,39,w*.2f,40,25,Paper,true);
        g.TextAt("Connections",w*.75f,16,w*.24f,23,13,Soft);
        g.TextAt(streams.ToString(),w*.75f,39,w*.22f,40,25,Paper,true);
        float x=23,top=98,bottom=h-36,right=w-23;
        for(int i=0;i<4;i++)g.Line(x,top+(bottom-top)*i/3,right,top+(bottom-top)*i/3,Edge);
        using var dashes=new Pen(Hex(0x323346)){DashPattern=[2,5]};
        for(int i=1;i<6;i++)g.DrawLine(dashes,x+i*(right-x)/6,top,x+i*(right-x)/6,bottom);
        var values=history.ToArray();
        double max=Math.Max(1024,values.Length>0?values.Max():0)*1.12;
        float y=bottom;
        using var curve=new GraphicsPath();
        float dx=(right-x)/60;
        float last=x;
        for(int i=0;i<values.Length;i++){
            float next=right-(values.Length-i-1)*dx;
            float height=bottom-(float)(values[i]/max)*(bottom-top);
            if(i==0){curve.AddLine(x,bottom,next,bottom);curve.AddLine(next,bottom,next,height);}
            else curve.AddBezier(last,y,last+dx*.45f,y,next-dx*.45f,height,next,height);
            last=next;y=height;
        }
        if(values.Length==0)curve.AddLine(x,bottom,right,bottom);
        using var area=(GraphicsPath)curve.Clone();
        area.AddLine(right,y,right,bottom);area.CloseFigure();
        using var gradient=new LinearGradientBrush(new PointF(0,top),new PointF(0,bottom+1),Color.FromArgb(125,Violet),Color.FromArgb(7,Violet));
        g.FillPath(gradient,area);
        using var stroke=new Pen(Lilac,2.25f){LineJoin=LineJoin.Round};
        g.DrawPath(stroke,curve);
        g.Box(right-7,y-7,14,14,7,Color.FromArgb(55,Lilac));
        g.Box(right-3.5f,y-3.5f,7,7,4,Lilac);
        g.TextAt("60s ago",20,bottom+6,88,21,12,Muted);
        g.TextAt("Now",w-83,bottom+6,63,21,12,Soft,false,StringAlignment.Far);
    }
}

// The native list box handles scrolling, multi-select and keyboard navigation.
// Owner drawing keeps the UI cost proportional to visible rows.
sealed partial class TransferList:ListBox
{
    public event Action<Transfer,string>? Command;
    int hot=-1,slot=-1;
    readonly record struct Frame(string State,string Detail,bool Removing,long Bytes,long Size,long Speed,int Check,bool Mirror);
    readonly Dictionary<int,Frame> painted=[];
    static Frame Snapshot(Transfer t)=>new(t.State,t.Detail,t.Removing,t.Bytes,t.Size,t.Speed,Volatile.Read(ref t.CheckPercent),t.UsingMirror);
    public TransferList(){
        BorderStyle=BorderStyle.None;BackColor=Back;ForeColor=Paper;
        // Don't clear the native list before repainting an owner-drawn row.
        SetStyle(ControlStyles.Opaque,true);
        IntegralHeight=false;SelectionMode=SelectionMode.MultiExtended;
        DrawMode=DrawMode.OwnerDrawFixed;
        ItemHeight=68;AccessibleName="Download files";
        Font=Face(14);
        scroll.Tick+=(_,_)=>ScrollDrag();
    }
    public void Sync(Transfer[] files){
        if(!visibleFiles.AsSpan().SequenceEqual(files)){
            Rebuild(files);return;
        }
        if(!Visible || Items.Count==0)return;
        int top=TopIndex;
        int end=Math.Min(Items.Count,top+ClientSize.Height/ItemHeight+1);
        for(int i=Math.Max(0,top);i<end;i++){
            var next=Current(Items[i]!);
            bool known=painted.TryGetValue(i,out var prior);
            if(known && next==prior)continue;
            var area=GetItemRectangle(i);
            if(known && prior.State==next.State && prior.Removing==next.Removing && prior.Detail==next.Detail){
                // Leave the name, selection, hover buttons and scroll position alone.
                int left=(int)(area.Width*.426f);
                area=Rectangle.FromLTRB(left,area.Top,area.Right-115*DeviceDpi/96,area.Bottom);
            }
            Invalidate(area);
        }
    }
    internal string AdviceAt(Point p){
        var index=IndexFromPoint(p);
        if(index<0)return "Drag to select files. Hold Ctrl to add to the selection.";
        if(Items[index] is Bundle batch){
            var failed=batch.Files.FirstOrDefault(f=>f.State=="Failed" || f.ExtractionFailed);
            if(failed!=null)return failed.Name+"\n"+failed.Detail+"\nExpand the folder or open Attention to see all affected files.";
            return "Click the arrow to show files. Double-click a file for details.";
        }
        var item=First(Items[index]!);
        return item.Detail!=""?item.Detail:"Double-click for details. Right-click for actions.";
    }
    static string DefaultAction(Transfer t)=>t.State switch{
        "Paused"=>"resume","Failed" or "Cancelled"=>"retry","Review"=>"review",
        "Complete" or "Extracting"=>"details",_=>"pause"
    };
    static int Slot(float x,float width)=>x>width-42?2:x>width-80?1:x>width-118?0:-1;
    protected override void OnMouseMove(MouseEventArgs e){
        base.OnMouseMove(e);
        int row=IndexFromPoint(e.Location);
        var op=Slot(e.X*96f/DeviceDpi,ClientSize.Width*96f/DeviceDpi);
        if(row==hot && slot==op)return;
        int before=hot;
        hot=row;slot=op;Cursor=row>=0 && (op>=0 || Items[row] is Bundle && e.X<61*DeviceDpi/96)?Cursors.Hand:Cursors.Default;
        if(before>=0 && before<Items.Count)Invalidate(GetItemRectangle(before));
        if(hot>=0)Invalidate(GetItemRectangle(hot));
    }
    protected override void OnMouseLeave(EventArgs e){
        int before=hot;hot=slot=-1;
        if(before>=0 && before<Items.Count)Invalidate(GetItemRectangle(before));
        base.OnMouseLeave(e);
    }
    protected override void OnMouseDown(MouseEventArgs e){
        int i=IndexFromPoint(e.Location);
        if(i<0)return;
        if(GetSelected(i) && (e.Button==MouseButtons.Right ||
            Slot(e.X*96f/DeviceDpi,ClientSize.Width*96f/DeviceDpi)==2))return;
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e){
        base.OnMouseUp(e);
        var i=IndexFromPoint(e.Location);
        if(i<0 || e.Button is not (MouseButtons.Left or MouseButtons.Right))return;
        var group=Items[i] as Bundle;
        var t=First(Items[i]!);
        var pos=Slot(e.X*96f/DeviceDpi,ClientSize.Width*96f/DeviceDpi);
        if(e.Button==MouseButtons.Right || pos==2)Command?.Invoke(t,"menu");
        else if(pos==1)Command?.Invoke(t,"folder");
        else if(pos==0){
            var cmd=group==null?DefaultAction(t):GroupAction(group);
            if(cmd=="toggle")Toggle(i);else Command?.Invoke(t,cmd);
        }
    }
    protected override void OnDoubleClick(EventArgs e){
        if(slot<0 && SelectedItem is Bundle)Toggle(SelectedIndex);
        else if(SelectedItem is Transfer t && slot<0)Command?.Invoke(t,t.State=="Review"?"review":"details");
        base.OnDoubleClick(e);
    }
    protected override void OnKeyDown(KeyEventArgs e){
        if(e.KeyCode==Keys.Escape && origin!=null){FinishDrag();e.SuppressKeyPress=true;return;}
        if(SelectedItem is Bundle group && e.KeyCode is Keys.Right or Keys.Left or Keys.Enter or Keys.Space or Keys.Delete or Keys.Apps){
            var key=e.KeyCode;
            var action=key switch{Keys.Delete=>"delete",Keys.Apps=>"menu",Keys.Space=>GroupAction(group),_=>"toggle"};
            if(action!="toggle")Command?.Invoke(group.First,action);
            else if(key is Keys.Enter or Keys.Space || (key==Keys.Left)==expanded.Contains(group.First.Batch)){
                var index=SelectedIndex;Toggle(index);SelectedIndex=index;
            }
            e.SuppressKeyPress=true;return;
        }
        if(e.Control && e.KeyCode==Keys.A){
            BeginUpdate();for(int i=0;i<Items.Count;i++)SetSelected(i,true);EndUpdate();
            e.SuppressKeyPress=true;return;
        }
        if(SelectedItem is Transfer t && e.KeyCode is Keys.Enter or Keys.Apps or Keys.Space or Keys.Delete){
            Command?.Invoke(t,e.KeyCode switch {Keys.Delete=>"delete",Keys.Apps=>"menu",Keys.Space=>DefaultAction(t),_=>t.State=="Review"?"review":"details"});
            e.SuppressKeyPress=true;return;
        }
        base.OnKeyDown(e);
    }
    protected override void OnDrawItem(DrawItemEventArgs e){
        if(e.Index<0 || e.Index>=Items.Count)return;
        var row=Items[e.Index]!;
        var group=row as Bundle;
        var t=First(row);
        var frame=Current(row);
        painted[e.Index]=frame;
        using var buffer=BufferedGraphicsManager.Current.Allocate(e.Graphics,e.Bounds);
        var g=buffer.Graphics;
        g.TranslateTransform(e.Bounds.X,e.Bounds.Y);
        float scale=g.Prepare(this),w=e.Bounds.Width/scale,h=e.Bounds.Height/scale;
        var selected=(e.State&DrawItemState.Selected)!=0;
        var hover=hot==e.Index;
        var color=frame.State switch{
            "Complete"=>Mint,"Review" or "Refresh" or "Paused"=>Gold,"Failed" or "Attention"=>Red,
            "Cancelled" or "Queued"=>Muted,_=>Lilac
        };
        g.Clear(selected?Hex(0x26243e):hover?Ink.Panel:group!=null?Hex(0x181a28):Back);
        if(selected)g.Box(0,12,3,h-24,1,Lilac);
        g.Line(0,h-1,w,h-1,Edge);
        float progress=w*.427f,stats=w*.669f;
        bool child=group==null && children.Contains(t);
        float xIcon=child?37:group!=null?34:12;
        if(group!=null)g.IconAt(expanded.Contains(t.Batch)?"collapse":"expand",10,24,18,Lilac);
        if(child)g.Line(19,0,19,h,Edge);
        g.Box(xIcon,14,39,39,10,Blend(Ink.Panel,group!=null?Lilac:color,.13f));
        string icon=group!=null?"folder":t.Torrent?"torrent":Archives.IsFirst(t.Name)||t.Name.EndsWith(".rar",StringComparison.OrdinalIgnoreCase)?"archive":"file";
        g.IconAt(icon,xIcon+9,23,21,group!=null?Lilac:color);
        g.TextAt(group!=null?t.Title:t.Name,xIcon+50,9,progress-xIcon-70,24,14,Paper,true);
        bool advice=group==null && (frame.State is "Failed" or "Review" || t.ExtractionFailed || t.IssueCode=="NoPeers");
        g.TextAt(group!=null || advice?frame.Detail:t.FolderName??t.Title,xIcon+50,32,progress-xIcon-70,22,12,advice?Gold:group!=null?Lilac:Muted);
        float bar=stats-progress-30;
        bool checking=group==null && t.Torrent && frame.State=="Checking";
        double pct=checking || (group!=null && frame.Size<=0)?frame.Check:frame.Size>0?Math.Clamp(100.0*frame.Bytes/frame.Size,0,100):-1;
        string label=frame.Removing?"Removing…":frame.State=="Waiting"?"Retrying":group!=null?frame.State:t.RepairCheckFailed?"Repair failed":t.ExtractionFailed?"Unpack failed":frame.Mirror?"Web mirror":t.IssueCode=="NoPeers"?"No peers":frame.State;
        g.TextAt(label,progress,9,bar-54,22,13,group==null && t.ExtractionFailed?Red:color,true);
        g.TextAt(pct>=0?$"{pct:0.#}%":"—",progress+bar-54,9,54,22,12,Soft,true,StringAlignment.Far);
        g.Box(progress+2,40,bar-2,5,3,Hex(0x343747));
        if(pct>0)g.Box(progress+2,40,(float)(pct/100)*(bar-2),5,3,color);
        float available=w-121-stats;
        string size=frame.Size>0?Korvi.Format.Bytes(frame.Size):"—";
        bool live=frame.State=="Downloading" && !frame.Removing;
        string amount=frame.State=="Complete"?size:Korvi.Format.Bytes(frame.Bytes)+" / "+size;
        g.TextAt(amount,stats,9,available,23,13,Paper,true);
        if(live){
            g.TextAt(Korvi.Format.Bytes(frame.Speed)+"/s",stats,33,available*.52f,20,12,Mint);
            g.TextAt("ETA "+Korvi.Format.Eta(frame.Size,frame.Bytes,frame.Speed),stats+available*.48f,33,available*.52f,20,12,Soft,false,StringAlignment.Far);
        }else{
            string detail=frame.Removing?"Please wait":group!=null?(expanded.Contains(t.Batch)?"Hide files":"Show files"):checking?"Verifying pieces":frame.State=="Paused"?"Paused":advice?"Double-click for details":
                frame.Detail==""?t.Torrent?"BitTorrent":"HTTPS":frame.Detail;
            g.TextAt(detail,stats,33,available,20,12,Muted);
        }
        string action=group==null?DefaultAction(t):GroupAction(group);
        for(int j=0;j<3;j++){
            string glyph=j==2?"more":j==1?"folder":action switch{"details"=>"info","review"=>"check","toggle"=>expanded.Contains(t.Batch)?"collapse":"expand",_=>action};
            float x=w-113+38*j;
            if(hover && slot==j)g.Box(x,17,32,32,8,Hex(0x38394f));
            g.IconAt(glyph,x+7,24,18,j==0 && action!="details"?color:Soft);
        }
        // Blend the selection with the fresh row, never with a prior overlay.
        if(origin!=null){
            var box=SelectionBox();
            if(!box.IsEmpty){
                g.ResetTransform();
                box.Offset(-e.Bounds.X,-e.Bounds.Y);
                DrawSelectionBox(g,box);
            }
        }
        buffer.Render(e.Graphics);
    }
}

sealed class EmptyLibrary:Control
{
    public bool Filtered;
    public EmptyLibrary(){DoubleBuffered=true;ResizeRedraw=true;BackColor=Back;}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;
        float scale=g.Prepare(this),w=Width/scale,h=Height/scale;
        float middle=w/2,y=h/2-15;
        if(h>144){
            y+=30;
            g.Box(middle-44,y-75,88,62,20,Hex(0x171824));
            var save=g.Save();
            g.TranslateTransform(middle,y-47);
            g.RotateTransform(-13);
            g.Box(-24,-24,42,42,10,Hex(0x40336a),Hex(0x7055c9));
            g.Restore(save);
            g.Box(middle-17,y-66,42,42,10,Hex(0x8871ef),Lilac);
            g.IconAt("tray",middle-9,y-58,26,Paper);
            g.Line(middle-61,y-48,middle-43,y-48,Lilac,2);
            g.Line(middle-52,y-38,middle-39,y-38,Muted,2);
            g.Box(middle+36,y-55,5,5,3,Mint);
        }
        g.TextAt(Filtered?"No matching downloads":"Ready to download",0,y,w,31,19,Paper,true,StringAlignment.Center);
        g.TextAt(Filtered?"Choose a different filter or clear your search.":"Send files from the extension, add a link or open a torrent.",0,y+32,w,26,14,Muted,false,StringAlignment.Center);
    }
}
