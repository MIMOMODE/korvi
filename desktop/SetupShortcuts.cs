using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace Korvi;

// Every entry starts the installed manager. A browser restart must never invoke setup.
internal static class SetupShortcuts
{
    internal static string Programs=>Environment.GetFolderPath(Environment.SpecialFolder.Programs);
    readonly record struct Entry(string Title,string Arguments,string Description,SetupBrowser? Browser=null);
    static readonly Entry[] Entries=[
        new("Korvi Manager","","Manage your downloads"),
        new("Korvi Setup","--install","Set up Korvi in another browser"),
        new("Reload Korvi in Zen","--reload-zen","Load the temporary add-on after restarting Zen",SetupBrowser.Zen),
        new("Reload Korvi in Firefox","--reload-firefox","Load the temporary add-on after restarting Firefox",SetupBrowser.Firefox)
    ];

    internal static SetupBrowser? ReloadTarget(string[] args)=>args.Length==1
        ? Entries.FirstOrDefault(e=>e.Arguments==args[0]).Browser : null;

    // Windows uses this identity for both the shortcut and the running window.
    // Keep setup and temporary add-on guides separate from pinned Manager launches.
    internal static string AppId(bool setup,SetupBrowser? reload)=>"MIMOMODE.Korvi."+
        (reload!=null?"Reload"+reload:setup?"Setup":"Manager");
    internal static void SetIdentity(bool setup,SetupBrowser? reload)=>
        SetCurrentProcessExplicitAppUserModelID(AppId(setup,reload));

    internal static bool Create(string programs,string root,SetupBrowser selected){
        if(!Path.IsPathFullyQualified(programs))return false;
        string folder=Path.Combine(programs,"Korvi"),exe=Path.Combine(root,"bin","Korvi.Manager.exe");
        if(!File.Exists(exe))return false;
        try{Guard.SafeDirectory(folder);}
        catch(Exception ex) when(OptionalFailure(ex)){return false;}
        bool ready=true;
        foreach(var entry in Entries){
            if(entry.Browser is {} browser && browser!=selected &&
               !(File.Exists(Path.Combine(root,browser.Guide())) && SetupPackage.ReadyToReload(root,browser)))continue;
            try{
                string path=Path.Combine(folder,entry.Title+".lnk");
                if(File.Exists(path)){
                    // Preserve existing links and never replace an unrelated shortcut.
                    ready&=PointsTo(path,exe,entry.Arguments);
                    continue;
                }
                Save(path,exe,entry);
            }catch(Exception ex) when(OptionalFailure(ex)){ready=false;}
        }
        return ready;
    }

    internal static void Remove(string programs,string root){
        if(!Path.IsPathFullyQualified(programs))return;
        string folder=Path.Combine(programs,"Korvi"),exe=Path.Combine(root,"bin","Korvi.Manager.exe");
        if(!Directory.Exists(folder) || File.GetAttributes(folder).HasFlag(FileAttributes.ReparsePoint))return;
        foreach(var entry in Entries){
            string path=Path.Combine(folder,entry.Title+".lnk");
            try{
                if(File.Exists(path) && PointsTo(path,exe,entry.Arguments))File.Delete(path);
            }catch(Exception ex) when(OptionalFailure(ex)){/* Leave inaccessible and foreign files alone. */}
        }
        if(!Directory.EnumerateFileSystemEntries(folder).Any())Directory.Delete(folder);
    }

    static bool OptionalFailure(Exception ex)=>ex is IOException or UnauthorizedAccessException or COMException
        or InvalidDataException or System.Security.SecurityException or InvalidCastException;

    static void Save(string path,string exe,Entry entry){
        var link=(IShellLinkW)new ShellLink();
        string stage=Path.Combine(Path.GetDirectoryName(path)!,Guid.NewGuid().ToString("N")+".lnk");
        try{
            link.SetPath(exe);
            link.SetArguments(entry.Arguments);
            link.SetWorkingDirectory(Path.GetDirectoryName(exe)!);
            link.SetDescription(entry.Description);
            var properties=(IPropertyStore)link;
            var value=new PropVariant{Type=31,Pointer=Marshal.StringToCoTaskMemUni(AppId(entry.Arguments!="",entry.Browser))};
            try{
                properties.SetValue(in AppIdKey,in value);
                properties.Commit();
            }finally{PropVariantClear(ref value);}
            ((IPersistFile)link).Save(stage,true);
            File.Move(stage,path);
        }finally{
            Marshal.FinalReleaseComObject(link);
            if(File.Exists(stage))File.Delete(stage);
        }
    }

    // Read the stored path without resolving or executing the shortcut.
    internal static bool PointsTo(string path,string exe,string arguments){
        if(File.GetAttributes(path).HasFlag(FileAttributes.ReparsePoint))return false;
        var link=(IShellLinkW)new ShellLink();
        try{
            ((IPersistFile)link).Load(path,0);
            var target=new StringBuilder(32768);
            var args=new StringBuilder(32768);
            link.GetPath(target,target.Capacity,IntPtr.Zero,4); // SLGP_RAWPATH
            link.GetArguments(args,args.Capacity);
            if(!string.Equals(target.ToString(),exe,StringComparison.OrdinalIgnoreCase) || args.ToString()!=arguments)return false;
            ((IPropertyStore)link).GetValue(in AppIdKey,out var value);
            try{
                return value.Type==31 && Marshal.PtrToStringUni(value.Pointer)==AppId(arguments!="",ReloadTarget([arguments]));
            }finally{PropVariantClear(ref value);}
        }finally{Marshal.FinalReleaseComObject(link);}
    }

    [DllImport("shell32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int SetCurrentProcessExplicitAppUserModelID(string appId);
    [DllImport("ole32.dll")]static extern int PropVariantClear(ref PropVariant value);
    [StructLayout(LayoutKind.Sequential,Pack=4)]
    struct PropertyKey {public Guid Format; public uint Id;}
    static readonly PropertyKey AppIdKey=new(){Format=new("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"),Id=5};
    [StructLayout(LayoutKind.Explicit,Size=24)]
    struct PropVariant {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public IntPtr Pointer;
    }
    [ComImport,Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IPropertyStore
    {
        void GetCount(out uint count);
        void GetAt(uint index,out PropertyKey key);
        void GetValue(in PropertyKey key,out PropVariant value);
        void SetValue(in PropertyKey key,in PropVariant value);
        void Commit();
    }

    // Use Shell32 directly. No dependency on scripting hosts or a browser profile.
    [ComImport,Guid("00021401-0000-0000-C000-000000000046")]
    class ShellLink {}
    [ComImport,Guid("000214F9-0000-0000-C000-000000000046"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellLinkW
    {
        void GetPath([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder path,int length,IntPtr data,uint flags);
        void GetIDList(out IntPtr pidl);
        void SetIDList(IntPtr pidl);
        void GetDescription(IntPtr text,int length);
        void SetDescription([MarshalAs(UnmanagedType.LPWStr)]string text);
        void GetWorkingDirectory(IntPtr folder,int length);
        void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)]string folder);
        void GetArguments([Out,MarshalAs(UnmanagedType.LPWStr)]StringBuilder arguments,int length);
        void SetArguments([MarshalAs(UnmanagedType.LPWStr)]string arguments);
        void GetHotkey(out short key);
        void SetHotkey(short key);
        void GetShowCmd(out int cmd);
        void SetShowCmd(int cmd);
        void GetIconLocation(IntPtr path,int length,out int index);
        void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)]string path,int index);
        void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)]string path,uint reserved);
        void Resolve(IntPtr window,uint flags);
        void SetPath([MarshalAs(UnmanagedType.LPWStr)]string path);
    }
}
