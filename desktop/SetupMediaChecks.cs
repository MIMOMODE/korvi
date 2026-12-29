#if DEBUG
namespace Korvi;

static partial class Checks
{
    // Keep all downloads, installation and browser launches outside UI tests.
    static void VerifyMediaWindow(Action<Control,string> capture,Action<bool,string> require){
        const string progress="Downloading FFmpeg and FFprobe…";
        const string failure="Media download failed. Check your internet connection, then retry.";
        foreach(bool cancel in new[]{false,true}){
            int installs=0,opens=0,attempts=0;
            bool cancelled=false;
            var release=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task Prepare(IProgress<string> status,CancellationToken ct){
                if(Interlocked.Increment(ref attempts)!=1)return;
                status.Report(progress);
                try{await release.Task.WaitAsync(ct);}
                catch(OperationCanceledException){cancelled=true;throw;}
                throw new MediaError(failure);
            }
            using var setup=new SetupWindow(@"C:\Users\Alex\AppData\Local\Korvi",_=>installs++,
                (_,_)=>{opens++;return Task.FromResult(true);},bootstrap:Prepare){
                StartPosition=FormStartPosition.Manual,Location=new(-5000,-5000)};
            using var timer=new System.Windows.Forms.Timer{Interval=40};
            var picker=setup.Controls.OfType<ComboBox>().Single();
            var bar=setup.Controls.OfType<ProgressBar>().Single();
            ActionButton Button(string text)=>setup.Controls.OfType<ActionButton>().Single(b=>b.Text==text);
            bool Shown(string text)=>setup.Controls.OfType<Label>().Any(l=>l.Visible && l.Text==text);
            int step=0;
            var deadline=DateTime.UtcNow.AddSeconds(5);
            setup.Shown+=(_,_)=>setup.BeginInvoke(()=>{
                picker.SelectedItem=SetupBrowser.Chrome;
                var downloads=setup.Controls.OfType<Label>().Single(l=>l.AccessibleName=="Download location");
                require(downloads.Visible && Button("Choose").Enabled && Button("Choose").Visible &&
                    !Button("Default").Enabled && !downloads.Bounds.IntersectsWith(Button("Choose").Bounds),
                    "New setup offers the downloads folder before installation");
                Button("Install and open Chrome").PerformClick();
                require(!Button("Choose").Enabled && !Button("Default").Enabled,"Lock folder controls while installing");
                timer.Start();
            });
            timer.Tick+=(_,_)=>{
                require(DateTime.UtcNow<deadline,"Timed out waiting for media setup");
                if(step==0 && Shown(progress)){
                    require(bar.Visible && !picker.Enabled && !Button("Choose").Visible && !Button("Default").Visible &&
                        installs==1 && opens==0 && !setup.Installed,
                        "Setup waits for the media tools before launching the browser");
                    step++;
                    if(cancel){Button("Cancel").PerformClick();return;}
                    capture(setup,"setup-media-progress");
                    release.SetResult();
                }else if(step==1 && Shown(failure)){
                    var retry=Button("Retry tools");
                    require(!bar.Visible && retry.Visible && retry.Enabled && setup.Installed && opens==1,
                        "Media setup failure keeps the browser guide and offers a retry");
                    capture(setup,"setup-media-retry");
                    step++;
                    retry.PerformClick();
                }else if(step==2 && Shown("Manager and media tools ready")){
                    require(!bar.Visible && !Button("Retry tools").Visible,"Successful retry clears the warning");
                    step++;
                    setup.Close();
                }
            };
            setup.ShowDialog();
            timer.Stop();
            require(installs==1 && (cancel?step==1 && cancelled && opens==0:
                step==3 && attempts==2 && opens==1),"Cancel stops media work. Retry runs only the media step.");
        }
    }
}
#endif
