using static Korvi.Ink;

namespace Korvi;

static class TransferDiagnostics
{
    // Build only from known values. Raw messages, host responses and the
    // contents of the details box can include paths, tokens or file names.
    static string Issue(Transfer t){
        if(t.RepairCheckFailed)return "Repair verification failed";
        if(t.ExtractionFailed)return "Extraction failed";
        return t.IssueCode switch{
            "Host"=>"Host rejected the transfer",
            "Network"=>"Connection interrupted",
            "Disk"=>"Destination or storage error",
            "Integrity"=>"Integrity check failed",
            "FileName"=>"Invalid file name",
            "FileType"=>"Unsupported file type",
            "MissingSource"=>"Missing source",
            "Duplicate"=>"Duplicate transfer",
            "InvalidLink"=>"Invalid link",
            "InvalidTorrent"=>"Invalid torrent",
            "MissingTorrent"=>"Missing torrent metadata",
            "UnsafeTorrent"=>"Blocked torrent",
            "TorrentMismatch"=>"Torrent mismatch",
            "NoPeers"=>"No peers available",
            "InvalidBatch"=>"Invalid batch",
            "QueueFull"=>"Queue full",
            null when t.State!="Failed"=>"None reported",
            _=>"Unknown"
        };
    }

    internal static string Report(Transfer t,Options options){
        string snapshot=t.State;
        string state=snapshot switch{
            "Queued" or "Waiting" or "Connecting" or "Downloading" or "Checking" or "Refresh" or
            "Metadata" or "Review" or "Stopping" or "Paused" or "Cancelled" or "Failed" or
            "Complete" or "Extracting"=>snapshot,
            _=>"Unknown"
        };
        string mode=options.Mode switch{
            DownloadMode.Balanced=>"Balanced",DownloadMode.FullSpeed=>"Full speed",DownloadMode.Gaming=>"Gaming",_=>"Unknown"
        };
        string type=t.Torrent?"BitTorrent":t.YouTubeFormat!=null?"YouTube":t.MediaFileFormat!=null?"Web media":t.StreamChoice!=null?"Video on demand":"Direct file";
        string schedule=options.StartHour==options.EndHour?"Always on":options.CanRun(DateTime.Now.Hour)?"Open":"Waiting";
        string rate=options.Rate==0?"Unlimited":options.Rate+" KiB/s";
        string progress=t.Size>0?(int)t.Percent+"%":"Unknown size";
        return string.Join(Environment.NewLine,[
            "Korvi Manager "+typeof(TransferDiagnostics).Assembly.GetName().Version!.ToString(2),
            "Transfer · "+type+(t.Captured?" (browser)":""),
            "State · "+state,
            "Issue · "+Issue(t),
            "Progress · "+progress,
            $"Retries · {t.RetryCount}    Link renewals · {t.Renewals}",
            $"Sources · {t.Sources.Length}    Active connections · {t.Streams}",
            "",
            "Mode · "+mode,
            "Schedule · "+schedule,
            "Speed limit · "+rate,
            $"File slots · {options.FileSlots}    HTTP connections per file · {options.Streams}"
        ]);
    }
}

sealed partial class Window
{
    void ShowDiagnostics(Form owner,Transfer t){
        // Keep the preview and clipboard identical even as the transfer advances.
        string report=TransferDiagnostics.Report(t,manager.Settings);
        using var dialog=Sheet("Diagnostics",464,528);
        LabelAt(dialog,"Review this snapshot before sharing. It excludes file names, folders, links and identifiers. Korvi sends nothing automatically.",24,52,480,52);
        dialog.Paint+=(_,e)=>e.Graphics.Box(24,114,480,244,10,Raised,Edge);
        var preview=new TextBox{AccessibleName="Diagnostic report preview",ReadOnly=true,Multiline=true,
            ScrollBars=ScrollBars.Vertical,BorderStyle=BorderStyle.None,BackColor=Raised,ForeColor=Paper,Text=report};
        Place(preview,38,126,452,220);
        var result=new Label{AccessibleRole=AccessibleRole.StatusBar,TextAlign=ContentAlignment.MiddleLeft,
            UseMnemonic=false,Font=Face(Px(13))};
        Place(result,24,362,480,30);
        dialog.Controls.AddRange([preview,result]);
        var back=Choice(dialog,"Back","",24,110,DialogResult.Cancel);
        dialog.AcceptButton=back;
        dialog.ActiveControl=back;
        var copy=Choice(dialog,"Copy report","",342,162,DialogResult.None,true);
        copy.Click+=(_,_)=>{
            try{
                Clipboard.SetText(report);
                result.ForeColor=Mint;result.Text="Report copied to the clipboard.";
            }catch(System.Runtime.InteropServices.ExternalException){
                result.ForeColor=Gold;result.Text="Clipboard busy. Try again or select the text and press Ctrl+C.";
            }
        };
        dialog.ShowDialog(owner);
    }
}

#if DEBUG
static partial class Checks
{
    static void DiagnosticsTests(){
        const string secret="private-sentinel";
        const string url="https://media.test/video?token="+secret;
        var options=new Options{Mode=DownloadMode.Gaming,DownloadRoot=@"D:\private-sentinel"};
        var t=new Transfer{
            Id=secret,Batch=secret,Name=secret,Title=secret,FolderName=secret,DownloadRoot=options.DownloadRoot,
            Sources=[url],Page=url,Hash=secret,InfoHash=secret,Validator=secret,TorrentSummary=secret,
            Detail=url+"\r\n"+secret,State="Failed",IssueCode="Integrity",RetryCount=3,Renewals=1,Size=100,Bytes=37
        };
        string report=TransferDiagnostics.Report(t,options);
        Expect(report.Contains("State · Failed") && report.Contains("Issue · Integrity check failed") &&
            report.Contains("Mode · Gaming") && report.Contains("Retries · 3") && report.Contains("Progress · 37%"),
            "Diagnostic preview shows useful transfer state, issue and counters");
        Expect(!report.Contains(secret) && !report.Contains("https:") && !report.Contains("token="),
            "Diagnostics exclude links, paths, names, raw messages and identifiers");
        t.State="Downloading\r\n"+secret;t.IssueCode="Host "+url;
        report=TransferDiagnostics.Report(t,options);
        Expect(!report.Contains(secret) && report.Contains("State · Unknown") && report.Contains("Issue · Unknown"),
            "Unrecognized diagnostic states and issue codes cannot inject report text");
    }
}
#endif
