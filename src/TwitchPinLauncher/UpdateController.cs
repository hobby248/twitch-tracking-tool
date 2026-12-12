using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using System.Drawing;

namespace TwitchPinLauncher
{
    internal sealed class ReleaseAsset
    {
        public string name { get; set; }
        public string browser_download_url { get; set; }
        public string digest { get; set; }
    }
    internal sealed class ReleaseInfo
    {
        public string tag_name { get; set; }
        public bool draft { get; set; }
        public bool prerelease { get; set; }
        public string body { get; set; }
        public List<ReleaseAsset> assets { get; set; }
    }

    internal sealed class UpdateController : IDisposable
    {
        internal const string Repository = "hobby248/twitch-tracking-tool";
        private readonly Action<string> publish;
        private readonly Action exit;
        private readonly System.Windows.Forms.Timer timer;
        private ReleaseInfo candidate;
        private bool automatic;
        private bool busy;
        private bool disposed;
        private string deferredVersion;
        private string status = "尚未檢查更新";
        private UpdatePrompt prompt;

        internal UpdateController(Action<string> publish, Action exit)
        {
            this.publish = publish;
            this.exit = exit;
            timer = new System.Windows.Forms.Timer { Interval = 6 * 60 * 60 * 1000 };
            timer.Tick += async delegate { if (automatic) await CheckAsync(false); };
            timer.Start();
        }

        internal void Configure(bool enabled)
        {
            var newlyEnabled = enabled && !automatic;
            automatic = enabled;
            if (!enabled && prompt != null) prompt.Defer();
            if (newlyEnabled) { var task = CheckAsync(false); GC.KeepAlive(task); }
            Send();
        }

        internal void Send()
        {
            if (disposed) return;
            publish(new JavaScriptSerializer().Serialize(new { type = "update-status", message = status, busy = busy,
                available = candidate != null, version = candidate == null ? "" : candidate.tag_name,
                notes = candidate == null ? "" : (candidate.body ?? "").Substring(0, Math.Min(12000, (candidate.body ?? "").Length)) }));
        }

        internal async Task CheckAsync(bool manual)
        {
            if (busy || disposed) return;
            busy = true;
            candidate = null;
            status = "正在檢查 GitHub Releases...";
            Send();
            try
            {
                var release = await Task.Run(() => GetLatest());
                if (disposed) return;
                candidate = SelectNewer(release, Program.AppVersion);
                status = candidate == null ? "目前已是最新正式版" : "可更新至 " + candidate.tag_name;
            }
            catch (Exception error) { status = "檢查更新失敗：" + error.Message; }
            finally { busy = false; Send(); }
            if (!manual && automatic && candidate != null && candidate.tag_name != deferredVersion && !disposed)
                await InstallAsync(true);
        }

        internal async Task InstallAsync(bool automaticInstall)
        {
            if (busy || disposed || candidate == null) return;
            var release = candidate;
            busy = true;
            status = "下載並驗證 " + release.tag_name + "...";
            Send();
            try
            {
                var jobPath = await Task.Run(() => Prepare(release));
                if (disposed) return;
                if (automaticInstall && !automatic) { status = "已取消自動安裝"; return; }
                using (prompt = new UpdatePrompt(release.tag_name, automaticInstall))
                {
                    if (prompt.ShowDialog() != DialogResult.OK)
                    {
                        deferredVersion = release.tag_name;
                        status = "已延後更新，可隨時手動安裝";
                        return;
                    }
                }
                prompt = null;
                if (disposed || (automaticInstall && !automatic)) return;
                var runner = Path.Combine(Path.GetDirectoryName(jobPath), "runner.exe");
                var process = Process.Start(new ProcessStartInfo(runner, "\"" + jobPath + "\"")
                { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(jobPath), CreateNoWindow = true });
                if (process == null) throw new IOException("無法啟動更新器。");
                process.Dispose();
                exit();
            }
            catch (Exception error) { status = "更新失敗：" + error.Message; }
            finally { prompt = null; busy = false; Send(); }
        }

        internal static ReleaseInfo SelectNewer(ReleaseInfo release, string current)
        {
            if (release == null || release.draft || release.prerelease) return null;
            if (UpdatePackage.ParseVersion(release.tag_name).CompareTo(UpdatePackage.ParseVersion(current)) <= 0) return null;
            FindAsset(release);
            return release;
        }

        private static ReleaseAsset FindAsset(ReleaseInfo release)
        {
            var name = "Twitch-Tracking-Tool-v" + UpdatePackage.ParseVersion(release.tag_name) + ".zip";
            foreach (var asset in release.assets ?? new List<ReleaseAsset>())
            {
                if (asset.name != name) continue;
                var expected = "https://github.com/" + Repository + "/releases/download/" + release.tag_name + "/" + name;
                if (!String.Equals(asset.browser_download_url, expected, StringComparison.Ordinal)
                    || !Regex.IsMatch(asset.digest ?? "", "^sha256:[a-fA-F0-9]{64}$"))
                    throw new InvalidDataException("新版下載位置或 SHA-256 不完整，請確認 Release 附件。");
                return asset;
            }
            throw new InvalidDataException("Release 缺少 " + name);
        }

        private static ReleaseInfo GetLatest()
        {
            using (var memory = new MemoryStream())
            {
                Download("https://api.github.com/repos/" + Repository + "/releases/latest", memory, 2 * 1024 * 1024);
                return new JavaScriptSerializer().Deserialize<ReleaseInfo>(Encoding.UTF8.GetString(memory.ToArray()));
            }
        }

        private static string Prepare(ReleaseInfo release)
        {
            var asset = FindAsset(release);
            var target = AppDomain.CurrentDomain.BaseDirectory;
            var sourceRunner = Path.Combine(target, "TwitchUpdater.exe");
            if (!File.Exists(sourceRunner)) throw new FileNotFoundException("缺少 TwitchUpdater.exe，請重新解壓完整更新包。");
            var probe = Path.Combine(target, ".update-write-" + Guid.NewGuid().ToString("N"));
            using (File.Create(probe)) { }
            File.Delete(probe);
            var folder = Path.Combine(Program.AppDataDirectory, "Updates", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            var zip = Path.Combine(folder, "package.zip");
            using (var file = File.Create(zip)) Download(asset.browser_download_url, file, 100 * 1024 * 1024);
            var hash = asset.digest.Substring(7);
            UpdatePackage.Extract(zip, Path.Combine(folder, "preview"), hash, release.tag_name);
            File.Copy(sourceRunner, Path.Combine(folder, "runner.exe"));
            using (var process = Process.GetCurrentProcess())
            {
                var job = new UpdateJob { ParentId = process.Id, ParentStarted = process.StartTime.ToUniversalTime().Ticks,
                    Target = target, Zip = zip, Hash = hash, Version = release.tag_name,
                    LaunchName = Path.GetFileName(process.MainModule.FileName) };
                var jobPath = Path.Combine(folder, "job.json");
                File.WriteAllText(jobPath, new JavaScriptSerializer().Serialize(job));
                return jobPath;
            }
        }

        private static void Download(string url, Stream destination, long maximum)
        {
            for (var redirects = 0; redirects < 6; redirects++)
            {
                var uri = new Uri(url);
                if (uri.Scheme != "https" || (uri.Host != "api.github.com" && uri.Host != "github.com"
                    && uri.Host != "release-assets.githubusercontent.com" && uri.Host != "objects.githubusercontent.com"
                    && uri.Host != "github-releases.githubusercontent.com")) throw new IOException("不接受的更新下載來源。");
                var request = (HttpWebRequest)WebRequest.Create(uri);
                request.UserAgent = "Twitch-Tracking-Tool/" + Program.AppVersion;
                request.Timeout = 20000;
                request.ReadWriteTimeout = 30000;
                request.AllowAutoRedirect = false;
                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    var code = (int)response.StatusCode;
                    if (code >= 300 && code < 400)
                    {
                        url = new Uri(uri, response.Headers["Location"]).AbsoluteUri;
                        continue;
                    }
                    if (response.ContentLength > maximum) throw new IOException("下載檔案過大。");
                    using (var input = response.GetResponseStream())
                    {
                        var buffer = new byte[65536];
                        long total = 0;
                        int count;
                        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            total += count;
                            if (total > maximum) throw new IOException("下載檔案過大。");
                            destination.Write(buffer, 0, count);
                        }
                    }
                    return;
                }
            }
            throw new IOException("下載重新導向次數過多。");
        }

        public void Dispose()
        {
            disposed = true;
            automatic = false;
            timer.Dispose();
            if (prompt != null) prompt.Defer();
        }
    }

    internal sealed class UpdatePrompt : Form
    {
        private readonly System.Windows.Forms.Timer timer;
        private readonly Label label;
        private int remaining = 30;
        internal UpdatePrompt(string version, bool automatic)
        {
            DesktopTheme.Apply(this);
            Text = "Twitch 追台工具 - 更新";
            ClientSize = new Size(480, 210);
            StartPosition = FormStartPosition.CenterScreen;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            TopMost = true;
            label = new Label { Dock = DockStyle.Fill, Padding = new Padding(22, 24, 22, 0), Text = version + " 已下載。\n安裝會重新啟動並短暫中斷播放。" };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 66, Padding = new Padding(16, 10, 16, 16), FlowDirection = FlowDirection.RightToLeft };
            var defer = new Button { Text = "延後", Width = 100, Height = 34, DialogResult = DialogResult.Cancel };
            var install = new Button { Text = "立即安裝", Width = 100, Height = 34, DialogResult = DialogResult.OK };
            DesktopTheme.StyleButton(defer, false);
            DesktopTheme.StyleButton(install, true);
            buttons.Controls.Add(defer);
            buttons.Controls.Add(install);
            Controls.Add(label);
            Controls.Add(buttons);
            CancelButton = defer;
            timer = new System.Windows.Forms.Timer { Interval = 1000 };
            if (automatic)
            {
                label.Text += "\n30 秒後自動安裝。";
                timer.Tick += delegate
                {
                    remaining--;
                    label.Text = version + " 已下載。\n安裝會重新啟動並短暫中斷播放。\n" + remaining + " 秒後自動安裝。";
                    if (remaining <= 0) { timer.Stop(); DialogResult = DialogResult.OK; Close(); }
                };
                timer.Start();
            }
        }
        internal void Defer() { DialogResult = DialogResult.Cancel; Close(); }
        protected override void Dispose(bool disposing) { if (disposing) timer.Dispose(); base.Dispose(disposing); }
    }
}
