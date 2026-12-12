using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace TwitchPinLauncher
{
    internal static class UpdateInstaller
    {
        [STAThread]
        private static void Main(string[] args)
        {
            string directory = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                if (args.Length != 1) throw new InvalidOperationException("請從程式內啟動更新。");
                var jobPath = Path.GetFullPath(args[0]);
                directory = Path.GetDirectoryName(jobPath);
                var job = new JavaScriptSerializer().Deserialize<UpdateJob>(File.ReadAllText(jobPath));
                if (job.LaunchName != "Twitch 追台工具.exe" && job.LaunchName != "TwitchPin.exe")
                    throw new InvalidDataException("啟動檔名稱不正確。");
                job.Target = Path.GetFullPath(job.Target);
                var content = Path.Combine(directory, "verified-content");
                UpdatePackage.Extract(job.Zip, content, job.Hash, job.Version);
                Process parent = null;
                try { parent = Process.GetProcessById(job.ParentId); } catch (ArgumentException) { }
                if (parent != null)
                {
                    using (parent)
                    {
                        if (parent.StartTime.ToUniversalTime().Ticks != job.ParentStarted)
                            throw new InvalidOperationException("原程式程序已變更，取消更新。");
                        if (!parent.WaitForExit(60000)) throw new IOException("程式尚未關閉，取消更新。");
                    }
                }
                bool created;
                using (var updateLock = new Mutex(true, "TwitchPinLauncher.SingleInstance", out created))
                {
                if (!created) throw new IOException("另一個程式實例正在啟動，取消更新。");
                // WebView2 child processes may briefly retain DLL handles after the main process exits.
                for (var attempt = 0; attempt < 30; attempt++)
                {
                    try
                    {
                        foreach (var name in UpdatePackage.Required)
                        {
                            var file = Path.Combine(job.Target, name);
                            if (File.Exists(file)) using (File.Open(file, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
                        }
                        break;
                    }
                    catch (IOException) { if (attempt == 29) throw; Thread.Sleep(1000); }
                }
                UpdatePackage.Install(content, job.Target, Path.Combine(directory, "backup"));
                updateLock.ReleaseMutex();
                }
                Process.Start(new ProcessStartInfo(Path.Combine(job.Target, job.LaunchName)) { WorkingDirectory = job.Target, UseShellExecute = false });
            }
            catch (Exception error)
            {
                try { File.WriteAllText(Path.Combine(directory, "update-error.log"), error.ToString()); } catch { }
                MessageBox.Show("更新未完成。原始資料未清除，請查看更新紀錄並重新開啟程式。\n\n" + error.Message
                    + "\n\n" + Path.Combine(directory, "update-error.log"), "Twitch 追台工具 - 更新失敗", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}
