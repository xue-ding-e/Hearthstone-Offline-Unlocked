using System;
using System.IO;
using SoloStone;

static partial class Program
{
    // #197 (review round): the launch marker's wait, on a virtual monotonic clock. The plain deadline extends while the
    // client stays alive and its log advances past the pre-launch baseline (a slow first boot: BepInEx extraction, an
    // antivirus scan) and while the plugin's own check holds; every extension is bounded, and the log extension resets
    // a short quiet window on each change, so a log that writes once a second keeps the wait alive while a log that
    // stops ends it soon after its last change. The elapsed clock is monotonic (Func<long>), never the wall clock: a
    // system clock jump cannot shorten or extend it. The stop message routes on the timed-out flag and the exit code
    // read BEFORE any kill, so a killed client's meaningless code cannot relabel a timeout as another failure.
    sealed class VirtualClock
    {
        internal long At; // milliseconds since the wait began, monotonic by construction
        internal int Polls;
        readonly Action<long> duringSleep;
        internal VirtualClock(Action<long> duringSleep=null) { this.duringSleep=duringSleep; }
        internal long Elapsed() => At;
        internal void Sleep(int milliseconds) { Polls++; At+=milliseconds; duringSleep?.Invoke(At); }
    }
    // A boot log that appends one byte at every whole second of virtual time (the review's reproduction: 1 write/sec).
    static Action<long> WritingEverySecond(string log)
    {
        long seconds=-1;
        return at => { long whole=at/1000; while(whole>seconds) { seconds++; if(seconds>0) File.AppendAllText(log,"x"); } };
    }
    static void LaunchHandshakeTests(string temp) {
        string reports=Path.Combine(temp,"handshake"); Directory.CreateDirectory(reports);
        bool timedOut=true;
        // The marker appears inside the plain deadline.
        var clock=new VirtualClock();
        int markerAt=45; // polls, not seconds: the poll closure counts its calls (poll 46 is t=9.0s)
        int polls=0;
        Check(LaunchWait.Wait(()=>polls++==markerAt?LaunchWait.Poll.Ready:LaunchWait.Poll.Waiting,null,null,30,330,600,3,clock.Elapsed,clock.Sleep,out timedOut) && !timedOut,
            "the marker inside the deadline confirms the launch");
        // Nothing advances: the wait ends at the deadline and reports a timeout.
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,null,null,5,330,600,3,clock.Elapsed,clock.Sleep,out timedOut) && timedOut && clock.At==5000,
            "a client that never confirms times out at the plain deadline");
        // #review: a boot log writing once a second keeps the wait alive past the 5s deadline; the marker at 9s makes it.
        string boot=Path.Combine(reports,"Unity.log"); File.Delete(boot);
        var writing=new VirtualClock(WritingEverySecond(boot));
        polls=0;
        Check(LaunchWait.Wait(()=>polls++==markerAt?LaunchWait.Poll.Ready:LaunchWait.Poll.Waiting,null,ClientLogProgress.Baseline(boot).Advanced,5,330,600,3,writing.Elapsed,writing.Sleep,out timedOut) && !timedOut,
            "a log that writes once a second is not killed at the deadline (marker at 9s)");
        // #review: an unchanged log left by a previous run never counts as progress: the very first sample compares
        // against the pre-launch baseline, so the wait ends at the plain deadline, not the slow-start cap.
        File.WriteAllText(boot,"left over from the previous run");
        var stale=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,null,ClientLogProgress.Baseline(boot).Advanced,5,330,600,3,stale.Elapsed,stale.Sleep,out timedOut) && timedOut && stale.At==5000,
            "an unchanged previous-run log does not extend the wait");
        // A log that stops ends the wait one quiet window after its last change, not at the slow-start cap.
        File.Delete(boot);
        var stalling=new VirtualClock(at => { if(at>0 && at<=5000) File.AppendAllText(boot,"x"); });
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,null,ClientLogProgress.Baseline(boot).Advanced,5,330,600,3,stalling.Elapsed,stalling.Sleep,out timedOut) && timedOut && stalling.At==8000,
            "a log that stopped advancing ends the wait one quiet window after its last change");
        // #review: only plugin-loaded.txt gets the log extension. A wait without it (the save-bound wait) ends at its
        // plain deadline while the same log writes once a second.
        File.Delete(boot);
        var busy=new VirtualClock(WritingEverySecond(boot));
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,null,null,5,330,600,3,busy.Elapsed,busy.Sleep,out timedOut) && timedOut && busy.At==5000,
            "a wait without the log extension (save-bound) ends at its plain deadline while the log writes");
        // The progress extension has its own bound.
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,null,()=>true,5,330,7,3,clock.Elapsed,clock.Sleep,out timedOut) && timedOut && clock.At==7000,
            "the progress extension stops at its own bound");
        // The plugin's own check hold extends the wait as before.
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Waiting,()=>true,null,5,9,600,3,clock.Elapsed,clock.Sleep,out timedOut) && timedOut && clock.At==9000,
            "the check hold extends the wait only to its own bound");
        // A client that exits or writes an unusable marker stops without a timeout.
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Exited,null,()=>true,30,330,600,3,clock.Elapsed,clock.Sleep,out timedOut) && !timedOut && clock.Polls==0,
            "a client that exits stops the wait at once, however the log advances");
        clock=new VirtualClock();
        Check(!LaunchWait.Wait(()=>LaunchWait.Poll.Bad,null,null,30,330,600,3,clock.Elapsed,clock.Sleep,out timedOut) && !timedOut && clock.Polls==0,
            "an oversized marker file stops the wait at once");
        // #review: WindowsHost wires the log extension into the plugin-loaded wait only; the save-bound wait keeps
        // its plain window, so a failed profile switch fails within FirstStartSeconds, never the 600s cap.
        string host=Source("WindowsHost.cs");
        int loadedAt=host.IndexOf("WaitMarker(client,Path.Combine(reports,\"plugin-loaded.txt\")",StringComparison.Ordinal);
        int saveAt=host.IndexOf("WaitMarker(client,Path.Combine(reports,\"save-bound.txt\")",StringComparison.Ordinal);
        string loadedTail=loadedAt<0?"":host.Substring(loadedAt);
        string saveTail=saveAt<0?"":host.Substring(saveAt);
        int plainAt=saveTail.IndexOf("Health.FirstStartSeconds,out unused",StringComparison.Ordinal);
        Check(loadedTail.Contains("bootLog") && loadedTail.Contains("MarkerSeconds"),"the plugin-loaded wait carries the baselined log progress");
        Check(plainAt>0 && !saveTail.Substring(0,plainAt).Contains("bootLog"),"the save-bound wait uses its plain window with no log extension");
        // The baseline itself: file logic, on a real temp folder.
        string logFile=Path.Combine(reports,"progress.log");
        File.Delete(logFile);
        var absent=ClientLogProgress.Baseline(logFile);
        Check(!absent.Advanced(),"a log that is still absent is no progress");
        File.WriteAllText(logFile,"first bytes");
        Check(absent.Advanced(),"a log appearing is progress");
        var present=ClientLogProgress.Baseline(logFile);
        Check(!present.Advanced(),"the first sample after the baseline does not count an existing log as progress");
        File.AppendAllText(logFile,"more");
        Check(present.Advanced(),"a log that grows past the baseline is progress");
        Check(!present.Advanced(),"a log that stopped is not progress again");
        File.WriteAllText(logFile,"shorter but rewritten");
        Check(present.Advanced(),"a rewritten (even shorter) log is progress");
        // The stop message: timeout vs pre-kill exit code.
        Check(LaunchStop.Message(true,null,code=>"exit "+code)==LaunchStop.TimeoutMessage,"a timeout prints the timeout message");
        Check(LaunchStop.Message(true,-1,code=>"exit "+code)==LaunchStop.TimeoutMessage,"the killed client's meaningless code cannot relabel the timeout (#197)");
        Check(LaunchStop.Message(false,0,code=>"exit "+code)==LaunchStop.NoConfirmMessage,"a clean exit without the marker prints the plugin message");
        Check(LaunchStop.Message(false,null,code=>"exit "+code)==LaunchStop.NoConfirmMessage,"a stopped client without a code prints the plugin message");
        Check(LaunchStop.Message(false,42,code=>"exit "+code)=="exit 42","a real exit code keeps its own message");
        Check(LaunchStop.TimeoutMessage.Contains("did not confirm the mod in time") && LaunchStop.NoConfirmMessage.Contains("offline safety plugin"),
            "both stop messages stay the player's words");
        // #review: startup cleanup takes only the exact "plugin-loaded.txt.<32-hex GUID>.tmp" shape the plugin writes
        // (ProfileStartupStatus.WriteLaunchMarker). A legacy plugin-loaded.txt.tmp — plain or a symlink — is not ours:
        // it is left alone instead of deleted or aborting the launch, while genuine stale temps are cleaned.
        string markerFolder=Path.Combine(temp,"marker-temps"); Directory.CreateDirectory(markerFolder);
        string stage=Path.Combine(markerFolder,StartupStage.FileName);
        File.WriteAllLines(stage,new[]{"first",StartupStage.Network});
        Check(StartupStage.Last(markerFolder,"first")==StartupStage.Network && StartupStage.Last(markerFolder,"next")!=StartupStage.Network,
            "only the current run contributes startup diagnostics");
        File.WriteAllLines(stage,new[]{"first","unrecognized"});
        Check(!StartupStage.Last(markerFolder,"first").Contains("unrecognized"),"unknown diagnostics cannot add arbitrary UI text");
        string legacy=Path.Combine(markerFolder,"plugin-loaded.txt.tmp");
        File.WriteAllText(legacy,"left by an old version");
        string lookalike=Path.Combine(markerFolder,"plugin-loaded.txt.nothex.tmp");
        File.WriteAllText(lookalike,"wrong shape");
        string shortId=Path.Combine(markerFolder,"plugin-loaded.txt."+new string('a',31)+".tmp");
        File.WriteAllText(shortId,"one hex digit short");
        string genuine=Path.Combine(markerFolder,"plugin-loaded.txt."+Guid.NewGuid().ToString("N")+".tmp");
        File.WriteAllText(genuine,"half written by a crashed run");
        MarkerTemps.RemoveStale(markerFolder);
        Check(File.Exists(legacy) && File.ReadAllText(legacy)=="left by an old version"
            && File.Exists(lookalike) && File.Exists(shortId),
            "a legacy plugin-loaded.txt.tmp and other lookalike names are ignored by startup cleanup");
        Check(!File.Exists(genuine),"a genuine 32-hex-GUID stale marker temp is cleaned");
        // A symlink at the legacy name is ignored exactly like a regular file; one at a genuine name is still refused.
        string victim=Path.Combine(markerFolder,"victim.txt"); File.WriteAllText(victim,"precious");
        File.Delete(legacy);
        if(LinkFile(legacy,victim,"a legacy plugin-loaded.txt.tmp symlink is ignored by startup cleanup")) {
            MarkerTemps.RemoveStale(markerFolder);
            Check(File.Exists(legacy) && File.ReadAllText(victim)=="precious",
                "a legacy plugin-loaded.txt.tmp symlink is neither followed nor deleted, and the launch path continues past it");
            File.Delete(legacy);
        }
        string planted=Path.Combine(markerFolder,"plugin-loaded.txt."+Guid.NewGuid().ToString("N")+".tmp");
        if(LinkFile(planted,victim,"a symlinked genuine marker temp is refused")) {
            Refuses(()=>MarkerTemps.RemoveStale(markerFolder),"Linked files");
            Check(File.Exists(planted) && File.ReadAllText(victim)=="precious","a planted symlink at a genuine temp name is not deleted through");
            File.Delete(planted);
        }
    }
}
