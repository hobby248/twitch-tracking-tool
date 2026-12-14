using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

// Isolated, muted public channel smoke and resource sampler. No settings or account access.
class LiveWatch {
    const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
    static void Pump(int ms) {
        var clock = Stopwatch.StartNew();
        while(clock.ElapsedMilliseconds < ms) { Application.DoEvents(); Thread.Sleep(15); }
    }
    static void Wait(Task t) {
        var clock = Stopwatch.StartNew();
        while(!t.IsCompleted && clock.Elapsed.TotalSeconds < 80) Pump(20);
        if(!t.IsCompleted) throw new TimeoutException();
        t.GetAwaiter().GetResult();
    }
    [STAThread] static int Main(string[] args) {
        Application.EnableVisualStyles();
        var assembly = Assembly.LoadFrom(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"TwitchPin.exe"));
        var root = Path.Combine(Path.GetTempPath(),"tp-live-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        assembly.GetType("TwitchPinLauncher.Program").GetField("appDataDirectory",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,root);
        var type=assembly.GetType("TwitchPinLauncher.ControlPanelForm");
        using(var form=(Form)Activator.CreateInstance(type,new object[]{"http://localhost:18573/"})) {
            type.GetField("settingsWebViewInitialized",F).SetValue(form,true);
            type.GetField("programMuted",F).SetValue(form,true);
            form.StartPosition=FormStartPosition.Manual;
            form.Location=new System.Drawing.Point(-20000,-20000);
            form.Size=new System.Drawing.Size(1600,900);
            form.Show();
            SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
            var update=type.GetMethod("UpdateViewerGridAsync",F);
            var list=(IList)Activator.CreateInstance(update.GetParameters()[0].ParameterType);
            foreach(var login in new[]{"eslcs","esl_dota2"})
                list.Add(Activator.CreateInstance(type.GetNestedType("ViewerChannel",BindingFlags.NonPublic),new object[]{login,"default","Test"}));
            Wait((Task)update.Invoke(form,new object[]{list,true}));
            var map=(IDictionary)type.GetField("viewerTiles",F).GetValue(form);
            var clock=Stopwatch.StartNew();
            bool unexpectedReload=false;
            for(int i=0;i<=int.Parse(args[0]);i++) {
                if(i>0) Pump(10000);
                CoreWebView2Environment env=null;
                foreach(var key in map.Keys) {
                    var tile=map[key];
                    var browser=(WebView2)tile.GetType().GetField("View").GetValue(tile);
                    env=browser.CoreWebView2.Environment;
                    var check=browser.CoreWebView2.ExecuteScriptAsync(@"(()=>{const v=document.querySelector('video');return [v?.videoHeight,Math.floor(v?.currentTime||0),!!document.querySelector('.chat-room,.chat-shell,[data-a-target=chat-input]'),!!document.querySelector('#seventv-extension,#seventv-stylesheet')]})()");
                    Wait(check);
                    var health=tile.GetType().GetField("Health").GetValue(tile);
                    var reloads=health.GetType().GetField("Reloads").GetValue(health);
                    if ((int)reloads>0) unexpectedReload=true;
                    var navigations=tile.GetType().GetField("Navigation").GetValue(tile);
                    var failed=tile.GetType().GetField("NavigationFailed").GetValue(tile);
                    var debug=browser.CoreWebView2.ExecuteScriptAsync(@"(()=>{const v=document.querySelector('video');return [v?.readyState,v?.paused,window.__tpHealth?.position,window.__tpHealth?.video===v,window.__twitchWatchSample?.position]})()");
                    Wait(debug);
                    Console.Write("{0}={1} reloads={2} nav={3} failed={4} probe={5} ",key,check.Result,reloads,navigations,failed,debug.Result);
                }
                var ids=env.GetProcessInfos().Select(p=>(int)p.ProcessId).Concat(new[]{Process.GetCurrentProcess().Id}).Distinct().ToArray();
                long bytes=0; double seconds=0;
                foreach(var id in ids) try { using(var p=Process.GetProcessById(id)){bytes+=p.PrivateMemorySize64; seconds+=p.TotalProcessorTime.TotalSeconds;} } catch(ArgumentException){}
                Console.WriteLine("t={0:F1} MiB={1} cpuSec={2:F2}",clock.Elapsed.TotalSeconds,bytes/1048576,seconds);
                Console.Out.Flush();
                File.WriteAllLines(args[1],ids.Select(id=>id.ToString()).ToArray());
            }
            list.Clear(); Wait((Task)update.Invoke(form,new object[]{list,true}));
            if (unexpectedReload) { Console.Error.WriteLine("Reload observed; inspect playback samples"); return 2; }
        }
        return 0;
    }
}
