#if DEBUG
using System.Diagnostics;

namespace Korvi;

static class MediaChecks
{
    internal static async Task<string> Fixture(MediaInstall tools,params string[] args){
        var start=new ProcessStartInfo(Path.Combine(tools.Directory,"ffmpeg.exe")){
            UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true
        };
        foreach(var arg in args)start.ArgumentList.Add(arg);
        using var child=Process.Start(start)??throw new Exception("Fixture encoder unavailable");
        var output=child.StandardOutput.ReadToEndAsync();
        var error=child.StandardError.ReadToEndAsync();
        await child.WaitForExitAsync();
        if(child.ExitCode!=0)throw new Exception(await error);
        return await output;
    }

    internal static async Task Run(string root,Action<bool,string> expect){
        async Task Reject(Func<Task> action,string description){
            try{await action();}
            catch(Exception e) when(e is InvalidDataException or MediaError or OperationCanceledException){expect(true,description);return;}
            throw new Exception(description);
        }
        var folder=Directory.CreateDirectory(Path.Combine(root,"media")).FullName;
        await Reject(()=>MediaTools.InspectTools(folder,default),"An empty tools folder runs nothing");
        await Reject(()=>MediaTools.InspectAsync("https://example.org/file.mp4",default),"The media module rejects network inputs");
        await Reject(()=>MediaTools.InspectAsync(Path.Combine(folder,"file.wav:secret"),default),"Media input rejects alternate streams");
        var toolDir=Environment.GetEnvironmentVariable("KORVI_TEST_FFMPEG");
        if(string.IsNullOrWhiteSpace(toolDir))return;
        var previous=MediaTools.TestInstall;
        try{
            var selected=await MediaTools.InspectTools(toolDir,default);
            MediaTools.TestInstall=selected;
            await Reject(()=>MediaTools.Approve(selected with{EncoderHash=new string('0',64)},default),
                "Modified encoder rejected before execution");
            await MediaTools.Approve(selected,default);
            string input=Path.Combine(folder,"مسار & Example.mkv");
            await Fixture(selected,"-v","error","-f","lavfi","-i","color=c=blue:size=160x90:rate=10:duration=2",
                "-f","lavfi","-i","anullsrc=channel_layout=stereo:sample_rate=48000:d=2",
                "-map","0:v","-map","1:a","-map","1:a","-c:v","mpeg4","-c:a","aac","-ac:a:0","1","-metadata:s:a:0","language=fra",
                "-metadata:s:a:1","language=ara","-threads","1",input);
            var original=await File.ReadAllBytesAsync(input);
            var info=await MediaTools.InspectAsync(input,default);
            expect(info.Audio.Length==2 && info.Audio[0].Channels==1 && info.Audio[1].Channels==2 && info.Audio[1].Language=="ara" && info.Videos==1 && info.Duration>1.9,
                "Local probe reports video, duration and selectable audio tracks");
            var track=info.Audio[1];
            foreach(var profile in AudioProfile.Choices){
                var format=profile.Format;
                string tag=profile.Kbps>0?profile.Kbps.ToString():"";
                string target=Path.Combine(folder,format+tag+MediaTools.Extension(format,track));
                double progress=0;
                await MediaTools.ConvertAsync(input,target,track,profile,default,value=>progress=value);
                await Fixture(selected,"-v","error","-xerror","-i",target,"-map","0:a","-f","null","-");
                expect(new FileInfo(target).Length>80 && progress==1,$"{profile} audio decoded fully after codec, channel and duration checks");
                if(format!=AudioFormat.Original)continue;
                string TrackId(string result)=>result.Trim().Split('=').Last();
                var a=await Fixture(selected,"-v","error","-i",input,"-map","0:a:1","-c:a","copy","-f","hash","-");
                var b=await Fixture(selected,"-v","error","-i",target,"-map","0:a:0","-c:a","copy","-f","hash","-");
                expect(TrackId(a)==TrackId(b) && TrackId(a).Length==64,"Original audio preserves the compressed track payload");
                await Reject(()=>MediaTools.ConvertAsync(input,target,track,profile,default),"An existing audio export cannot be overwritten");
            }
            string muted=Path.Combine(folder,"muted.mp4");
            await Fixture(selected,"-v","error","-i",input,"-map","0:v","-c:v","copy",muted);
            var mute=await MediaTools.InspectAsync(muted,default);
            expect(mute.Videos==1 && mute.Audio.Length==0,"A silent video has no selectable audio track");
            await Reject(()=>MediaTools.ConvertAsync(muted,Path.Combine(folder,"missing.wav"),track,new(AudioFormat.WAV),default),
                "A stale audio track cannot be exported from a silent video");
            string cancelled=Path.Combine(folder,"cancelled.wav");
            await Reject(()=>MediaTools.ConvertAsync(input,cancelled,track,new(AudioFormat.WAV),new CancellationToken(true)),
                "Cancelled audio conversion does not start");
            string subtitle=Path.Combine(folder,"sample.vtt"),muxed=Path.Combine(folder,"muxed.mkv");
            await File.WriteAllTextAsync(subtitle,"WEBVTT\n\n00:00:00.100 --> 00:00:01.000\nSample\n");
            await MediaTools.MuxAsync(input,Path.Combine(folder,"Original.m4a"),subtitle,muxed,default,
                audioLanguage:"ara",subtitleLanguage:"fra");
            var checkedMux=await MediaTools.InspectAsync(muxed,default);
            expect(checkedMux.Videos==1 && checkedMux.Audio.Single().Language=="ara" && checkedMux.Subtitles==1 &&
                checkedMux.Duration>1.9,"Local video, selected audio and captions mux to a verified MKV");
            foreach(var extension in new[]{"m4a","aac"}){
                string shortTrack=Path.Combine(folder,"short."+extension);
                string rejected=Path.Combine(folder,"mismatch-"+extension+".mkv");
                await Fixture(selected,"-v","error","-i",Path.Combine(folder,"Original.m4a"),"-t","0.1","-c:a","copy",shortTrack);
                await Reject(()=>MediaTools.MuxAsync(input,shortTrack,null,rejected,default),
                    $"Truncated {extension} audio cannot produce a seemingly complete video");
                expect(!File.Exists(rejected),"Mismatched "+extension+" output was not published");
            }
            string list=Path.Combine(folder,"disguised.mp4");
            await File.WriteAllTextAsync(list,"ffconcat version 1.0\nfile 'Original.m4a'\n");
            await Reject(()=>MediaTools.InspectAsync(list,default),"A playlist cannot make the local media tool read another file");
            var unchanged=await File.ReadAllBytesAsync(input);
            expect(!File.Exists(cancelled) && !Directory.EnumerateFiles(folder,".korvi-*").Any() &&
                original.SequenceEqual(unchanged),"Media source preserved and temporary outputs cleaned");
        }finally{MediaTools.TestInstall=previous;}
    }
}
#endif
