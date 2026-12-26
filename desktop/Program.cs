using System.Text;

namespace Korvi;

static class Program
{
    internal static string ErrorText(Exception error,string fallback){
        var detail=error.Message?.Split('\0',2)[0].Trim();
        return string.IsNullOrWhiteSpace(detail)
            ? $"{fallback}\n\n{error.GetType().Name} (0x{error.HResult:X8})"
            : detail;
    }

    [STAThread]
    static int Main(string[] args){
        if(args.Length>0 && (args[0].StartsWith("chrome-extension://",StringComparison.Ordinal) ||
            args[0].EndsWith(".json",StringComparison.OrdinalIgnoreCase))){
            if(args[0]!=Bridge.Origin && !Bridge.IsFirefoxHost(args))return 3;
            Bridge.HostLoop().GetAwaiter().GetResult();
            return 0;
        }
#if DEBUG
        if(args.Length==2 && args[0]=="--test-capture")return Checks.CapturePipe(args[1]).GetAwaiter().GetResult();
        if(args.Length==2 && args[0]=="--test")return Checks.Run(args[1]).GetAwaiter().GetResult();
#endif
        if(args.Length==2 && args[0]=="--verify-package")return SetupPackage.Matches(args[1])?0:2;
        if(args is ["--verify-media"]){
            try{
                MediaTools.VerifyConfigured(CancellationToken.None).GetAwaiter().GetResult();
                return 0;
            }catch{return 1;}
        }
        if(args is ["--install-silent"] or ["--install-silent",_]){
            try{
                var targets=SetupPackage.SilentTargets(Bridge.Root,args.ElementAtOrDefault(1));
                if(targets.Length==0)return 2;
                foreach(var target in targets)SetupPackage.Install(target);
                using var timeout=new CancellationTokenSource(TimeSpan.FromMinutes(30));
                MediaBootstrap.EnsureAsync(null,timeout.Token).GetAwaiter().GetResult();
                MediaTools.VerifyConfigured(timeout.Token).GetAwaiter().GetResult();
                return 0;
            }catch(MediaError){return 3;}
            catch(OperationCanceledException){return 4;}
            catch{return 1;}
        }
        var reload=SetupShortcuts.ReloadTarget(args);
        bool installing=reload!=null || args.Contains("--install") || SetupPackage.IsInstaller(Environment.ProcessPath!);
        SetupShortcuts.SetIdentity(installing,reload);
        ApplicationConfiguration.Initialize();
#if DEBUG
        if(args.Length==2 && args[0]=="--visual")return Window.TestView(args[1]);
#endif
        try {
            if(args.SequenceEqual(["--unregister"])){
                Bridge.Unregister();
                SetupShortcuts.Remove(SetupShortcuts.Programs,Bridge.Root);
                return 0;
            }
            if(installing){
                using var setup=new SetupWindow(reload);
                Application.Run(setup);
                return setup.Installed?0:1;
            }
            using var mutex=new Mutex(true,@"Local\"+Bridge.Pipe,out bool first);
            if(!first){
                if(!args.Contains("--background")) Bridge.Call(Encoding.UTF8.GetBytes("{\"type\":\"show\"}"),false).GetAwaiter().GetResult();
                return 0;
            }
            string data=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Korvi","data");
            string downloads=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads","Korvi");
#if DEBUG
            if(Environment.GetEnvironmentVariable("KORVI_TEST_HOME") is string test){
                data=Path.Combine(test,"data");downloads=Path.Combine(test,"downloads");
            }
#endif
            HttpMessageHandler? testPeer=null;
#if DEBUG
            if(Environment.GetEnvironmentVariable("KORVI_TEST_HOME")!=null)testPeer=new Checks.Peer();
#endif
            using var app=new Manager(data,downloads,testPeer);
            using var gui=new Window(app,args.Contains("--background"));
            Application.Run(gui);
            return 0;
        }catch(Exception ex){
            if(!args.Contains("--background")){
                var fallback=installing?"Korvi setup was interrupted. Reopen the installer to try again.":
                    "Korvi Manager could not start. Exit it from the tray and try again.";
                MessageBox.Show(ErrorText(ex,fallback),installing?"Korvi Setup":"Korvi Manager",MessageBoxButtons.OK,MessageBoxIcon.Error);
            }
            return 1;
        }
    }
}
