using Accessibility;
using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace Korvi;

internal enum SetupBrowser { Chrome, Opera, Firefox, Brave, Zen }

internal static class BrowserSetup
{
    const string Caption="Korvi setup";
    // Each family shares one extension build, identity and native messaging manifest.
    public static bool IsGecko(this SetupBrowser browser)=>browser switch{
        SetupBrowser.Firefox or SetupBrowser.Zen=>true,
        SetupBrowser.Chrome or SetupBrowser.Opera or SetupBrowser.Brave=>false,
        _=>throw new ArgumentOutOfRangeException(nameof(browser))
    };
    public static string Address(this SetupBrowser browser)=>browser switch{
        SetupBrowser.Chrome=>"chrome://extensions/",
        SetupBrowser.Opera=>"opera://extensions/",
        SetupBrowser.Brave=>"brave://extensions/",
        SetupBrowser.Firefox or SetupBrowser.Zen=>"about:debugging#/runtime/this-firefox",
        _=>throw new ArgumentOutOfRangeException(nameof(browser))
    };
    public static string Folder(this SetupBrowser browser)=>browser.IsGecko()?"firefox":"extension";
    public static string Selection(this SetupBrowser browser,string root){
        var path=Path.Combine(root,browser.Folder());
        return browser.IsGecko()?Path.Combine(path,"manifest.json"):path;
    }
    public static string Guide(this SetupBrowser browser)=>browser+" setup.html";
    public static string[] Steps(this SetupBrowser browser)=>browser.IsGecko()
        ? [$"In {browser}, open the temporary add-ons section.",
           "Click Load Temporary Add-on… and paste this file path.",
           "Click Open. Keep this file for next time."]
        : [$"On the {browser} Extensions page, turn on Developer mode.",
           "Click Load unpacked. Paste this path in the folder picker.",
           "Click Select Folder. Keep the folder in place."];
    public static string Note(this SetupBrowser browser)=>browser.IsGecko()
        ? $"After restart, use Start → Reload Korvi in {browser}. No reinstall needed."
        : "Already loaded from this folder? Click Reload on the Korvi card.";

    internal static byte[] GuideContent(SetupBrowser browser,string root){
        var steps=browser.Steps();
        var intro=!browser.IsGecko()?"Opening Extensions… If this guide stays open, enter":"Enter";
        return Encoding.UTF8.GetBytes($$"""
        <!doctype html><html lang="en"><meta charset="utf-8">
        <meta http-equiv="Content-Security-Policy" content="default-src 'none'; style-src 'unsafe-inline'">
        <meta name="viewport" content="width=device-width,initial-scale=1">
        <title>{{Caption}}</title>
        <style>
          body{background:#101118;color:#f4f5fc;font:17px/1.6 "Segoe UI",sans-serif;margin:0}
          main{max-width:640px;margin:10vh auto;padding:32px}h1{letter-spacing:-1px;line-height:1.2}
          li{padding:.45rem}li::marker,b{color:#b4a2ff}p{color:#b4b7ca}
          code{background:#242734;border-radius:6px;padding:.25rem .5rem;user-select:all;overflow-wrap:anywhere}
          pre{white-space:pre-wrap;line-height:2}
        </style><main><b>Korvi Manager installed</b><h1>Add Korvi to {{browser}}</h1>
        <p>{{intro}} <code>{{browser.Address()}}</code> in the address bar.</p>
        <ol><li>{{steps[0]}}</li><li>{{steps[1]}}
        <pre><code>{{System.Net.WebUtility.HtmlEncode(browser.Selection(root))}}</code></pre></li>
        <li>{{steps[2]}}</li></ol>
        <p>{{browser.Note()}}</p>
        <p>Open <b>Korvi Manager</b> from Start to manage downloads directly.
        Use <b>Korvi Setup</b> to add another browser.</p>
        <p>If the shortcuts are missing, open this file directly for your downloads.</p>
        <pre><code>{{System.Net.WebUtility.HtmlEncode(Path.Combine(root,"bin","Korvi.Manager.exe"))}}</code></pre>
        <p>Keep your Korvi folder in AppData. It holds your settings and queue.</p></main></html>
        """);
    }

    internal static string? Find(SetupBrowser target){
        var paths=new List<string?>();
        string exe=target switch{
            SetupBrowser.Chrome=>"chrome.exe", SetupBrowser.Opera=>"opera.exe", SetupBrowser.Firefox=>"firefox.exe",
            SetupBrowser.Brave=>"brave.exe", SetupBrowser.Zen=>"zen.exe",
            _=>throw new ArgumentOutOfRangeException(nameof(target))
        };
        foreach(string hive in new[]{"HKEY_CURRENT_USER","HKEY_LOCAL_MACHINE"}){
            try{paths.Add((Registry.GetValue(hive+@"\Software\Microsoft\Windows\CurrentVersion\App Paths\"+exe,"",null) as string)?.Trim('"'));}
            catch(System.Security.SecurityException){}catch(UnauthorizedAccessException){}
        }
        string[] folders=target switch {
            SetupBrowser.Chrome=>[@"Google\Chrome\Application"],
            SetupBrowser.Opera=>[@"Programs\Opera",@"Programs\Opera GX","Opera","Opera GX"],
            SetupBrowser.Brave=>[@"BraveSoftware\Brave-Browser\Application"],
            SetupBrowser.Firefox=>["Mozilla Firefox",@"Programs\Mozilla Firefox"],
            SetupBrowser.Zen=>["Zen Browser",@"Programs\Zen Browser","Zen",@"Programs\Zen"],
            _=>throw new ArgumentOutOfRangeException(nameof(target))
        };
        foreach(string variable in new[]{"LOCALAPPDATA","ProgramFiles","ProgramFiles(x86)"})
            if(Environment.GetEnvironmentVariable(variable) is string folder)
                foreach(var subfolder in folders)paths.Add(Path.Combine(folder,subfolder,exe));
        return paths.FirstOrDefault(p=>p!=null && Path.IsPathFullyQualified(p) && !p.StartsWith(@"\\") &&
            Path.GetFileName(p).Equals(exe,StringComparison.OrdinalIgnoreCase) && File.Exists(p));
    }

    internal static Task<bool> Open(SetupBrowser target,string root,CancellationToken token){
        token.ThrowIfCancellationRequested();
        var executable=Find(target);
        if(executable==null)return Task.FromResult(false);
        return Launch(target,root,executable,token,start=>{
            using var process=Process.Start(start);
            return process!=null;
        });
    }

    internal static Task<bool> Launch(SetupBrowser target,string root,string executable,CancellationToken token,
            Func<ProcessStartInfo,bool> startBrowser){
        token.ThrowIfCancellationRequested();
        var start=new ProcessStartInfo(executable){UseShellExecute=false};
        if(target.IsGecko()){
            start.ArgumentList.Add("-new-window");
            start.ArgumentList.Add(target.Address());
            return Task.FromResult(startBrowser(start));
        }
        var guide=new Uri(Path.Combine(root,target.Guide())).AbsoluteUri;
        start.ArgumentList.Add("--new-window");
        string url=guide+"#"+Guid.NewGuid().ToString("N");
        start.ArgumentList.Add(url);
        if(!startBrowser(start))return Task.FromResult(false);
        return NavigateGuide(target,executable,url,token);
    }

    static async Task<bool> NavigateGuide(SetupBrowser target,string executable,string url,CancellationToken token){
        bool opera=target==SetupBrowser.Opera;
        for(int attempt=0;attempt<(opera?48:24);attempt++){
            await Task.Delay(250,token).ConfigureAwait(false);
            foreach(var window in GuideWindows(opera)){
                if(!IsGuideWindow(window,executable,opera))continue;
                IAccessible? bar;
                try{
                    var guid=typeof(IAccessible).GUID;
                    if(AccessibleObjectFromWindow(window,0xfffffffc,ref guid,out var rootElement)!=0 || rootElement==null)continue;
                    bar=AddressBar(rootElement,url,0);
                }catch(Exception ex) when(ex is COMException or InvalidCastException){
                    // Opera GX may replace its startup window before the guide is ready.
                    continue;
                }
                if(bar==null)continue;

                return await NavigateWindow(target,window,bar,executable,url,token).ConfigureAwait(false);
            }
        }
        return false;
    }

    static async Task<bool> NavigateWindow(SetupBrowser target,IntPtr window,IAccessible bar,
            string executable,string url,CancellationToken token){
        bool opera=target==SetupBrowser.Opera;
        // Only act on the browser's own address field containing this launch's unique file URL.
        // Never retry input after a focus change or send global keys.
        bool InGuide()=>IsGuideWindow(window,executable,opera);
        bool Focused()=>(Convert.ToInt32(bar.get_accState(0))&4)!=0;
        token.ThrowIfCancellationRequested();
        if(!InGuide() || !SameAddress(bar.get_accValue(0),url))return false;
        var address=target.Address();
        if(opera){
            // Opera rejects internal URLs on the command line and its MSAA value is read-only.
            // F8 selects the address in this one window, even while GX finishes starting.
            if(!PressKey(window,Keys.F8,0x42))return false;
            for(int i=0;i<10;i++){
                await Task.Delay(75,token).ConfigureAwait(false);
                if(!InGuide() || !SameAddress(bar.get_accValue(0),url))return false;
                if(Focused())break;
            }
            if(!Focused())return false;
            token.ThrowIfCancellationRequested();
            foreach(char ch in address)
                if(!PostMessage(window,0x102,ch,1))return false; // WM_CHAR
        }else{
            bar.accSelect(1,0);
            if(!InGuide() || !Focused() || !SameAddress(bar.get_accValue(0),url))return false;
            bar.set_accValue(0,address);
        }
        // Wait for the posted characters to arrive. Never submit partial or user-edited text.
        for(int i=0;i<(opera?10:1);i++){
            await Task.Delay(100,token).ConfigureAwait(false);
            if(!InGuide() || !Focused())return false;
            if(bar.get_accValue(0)==address)break;
        }
        if(bar.get_accValue(0)!=address || !Focused() || !InGuide())return false;
        token.ThrowIfCancellationRequested();
        if(!PressKey(window,Keys.Enter,0x1c))return false;
        for(int i=0;i<15;i++){
            await Task.Delay(100,token).ConfigureAwait(false);
            if(!HasGuideTitle(window) && target.IsExtensionsAddress(bar.get_accValue(0)))return true;
        }
        return false;
    }

    // The committed address can use the Chromium scheme or omit the trailing slash.
    internal static bool IsExtensionsAddress(this SetupBrowser target,string? value){
        if(target.IsGecko() || string.IsNullOrEmpty(value))return false;
        string address=target.Address();
        return value==address || value==address[..^1] || value is "chrome://extensions" or "chrome://extensions/";
    }

    static bool PressKey(IntPtr window,Keys key,int scanCode){
        int data=(scanCode<<16)|1;
        return PostMessage(window,0x100,(int)key,data) &&
            PostMessage(window,0x101,(int)key,data|unchecked((int)0xc0000000));
    }

    internal static bool SameAddress(string? actual,string expected){
        // The omnibox can hide the file scheme or display decoded non-ASCII characters.
        if(!expected.StartsWith("file:///",StringComparison.Ordinal) || string.IsNullOrEmpty(actual))return false;
        var full=actual.StartsWith("file:///",StringComparison.Ordinal)?actual:"file:///"+actual;
        return Uri.UnescapeDataString(full)==Uri.UnescapeDataString(expected);
    }

    static IAccessible? AddressBar(IAccessible node,string url,int depth){
        if(depth>15)return null;
        int role=Convert.ToInt32(node.get_accRole(0));
        if(role==15)return null; // Never traverse page contents.
        if(role is 42 or 46){
            if(SameAddress(node.get_accValue(0),url))return node;
        }
        int count=Math.Min(80,node.accChildCount);
        if(count<=0)return null;
        object[] children=new object[count];
        if(AccessibleChildren(node,0,count,children,out var received)<0)return null;
        for(int i=0;i<received;i++){
            if(children[i] is not IAccessible child)continue;
            var match=AddressBar(child,url,depth+1);
            if(match!=null)return match;
        }
        return null;
    }

    static List<IntPtr> GuideWindows(bool opera){
        if(!opera)return [GetForegroundWindow()];
        // The new Opera window can be behind the installer or the GX splash screen.
        var windows=new List<IntPtr>();
        EnumWindows((window,_)=>{
            if(IsWindowVisible(window) && HasGuideTitle(window))windows.Add(window);
            return true;
        },IntPtr.Zero);
        return windows;
    }

    static bool HasGuideTitle(IntPtr window){
        var title=new StringBuilder(64);
        return GetWindowText(window,title,title.Capacity)>0 && title.ToString().StartsWith(Caption,StringComparison.Ordinal);
    }

    static bool IsGuideWindow(IntPtr window,string executable,bool opera){
        if(window==IntPtr.Zero || (!opera && GetForegroundWindow()!=window) || !HasGuideTitle(window))return false;
        GetWindowThreadProcessId(window,out int pid);
        try{
            using var p=Process.GetProcessById(pid);
            return string.Equals(p.MainModule?.FileName,executable,StringComparison.OrdinalIgnoreCase);
        }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception){return false;}
    }

    delegate bool WindowCallback(IntPtr window,IntPtr data);
    [DllImport("user32.dll")]static extern bool EnumWindows(WindowCallback callback,IntPtr data);
    [DllImport("user32.dll")]static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")]static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int GetWindowText(IntPtr h,StringBuilder text,int count);
    [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out int pid);
    [DllImport("user32.dll")]static extern bool PostMessage(IntPtr handle,uint msg,int key,int data);
    [DllImport("oleacc.dll")]static extern int AccessibleObjectFromWindow(IntPtr handle,uint objectId,ref Guid iid,[MarshalAs(UnmanagedType.Interface)]out IAccessible? result);
    [DllImport("oleacc.dll")]static extern int AccessibleChildren(IAccessible parent,int start,int count,[Out,MarshalAs(UnmanagedType.LPArray,SizeParamIndex=2)] object[] children,out int received);
}
