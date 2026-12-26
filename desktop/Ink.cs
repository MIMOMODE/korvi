using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace Korvi;

static class Ink
{
    public static readonly Color Back=Hex(0x101118),Panel=Hex(0x1a1c27),Raised=Hex(0x242734),
        Edge=Hex(0x2a2d3a),Paper=Hex(0xf4f5fc),Soft=Hex(0xb4b7ca),Muted=Hex(0x969bb5),
        Lilac=Hex(0xb4a2ff),Violet=Hex(0x8063f4),Mint=Hex(0x62dbbe),Gold=Hex(0xf5c17a),Red=Hex(0xff8f9a);
    public static Color Hex(int rgb)=>Color.FromArgb(unchecked((int)0xff000000u)|rgb);
    public static Color Blend(Color a,Color b,float amount){
        int Mix(int x,int y)=>(int)(x*(1-amount)+y*amount);
        return Color.FromArgb(Mix(a.R,b.R),Mix(a.G,b.G),Mix(a.B,b.B));
    }
    static readonly Dictionary<(int,bool),Font> fonts=[];
    public static Font Face(int size,bool bold=false){
        if(!fonts.TryGetValue((size,bold),out var f)){
            f=new Font(bold?"Segoe UI Semibold":"Segoe UI",size,FontStyle.Regular,GraphicsUnit.Pixel);
            fonts.Add((size,bold),f);
        }
        return f;
    }
    public static float Prepare(this Graphics g,Control c){
        float scale=c.DeviceDpi/96f;
        g.ScaleTransform(scale,scale);
        g.SmoothingMode=SmoothingMode.AntiAlias;
        g.TextRenderingHint=TextRenderingHint.ClearTypeGridFit;
        return scale;
    }
    public static void TextAt(this Graphics g,string value,float x,float y,float width,float height,int size,Color color,bool bold=false,StringAlignment align=StringAlignment.Near){
        if(width<=0||height<=0)return;
        using var ink=new SolidBrush(color);
        using var format=new StringFormat {Alignment=align,LineAlignment=StringAlignment.Center,
            Trimming=StringTrimming.EllipsisCharacter,FormatFlags=StringFormatFlags.NoWrap};
        g.DrawString(value,Face(size,bold),ink,new RectangleF(x,y,width,height),format);
    }
    public static GraphicsPath Shape(float x,float y,float w,float h,float radius){
        var p=new GraphicsPath();
        float d=Math.Min(Math.Min(w,h),radius*2);
        if(d<=0)p.AddRectangle(new RectangleF(x,y,w,h));
        else{
            p.AddArc(x,y,d,d,180,90);p.AddArc(x+w-d,y,d,d,270,90);
            p.AddArc(x+w-d,y+h-d,d,d,0,90);p.AddArc(x,y+h-d,d,d,90,90);p.CloseFigure();
        }
        return p;
    }
    public static void Box(this Graphics g,float x,float y,float w,float h,float radius,Color fill,Color? border=null){
        if(w<=0||h<=0)return;
        using var p=Shape(x,y,w,h,radius);
        using var brush=new SolidBrush(fill);
        g.FillPath(brush,p);
        if(border is Color c){using var pen=new Pen(c);g.DrawPath(pen,p);}
    }
    public static void Line(this Graphics g,float x,float y,float x2,float y2,Color color,float width=1){
        using var p=new Pen(color,width);g.DrawLine(p,x,y,x2,y2);
    }
    public static void IconAt(this Graphics g,string kind,float x,float y,float size,Color color){
        var saved=g.Save();g.TranslateTransform(x,y);g.ScaleTransform(size/24,size/24);
        using var pen=new Pen(color,1.8f){StartCap=LineCap.Round,EndCap=LineCap.Round,LineJoin=LineJoin.Round};
        using var fill=new SolidBrush(color);
        void L(float a,float b,float c,float d)=>g.DrawLine(pen,a,b,c,d);
        void Dot(float a,float b,float r=1.45f)=>g.FillEllipse(fill,a-r,b-r,2*r,2*r);
        void Lines(params PointF[] points)=>g.DrawLines(pen,points);
        switch(kind){
            case "expand":Lines(new(9,5),new(16,12),new(9,19));break;
            case "collapse":Lines(new(5,9),new(12,16),new(19,9));break;
            case "folder":Lines(new(2,6),new(2,19),new(21,19),new(22,8),new(11,8),new(9,5),new(2,5),new(2,7));break;
            case "settings":
                g.DrawEllipse(pen,4,4,16,16);g.DrawEllipse(pen,9,9,6,6);
                for(int i=0;i<8;i++){L(12,2,12,4);g.TranslateTransform(12,12);g.RotateTransform(45);g.TranslateTransform(-12,-12);}
                break;
            case "add":L(5,12,19,12);L(12,5,12,19);break;
            case "close":L(5,5,19,19);L(19,5,5,19);break;
            case "max":g.DrawRectangle(pen,5,5,14,14);break;
            case "restore":g.DrawRectangle(pen,4,8,12,12);Lines(new(8,6),new(8,4),new(20,4),new(20,16),new(18,16));break;
            case "min":L(5,12,19,12);break;
            case "more":Dot(5,12,1.7f);Dot(12,12,1.7f);Dot(19,12,1.7f);break;
            case "check":Lines(new(5,12),new(10,17),new(20,6));break;
            case "down":L(12,3,12,20);Lines(new(5,13),new(12,20),new(19,13));break;
            case "pause":g.Box(5,4,5,16,1.5f,color);g.Box(14,4,5,16,1.5f,color);break;
            case "resume":g.FillPolygon(fill,new PointF[]{new(6,3),new(21,12),new(6,21)});break;
            case "retry":g.DrawArc(pen,4,4,16,16,-125,290);Lines(new(3,3),new(3,9),new(9,9));break;
            case "search":g.DrawEllipse(pen,3,3,13,13);L(15,15,21,21);break;
            case "tray":Lines(new(3,14),new(3,20),new(21,20),new(21,14));L(12,3,12,15);Lines(new(7,10),new(12,15),new(17,10));break;
            case "torrent":L(6,7,6,16);L(9,19,15,19);Lines(new(18,16),new(18,12),new(13,12),new(6,8));g.DrawEllipse(pen,3,2,6,6);g.DrawEllipse(pen,3,16,6,6);g.DrawEllipse(pen,15,16,6,6);break;
            case "balance":g.DrawArc(pen,2,4,20,20,155,230);L(12,14,17,8);Dot(12,14,2);L(6,19,18,19);break;
            case "bolt":Lines(new(14,2),new(4,14),new(11,14),new(10,22),new(20,9),new(13,9),new(14,2));break;
            case "game":
                using(var p=new GraphicsPath()){
                    p.AddBezier(1,16,2,5,4,4,9,6);p.AddLine(9,6,15,6);p.AddBezier(15,6,20,4,22,5,23,16);
                    p.AddBezier(23,16,23,22,19,19,16,16);p.AddLine(16,16,8,16);p.AddBezier(8,16,5,19,1,22,1,16);g.DrawPath(pen,p);
                }
                L(5,11,9,11);L(7,9,7,13);Dot(15,12,1);Dot(18,10,1);break;
            case "file":Lines(new(5,2),new(14,2),new(19,7),new(19,22),new(5,22),new(5,2));Lines(new(14,2),new(14,8),new(19,8));L(9,13,15,13);L(9,17,13,17);break;
            case "archive":g.DrawRectangle(pen,3,4,18,5);Lines(new(5,10),new(5,20),new(19,20),new(19,10));L(10,13,14,13);break;
            case "links":
                g.DrawArc(pen,2,7,10,10,45,270);g.DrawArc(pen,12,7,10,10,225,270);L(8,12,16,12);break;
            case "media":
                Lines(new(3,4),new(21,4),new(21,20),new(3,20),new(3,4));
                g.FillPolygon(fill,new PointF[]{new(9,8),new(16,12),new(9,16)});break;
            case "info":g.DrawEllipse(pen,3,3,18,18);Dot(12,8,1);L(12,11,12,16);break;
        }
        g.Restore(saved);
    }
}

sealed class ActionButton : Button
{
    readonly System.Windows.Forms.Timer hover=new(){Interval=16};
    readonly bool solid;
    public string Glyph;
    public bool Highlighted;
    public string? Note;
    public bool TabStyle;
    public int Count;
    float mix;
    bool inside,pressed;
    public ActionButton(string title,string glyph,Action action,bool primary=false){
        Text=title;Glyph=glyph;solid=primary;Cursor=Cursors.Hand;
        BackColor=Ink.Back;ForeColor=Ink.Paper;
        SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;
        AccessibleName=title;
        Click+=(_,_)=>{try{action();}catch(Exception e){MessageBox.Show(FindForm(),e.Message,"Korvi Manager",MessageBoxButtons.OK,MessageBoxIcon.Warning);}};
        hover.Tick+=(_,_)=>{
            mix=Math.Clamp(mix+(inside?0.19f:-0.19f),0,1);
            Invalidate();
            if(mix is 0 or 1)hover.Stop();
        };
    }
    protected override void Dispose(bool disposing){if(disposing)hover.Dispose();base.Dispose(disposing);}
    void Animate(bool entered){
        inside=entered;
        if(SystemInformation.IsMenuAnimationEnabled)hover.Start();
        else{mix=inside?1:0;Invalidate();}
    }
    protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);Animate(true);}
    protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);pressed=false;Animate(false);}
    protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);pressed=true;Invalidate();}
    protected override void OnMouseUp(MouseEventArgs e){pressed=false;Invalidate();base.OnMouseUp(e);}
    protected override void OnPaint(PaintEventArgs e){
        var g=e.Graphics;var scale=g.Prepare(this);
        float w=Width/scale,h=Height/scale;
        g.Clear(BackColor);
        var fg=!Enabled?Ink.Muted:solid?Color.White:Highlighted?Ink.Lilac:Ink.Blend(Ink.Soft,Ink.Paper,mix);
        if(TabStyle){
            if(Highlighted)g.Box(1,h-3,w-5,3,1,Ink.Lilac);
            g.TextAt(Text,0,1,w-22,h-4,14,Highlighted?Ink.Paper:fg,true);
            if(Count>0){
                var text=Count>999?"999+":Count.ToString();
                float cw=14+text.Length*7;
                g.Box(w-cw-5,h/2-9,cw,18,6,Highlighted?Ink.Hex(0x392e61):Ink.Raised);
                g.TextAt(text,w-cw-5,h/2-10,cw,20,11,fg,true,StringAlignment.Center);
            }
        }else if(Note!=null){
            var color=Glyph=="game"?Ink.Mint:Glyph=="bolt"?Ink.Gold:Ink.Lilac;
            g.Box(1,1,w-2,h-2,10,Ink.Blend(Highlighted?Ink.Blend(Ink.Panel,color,.105f):BackColor,Ink.Raised,mix*.65f),
                Highlighted?Ink.Blend(Ink.Panel,color,.58f):null);
            g.IconAt(Glyph,14,h/2-10,20,Highlighted?color:Ink.Soft);
            g.TextAt(Text,46,h/2-21,w-80,21,14,Highlighted?color:Ink.Paper,true);
            g.TextAt(Note,46,h/2,w-75,18,12,Ink.Soft);
            g.Box(w-29,h/2-7,14,14,7,Highlighted?color:Ink.Panel,Highlighted?color:Ink.Muted);
            if(Highlighted)g.IconAt("check",w-28,h/2-6,12,Ink.Back);
        }else{
            var bg=solid?Ink.Violet:Text.Length>0?Ink.Raised:BackColor;
            if(!Enabled)bg=Ink.Panel;
            var tint=Glyph=="close"?Ink.Hex(0xce4057):solid?Ink.Hex(0x9a83ff):Ink.Hex(0x343849);
            g.Box(.5f,.5f,w-1,h-1,8,Ink.Blend(bg,tint,pressed?.75f:mix),!solid && Text.Length>0?Ink.Hex(0x333646):null);
            if(pressed)g.TranslateTransform(0,1);
            var size=Glyph is "min" or "max" or "restore" or "close"?16:19;
            if(Text.Length==0)g.IconAt(Glyph,(w-size)/2,(h-size)/2,size,fg);
            else{
                if(Glyph!="")g.IconAt(Glyph,13,(h-size)/2,size,fg);
                int left=Glyph==""?0:28;
                g.TextAt(Text,left,0,w-left,h,14,fg,true,StringAlignment.Center);
            }
        }
        if(Focused && ShowFocusCues)g.Box(2,2,w-4,h-4,7,Color.Transparent,Ink.Paper);
    }
}
