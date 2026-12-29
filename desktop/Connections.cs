using System.Diagnostics;
using static Korvi.Ink;

namespace Korvi;

sealed partial class TransferList
{
    // A collapsed batch may have finished its first file. Prefer the current
    // download, but always respect an explicitly selected child.
    internal Transfer ConnectionTarget(Transfer item){
        if(SelectedItems.Contains(item))return item;
        var group=SelectedItems.OfType<Bundle>().FirstOrDefault(b=>b.First==item);
        return group?.Files.FirstOrDefault(t=>t.Streams>0)??group?.Files.FirstOrDefault(t=>t.Busy)??item;
    }
}

sealed partial class Window
{
    sealed class ConnectionTable : DataGridView
    {
        ConnectionSnapshot[] previous=[];
        long sampled;
        public ConnectionTable(){DoubleBuffered=true;}

        // Keep the user's scroll position and selection. Only new or changed
        // cells need painting. Opening this window starts the speed samples.
        internal void UpdateRows(ConnectionSnapshot[] rows){
            long now=Stopwatch.GetTimestamp();
            double seconds=Stopwatch.GetElapsedTime(sampled,now).TotalSeconds;
            for(int i=Rows.Count-1;i>=0;i--){
                long id=(long)Rows[i].Tag!;
                if(!rows.Any(r=>r.Id==id))Rows.RemoveAt(i);
            }
            for(int i=0;i<rows.Length;i++){
                var current=rows[i];
                var before=Array.Find(previous,s=>s.Id==current.Id);
                if(i>=Rows.Count){
                    var range=current.From.HasValue?$"{current.From}–{current.To}":"Whole file";
                    int index=Rows.Add(current.Host,current.Endpoint??"—",
                        $"{current.Protocol} · {current.Status}",range,"","—");
                    Rows[index].Tag=current.Id;
                }
                var cells=Rows[i].Cells;
                if(before.Id==0 || before.Bytes!=current.Bytes){
                    var received=Format.Bytes(current.Bytes);
                    if(current.Length>0)received+=" / "+Format.Bytes(current.Length.Value);
                    if(!Equals(cells[4].Value,received))cells[4].Value=received;
                }
                var speed=before.Id==0 || seconds<=0?"—":Format.Bytes((long)((current.Bytes-before.Bytes)/seconds))+"/s";
                if(!Equals(cells[5].Value,speed))cells[5].Value=speed;
            }
            sampled=now;previous=rows;
        }
    }

    void ShowConnections(Form owner,Transfer t){
        using var dialog=ConnectionSheet(t);
        dialog.ShowDialog(owner);
    }

    Form ConnectionSheet(Transfer t){
        var area=Screen.FromControl(this).WorkingArea;
        int width=Math.Clamp((int)(area.Width/unit)-32,560,862);
        int height=t.Torrent?254:Math.Clamp((int)(area.Height/unit)-36,370,502);
        var dialog=Sheet("Live connections",height,width);
        var name=LinkStatus(dialog,24,56,width-48,26);
        name.AutoEllipsis=true;name.Text=t.Name;name.ForeColor=Paper;
        var status=LinkStatus(dialog,24,84,width-48,25);
        status.AccessibleRole=AccessibleRole.StatusBar;status.ForeColor=Mint;
        var note=LinkStatus(dialog,24,height-73,width-178,59);
        note.Text=t.Torrent?"Only the peer count is shown. Peer addresses stay private.":
            "HTTPS responses only. An IP may be unavailable on a reused connection. Hover over clipped values to read them.";
        dialog.AcceptButton=Choice(dialog,"Done","",width-132,108,DialogResult.OK,true);
        var grid=new ConnectionTable{
            AccessibleName="Active HTTPS responses",BackgroundColor=Ink.Panel,BorderStyle=BorderStyle.None,
            RowHeadersVisible=false,AllowUserToAddRows=false,AllowUserToDeleteRows=false,AllowUserToResizeRows=false,
            EnableHeadersVisualStyles=false,ReadOnly=true,MultiSelect=false,GridColor=Edge,
            CellBorderStyle=DataGridViewCellBorderStyle.SingleHorizontal,SelectionMode=DataGridViewSelectionMode.FullRowSelect,
            ColumnHeadersHeight=Px(31),ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersBorderStyle=DataGridViewHeaderBorderStyle.None,
            ColumnHeadersDefaultCellStyle=new(){BackColor=Raised,ForeColor=Soft,SelectionBackColor=Raised,Font=Face(Px(13),true)},
            DefaultCellStyle=new(){BackColor=Ink.Panel,ForeColor=Paper,Font=Face(Px(13)),SelectionBackColor=Hex(0x34304d),
                SelectionForeColor=Paper,Padding=new Padding(Px(5),0,0,0)}
        };
        grid.RowTemplate.Height=Px(33);
        void Column(string title,int size)=>grid.Columns.Add(new DataGridViewTextBoxColumn{
            HeaderText=title,Width=Px(size),SortMode=DataGridViewColumnSortMode.NotSortable});
        Column("Server",155);Column("IP and port",145);Column("Response",116);
        Column("Byte range",143);Column("Received",139);Column("Speed",94);
        Place(grid,24,121,width-48,height-202);
        dialog.Controls.Add(grid);
        var empty=LinkStatus(dialog,24,121,width-48,height-209);
        empty.BackColor=Ink.Panel;empty.TextAlign=ContentAlignment.MiddleCenter;
        var clock=new System.Windows.Forms.Timer{Interval=1000};
        void RefreshConnections(){
            var rows=ConnectionInfo.Snapshot(t);
            int active=t.Streams;
            var label=t.Torrent?"peers":"streams";
            var summary=$"{t.State}   ·   {active} {label}   ·   {Format.Bytes(t.Speed)}/s";
            if(status.Text!=summary)status.Text=summary;
            if(grid.Rows.Count>0 || rows.Length>0)grid.UpdateRows(rows);
            if(grid.Visible!=(rows.Length>0))grid.Visible=rows.Length>0;
            if(empty.Visible!=(rows.Length==0))empty.Visible=rows.Length==0;
            if(rows.Length==0){
                var hint=t.Torrent?"BitTorrent":active>0 || t.State=="Connecting"
                    ?"Waiting for a server response…":"No active connections for this file.";
                if(empty.Text!=hint)empty.Text=hint;
            }
        }
        dialog.Shown+=(_,_)=>{RefreshConnections();clock.Start();};
        clock.Tick+=(_,_)=>RefreshConnections();
        dialog.Disposed+=(_,_)=>clock.Dispose();
        return dialog;
    }
}
