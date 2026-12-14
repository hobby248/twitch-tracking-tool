using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace TwitchPinLauncher
{
    internal static class Program
    {
        internal const string AppName = "Twitch 追台工具";
        internal const string AppVersion = "v1.5.1";
        internal const string AppDisplayName = AppName + " " + AppVersion;
        private const string MutexName = "TwitchPinLauncher.SingleInstance";
        private static SynchronizationContext uiContext;
        private static ControlPanelForm controlPanel;
        private static string appDataDirectory;
        private static FileStream instanceLock;
        private static Action<string, string> notificationHandler;
        internal static Action ExitApplication;

        [STAThread]
        private static void Main()
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            if (!TryAcquireInstanceLock())
            {
                TryRequestExistingInstanceWindowWithRetry();
                return;
            }

            bool isFirstInstance;
            using (var mutex = new Mutex(true, MutexName, out isFirstInstance))
            {
                if (!isFirstInstance)
                {
                    ReleaseInstanceLock();
                    TryRequestExistingInstanceWindowWithRetry();
                    return;
                }

                try
                {
                    Application.Run(new TrayApplicationContext());
                }
                catch (Exception ex)
                {
                    MessageBox.Show(ex.Message, AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }

                GC.KeepAlive(mutex);
                GC.KeepAlive(instanceLock);
            }
        }

        internal static string UrlFilePath
        {
            get
            {
                return Path.Combine(AppDataDirectory, "server.url");
            }
        }

        internal static string AppDataDirectory
        {
            get
            {
                if (appDataDirectory == null)
                {
                    appDataDirectory = ResolveWritableDataDirectory();
                }

                return appDataDirectory;
            }
        }

        internal static void SaveUrl(string url)
        {
            File.WriteAllText(UrlFilePath, url, Encoding.UTF8);
        }

        internal static string ReadSavedUrl()
        {
            try
            {
                if (File.Exists(UrlFilePath))
                {
                    var url = File.ReadAllText(UrlFilePath, Encoding.UTF8).Trim();
                    if (url.Length > 0)
                    {
                        return url;
                    }
                }
            }
            catch
            {
                // Use default below.
            }

            return "http://localhost:5173/";
        }

        internal static void OpenAppWindow(string url)
        {
            if (uiContext != null)
            {
                uiContext.Post(delegate { ShowControlPanel(url); }, null);
                return;
            }

            ShowControlPanel(url);
        }

        internal static void SetUiContext(SynchronizationContext context)
        {
            uiContext = context;
        }

        internal static void SetNotificationHandler(Action<string, string> handler)
        {
            notificationHandler = handler;
        }

        internal static void ShowNotification(string title, string body)
        {
            var handler = notificationHandler;
            if (handler == null)
            {
                return;
            }

            if (uiContext != null)
            {
                uiContext.Post(delegate { handler(title, body); }, null);
            }
            else
            {
                handler(title, body);
            }
        }

        private static void ShowControlPanel(string url)
        {
            if (controlPanel == null || controlPanel.IsDisposed)
            {
                controlPanel = new ControlPanelForm(url);
            }

            controlPanel.RestoreFromTray();
        }

        internal static void DisposeControlPanel()
        {
            if (controlPanel != null) controlPanel.Dispose();
            controlPanel = null;
        }

        internal static void OpenSettingsWindow(string url)
        {
            if (controlPanel == null || controlPanel.IsDisposed) ShowControlPanel(url);
            controlPanel.ShowSettings();
        }

        private static string ResolveWritableDataDirectory()
        {
            var localDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TwitchPin");
            var portableFlag = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "portable.flag");
            var portableDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data");

            if (File.Exists(portableFlag))
            {
                try
                {
                    Directory.CreateDirectory(portableDir);
                    var probe = Path.Combine(portableDir, ".write-test");
                    File.WriteAllText(probe, "ok", Encoding.UTF8);
                    File.Delete(probe);
                    return portableDir;
                }
                catch
                {
                }
            }

            Directory.CreateDirectory(localDir);
            return localDir;
        }

        private static bool TryRequestExistingInstanceWindow(string url)
        {
            try
            {
                var request = (HttpWebRequest)WebRequest.Create(new Uri(new Uri(url), "show-window"));
                request.Method = "GET";
                request.Proxy = null;
                request.Timeout = 1200;
                request.ReadWriteTimeout = 1200;

                using (var response = (HttpWebResponse)request.GetResponse())
                {
                    if (response.StatusCode == HttpStatusCode.OK)
                    {
                        return true;
                    }
                }
            }
            catch
            {
                return false;
            }

            return false;
        }

        private static bool TryRequestExistingInstanceWindowWithRetry()
        {
            for (var attempt = 0; attempt < 8; attempt++)
            {
                if (TryRequestExistingInstanceWindow(ReadSavedUrl()))
                {
                    return true;
                }

                Thread.Sleep(250);
            }

            return false;
        }

        private static bool TryAcquireInstanceLock()
        {
            try
            {
                var lockPath = Path.Combine(AppDataDirectory, "app.lock");
                instanceLock = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
                return true;
            }
            catch (IOException)
            {
                return false;
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        internal static void ReleaseInstanceLock()
        {
            if (instanceLock == null)
            {
                return;
            }

            instanceLock.Dispose();
            instanceLock = null;
        }


    }

    internal sealed class SettingsPageOrigin : IDisposable
    {
        // Preserve the original localStorage/OAuth origin even when the native HTTP server falls back to another port.
        internal const string Url = "http://localhost:5173/";
        private readonly CoreWebView2 core;
        private readonly Uri backend;
        private bool disposed;

        internal SettingsPageOrigin(CoreWebView2 core, string backendUrl)
        {
            this.core = core;
            backend = new Uri(backendUrl);
            if (backend.Scheme != "http" || backend.Host != "localhost" || backend.AbsolutePath != "/"
                || !String.IsNullOrEmpty(backend.Query) || !String.IsNullOrEmpty(backend.Fragment))
                throw new InvalidOperationException("設定頁的本機服務位址不正確。");
            core.AddWebResourceRequestedFilter(Url + "*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
            core.WebResourceRequested += HandleRequest;
        }

        private async void HandleRequest(object sender, CoreWebView2WebResourceRequestedEventArgs e)
        {
            Uri requested;
            if (disposed || !Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out requested)
                || requested.Scheme != "http" || requested.Host != "localhost" || requested.Port != 5173) return;
            var deferral = e.GetDeferral();
            try
            {
                var method = e.Request.Method;
                if (method != "GET" && method != "HEAD")
                {
                    e.Response = core.Environment.CreateWebResourceResponse(null, 405, "Method Not Allowed", "Cache-Control: no-store\r\n");
                    return;
                }
                string contentType;
                byte[] bytes;
                if (LocalStaticServer.TryReadAsset(requested.AbsolutePath, out contentType, out bytes))
                {
                    e.Response = core.Environment.CreateWebResourceResponse(method == "HEAD" ? null : new MemoryStream(bytes, false),
                        200, "OK", "Content-Type: " + contentType + "\r\nCache-Control: no-store\r\n");
                    return;
                }
                var endpoint = new UriBuilder(backend) { Host = IPAddress.Loopback.ToString() };
                var request = (HttpWebRequest)WebRequest.Create(new Uri(endpoint.Uri.GetLeftPart(UriPartial.Authority) + requested.PathAndQuery));
                request.Method = method;
                request.Proxy = null;
                request.AllowAutoRedirect = false;
                request.Timeout = 30000;
                request.ReadWriteTimeout = 30000;
                if (e.Request.Headers.Contains("Authorization"))
                    request.Headers[HttpRequestHeader.Authorization] = e.Request.Headers.GetHeader("Authorization");
                HttpWebResponse response;
                try { response = (HttpWebResponse)await request.GetResponseAsync(); }
                catch (WebException error)
                {
                    response = error.Response as HttpWebResponse;
                    if (response == null) throw;
                }
                using (response)
                {
                    var body = new MemoryStream();
                    using (var input = response.GetResponseStream())
                    {
                        var buffer = new byte[16384];
                        int count;
                        while ((count = await input.ReadAsync(buffer, 0, buffer.Length)) > 0)
                        {
                            if (body.Length + count > 4 * 1024 * 1024) throw new IOException("設定頁回應超過大小上限。");
                            body.Write(buffer, 0, count);
                        }
                    }
                    body.Position = 0;
                    if (disposed) { body.Dispose(); return; }
                    e.Response = core.Environment.CreateWebResourceResponse(body, (int)response.StatusCode, response.StatusDescription,
                        "Content-Type: " + response.ContentType + "\r\nCache-Control: no-store\r\n");
                }
            }
            catch (Exception error)
            {
                Debug.WriteLine("Settings resource unavailable: " + error.GetType().Name);
                if (!disposed)
                {
                    try
                    {
                        e.Response = core.Environment.CreateWebResourceResponse(new MemoryStream(Encoding.UTF8.GetBytes("Local settings service unavailable.")),
                            503, "Service Unavailable", "Content-Type: text/plain; charset=utf-8\r\nCache-Control: no-store\r\n");
                    }
                    catch (COMException) { }
                    catch (InvalidOperationException) { }
                }
            }
            finally
            {
                try { deferral.Complete(); }
                catch (COMException) { }
                catch (InvalidOperationException) { }
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            core.WebResourceRequested -= HandleRequest;
            core.RemoveWebResourceRequestedFilter(Url + "*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        }
    }

    internal static class DesktopTheme
    {
        internal static readonly Icon AppIcon = new Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("TwitchPin.ico"), 32, 32);
        internal static readonly Icon TrayIcon = new Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("TwitchPin.ico"), SystemInformation.SmallIconSize);
        internal static readonly Bitmap Brand = new Icon(Assembly.GetExecutingAssembly().GetManifestResourceStream("TwitchPin.ico"), 48, 48).ToBitmap();
        internal static readonly Color Background = Color.FromArgb(16, 16, 20);
        internal static readonly Color Surface = Color.FromArgb(26, 26, 33);
        internal static readonly Color Border = Color.FromArgb(52, 52, 63);
        internal static readonly Color Text = Color.FromArgb(242, 240, 247);
        internal static readonly Color Muted = Color.FromArgb(170, 168, 186);
        internal static readonly Color Accent = Color.FromArgb(183, 154, 255);

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        internal static void Apply(Form form)
        {
            form.Icon = AppIcon;
            form.BackColor = Background;
            form.ForeColor = Text;
            form.Font = new Font("Microsoft JhengHei UI", 9f);
            form.HandleCreated += delegate
            {
                try
                {
                    var enabled = 1;
                    if (DwmSetWindowAttribute(form.Handle, 20, ref enabled, 4) != 0)
                        DwmSetWindowAttribute(form.Handle, 19, ref enabled, 4);
                    var caption = ColorTranslator.ToWin32(Surface);
                    DwmSetWindowAttribute(form.Handle, 35, ref caption, 4);
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
            };
        }

        internal static void StyleButton(Button button, bool primary)
        {
            button.FlatStyle = FlatStyle.Flat;
            button.UseVisualStyleBackColor = false;
            button.BackColor = primary ? Accent : Color.FromArgb(37, 37, 46);
            button.ForeColor = primary ? Color.FromArgb(35, 22, 52) : Text;
            button.FlatAppearance.BorderColor = primary ? Accent : Color.FromArgb(67, 62, 79);
            button.FlatAppearance.BorderSize = 1;
            button.FlatAppearance.MouseOverBackColor = primary ? Color.FromArgb(199, 176, 255) : Color.FromArgb(50, 48, 62);
            button.FlatAppearance.MouseDownBackColor = primary ? Color.FromArgb(162, 129, 240) : Color.FromArgb(64, 56, 80);
            button.Cursor = Cursors.Hand;
        }
    }

    internal sealed class ControlPanelForm : Form
    {
        private readonly string url;
        private readonly TableLayoutPanel viewerGrid;
        private readonly Panel viewerScrollPanel;
        private readonly Panel viewerPlaceholder;
        private readonly SettingsForm settingsForm;
        private readonly WebView2 settingsWebView;
        private SettingsPageOrigin settingsPageOrigin;
        private int layoutColumns;
        private readonly Dictionary<string, ViewerTile> viewerTiles = new Dictionary<string, ViewerTile>(StringComparer.OrdinalIgnoreCase);
        private List<ViewerChannel> activeViewerChannels = new List<ViewerChannel>();
        private CoreWebView2Environment viewerEnvironment;
        private string focusedChannel;
        private bool settingsWebViewInitialized;
        private bool navigationLockEnabled;
        private float programVolume = 0.01f;
        private bool programMuted;
        private readonly System.Windows.Forms.Timer playbackKeepAliveTimer;
        private bool playbackKeepAliveRunning;
        private readonly System.Windows.Forms.Timer statisticsTimer;
        private readonly WatchStatistics watchStatistics;
        private readonly UpdateController updateController;
        private readonly string statisticsScript;
        private readonly string healthScript;
        private readonly string memoryScript;
        private int chatLimit = 100;
        private bool animate7tv = true;
        private readonly System.Windows.Forms.Timer idleTimer = new System.Windows.Forms.Timer { Interval = 30000 };
        private int idleGeneration;
        private bool settingsIdle;
        private bool collectingStatistics;
        private readonly RecoveryGate recovery = new RecoveryGate();
        private string sampleScript;
        private string healthOnlyScript;
        private bool watchTimeEnabled = true;
        private int statisticsGeneration;
        private int statisticsSaveTicks;
        private bool viewerUpdateRunning;
        private bool viewerGridDirty;
        private List<ViewerChannel> pendingViewerChannels;
        private List<ViewerChannel> requestedViewerChannels;
        private bool pendingViewerLayout;
        private FormWindowState restoredWindowState = FormWindowState.Normal;
        private bool choosingCloseAction;

        internal void RestoreFromTray()
        {
            var targetState = restoredWindowState;
            Show();
            WindowState = targetState;
            Activate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (WindowState == FormWindowState.Minimized)
            {
                Hide();
            }
            else
            {
                restoredWindowState = WindowState;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                if (choosingCloseAction) return;
                var action = AppSettings.Current.CloseBehavior;
                if (action != "tray" && action != "exit")
                {
                    choosingCloseAction = true;
                    try
                    {
                        using (var prompt = new CloseChoiceForm())
                        {
                            if (prompt.ShowDialog(this) != DialogResult.OK) return;
                            action = prompt.Choice;
                            if (prompt.RememberChoice) SaveCloseBehavior(action);
                        }
                    }
                    finally { choosingCloseAction = false; }
                }
                if (action == "exit") BeginInvoke(new Action(delegate { if (Program.ExitApplication != null) Program.ExitApplication(); }));
                else Hide();
            }
            base.OnFormClosing(e);
        }

        public ControlPanelForm(string url)
        {
            this.url = url;
            DesktopTheme.Apply(this);
            updateController = new UpdateController(PostUpdateStatus, delegate { if (Program.ExitApplication != null) Program.ExitApplication(); });
            watchStatistics = new WatchStatistics(Path.Combine(Program.AppDataDirectory, "watch-statistics.json"));
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("statistics-probe.js")))
                statisticsScript = reader.ReadToEnd();
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("playback-health.js")))
                healthScript = reader.ReadToEnd();
            sampleScript = "({health:" + healthScript + ",stats:" + statisticsScript + "})";
            healthOnlyScript = "({health:" + healthScript + ",stats:null})";
            using (var reader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("viewer-memory.js")))
                memoryScript = reader.ReadToEnd();
            statisticsTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            statisticsTimer.Tick += async delegate { await CollectStatisticsAsync(); };
            statisticsTimer.Start();
            Text = Program.AppDisplayName;
            StartPosition = FormStartPosition.CenterScreen;
            Width = 1500;
            Height = 900;
            MinimumSize = new Size(960, 640);

            var viewerPanel = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = DesktopTheme.Background
            };

            playbackKeepAliveTimer = new System.Windows.Forms.Timer
            {
                Interval = 15000
            };
            playbackKeepAliveTimer.Tick += async delegate { await KeepViewerPlaybackAliveAsync(); };
            playbackKeepAliveTimer.Start();

            viewerGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                ColumnCount = 1,
                RowCount = 1,
                BackColor = DesktopTheme.Background,
                Padding = new Padding(10),
                Visible = false
            };

            viewerScrollPanel = new Panel
            {
                Dock = DockStyle.Fill,
                AutoScroll = true,
                BackColor = DesktopTheme.Background
            };
            viewerScrollPanel.Controls.Add(viewerGrid);
            viewerScrollPanel.Resize += delegate
            {
                if (WindowState != FormWindowState.Minimized && activeViewerChannels.Count > 0)
                {
                    ConfigureViewerGridLayout(GetDisplayedChannelCount(activeViewerChannels));
                }
            };

            viewerPlaceholder = new Panel { Dock = DockStyle.Fill, BackColor = DesktopTheme.Background };
            var emptyLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 3 };
            emptyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            emptyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 480));
            emptyLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            emptyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            emptyLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 240));
            emptyLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
            var emptyCard = new Panel { Dock = DockStyle.Fill, BackColor = DesktopTheme.Surface };
            var emptyMark = new PictureBox { Image = DesktopTheme.Brand, SizeMode = PictureBoxSizeMode.CenterImage, Location = new Point(205, 22), Size = new Size(70, 54) };
            var emptyTitle = new Label { Text = "你的直播空間", Font = new Font("Microsoft JhengHei UI", 17f, FontStyle.Bold),
                ForeColor = DesktopTheme.Text, TextAlign = ContentAlignment.MiddleCenter, Location = new Point(20, 84), Size = new Size(440, 38) };
            var emptyDescription = new Label { Text = "在設定中登入並加入台主，\r\n開台時就會自動顯示在這裡。", ForeColor = DesktopTheme.Muted,
                TextAlign = ContentAlignment.MiddleCenter, Location = new Point(20, 128), Size = new Size(440, 42) };
            var emptySettings = new Button { Name = "emptySettingsButton", Text = "設定追蹤清單", Location = new Point(164, 186), Size = new Size(152, 36) };
            DesktopTheme.StyleButton(emptySettings, true);
            emptySettings.Click += delegate { ShowSettings(); };
            emptyCard.Controls.AddRange(new Control[] { emptyMark, emptyTitle, emptyDescription, emptySettings });
            emptyLayout.Controls.Add(emptyCard, 1, 1);
            viewerPlaceholder.Controls.Add(emptyLayout);

            settingsWebView = new WebView2
            {
                Dock = DockStyle.Fill
            };

            settingsForm = new SettingsForm(settingsWebView);
            idleTimer.Tick += delegate { BeginSettingsIdle(); };
            settingsForm.VisibleChanged += delegate { UpdateSettingsActivity(); };
            settingsForm.Resize += delegate { UpdateSettingsActivity(); };
            settingsWebView.NavigationCompleted += delegate { UpdateSettingsActivity(); };

            viewerPanel.Controls.Add(viewerScrollPanel);
            viewerPanel.Controls.Add(viewerPlaceholder);
            Controls.Add(viewerPanel);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                idleGeneration++;
                idleTimer.Dispose();
                playbackKeepAliveTimer.Dispose();
                statisticsTimer.Dispose();
                updateController.Dispose();
                watchStatistics.Save();
                if (settingsPageOrigin != null) settingsPageOrigin.Dispose();
                foreach (var tile in viewerTiles.Values)
                    if (!tile.Container.IsDisposed) tile.Container.Dispose();
                viewerTiles.Clear();
                settingsForm.Dispose();
            }

            base.Dispose(disposing);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var task = EnsureSettingsWebViewAsync();
            GC.KeepAlive(task);
        }

        private bool SettingsActive()
        {
            return settingsForm.Visible && settingsForm.WindowState != FormWindowState.Minimized;
        }

        private void UpdateSettingsActivity()
        {
            if (Disposing || IsDisposed || settingsWebView.IsDisposed) return;
            idleGeneration++;
            idleTimer.Stop();
            var core = settingsWebView.CoreWebView2;
            if (core == null) return;
            if (!SettingsActive()) { idleTimer.Start(); return; }
            if (!settingsIdle) { PostStatistics(); return; }
            settingsIdle = false;
            try
            {
                settingsWebView.Visible = true;
                core.Resume();
                var task = core.ExecuteScriptAsync("window.setSettingsIdle?.(false)");
                GC.KeepAlive(task);
                PostStatistics();
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        }

        private async void BeginSettingsIdle()
        {
            idleTimer.Stop();
            if (IsDisposed || Disposing || SettingsActive() || settingsWebView.IsDisposed) return;
            var core = settingsWebView.CoreWebView2;
            if (core == null || !core.Source.StartsWith(SettingsPageOrigin.Url, StringComparison.OrdinalIgnoreCase)) return;
            int generation = idleGeneration;
            settingsIdle = true;
            try
            {
                var safe = await core.ExecuteScriptAsync("window.setSettingsIdle?.(true)");
                if (safe != "true" || settingsForm.IsDisposed) return;
                settingsForm.BeginInvoke(new Action(delegate
                {
                    if (generation != idleGeneration || IsDisposed || Disposing || SettingsActive()) return;
                    settingsWebView.Visible = false;
                    SuspendHiddenSettingsAsync(core);
                }));
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        }

        private async void SuspendHiddenSettingsAsync(CoreWebView2 core)
        {
            try
            {
                if (await core.TrySuspendAsync() && !settingsForm.IsDisposed)
                    settingsForm.BeginInvoke(new Action(delegate
                    {
                        if (!IsDisposed && !Disposing && SettingsActive()) core.Resume();
                    }));
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        }

        internal void ShowSettings()
        {
            settingsForm.Show();
            if (settingsForm.WindowState == FormWindowState.Minimized) settingsForm.WindowState = FormWindowState.Normal;
            settingsForm.Activate();
            var task = EnsureSettingsWebViewAsync();
            GC.KeepAlive(task);
        }

        private async Task EnsureSettingsWebViewAsync()
        {
            if (settingsWebViewInitialized)
            {
                return;
            }

            settingsWebViewInitialized = true;
            try
            {
                // Keep this single settings page alive even while its window is hidden.
                var settingsHandle = settingsForm.Handle;
                viewerEnvironment = viewerEnvironment ?? await WebViewEnvironment.GetAsync();
                await settingsWebView.EnsureCoreWebView2Async(viewerEnvironment);
                // Viewer/login/7TV windows load extensions; keep local settings startup independent of first-install callbacks.
                if (settingsPageOrigin != null) settingsPageOrigin.Dispose();
                settingsPageOrigin = new SettingsPageOrigin(settingsWebView.CoreWebView2, url);
                settingsWebView.CoreWebView2.WebMessageReceived += delegate(object sender, CoreWebView2WebMessageReceivedEventArgs e)
                {
                    Uri source;
                    var local = new Uri(SettingsPageOrigin.Url);
                    if (Uri.TryCreate(e.Source, UriKind.Absolute, out source)
                        && source.Scheme == local.Scheme && source.Host == local.Host && source.Port == local.Port)
                    {
                        HandleWebMessageJson(e.WebMessageAsJson);
                    }
                };
                settingsWebView.CoreWebView2.Navigate(SettingsPageOrigin.Url);
            }
            catch (Exception ex)
            {
                settingsWebViewInitialized = false;
                MessageBox.Show("WebView2 設定頁初始化失敗。請確認程式資料夾內有 WebView2Runtime，或此電腦已安裝 Microsoft Edge WebView2 Runtime。\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void HandleWebMessageJson(string json)
        {
            if (MatchJsonString(json, "type") == "reload-viewer")
            {
                ViewerTile tile;
                if (viewerTiles.TryGetValue(MatchJsonString(json, "login"), out tile)
                    && tile.ProfileId == MatchJsonString(json, "profileId"))
                {
                    if (tile.RendererLost) RebuildViewer(tile);
                    else ReloadChannel(tile, true);
                }
                return;
            }
            if (MatchJsonString(json, "type") == "close-behavior")
            {
                var value = MatchJsonString(json, "value");
                if (value == "ask" || value == "tray" || value == "exit") SaveCloseBehavior(value);
                else PostCloseBehavior();
                return;
            }
            if (MatchJsonString(json, "type") == "update-settings")
            {
                updateController.Configure(MatchJsonString(json, "enabled") == "true");
                return;
            }
            if (MatchJsonString(json, "type") == "update-action")
            {
                var action = MatchJsonString(json, "action");
                if (action == "check") { var task = updateController.CheckAsync(true); GC.KeepAlive(task); }
                else if (action == "install") { var task = updateController.InstallAsync(false); GC.KeepAlive(task); }
                else updateController.Send();
                return;
            }
            if (MatchJsonString(json, "type") == "viewer-memory")
            {
                int value;
                if (Int32.TryParse(MatchJsonString(json, "limit"), out value) &&
                    (value == 0 || (value >= 100 && value <= 750 && value % 10 == 0)))
                {
                    chatLimit = value;
                    animate7tv = MatchJsonString(json, "animate") != "false";
                    RefreshMemoryPolicy();
                }
                return;
            }
            if (MatchJsonString(json, "type") == "statistics-settings")
            {
                watchTimeEnabled = MatchJsonString(json, "watchTime") != "false";
                statisticsGeneration++;
                watchStatistics.Save();
                foreach (var tile in viewerTiles.Values)
                {
                    tile.StatisticsPrimed = false;
                    tile.StatisticsLabel.Visible = watchTimeEnabled;
                    tile.StatisticsLabel.Text = "統計等待取樣";
                }
                PostStatistics();
                return;
            }
            if (MatchJsonString(json, "type") == "viewer-layout")
            {
                int columns;
                if (Int32.TryParse(MatchJsonString(json, "columns"), out columns) && columns >= 0 && columns <= 5 && columns != layoutColumns)
                {
                    layoutColumns = columns;
                    RefreshViewerGridLayout();
                }
                return;
            }
            string browserExtensionAction;
            if (TryParseBrowserExtensionMessage(json, out browserExtensionAction))
            {
                var browserExtensionTask = HandleBrowserExtensionActionAsync(browserExtensionAction);
                GC.KeepAlive(browserExtensionTask);
                return;
            }

            string accountProfileAction;
            string accountProfileId;
            string accountProfileName;
            if (TryParseAccountProfileMessage(json, out accountProfileAction, out accountProfileId, out accountProfileName))
            {
                HandleAccountProfileAction(accountProfileAction, accountProfileId, accountProfileName);
                return;
            }

            string notificationTitle;
            string notificationBody;
            if (TryParseLiveNotificationMessage(json, out notificationTitle, out notificationBody))
            {
                Program.ShowNotification(notificationTitle, notificationBody);
                return;
            }

            string cacheLocationAction;
            string cacheLocationPath;
            if (TryParseCacheLocationActionMessage(json, out cacheLocationAction, out cacheLocationPath))
            {
                var cacheLocationTask = HandleCacheLocationActionAsync(cacheLocationAction, cacheLocationPath);
                GC.KeepAlive(cacheLocationTask);
                return;
            }

            string cacheAction;
            if (TryParseCacheActionMessage(json, out cacheAction))
            {
                var cacheTask = HandleCacheActionAsync(cacheAction);
                GC.KeepAlive(cacheTask);
                return;
            }

            bool lockEnabled;
            if (TryParseNavigationLockSettings(json, out lockEnabled))
            {
                navigationLockEnabled = lockEnabled;
                return;
            }

            float audioVolume;
            bool audioMuted;
            if (TryParseAudioSettings(json, out audioVolume, out audioMuted))
            {
                programVolume = audioVolume;
                programMuted = audioMuted;
                ApplyProgramAudioSettings();
                foreach (var tile in viewerTiles.Values)
                    if (tile.Initialized && !tile.RendererLost) ScheduleTileAudioSettings(tile);
                return;
            }

            var channels = ParseViewerChannels(json);
            if (channels == null)
            {
                return;
            }

            var updateTask = UpdateViewerGridAsync(channels);
            GC.KeepAlive(updateTask);
        }

        private void HandleAccountProfileAction(string action, string profileId, string profileName)
        {
            if (String.Equals(action, "7tv", StringComparison.OrdinalIgnoreCase))
            {
                var extensionForm = new SevenTvForm(profileId, profileName);
                extensionForm.Show(settingsForm);
                return;
            }
            if (String.Equals(action, "login", StringComparison.OrdinalIgnoreCase))
            {
                var form = new ProfileLoginForm(profileId, profileName);
                form.Show(settingsForm);
                form.Activate();
                return;
            }

        }

        private async Task HandleCacheActionAsync(string action)
        {
            var idle = String.Equals(action, "clear-idle", StringComparison.OrdinalIgnoreCase);
            if (!idle && !String.Equals(action, "clear", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            try
            {
                viewerEnvironment = viewerEnvironment ?? await WebViewEnvironment.GetAsync();
                if (settingsWebView.CoreWebView2 == null)
                {
                    await settingsWebView.EnsureCoreWebView2Async(viewerEnvironment);
                }

                var deletedFolders = await WebViewCacheCleaner.ClearCacheAsync(settingsWebView.CoreWebView2.Profile);
                var clearedProfiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                clearedProfiles.Add(settingsWebView.CoreWebView2.Profile.ProfilePath);
                foreach (var tile in new List<ViewerTile>(viewerTiles.Values))
                {
                    if (tile.View.IsDisposed || tile.View.CoreWebView2 == null) continue;
                    var profile = tile.View.CoreWebView2.Profile;
                    if (clearedProfiles.Add(profile.ProfilePath))
                    {
                        await profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
                    }
                }
                if (idle)
                {
                    Program.ShowNotification("已閒置清理快取", "已清除 WebView2 暫存快取，保留 Twitch 登入資料。");
                }
                else
                {
                    MessageBox.Show(
                        "已清除 WebView2 快取。\n\n保留項目：Twitch 登入 Cookie、Local Storage、IndexedDB、追蹤清單。\n清理資料夾：" + deletedFolders,
                        Program.AppName,
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                if (idle)
                {
                    Program.ShowNotification("閒置清理快取失敗", ex.Message);
                }
                else
                {
                    MessageBox.Show("清除快取失敗。\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private async Task HandleCacheLocationActionAsync(string action, string path)
        {
            try
            {
                await Task.Yield();
                if (String.Equals(action, "status", StringComparison.OrdinalIgnoreCase))
                {
                    PostCacheLocationStatus(String.Empty);
                    return;
                }

                if (String.Equals(action, "open", StringComparison.OrdinalIgnoreCase))
                {
                    var directory = WebViewEnvironment.RootDataDirectory;
                    Directory.CreateDirectory(directory);
                    Process.Start("explorer.exe", directory);
                    PostCacheLocationStatus("已開啟目前 WebView2 資料/快取位置。");
                    return;
                }

                if (String.Equals(action, "browse", StringComparison.OrdinalIgnoreCase))
                {
                    using (var dialog = new FolderBrowserDialog())
                    {
                        dialog.Description = "選擇 WebView2 資料/快取位置";
                        dialog.SelectedPath = Directory.Exists(path) ? path : WebViewEnvironment.RootDataDirectory;
                        if (dialog.ShowDialog(settingsForm) != DialogResult.OK)
                        {
                            PostCacheLocationStatus(String.Empty);
                            return;
                        }

                        path = dialog.SelectedPath;
                    }
                }

                if (!String.Equals(action, "save", StringComparison.OrdinalIgnoreCase)
                    && !String.Equals(action, "browse", StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var currentRoot = WebViewEnvironment.RootDataDirectory;
                var normalizedPath = NormalizeCacheRootPath(path);
                var targetRoot = String.IsNullOrWhiteSpace(normalizedPath) ? Program.AppDataDirectory : normalizedPath;
                if (!IsSamePath(currentRoot, targetRoot) && IsSubPathOf(targetRoot, currentRoot))
                {
                    throw new InvalidOperationException("新位置不能放在目前 WebView2 資料夾底下，請選擇另一個獨立資料夾。");
                }

                AppSettings.Current.CacheRootDirectory = normalizedPath;
                AppSettings.Current.PendingCacheTransferSourceDirectory = IsSamePath(currentRoot, targetRoot) ? String.Empty : currentRoot;
                AppSettings.Save();
                PostCacheLocationStatus(IsSamePath(currentRoot, targetRoot)
                    ? "快取位置未變更。"
                    : "已設定轉移位置；下次啟動程式前會先轉移 WebView2 資料。");
            }
            catch (Exception ex)
            {
                MessageBox.Show("更改快取位置失敗。\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                PostCacheLocationStatus(String.Empty);
            }
        }

        private static string NormalizeCacheRootPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path))
            {
                return String.Empty;
            }

            var fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim().Trim('"')));
            if (File.Exists(fullPath))
            {
                throw new InvalidOperationException("快取位置必須是資料夾，不能是檔案。");
            }

            Directory.CreateDirectory(fullPath);
            return fullPath;
        }

        private static bool IsSamePath(string left, string right)
        {
            return String.Equals(NormalizeDirectoryForCompare(left), NormalizeDirectoryForCompare(right), StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSubPathOf(string path, string parent)
        {
            var normalizedPath = NormalizeDirectoryForCompare(path) + Path.DirectorySeparatorChar;
            var normalizedParent = NormalizeDirectoryForCompare(parent) + Path.DirectorySeparatorChar;
            return normalizedPath.StartsWith(normalizedParent, StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeDirectoryForCompare(string path)
        {
            return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }

        private void PostCacheLocationStatus(string message)
        {
            try
            {
                if (settingsWebView.CoreWebView2 == null)
                {
                    return;
                }

                var json = "{"
                    + "\"type\":\"cache-location-status\","
                    + "\"path\":\"" + JsonStringValue(AppSettings.Current.CacheRootDirectory) + "\","
                    + "\"effectivePath\":\"" + JsonStringValue(WebViewEnvironment.RootDataDirectory) + "\","
                    + "\"message\":\"" + JsonStringValue(message) + "\""
                    + "}";
                settingsWebView.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch
            {
            }
        }

        private async Task HandleBrowserExtensionActionAsync(string action)
        {
            try
            {
                viewerEnvironment = viewerEnvironment ?? await WebViewEnvironment.GetAsync();
                if (settingsWebView.CoreWebView2 == null)
                {
                    await settingsWebView.EnsureCoreWebView2Async(viewerEnvironment);
                }

                if (String.Equals(action, "open-folder", StringComparison.OrdinalIgnoreCase))
                {
                    var directory = BrowserExtensionLoader.EnsureExtensionsDirectory();
                    Process.Start("explorer.exe", directory);
                    return;
                }

                if (String.Equals(action, "reload", StringComparison.OrdinalIgnoreCase))
                {
                    BrowserExtensionLoader.Reload();
                    await BrowserExtensionLoader.TryLoadAllAsync(settingsWebView.CoreWebView2.Profile);
                    foreach (var tile in new List<ViewerTile>(viewerTiles.Values))
                    {
                        if (!tile.View.IsDisposed && tile.View.CoreWebView2 != null)
                            await BrowserExtensionLoader.TryLoadAllAsync(tile.View.CoreWebView2.Profile);
                    }
                    MessageBox.Show(BrowserExtensionLoader.StatusText(), Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                await BrowserExtensionLoader.TryLoadAllAsync(settingsWebView.CoreWebView2.Profile);
                MessageBox.Show(BrowserExtensionLoader.StatusText(), Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("擴充功能操作失敗。\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async Task UpdateViewerGridAsync(List<ViewerChannel> channels, bool forceLayout = false)
        {
            pendingViewerChannels = NormalizeViewerChannels(channels);
            requestedViewerChannels = pendingViewerChannels;
            pendingViewerLayout |= forceLayout;
            if (viewerUpdateRunning) return;

            viewerUpdateRunning = true;
            try
            {
                // Coalesce updates while a WebView is awaiting initialization.
                while (pendingViewerChannels != null && !IsDisposed && !Disposing)
                {
                    var next = pendingViewerChannels;
                    var layout = pendingViewerLayout;
                    pendingViewerChannels = null;
                    pendingViewerLayout = false;
                    await ApplyViewerGridAsync(next, layout);
                }
            }
            finally
            {
                viewerUpdateRunning = false;
            }
        }

        private async Task ApplyViewerGridAsync(List<ViewerChannel> channels, bool forceLayout)
        {
            try
            {
                channels = NormalizeViewerChannels(channels);
                if (!forceLayout && !viewerGridDirty && SameChannels(activeViewerChannels, channels))
                {
                    return;
                }
                viewerGridDirty = true;

                var activeSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var channel in channels)
                {
                    activeSet.Add(channel.Login);
                }

                foreach (var login in new List<string>(viewerTiles.Keys))
                {
                    if (!activeSet.Contains(login))
                    {
                        var oldTile = viewerTiles[login];
                        viewerTiles.Remove(login);
                        recovery.Remove(login);
                        oldTile.Container.Dispose();
                    }
                }

                if (!String.IsNullOrEmpty(focusedChannel) && !activeSet.Contains(focusedChannel))
                {
                    focusedChannel = null;
                }

                viewerGrid.SuspendLayout();
                viewerGrid.Controls.Clear();
                viewerGrid.Visible = channels.Count > 0;
                viewerPlaceholder.Visible = channels.Count == 0;
                ConfigureViewerGridLayout(GetDisplayedChannelCount(channels));
                viewerGrid.ResumeLayout(true);

                var loading = new List<Task>(2);
                for (var index = 0; index < channels.Count; index++)
                {
                    if (IsDisposed || Disposing) return;
                    if (pendingViewerChannels != null && !SameChannels(channels, pendingViewerChannels))
                    {
                        activeViewerChannels = new List<ViewerChannel>();
                        return;
                    }
                    var channel = channels[index];
                    if (!ShouldDisplayChannel(channel.Login))
                    {
                        continue;
                    }

                    ViewerTile tile = null;
                    if (viewerTiles.TryGetValue(channel.Login, out tile) && !String.Equals(tile.ProfileId, channel.ProfileId, StringComparison.OrdinalIgnoreCase))
                    {
                        viewerTiles.Remove(channel.Login);
                        recovery.Remove(channel.Login);
                        tile.Container.Dispose();
                        tile = null;
                    }

                    if (tile == null && !viewerTiles.TryGetValue(channel.Login, out tile))
                    {
                        tile = CreateViewerTile(channel);
                        viewerTiles[channel.Login] = tile;
                    }
                    if (!tile.Initialized)
                    {
                        var newIndex = viewerGrid.Controls.Count;
                        viewerGrid.Controls.Add(tile.Container, newIndex % viewerGrid.ColumnCount, newIndex / viewerGrid.ColumnCount);
                        loading.Add(InitializeViewerAsync(tile, channel));
                        if (loading.Count == 2)
                        {
                            await Task.WhenAll(loading);
                            loading.Clear();
                            if (IsDisposed || Disposing) return;
                        }
                    }

                    if (!viewerGrid.Controls.Contains(tile.Container))
                    {
                        var displayIndex = viewerGrid.Controls.Count;
                        viewerGrid.Controls.Add(tile.Container, displayIndex % viewerGrid.ColumnCount, displayIndex / viewerGrid.ColumnCount);
                    }
                    UpdateTileFocusButton(tile);
                }
                if (loading.Count != 0) await Task.WhenAll(loading);
                if (IsDisposed || Disposing) return;
                viewerGrid.ResumeLayout(true);
                viewerGrid.BringToFront();
                activeViewerChannels = channels;
                RefreshMemoryPolicy();
                viewerGridDirty = false;
            }
            catch (Exception ex)
            {
                if (IsDisposed || Disposing) return;
                activeViewerChannels = new List<ViewerChannel>();
                foreach (var login in new List<string>(viewerTiles.Keys))
                {
                    if (!viewerTiles[login].Initialized)
                    {
                        viewerTiles[login].Container.Dispose();
                        viewerTiles.Remove(login);
                    }
                }
                MessageBox.Show("WebView2 原站九宮格初始化失敗。請確認程式資料夾內有 WebView2Runtime，或此電腦已安裝 Microsoft Edge WebView2 Runtime。\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                if (!viewerGrid.IsDisposed) viewerGrid.ResumeLayout(true);
            }
        }

        private async Task InitializeViewerAsync(ViewerTile tile, ViewerChannel channel)
        {
            var environment = await WebViewEnvironment.GetAsync(channel.ProfileId);
            if (IsDisposed || Disposing) return;
            await tile.View.EnsureCoreWebView2Async(environment);
            if (IsDisposed || Disposing) return;
            ConfigureTwitchWebView(tile.View);
            ApplyTileMuteState(tile);
            await SevenTvLocalization.InstallAsync(tile.View.CoreWebView2);
            await BrowserExtensionLoader.TryLoadAllAsync(tile.View.CoreWebView2.Profile);
            if (IsDisposed || Disposing) return;
            tile.View.CoreWebView2.NavigationStarting += delegate(object sender, CoreWebView2NavigationStartingEventArgs e)
            {
                HandleTileNavigationStarting(tile, e);
                if (!e.Cancel)
                {
                    tile.Navigation++;
                    tile.NavigationFailed = false;
                    tile.StatisticsPrimed = false;
                }
            };
            tile.View.CoreWebView2.NewWindowRequested += delegate(object sender, CoreWebView2NewWindowRequestedEventArgs e)
            {
                if (navigationLockEnabled) e.Handled = true;
            };
            tile.View.CoreWebView2.ProcessFailed += delegate(object sender, CoreWebView2ProcessFailedEventArgs e)
            {
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                    tile.RendererLost = true;
            };
            tile.View.CoreWebView2.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs args)
            {
                if (args.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return;
                tile.NavigationFailed = !args.IsSuccess;
                if (tile.NavigationFailed) return;
                ApplyMemoryPolicy(tile);
                ScheduleTileAudioSettings(tile);
                ApplyProgramAudioSettings();
                var keepAliveTask = KeepViewerPlaybackAliveAsync(tile.View);
                GC.KeepAlive(keepAliveTask);
            };
            await NavigateViewerAsync(tile.View, "https://www.twitch.tv/" + channel.Login);
            if (IsDisposed || Disposing) return;
            tile.Initialized = true;
        }

        private async Task NavigateViewerAsync(WebView2 view, string target)
        {
            var core = view.CoreWebView2;
            var completed = new TaskCompletionSource<bool>();
            EventHandler<CoreWebView2NavigationCompletedEventArgs> handler = delegate(object sender, CoreWebView2NavigationCompletedEventArgs e)
            {
                completed.TrySetResult(e.IsSuccess);
            };
            core.NavigationCompleted += handler;
            try
            {
                core.Navigate(target);
                // Release this batch slot without stopping a partially loaded live player.
                await Task.WhenAny(completed.Task, Task.Delay(20000));
                if (IsDisposed || Disposing || view.IsDisposed) return;
                // Let the current page settle before starting another channel.
                await Task.Yield();
            }
            finally
            {
                if (!view.IsDisposed) core.NavigationCompleted -= handler;
            }
        }

        private ViewerTile CreateViewerTile(ViewerChannel channel)
        {
            var tile = new ViewerTile(channel);
            tile.StatisticsLabel.Visible = watchTimeEnabled;
            tile.VolumeSlider.ValueChanged += delegate
            {
                tile.Volume = tile.VolumeSlider.Value / 100.0;
                if (tile.Volume > 0 && tile.Muted)
                {
                    tile.Muted = false;
                    tile.MuteButton.Text = "靜音";
                }

                tile.VolumeLabel.Text = tile.Muted ? "靜音" : tile.VolumeSlider.Value + "%";
                ScheduleTileAudioSettings(tile);
            };

            tile.MuteButton.Click += delegate
            {
                tile.Muted = !tile.Muted;
                tile.MuteButton.Text = tile.Muted ? "解除" : "靜音";
                tile.VolumeLabel.Text = tile.Muted ? "靜音" : tile.VolumeSlider.Value + "%";
                ScheduleTileAudioSettings(tile);
            };

            tile.FocusButton.Click += delegate
            {
                if (String.Equals(focusedChannel, tile.Login, StringComparison.OrdinalIgnoreCase))
                {
                    focusedChannel = null;
                }
                else
                {
                    focusedChannel = tile.Login;
                }

                RefreshViewerGridLayout();
            };

            return tile;
        }

        private void HandleTileNavigationStarting(ViewerTile tile, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!navigationLockEnabled || tile == null || String.IsNullOrEmpty(e.Uri))
            {
                return;
            }

            if (IsAllowedTileUri(tile.Login, e.Uri))
            {
                return;
            }

            e.Cancel = true;
            var resetTask = ResetTileNavigationAsync(tile);
            GC.KeepAlive(resetTask);
        }

        private async Task ResetTileNavigationAsync(ViewerTile tile)
        {
            try
            {
                await Task.Delay(100);
                if (tile.View == null || tile.View.IsDisposed || tile.View.CoreWebView2 == null)
                {
                    return;
                }

                var expected = "https://www.twitch.tv/" + tile.Login;
                if (!IsAllowedTileUri(tile.Login, tile.View.Source == null ? String.Empty : tile.View.Source.ToString()))
                {
                    tile.View.CoreWebView2.Navigate(expected);
                }
            }
            catch
            {
                // Navigation guard should never interrupt playback if WebView2 is navigating.
            }
        }

        private static bool IsAllowedTileUri(string login, string uriText)
        {
            if (String.IsNullOrWhiteSpace(login) || String.IsNullOrWhiteSpace(uriText))
            {
                return true;
            }

            Uri uri;
            if (!Uri.TryCreate(uriText, UriKind.Absolute, out uri))
            {
                return true;
            }

            if (uri.Scheme == "about" || uri.Scheme == "edge")
            {
                return true;
            }

            if (!String.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
                && !String.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var host = uri.Host.ToLowerInvariant();
            if (!String.Equals(host, "www.twitch.tv", StringComparison.OrdinalIgnoreCase)
                && !String.Equals(host, "twitch.tv", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var path = uri.AbsolutePath.Trim('/');
            if (path.Length == 0)
            {
                return false;
            }

            var firstSegment = path.Split('/')[0];
            return String.Equals(firstSegment, login, StringComparison.OrdinalIgnoreCase);
        }

        private void RefreshMemoryPolicy()
        {
            foreach (var tile in viewerTiles.Values) ApplyMemoryPolicy(tile);
        }

        private async void ApplyMemoryPolicy(ViewerTile tile)
        {
            if (tile.RendererLost || tile.View.IsDisposed || tile.View.CoreWebView2 == null) return;
            int limit = viewerTiles.Count > 1 ? chatLimit : 0;
            bool reduce = limit > 0 && !String.Equals(focusedChannel, tile.Login, StringComparison.OrdinalIgnoreCase);
            try
            {
                var core = tile.View.CoreWebView2;
                var target = reduce ? CoreWebView2MemoryUsageTargetLevel.Low : CoreWebView2MemoryUsageTargetLevel.Normal;
                if (core.MemoryUsageTargetLevel != target) core.MemoryUsageTargetLevel = target;
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
            if (!IsStatisticsPage(tile)) return;
            try
            {
                var key = limit + "," + (reduce ? "true" : "false") + "," + (animate7tv ? "true" : "false");
                if (tile.PolicyKey != key)
                {
                    tile.PolicyKey = key;
                    tile.PolicyScript = memoryScript + "(" + key + ")";
                }
                await tile.View.CoreWebView2.ExecuteScriptAsync(tile.PolicyScript);
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
        }

        private async Task KeepViewerPlaybackAliveAsync()
        {
            if (playbackKeepAliveRunning)
            {
                return;
            }

            playbackKeepAliveRunning = true;
            try
            {
                var tasks = new List<Task>();
                foreach (var tile in new List<ViewerTile>(viewerTiles.Values))
                {
                    if (!tile.Initialized || tile.RendererLost) continue;
                    ApplyMemoryPolicy(tile);
                    if (!programMuted && programVolume > 0 && !tile.Muted && tile.Volume > 0)
                        tasks.Add(ApplyTileAudioSettingsAsync(tile));
                }
                await Task.WhenAll(tasks);

                ApplyProgramAudioSettings();
            }
            finally
            {
                playbackKeepAliveRunning = false;
            }
        }

        private bool IsStatisticsPage(ViewerTile tile)
        {
            if (tile.View.IsDisposed || tile.View.CoreWebView2 == null) return false;
            Uri uri;
            return Uri.TryCreate(tile.View.CoreWebView2.Source, UriKind.Absolute, out uri)
                && uri.Scheme == "https" && (uri.Host == "www.twitch.tv" || uri.Host == "twitch.tv")
                && String.Equals(uri.AbsolutePath.Trim('/'), tile.Login, StringComparison.OrdinalIgnoreCase);
        }

        private void RebuildViewer(ViewerTile tile)
        {
            if (viewerUpdateRunning || IsDisposed || Disposing || !ShouldDisplayChannel(tile.Login)) return;
            ViewerTile current;
            if (!viewerTiles.TryGetValue(tile.Login, out current) || current != tile) return;
            var channels = requestedViewerChannels ?? activeViewerChannels;
            var channel = channels.Find(c => c.Login == tile.Login && c.ProfileId == tile.ProfileId);
            if (channel == null) return;
            var replacement = CreateViewerTile(channel);
            replacement.Health = tile.Health;
            replacement.Health.Reloaded(DateTime.UtcNow, false);
            replacement.Health.Rebuilds++;
            replacement.VolumeSlider.Value = tile.VolumeSlider.Value;
            replacement.Volume = tile.Volume;
            replacement.Muted = tile.Muted;
            replacement.MuteButton.Text = tile.MuteButton.Text;
            replacement.VolumeLabel.Text = tile.VolumeLabel.Text;
            viewerTiles[tile.Login] = replacement;
            tile.Container.Dispose();
            RefreshViewerGridLayout();
        }

        private void ReloadChannel(ViewerTile tile, bool manual)
        {
            if (!tile.Initialized || tile.View.IsDisposed || tile.View.CoreWebView2 == null) return;
            try
            {
                tile.Health.Reloaded(DateTime.UtcNow, manual);
                recovery.Remove(tile.Login);
                tile.StatisticsPrimed = false;
                tile.View.CoreWebView2.Navigate("https://www.twitch.tv/" + tile.Login);
            }
            catch (Exception ex) { Debug.WriteLine(ex.Message); }
        }

        private async Task CollectStatisticsAsync()
        {
            if (collectingStatistics || IsDisposed || viewerTiles.Count == 0) return;
            collectingStatistics = true;
            var generation = statisticsGeneration;
            try
            {
                var tasks = new List<Task>();
                var online = System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable();
                var script = watchTimeEnabled ? sampleScript : healthOnlyScript;
                foreach (var tile in new List<ViewerTile>(viewerTiles.Values))
                    if (tile.Initialized) tasks.Add(SampleViewerAsync(tile, generation, script, online));
                await Task.WhenAll(tasks);
                if (IsDisposed || Disposing) return;
                if (++statisticsSaveTicks >= 3) { statisticsSaveTicks = 0; watchStatistics.Save(); }
                if (watchTimeEnabled && SettingsActive()) PostStatistics();
            }
            finally { collectingStatistics = false; }
        }

        private async Task SampleViewerAsync(ViewerTile tile, int generation, string script, bool online)
        {
            try
            {
                if (!tile.RendererLost && !tile.NavigationFailed && !IsStatisticsPage(tile))
                {
                    recovery.Remove(tile.Login);
                    tile.StatisticsPrimed = false;
                    return;
                }
                var navigation = tile.Navigation;
                Dictionary<string, object> envelope = null;
                // NavigationCompleted can report failure even though the channel is already playing.
                if (!tile.RendererLost && IsStatisticsPage(tile) && (tile.PendingSample == null || tile.PendingSample.IsCompleted))
                {
                    try
                    {
                        var read = tile.PendingSample = tile.View.CoreWebView2.ExecuteScriptAsync(script);
                        if (await Task.WhenAny(read, Task.Delay(4000)) == read)
                            envelope = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(await read);
                    }
                    catch (Exception ex) { Debug.WriteLine(ex.Message); }
                }
                ViewerTile current;
                if (IsDisposed || Disposing || generation != statisticsGeneration ||
                    !viewerTiles.TryGetValue(tile.Login, out current) || current != tile || navigation != tile.Navigation ||
                    (!tile.RendererLost && !tile.NavigationFailed && !IsStatisticsPage(tile))) return;
                var health = envelope == null ? null : envelope["health"] as Dictionary<string, object>;
                var state = health == null ? "error" : (string)health["state"];
                if (health != null && PlaybackHealth.Protected(state)) tile.NavigationFailed = false;
                var auth = health == null ? "unknown" : (string)health["auth"];
                var points = health == null ? "" : (string)health["points"];
                if (!online) state = "offline";
                var sampledAt = DateTime.UtcNow;
                var action = tile.Health.Observe(sampledAt, state, auth);
                if (online && tile.RendererLost) action = "rebuild";
                if (action == "reload" && tile.Health.RepeatedFailure) action = "rebuild";
                if (tile.Health.WarnLogin && recovery.Notify(tile.ProfileId, sampledAt))
                    Program.ShowNotification("Twitch 網站未登入", tile.Login + " 等使用同一設定檔的頻道請確認網站登入。");
                if (action == "rebuild" && (viewerUpdateRunning || !ShouldDisplayChannel(tile.Login)))
                {
                    recovery.Remove(tile.Login);
                    action = "queued";
                }
                else action = recovery.Schedule(tile.Login, state, action, sampledAt);
                if (action == "retry" && !tile.NavigationFailed)
                {
                    var retryTask = tile.View.CoreWebView2.ExecuteScriptAsync(
                        "(()=>{const b=document.querySelector('[data-a-target=\"player-overlay-content-retry-button\"]');if(b)b.click();else document.querySelector('video')?.play()?.catch(()=>{});})()");
                    GC.KeepAlive(retryTask);
                }
                if (action == "reload") ReloadChannel(tile, false);
                if (action == "rebuild") RebuildViewer(tile);
                if (SettingsActive() && settingsWebView.CoreWebView2 != null &&
                    settingsWebView.CoreWebView2.Source.Split('#')[0] == SettingsPageOrigin.Url)
                    PostUpdateStatus(new JavaScriptSerializer().Serialize(new {
                        type = "viewer-health", login = tile.Login, profileId = tile.ProfileId,
                        state, auth, points, action, reloads = tile.Health.Reloads, rebuilds = tile.Health.Rebuilds
                    }));
                if (!watchTimeEnabled || envelope == null || action == "reload" || action == "rebuild")
                {
                    tile.StatisticsPrimed = false;
                    return;
                }
                var sample = (Dictionary<string, object>)envelope["stats"];
                var account = Convert.ToString(sample["account"], CultureInfo.InvariantCulture);
                var record = watchStatistics.Get(tile.ProfileId, tile.Login, account);
                var now = DateTime.UtcNow;
                var continuous = tile.StatisticsPrimed && tile.StatisticsAccount == account
                    && (now - tile.LastStatisticsAt).TotalSeconds > 0 && (now - tile.LastStatisticsAt).TotalSeconds <= 10;
                var seconds = continuous && watchTimeEnabled ? Convert.ToDouble(sample["seconds"], CultureInfo.InvariantCulture) : 0;
                watchStatistics.Add(record, seconds);
                tile.StatisticsAccount = account;
                tile.StatisticsPrimed = true;
                tile.LastStatisticsAt = now;
                tile.StatisticsLabel.Visible = true;
                tile.StatisticsLabel.Text = "本次 " + WatchStatistics.Duration(watchStatistics.Session(record))
                    + "\n累計 " + WatchStatistics.Duration(record.Seconds);
            }
            catch (Exception ex) { tile.StatisticsPrimed = false; Debug.WriteLine(ex.Message); }
        }

        private void PostStatistics()
        {
            if (settingsIdle) return;
            try
            {
                if (!settingsWebView.IsDisposed && settingsWebView.CoreWebView2 != null)
                    settingsWebView.CoreWebView2.PostWebMessageAsJson(watchStatistics.Snapshot());
            }
            catch { /* The settings page can be navigating through login. */ }
        }

        private void PostUpdateStatus(string json)
        {
            try
            {
                if (settingsWebView != null && !settingsWebView.IsDisposed && settingsWebView.CoreWebView2 != null)
                    settingsWebView.CoreWebView2.PostWebMessageAsJson(json);
            }
            catch { }
        }

        private void SaveCloseBehavior(string value)
        {
            var previous = AppSettings.Current.CloseBehavior;
            try
            {
                AppSettings.Current.CloseBehavior = value;
                AppSettings.Save();
            }
            catch (Exception error)
            {
                AppSettings.Current.CloseBehavior = previous;
                MessageBox.Show("無法儲存關閉選項：" + error.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            PostCloseBehavior();
        }

        private void PostCloseBehavior()
        {
            PostUpdateStatus(new JavaScriptSerializer().Serialize(new { type = "close-behavior", value = AppSettings.Current.CloseBehavior }));
        }

        private async Task KeepViewerPlaybackAliveAsync(WebView2 view)
        {
            try
            {
                if (view == null || view.IsDisposed || view.CoreWebView2 == null)
                {
                    return;
                }

                await view.CoreWebView2.ExecuteScriptAsync(
                    "(function(){"
                    + "var videos=document.querySelectorAll('video');"
                    + "for(var i=0;i<videos.length;i++){"
                    + "var video=videos[i];"
                    + "try{"
                    + "if(video.paused||video.ended){var promise=video.play();if(promise&&promise.catch){promise.catch(function(){});}}"
                    + "}catch(e){}"
                    + "}"
                    + "})();");
            }
            catch
            {
                // Twitch pages can navigate or reload while the keepalive tick runs.
            }
        }

        private void ScheduleTileAudioSettings(ViewerTile tile)
        {
            var version = ++tile.AudioApplyVersion;
            var task = ApplyTileAudioSettingsWithRetryAsync(tile, version);
            GC.KeepAlive(task);
        }

        private async Task ApplyTileAudioSettingsWithRetryAsync(ViewerTile tile, int version)
        {
            for (var attempt = 0; attempt < 8 && version == tile.AudioApplyVersion && !tile.View.IsDisposed; attempt++)
            {
                await ApplyTileAudioSettingsAsync(tile);
                if (attempt < 7)
                {
                    await Task.Delay(500);
                }
            }
        }

        private async Task ApplyTileAudioSettingsAsync(ViewerTile tile)
        {
            try
            {
                if (tile == null || tile.RendererLost || tile.View == null || tile.View.IsDisposed || tile.View.CoreWebView2 == null)
                {
                    return;
                }

                ApplyTileMuteState(tile);
                bool silent = tile.Muted || tile.Volume <= 0 || programMuted || programVolume <= 0;
                if (silent && !tile.AudioStarted) return;
                if (!silent) tile.AudioStarted = true;
                if (tile.AudioScript == null || tile.ScriptVolume != tile.Volume || tile.ScriptSilent != silent)
                {
                    tile.ScriptVolume = tile.Volume;
                    tile.ScriptSilent = silent;
                    tile.AudioScript = BuildTileAudioScript(tile.Volume, silent);
                }
                await tile.View.CoreWebView2.ExecuteScriptAsync(tile.AudioScript);
            }
            catch
            {
                // Twitch can replace video elements during navigation; the next retry will reapply audio settings.
            }
        }

        private static string BuildTileAudioScript(double volume, bool muted)
        {
            var volumeText = Math.Max(0, Math.Min(1, volume)).ToString("0.###", CultureInfo.InvariantCulture);
            var mutedText = muted ? "true" : "false";
            return "(function(){"
                + "var volume=" + volumeText + ", muted=" + mutedText + ";"
                + "var videos=document.querySelectorAll('video');"
                + "var AudioContext=window.AudioContext||window.webkitAudioContext;"
                + "var tracked=window.__twitchPinVideos||(window.__twitchPinVideos=new Set());"
                + "tracked.forEach(function(old){if(!old.isConnected){"
                + "old.__twitchPinAudio.gain.disconnect();old.__twitchPinAudio.source.disconnect();tracked.delete(old);}});"
                + "for(var i=0;i<videos.length;i++){"
                + "var video=videos[i];"
                + "try{"
                + "if(muted && !video.__twitchPinAudio){continue;}"
                + "video.muted=false;"
                + "if(!AudioContext){video.volume=muted?0:volume;continue;}"
                + "if(!window.__twitchPinAudioContext){window.__twitchPinAudioContext=new AudioContext();}"
                + "var context=window.__twitchPinAudioContext;"
                + "if(!video.__twitchPinAudio){"
                + "var source=context.createMediaElementSource(video);"
                + "var gain=context.createGain();"
                + "video.__twitchPinAudio={gain:gain,source:source};"
                + "}"
                + "if(!tracked.has(video)){var audio=video.__twitchPinAudio;audio.source.connect(audio.gain);audio.gain.connect(context.destination);tracked.add(video);}"
                + "video.__twitchPinAudio.gain.gain.value=muted?0:volume;"
                + "if(!muted && context.state==='suspended'){context.resume().catch(function(){});}"
                + "}catch(e){}"
                + "}"
                + "})();";
        }

        private static List<ViewerChannel> ParseViewerChannels(string json)
        {
            if (String.IsNullOrEmpty(json) || json.IndexOf("\"viewer-channels\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return null;
            }

            var result = new List<ViewerChannel>();
            var arrayMatch = Regex.Match(json, "\"channels\"\\s*:\\s*\\[(?<items>.*?)\\]", RegexOptions.IgnoreCase | RegexOptions.Singleline);
            if (!arrayMatch.Success)
            {
                return result;
            }

            var items = arrayMatch.Groups["items"].Value;
            foreach (Match objectMatch in Regex.Matches(items, "\\{(?<item>.*?)\\}", RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                var item = objectMatch.Groups["item"].Value;
                var login = MatchJsonString(item, "login");
                var profileId = MatchJsonString(item, "profileId");
                var profileName = MatchJsonString(item, "profileName");
                result.Add(new ViewerChannel(login, profileId, profileName));
            }

            if (result.Count > 0)
            {
                return result;
            }

            foreach (Match itemMatch in Regex.Matches(items, "\"(?<login>[^\"\\\\]*(?:\\\\.[^\"\\\\]*)*)\""))
            {
                result.Add(new ViewerChannel(itemMatch.Groups["login"].Value, "default", "預設帳號"));
            }

            return result;
        }

        private static bool TryParseNavigationLockSettings(string json, out bool enabled)
        {
            enabled = false;
            if (String.IsNullOrEmpty(json) || json.IndexOf("\"navigation-lock-settings\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            var enabledMatch = Regex.Match(json, "\"enabled\"\\s*:\\s*(?<enabled>true|false)", RegexOptions.IgnoreCase);
            if (enabledMatch.Success)
            {
                enabled = String.Equals(enabledMatch.Groups["enabled"].Value, "true", StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }

        private static string MatchJsonString(string json, string name)
        {
            var pattern = "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"(?<value>[^\"\\\\]*(?:\\\\.[^\"\\\\]*)*)\"";
            var match = Regex.Match(json, pattern, RegexOptions.IgnoreCase);
            return match.Success ? Regex.Unescape(match.Groups["value"].Value) : String.Empty;
        }

        private static string JsonStringValue(string value)
        {
            if (String.IsNullOrEmpty(value))
            {
                return String.Empty;
            }

            return value
                .Replace("\\", "\\\\")
                .Replace("\"", "\\\"")
                .Replace("\r", "\\r")
                .Replace("\n", "\\n")
                .Replace("\t", "\\t");
        }

        private static bool TryParseBrowserExtensionMessage(string json, out string action)
        {
            action = String.Empty;
            if (String.IsNullOrEmpty(json) || json.IndexOf("\"browser-extension\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            var actionMatch = Regex.Match(json, "\"action\"\\s*:\\s*\"(?<action>[^\"\\\\]*(?:\\\\.[^\"\\\\]*)*)\"", RegexOptions.IgnoreCase);
            if (actionMatch.Success)
            {
                action = Regex.Unescape(actionMatch.Groups["action"].Value);
            }

            return action.Length > 0;
        }

        private static bool TryParseLiveNotificationMessage(string json, out string title, out string body)
        {
            title = String.Empty;
            body = String.Empty;
            if (String.IsNullOrEmpty(json) || json.IndexOf("\"live-notification\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            title = MatchJsonString(json, "title");
            body = MatchJsonString(json, "body");
            return title.Length > 0 || body.Length > 0;
        }

        private static bool TryParseCacheActionMessage(string json, out string action)
        {
            action = String.Empty;
            if (String.IsNullOrEmpty(json) || json.IndexOf("\"cache-action\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            var actionMatch = Regex.Match(json, "\"action\"\\s*:\\s*\"(?<action>[^\"\\\\]*(?:\\\\.[^\"\\\\]*)*)\"", RegexOptions.IgnoreCase);
            if (actionMatch.Success)
            {
                action = Regex.Unescape(actionMatch.Groups["action"].Value);
            }

            return action.Length > 0;
        }

        private static bool TryParseCacheLocationActionMessage(string json, out string action, out string path)
        {
            action = String.Empty;
            path = String.Empty;
            if (String.IsNullOrEmpty(json) || json.IndexOf("\"cache-location-action\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            action = MatchJsonString(json, "action");
            path = MatchJsonString(json, "path");
            return action.Length > 0;
        }

        private static bool TryParseAccountProfileMessage(string json, out string action, out string profileId, out string profileName)
        {
            action = String.Empty;
            profileId = "default";
            profileName = "預設帳號";
            if (String.IsNullOrEmpty(json) || json.IndexOf("\"account-profile\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            action = MatchJsonString(json, "action");
            profileId = MatchJsonString(json, "profileId");
            profileName = MatchJsonString(json, "profileName");
            return action.Length > 0;
        }

        private static bool TryParseAudioSettings(string json, out float volume, out bool muted)
        {
            volume = 0.01f;
            muted = false;
            if (String.IsNullOrEmpty(json) || json.IndexOf("\"audio-settings\"", StringComparison.OrdinalIgnoreCase) < 0)
            {
                return false;
            }

            var volumeMatch = Regex.Match(json, "\"volume\"\\s*:\\s*(?<volume>-?\\d+(?:\\.\\d+)?)", RegexOptions.IgnoreCase);
            if (volumeMatch.Success)
            {
                float parsed;
                if (Single.TryParse(volumeMatch.Groups["volume"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
                {
                    volume = Math.Max(0f, Math.Min(1f, parsed));
                }
            }

            var mutedMatch = Regex.Match(json, "\"muted\"\\s*:\\s*(?<muted>true|false)", RegexOptions.IgnoreCase);
            if (mutedMatch.Success)
            {
                muted = String.Equals(mutedMatch.Groups["muted"].Value, "true", StringComparison.OrdinalIgnoreCase);
            }

            return true;
        }

        private void ApplyProgramAudioSettings()
        {
            foreach (var tile in new List<ViewerTile>(viewerTiles.Values)) ApplyTileMuteState(tile);
            try
            {
                using (var current = Process.GetCurrentProcess())
                {
                    AudioSessionVolumeManager.ApplyToProcessTree(current.Id, programVolume, programMuted);
                }
            }
            catch
            {
                // Program-wide volume is best-effort; playback should continue if Windows audio sessions are not ready.
            }
        }

        private void ApplyTileMuteState(ViewerTile tile)
        {
            if (tile.RendererLost || tile.View.IsDisposed || tile.View.CoreWebView2 == null) return;
            var silent = programMuted || programVolume <= 0 || tile.Muted || tile.Volume <= 0;
            if (tile.View.CoreWebView2.IsMuted != silent) tile.View.CoreWebView2.IsMuted = silent;
        }

        private static List<ViewerChannel> NormalizeViewerChannels(List<ViewerChannel> channels)
        {
            var result = new List<ViewerChannel>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (channels == null)
            {
                return result;
            }

            foreach (var channel in channels)
            {
                var login = NormalizeChannel(channel.Login);
                if (login.Length > 0 && seen.Add(login))
                {
                    result.Add(new ViewerChannel(login, channel.ProfileId, channel.ProfileName));
                }

            }

            return result;
        }

        private static string NormalizeChannel(string value)
        {
            if (String.IsNullOrWhiteSpace(value))
            {
                return String.Empty;
            }

            var text = value.Trim().ToLowerInvariant();
            text = Regex.Replace(text, "^https?://(www\\.)?twitch\\.tv/", String.Empty, RegexOptions.IgnoreCase);
            text = text.Trim('/');
            var match = Regex.Match(text, "^[a-z0-9_]{3,25}$", RegexOptions.IgnoreCase);
            return match.Success ? match.Value.ToLowerInvariant() : String.Empty;
        }

        private static bool SameChannels(List<ViewerChannel> first, List<ViewerChannel> second)
        {
            if (first == null || second == null || first.Count != second.Count)
            {
                return false;
            }

            for (var index = 0; index < first.Count; index++)
            {
                if (!String.Equals(first[index].Login, second[index].Login, StringComparison.OrdinalIgnoreCase)
                    || !String.Equals(first[index].ProfileId, second[index].ProfileId, StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }

        private bool ShouldDisplayChannel(string login)
        {
            return String.IsNullOrEmpty(focusedChannel) || String.Equals(focusedChannel, login, StringComparison.OrdinalIgnoreCase);
        }

        private int GetDisplayedChannelCount(List<ViewerChannel> channels)
        {
            if (String.IsNullOrEmpty(focusedChannel))
            {
                return channels.Count;
            }

            foreach (var channel in channels)
            {
                if (String.Equals(channel.Login, focusedChannel, StringComparison.OrdinalIgnoreCase))
                {
                    return 1;
                }
            }

            return channels.Count;
        }

        private void RefreshViewerGridLayout()
        {
            var task = UpdateViewerGridAsync(requestedViewerChannels ?? activeViewerChannels, true);
            GC.KeepAlive(task);
        }

        private void UpdateTileFocusButton(ViewerTile tile)
        {
            tile.FocusButton.Text = String.Equals(focusedChannel, tile.Login, StringComparison.OrdinalIgnoreCase) ? "還原" : "放大";
        }

        private void ConfigureViewerGridLayout(int count)
        {
            var columns = 1;

            if (!String.IsNullOrEmpty(focusedChannel))
            {
                columns = 1;
            }
            else if (layoutColumns > 0)
            {
                columns = layoutColumns;
            }
            else if (count > 16)
            {
                columns = 5;
            }
            else if (count > 9)
            {
                columns = 4;
            }
            else if (count > 4)
            {
                columns = 3;
            }
            else if (count > 2)
            {
                columns = 2;
            }
            else if (count > 1)
            {
                columns = 2;
            }

            columns = Math.Max(1, Math.Min(5, Math.Min(columns, Math.Max(1, count))));
            var rows = Math.Max(1, (int)Math.Ceiling(count / (double)columns));
            var availableHeight = Math.Max(320, viewerScrollPanel.ClientSize.Height - viewerGrid.Padding.Vertical - 8);
            int rowHeight;
            if (!String.IsNullOrEmpty(focusedChannel) || count <= 1)
            {
                rowHeight = availableHeight;
            }
            else if (rows <= 3)
            {
                rowHeight = Math.Max(260, availableHeight / rows);
            }
            else
            {
                rowHeight = 300;
            }

            viewerGrid.ColumnCount = columns;
            viewerGrid.RowCount = rows;
            viewerGrid.Width = Math.Max(320, viewerScrollPanel.ClientSize.Width - 4);
            viewerGrid.Height = Math.Max(availableHeight, rows * rowHeight + viewerGrid.Padding.Vertical);
            viewerGrid.ColumnStyles.Clear();
            viewerGrid.RowStyles.Clear();

            for (var column = 0; column < columns; column++)
            {
                viewerGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            }

            for (var row = 0; row < rows; row++)
            {
                viewerGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, rowHeight));
            }
        }

        private static void ConfigureTwitchWebView(WebView2 view)
        {
            if (view.CoreWebView2 == null)
            {
                return;
            }

            view.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
            view.CoreWebView2.Settings.AreDevToolsEnabled = false;
            view.CoreWebView2.Settings.IsStatusBarEnabled = false;
            view.CoreWebView2.Settings.IsZoomControlEnabled = true;
        }

        private sealed class ViewerChannel
        {
            public readonly string Login;
            public readonly string ProfileId;
            public readonly string ProfileName;

            public ViewerChannel(string login, string profileId, string profileName)
            {
                Login = NormalizeChannel(login);
                ProfileId = NormalizeProfileId(profileId);
                ProfileName = String.IsNullOrWhiteSpace(profileName) ? "預設帳號" : profileName.Trim();
            }

            private static string NormalizeProfileId(string value)
            {
                if (String.IsNullOrWhiteSpace(value))
                {
                    return "default";
                }

                var text = value.Trim().ToLowerInvariant();
                text = Regex.Replace(text, "[^a-z0-9_-]", "-");
                text = Regex.Replace(text, "-+", "-").Trim('-');
                return text.Length == 0 ? "default" : text;
            }
        }

        internal sealed class RecoveryGate
        {
            private readonly Dictionary<string,string> waiting = new Dictionary<string,string>();
            private readonly Dictionary<string,DateTime> notifications = new Dictionary<string,DateTime>();
            private DateTime next;

            public void Remove(string login) { waiting.Remove(login); }
            public bool Notify(string profile, DateTime now)
            {
                DateTime previous;
                if (notifications.TryGetValue(profile, out previous) && (now - previous).TotalMinutes < 5) return false;
                notifications[profile] = now;
                return true;
            }
            public string Schedule(string login, string state, string action, DateTime now)
            {
                if (state == "offline" || PlaybackHealth.Protected(state))
                {
                    Remove(login);
                    return "";
                }
                if (action != "") waiting[login] = action;
                if (!waiting.TryGetValue(login, out action)) return "";
                if (now < next) return "queued";
                next = now.AddSeconds(3);
                Remove(login);
                return action;
            }
        }

        internal sealed class PlaybackHealth
        {
            private DateTime stopped, nextReload, loggedOut, lastSample;
            private bool retried, disconnected, warned;
            private int failures;
            public bool WarnLogin;
            public int Reloads;
            public int Rebuilds;
            public bool RepeatedFailure { get { return failures >= 2; } }
            public static bool Protected(string state)
            {
                return state == "playing" || state == "blocked" || state == "manual" || state == "ended" || state == "ad";
            }

            public void Reloaded(DateTime now, bool manual)
            {
                Reloads++;
                failures = manual ? 0 : Math.Min(4, failures + 1);
                nextReload = now.AddSeconds(30 * (1 << failures));
                stopped = now;
                retried = false;
            }

            public string Observe(DateTime now, string state, string auth)
            {
                WarnLogin = false;
                bool resumed = lastSample != default(DateTime) && (now - lastSample).TotalSeconds > 25;
                lastSample = now;
                if (state == "offline") { disconnected = true; loggedOut = default(DateTime); return ""; }
                if (auth == "out")
                {
                    if (loggedOut == default(DateTime) || resumed) loggedOut = now;
                    if (!warned && (now - loggedOut).TotalSeconds >= 30) WarnLogin = warned = true;
                }
                else
                {
                    loggedOut = default(DateTime);
                    if (auth == "in") warned = false;
                }
                var recovered = disconnected || resumed;
                disconnected = false;
                if (Protected(state))
                {
                    stopped = default(DateTime);
                    retried = false;
                    if (state == "playing") failures = 0;
                    return "";
                }
                if (recovered) retried = false;
                if (recovered || stopped == default(DateTime)) stopped = now;
                var elapsed = (now - stopped).TotalSeconds;
                if (elapsed >= (state == "buffering" ? 90 : 60) && now >= nextReload) return "reload";
                if (!retried && (recovered || elapsed >= (state == "error" ? 5 : 20)))
                {
                    retried = true;
                    return "retry";
                }
                return "";
            }
        }

        private sealed class ViewerTile
        {
            public readonly string Login;
            public readonly string ProfileId;
            public readonly Panel Container;
            public readonly WebView2 View;
            public readonly TrackBar VolumeSlider;
            public readonly Label VolumeLabel;
            public readonly Button MuteButton;
            public readonly Button FocusButton;
            public readonly Label StatisticsLabel;
            public bool StatisticsPrimed;
            public bool NavigationFailed;
            public int Navigation;
            public Task<string> PendingSample;
            public PlaybackHealth Health = new PlaybackHealth();
            public bool RendererLost;
            public string PolicyKey, PolicyScript;
            public bool AudioStarted, ScriptSilent;
            public double ScriptVolume;
            public string AudioScript;
            public string StatisticsAccount;
            public DateTime LastStatisticsAt;
            public double Volume = 0.01;
            public bool Muted;
            public int AudioApplyVersion;
            public bool Initialized;

            public ViewerTile(ViewerChannel channel)
            {
                Login = channel.Login;
                ProfileId = channel.ProfileId;
                Container = new Panel
                {
                    Dock = DockStyle.Fill,
                    Margin = new Padding(5),
                    BackColor = DesktopTheme.Background,
                    BorderStyle = BorderStyle.FixedSingle
                };

                var controlBar = new Panel
                {
                    Dock = DockStyle.None,
                    Height = 92,
                    BackColor = DesktopTheme.Surface,
                    Padding = new Padding(10, 6, 8, 6)
                };

                var actions = new Panel
                {
                    Dock = DockStyle.None,
                    Width = 305,
                    BackColor = DesktopTheme.Surface,
                    Padding = new Padding(0),
                    Margin = new Padding(0)
                };

                VolumeLabel = new Label
                {
                    AutoSize = false,
                    Width = 38,
                    Height = 24,
                    ForeColor = DesktopTheme.Muted,
                    TextAlign = ContentAlignment.MiddleCenter,
                    Text = "1%"
                };

                VolumeSlider = new TrackBar
                {
                    AutoSize = false,
                    Width = 96,
                    Height = 24,
                    Minimum = 0,
                    Maximum = 100,
                    TickStyle = TickStyle.None,
                    Value = 1
                };

                MuteButton = CreateTileButton("靜音", 54);
                FocusButton = CreateTileButton("放大", 54);

                actions.Controls.Add(VolumeLabel);
                actions.Controls.Add(VolumeSlider);
                actions.Controls.Add(MuteButton);
                actions.Controls.Add(FocusButton);

                View = new WebView2
                {
                    Dock = DockStyle.None,
                    Margin = new Padding(0)
                };

                StatisticsLabel = new Label
                {
                    Dock = DockStyle.None,
                    ForeColor = DesktopTheme.Muted, AutoEllipsis = true,
                    Font = new Font("Microsoft JhengHei UI", 8f), Text = "統計等待取樣",
                    TextAlign = ContentAlignment.MiddleRight
                };
                controlBar.Controls.Add(StatisticsLabel);
                controlBar.Controls.Add(actions);
                bool layingOut = false;
                Container.Layout += delegate
                {
                    if (layingOut) return;
                    layingOut = true;
                    try
                    {
                        // Keep the native browser HWND entirely outside the control strip, including during resize and DPI changes.
                        var scale = Container.DeviceDpi / 96f;
                        var width = Container.ClientSize.Width;
                        var height = Container.ClientSize.Height;
                        var pad = (int)(6 * scale);
                        var innerWidth = Math.Max(0, width - pad * 2);
                        var actionHeight = (int)(26 * scale);
                        var statisticsHeight = Math.Max((int)(32 * scale), StatisticsLabel.Font.Height * 2);
                        var statisticsWidth = Math.Min(innerWidth, (int)(150 * scale));
                        var stacked = innerWidth < (int)(176 * scale) + pad + statisticsWidth;
                        var barHeight = Math.Min(height, stacked
                            ? actionHeight + statisticsHeight + pad * 3
                            : Math.Max(actionHeight, statisticsHeight) + pad * 2);
                        View.SetBounds(0, 0, width, Math.Max(0, height - barHeight));
                        controlBar.SetBounds(0, height - barHeight, width, barHeight);
                        var actionWidth = Math.Min((int)(305 * scale), stacked ? innerWidth : Math.Max(0, innerWidth - statisticsWidth - pad));
                        actions.SetBounds(pad, stacked ? pad : (barHeight - actionHeight) / 2, actionWidth, actionHeight);
                        StatisticsLabel.SetBounds(width - pad - statisticsWidth, barHeight - pad - statisticsHeight,
                            statisticsWidth, statisticsHeight);
                        var gap = (int)(4 * scale);
                        var buttonWidth = (int)((actionWidth < 260 * scale ? 44 : 54) * scale);
                        var labelWidth = (int)((actionWidth < 260 * scale ? 28 : 38) * scale);
                        var sliderWidth = Math.Max(0, Math.Min((int)(96 * scale), actionWidth - buttonWidth * 2 - labelWidth - gap * 3));
                        VolumeLabel.SetBounds(0, 0, labelWidth, actionHeight);
                        VolumeSlider.SetBounds(VolumeLabel.Right + gap, 0, sliderWidth, actionHeight);
                        MuteButton.SetBounds(VolumeSlider.Right + gap, 0, buttonWidth, actionHeight);
                        FocusButton.SetBounds(MuteButton.Right + gap, 0, buttonWidth, actionHeight);
                    }
                    finally { layingOut = false; }
                };
                Container.Controls.Add(View);
                Container.Controls.Add(controlBar);
                Container.PerformLayout();
            }

            private static Button CreateTileButton(string text, int width)
            {
                var button = new Button
                {
                    Width = width,
                    Height = 24,
                    Text = text,
                    Font = new Font("Microsoft JhengHei UI", 8f, FontStyle.Bold),
                    Margin = new Padding(4, 0, 0, 0)
                };
                DesktopTheme.StyleButton(button, false);
                return button;
            }
        }
    }

    internal sealed class SettingsForm : Form
    {
        private readonly WebView2 page;

        protected override void SetVisibleCore(bool value)
        {
            // Notify the WebView controller before WinForms hides its parent.
            if (page != null && !page.IsDisposed && !value) page.Visible = false;
            base.SetVisibleCore(value);
            if (page != null && !page.IsDisposed && value) page.Visible = true;
        }

        public SettingsForm(WebView2 webView)
        {
            page = webView;
            DesktopTheme.Apply(this);
            Text = Program.AppDisplayName + " - 設定";
            StartPosition = FormStartPosition.CenterScreen;
            Width = 1180;
            Height = 900;
            MinimumSize = new Size(360, 620);

            Controls.Add(webView);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
            }
            base.OnFormClosing(e);
        }
    }

    internal sealed class CloseChoiceForm : Form
    {
        private readonly CheckBox remember;
        internal string Choice { get; private set; }
        internal bool RememberChoice { get { return remember.Checked; } }
        internal CloseChoiceForm()
        {
            DesktopTheme.Apply(this);
            Text = "關閉 Twitch 追台工具";
            ClientSize = new Size(480, 210);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            var message = new Label { Dock = DockStyle.Top, Height = 90, Padding = new Padding(22, 24, 22, 0), Font = new Font("Microsoft JhengHei UI", 10f),
                Text = "縮至系統匣會繼續播放。\n結束程式會停止所有直播。" };
            remember = new CheckBox { Dock = DockStyle.Top, Height = 36, Padding = new Padding(22, 0, 0, 0), Text = "記住我的選擇" };
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 66, Padding = new Padding(16, 10, 16, 16), FlowDirection = FlowDirection.RightToLeft };
            var cancel = new Button { Text = "取消", Width = 80, Height = 34, DialogResult = DialogResult.Cancel };
            var exit = new Button { Text = "結束程式", Width = 110, Height = 34 };
            var tray = new Button { Text = "縮至系統匣", Width = 110, Height = 34 };
            DesktopTheme.StyleButton(cancel, false);
            DesktopTheme.StyleButton(exit, false);
            DesktopTheme.StyleButton(tray, true);
            tray.Click += delegate { Choice = "tray"; DialogResult = DialogResult.OK; Close(); };
            exit.Click += delegate { Choice = "exit"; DialogResult = DialogResult.OK; Close(); };
            buttons.Controls.Add(cancel);
            buttons.Controls.Add(exit);
            buttons.Controls.Add(tray);
            Controls.Add(remember);
            Controls.Add(message);
            Controls.Add(buttons);
            CancelButton = cancel;
        }
    }

    internal sealed class SevenTvForm : Form
    {
        private readonly string profileId;
        private readonly WebView2 view = new WebView2 { Dock = DockStyle.Fill };
        private readonly Button settingsButton = new Button { Text = "7TV 設定", AutoSize = true, Enabled = false };
        private readonly Button popupButton = new Button { Text = "7TV 擴充選單", AutoSize = true, Enabled = false };
        private readonly Label status = new Label { AutoSize = true, Text = "載入中", Padding = new Padding(8) };
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = 500 };
        private string extensionId;
        private int attempts;
        private bool probing;
        private bool settingsRequested;

        internal SevenTvForm(string profileId, string profileName)
        {
            DesktopTheme.Apply(this);
            this.profileId = profileId;
            Text = Program.AppName + " - 7TV - " + profileName;
            Width = 1100;
            Height = 800;
            StartPosition = FormStartPosition.CenterParent;
            DesktopTheme.StyleButton(settingsButton, true);
            DesktopTheme.StyleButton(popupButton, false);
            settingsButton.Height = popupButton.Height = 34;
            var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(10, 6, 10, 6), BackColor = DesktopTheme.Surface };
            toolbar.Controls.Add(settingsButton);
            toolbar.Controls.Add(popupButton);
            toolbar.Controls.Add(status);
            Controls.Add(view);
            Controls.Add(toolbar);
            settingsButton.Click += delegate { OpenSettings(); };
            popupButton.Click += delegate {
                settingsRequested = false;
                timer.Stop();
                view.CoreWebView2.Navigate("chrome-extension://" + extensionId + "/popup.html");
                status.Text = "擴充選單";
            };
            timer.Tick += async delegate {
                if (probing || IsDisposed) return;
                probing = true;
                try
                {
                    var result = await view.CoreWebView2.ExecuteScriptAsync(
                        "(()=>{const b=document.querySelector('button[aria-label=\"7TV Settings\"]');if(!b)return false;b.click();return true})()");
                    if (IsDisposed) return;
                    if (result == "true") { timer.Stop(); status.Text = "7TV 設定"; }
                    else if (++attempts >= 60) { timer.Stop(); status.Text = "未找到設定入口，請稍後再按 7TV 設定。"; }
                }
                catch { if (!IsDisposed) { timer.Stop(); status.Text = "設定頁載入失敗，請重試。"; } }
                finally { probing = false; }
            };
        }

        protected override async void OnShown(EventArgs e)
        {
            base.OnShown(e);
            try
            {
                var environment = await WebViewEnvironment.GetAsync(profileId);
                if (IsDisposed) return;
                await view.EnsureCoreWebView2Async(environment);
                await SevenTvLocalization.InstallAsync(view.CoreWebView2);
                view.CoreWebView2.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs args) {
                    if (!settingsRequested || IsDisposed) return;
                    if (args.IsSuccess) timer.Start();
                    else status.Text = "設定頁連線失敗，請重試。";
                };
                var loaded = await BrowserExtensionLoader.TryLoadAllAsync(view.CoreWebView2.Profile);
                if (IsDisposed) return;
                foreach (var extension in loaded)
                    if (extension.Loaded && String.Equals(extension.Name, "7TV", StringComparison.OrdinalIgnoreCase)) extensionId = extension.Id;
                if (String.IsNullOrEmpty(extensionId)) { status.Text = "未載入 7TV，請確認 Extensions\\7TV 資料夾。"; return; }
                view.CoreWebView2.IsMuted = true;
                settingsButton.Enabled = popupButton.Enabled = true;
                OpenSettings();
            }
            catch (Exception error) { if (!IsDisposed) status.Text = "7TV 載入失敗：" + error.Message; }
        }

        private void OpenSettings()
        {
            timer.Stop();
            attempts = 0;
            settingsRequested = true;
            status.Text = "載入設定中";
            view.CoreWebView2.Navigate("https://www.twitch.tv/directory");
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); view.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class ProfileLoginForm : Form
    {
        private readonly string profileId;
        private readonly string profileName;
        private readonly WebView2 webView;

        public ProfileLoginForm(string profileId, string profileName)
        {
            DesktopTheme.Apply(this);
            this.profileId = String.IsNullOrWhiteSpace(profileId) ? "default" : profileId;
            this.profileName = String.IsNullOrWhiteSpace(profileName) ? "預設帳號" : profileName;
            Text = Program.AppName + " - 登入 " + this.profileName;
            Width = 1100;
            Height = 760;
            StartPosition = FormStartPosition.CenterParent;

            webView = new WebView2
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0)
            };
            Controls.Add(webView);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            var task = InitializeAsync();
            GC.KeepAlive(task);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                webView.Dispose();
            }

            base.Dispose(disposing);
        }

        private async Task InitializeAsync()
        {
            try
            {
                var environment = await WebViewEnvironment.GetAsync(profileId);
                await webView.EnsureCoreWebView2Async(environment);
                webView.CoreWebView2.Settings.AreDefaultContextMenusEnabled = true;
                webView.CoreWebView2.Settings.AreDevToolsEnabled = false;
                webView.CoreWebView2.Settings.IsStatusBarEnabled = false;
                webView.CoreWebView2.Settings.IsZoomControlEnabled = true;
                await SevenTvLocalization.InstallAsync(webView.CoreWebView2);
                await BrowserExtensionLoader.TryLoadAllAsync(webView.CoreWebView2.Profile);
                webView.CoreWebView2.Navigate("https://www.twitch.tv/login");
            }
            catch (Exception ex)
            {
                MessageBox.Show("帳號設定檔登入視窗初始化失敗。\n\n" + ex.Message, Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }

    internal static class AudioSessionVolumeManager
    {
        public static void ApplyToProcessTree(int rootProcessId, float volume, bool muted)
        {
            volume = Math.Max(0f, Math.Min(1f, volume));
            var targetProcessIds = ProcessTree.GetProcessTreeIds(rootProcessId);
            var eventContext = Guid.Empty;

            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioSessionManager2 manager = null;
            IAudioSessionEnumerator sessions = null;

            try
            {
                enumerator = (IMMDeviceEnumerator)(new MMDeviceEnumerator());
                if (enumerator.GetDefaultAudioEndpoint(EDataFlow.eRender, ERole.eMultimedia, out device) != 0 || device == null)
                {
                    return;
                }

                var managerGuid = typeof(IAudioSessionManager2).GUID;
                object managerObject;
                if (device.Activate(ref managerGuid, 23, IntPtr.Zero, out managerObject) != 0 || managerObject == null)
                {
                    return;
                }

                manager = (IAudioSessionManager2)managerObject;
                if (manager.GetSessionEnumerator(out sessions) != 0 || sessions == null)
                {
                    return;
                }

                int count;
                if (sessions.GetCount(out count) != 0)
                {
                    return;
                }

                for (var index = 0; index < count; index++)
                {
                    IAudioSessionControl control = null;
                    IAudioSessionControl2 control2 = null;
                    ISimpleAudioVolume simpleVolume = null;
                    try
                    {
                        if (sessions.GetSession(index, out control) != 0 || control == null)
                        {
                            continue;
                        }

                        control2 = control as IAudioSessionControl2;
                        if (control2 == null)
                        {
                            continue;
                        }

                        uint sessionProcessId;
                        if (control2.GetProcessId(out sessionProcessId) != 0 || !targetProcessIds.Contains((int)sessionProcessId))
                        {
                            continue;
                        }

                        simpleVolume = control as ISimpleAudioVolume;
                        if (simpleVolume == null)
                        {
                            continue;
                        }

                        simpleVolume.SetMasterVolume(volume, ref eventContext);
                        simpleVolume.SetMute(muted, ref eventContext);
                    }
                    catch
                    {
                        // Ignore sessions that disappear while WebView2 is starting or navigating.
                    }
                    finally
                    {
                        GC.KeepAlive(simpleVolume);
                        GC.KeepAlive(control2);
                        ReleaseCom(control);
                    }
                }
            }
            catch
            {
                // Volume control is best-effort; playback must continue even if Windows audio COM fails.
            }
            finally
            {
                ReleaseCom(sessions);
                ReleaseCom(manager);
                ReleaseCom(device);
                ReleaseCom(enumerator);
            }
        }

        private static void ReleaseCom(object value)
        {
            if (value != null && Marshal.IsComObject(value))
            {
                Marshal.ReleaseComObject(value);
            }
        }

        private enum EDataFlow
        {
            eRender = 0,
            eCapture = 1,
            eAll = 2
        }

        private enum ERole
        {
            eConsole = 0,
            eMultimedia = 1,
            eCommunications = 2
        }

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        private class MMDeviceEnumerator
        {
        }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDeviceEnumerator
        {
            [PreserveSig]
            int EnumAudioEndpoints(EDataFlow dataFlow, int dwStateMask, out IntPtr ppDevices);

            [PreserveSig]
            int GetDefaultAudioEndpoint(EDataFlow dataFlow, ERole role, out IMMDevice ppEndpoint);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IMMDevice
        {
            [PreserveSig]
            int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport]
        [Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionManager2
        {
            [PreserveSig]
            int GetAudioSessionControl(IntPtr audioSessionGuid, int streamFlags, out IAudioSessionControl sessionControl);

            [PreserveSig]
            int GetSimpleAudioVolume(IntPtr audioSessionGuid, int streamFlags, out ISimpleAudioVolume audioVolume);

            [PreserveSig]
            int GetSessionEnumerator(out IAudioSessionEnumerator sessionEnum);
        }

        [ComImport]
        [Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionEnumerator
        {
            [PreserveSig]
            int GetCount(out int sessionCount);

            [PreserveSig]
            int GetSession(int sessionIndex, out IAudioSessionControl sessionControl);
        }

        [ComImport]
        [Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl
        {
        }

        [ComImport]
        [Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IAudioSessionControl2
        {
            [PreserveSig]
            int GetState(out int state);

            [PreserveSig]
            int GetDisplayName(out IntPtr displayName);

            [PreserveSig]
            int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string displayName, ref Guid eventContext);

            [PreserveSig]
            int GetIconPath(out IntPtr iconPath);

            [PreserveSig]
            int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string iconPath, ref Guid eventContext);

            [PreserveSig]
            int GetGroupingParam(out Guid groupingParam);

            [PreserveSig]
            int SetGroupingParam(ref Guid groupingParam, ref Guid eventContext);

            [PreserveSig]
            int RegisterAudioSessionNotification(IntPtr newNotifications);

            [PreserveSig]
            int UnregisterAudioSessionNotification(IntPtr newNotifications);

            [PreserveSig]
            int GetSessionIdentifier(out IntPtr sessionId);

            [PreserveSig]
            int GetSessionInstanceIdentifier(out IntPtr sessionInstanceId);

            [PreserveSig]
            int GetProcessId(out uint processId);

            [PreserveSig]
            int IsSystemSoundsSession();

            [PreserveSig]
            int SetDuckingPreference([MarshalAs(UnmanagedType.Bool)] bool optOut);
        }

        [ComImport]
        [Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface ISimpleAudioVolume
        {
            [PreserveSig]
            int SetMasterVolume(float level, ref Guid eventContext);

            [PreserveSig]
            int GetMasterVolume(out float level);

            [PreserveSig]
            int SetMute([MarshalAs(UnmanagedType.Bool)] bool isMuted, ref Guid eventContext);

            [PreserveSig]
            int GetMute(out bool isMuted);
        }
    }

    internal static class ProcessTree
    {
        private const uint TH32CS_SNAPPROCESS = 0x00000002;
        private static readonly IntPtr InvalidHandleValue = new IntPtr(-1);

        public static HashSet<int> GetProcessTreeIds(int rootProcessId)
        {
            var processIds = new HashSet<int>();
            var parentMap = SnapshotParentMap();
            var queue = new Queue<int>();
            processIds.Add(rootProcessId);
            queue.Enqueue(rootProcessId);

            while (queue.Count > 0)
            {
                var parent = queue.Dequeue();
                foreach (var pair in parentMap)
                {
                    if (pair.Value == parent && processIds.Add(pair.Key))
                    {
                        queue.Enqueue(pair.Key);
                    }
                }
            }

            return processIds;
        }

        private static Dictionary<int, int> SnapshotParentMap()
        {
            var result = new Dictionary<int, int>();
            var snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (snapshot == InvalidHandleValue)
            {
                return result;
            }

            try
            {
                var entry = new PROCESSENTRY32();
                entry.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));
                if (!Process32First(snapshot, ref entry))
                {
                    return result;
                }

                do
                {
                    result[(int)entry.th32ProcessID] = (int)entry.th32ParentProcessID;
                }
                while (Process32Next(snapshot, ref entry));
            }
            finally
            {
                CloseHandle(snapshot);
            }

            return result;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Process32First(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool Process32Next(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;

            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }
    }

    internal sealed class AppSettings
    {
        public string CloseBehavior { get; set; }
        private static AppSettings current;

        public string CacheRootDirectory { get; set; }

        public string PendingCacheTransferSourceDirectory { get; set; }

        public static AppSettings Current
        {
            get
            {
                if (current == null)
                {
                    current = Load();
                }

                return current;
            }
        }

        public static string SettingsPath
        {
            get
            {
                return Path.Combine(Program.AppDataDirectory, "settings.json");
            }
        }

        public static void Save()
        {
            Directory.CreateDirectory(Program.AppDataDirectory);
            var json = "{\n"
                + "  \"cacheRootDirectory\": \"" + JsonEscape(Current.CacheRootDirectory) + "\",\n"
                + "  \"closeBehavior\": \"" + JsonEscape(Current.CloseBehavior) + "\",\n"
                + "  \"pendingCacheTransferSourceDirectory\": \"" + JsonEscape(Current.PendingCacheTransferSourceDirectory) + "\"\n"
                + "}";
            File.WriteAllText(SettingsPath, json, Encoding.UTF8);
        }

        public static void ApplyPendingCacheTransfer()
        {
            var source = Current.PendingCacheTransferSourceDirectory;
            if (String.IsNullOrWhiteSpace(source))
            {
                return;
            }

            var target = String.IsNullOrWhiteSpace(Current.CacheRootDirectory)
                ? Program.AppDataDirectory
                : Current.CacheRootDirectory;

            try
            {
                TransferWebViewData(source, target);
                Current.PendingCacheTransferSourceDirectory = String.Empty;
                Save();
            }
            catch (Exception ex)
            {
                try
                {
                    File.AppendAllText(
                        Path.Combine(Program.AppDataDirectory, "cache-transfer.log"),
                        DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " " + ex + Environment.NewLine,
                        Encoding.UTF8);
                }
                catch
                {
                }
            }
        }

        private static void TransferWebViewData(string sourceRoot, string targetRoot)
        {
            sourceRoot = Path.GetFullPath(sourceRoot);
            targetRoot = Path.GetFullPath(targetRoot);
            if (String.Equals(
                sourceRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                targetRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            Directory.CreateDirectory(targetRoot);
            TransferChildDirectory(sourceRoot, targetRoot, "WebView2Profile");
            TransferChildDirectory(sourceRoot, targetRoot, "Profiles");
        }

        private static void TransferChildDirectory(string sourceRoot, string targetRoot, string childName)
        {
            var source = Path.Combine(sourceRoot, childName);
            if (!Directory.Exists(source))
            {
                return;
            }

            var target = Path.Combine(targetRoot, childName);
            MoveDirectoryContents(source, target);

            try
            {
                if (Directory.Exists(source) && Directory.GetFileSystemEntries(source).Length == 0)
                {
                    Directory.Delete(source, false);
                }
            }
            catch
            {
            }
        }

        private static void MoveDirectoryContents(string source, string target)
        {
            Directory.CreateDirectory(target);

            foreach (var directory in Directory.GetDirectories(source))
            {
                var destination = Path.Combine(target, Path.GetFileName(directory));
                MoveDirectoryContents(directory, destination);
                try
                {
                    if (Directory.Exists(directory) && Directory.GetFileSystemEntries(directory).Length == 0)
                    {
                        Directory.Delete(directory, false);
                    }
                }
                catch
                {
                }
            }

            foreach (var file in Directory.GetFiles(source))
            {
                var destination = Path.Combine(target, Path.GetFileName(file));
                Directory.CreateDirectory(Path.GetDirectoryName(destination));
                if (File.Exists(destination))
                {
                    File.Delete(destination);
                }

                File.Move(file, destination);
            }
        }

        private static AppSettings Load()
        {
            var settings = new AppSettings
            {
                CloseBehavior = "ask",
                CacheRootDirectory = String.Empty,
                PendingCacheTransferSourceDirectory = String.Empty
            };

            try
            {
                if (!File.Exists(SettingsPath))
                {
                    return settings;
                }

                var json = File.ReadAllText(SettingsPath, Encoding.UTF8);
                var closeBehavior = MatchJsonString(json, "closeBehavior");
                settings.CloseBehavior = closeBehavior == "tray" || closeBehavior == "exit" ? closeBehavior : "ask";
                settings.CacheRootDirectory = MatchJsonString(json, "cacheRootDirectory");
                settings.PendingCacheTransferSourceDirectory = MatchJsonString(json, "pendingCacheTransferSourceDirectory");
            }
            catch
            {
                settings.CacheRootDirectory = String.Empty;
                settings.CloseBehavior = "ask";
                settings.PendingCacheTransferSourceDirectory = String.Empty;
            }

            return settings;
        }

        private static string MatchJsonString(string json, string name)
        {
            var pattern = "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"(?<value>[^\"\\\\]*(?:\\\\.[^\"\\\\]*)*)\"";
            var match = Regex.Match(json, pattern, RegexOptions.IgnoreCase);
            return match.Success ? Regex.Unescape(match.Groups["value"].Value) : String.Empty;
        }

        private static string JsonEscape(string value)
        {
            return String.IsNullOrEmpty(value)
                ? String.Empty
                : value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }
    }

    internal static class WebViewEnvironment
    {
        private static readonly Dictionary<string, Task<CoreWebView2Environment>> EnvironmentTasks = new Dictionary<string, Task<CoreWebView2Environment>>(StringComparer.OrdinalIgnoreCase);
        private static string userDataFolder;
        private static string rootDataDirectory;

        public static string RootDataDirectory
        {
            get
            {
                if (rootDataDirectory == null)
                {
                    rootDataDirectory = String.IsNullOrWhiteSpace(AppSettings.Current.CacheRootDirectory)
                        ? Program.AppDataDirectory
                        : AppSettings.Current.CacheRootDirectory;
                }

                return rootDataDirectory;
            }
        }

        public static string UserDataFolder
        {
            get
            {
                if (userDataFolder == null)
                {
                    userDataFolder = Path.Combine(RootDataDirectory, "WebView2Profile");
                }

                return userDataFolder;
            }
        }

        public static Task<CoreWebView2Environment> GetAsync()
        {
            return GetAsync("default");
        }

        public static Task<CoreWebView2Environment> GetAsync(string profileId)
        {
            var id = NormalizeProfileId(profileId);
            Task<CoreWebView2Environment> task;
            lock (EnvironmentTasks)
            {
                if (!EnvironmentTasks.TryGetValue(id, out task))
                {
                    var userData = UserDataFolderForProfile(id);
                    Directory.CreateDirectory(userData);
                    var options = new CoreWebView2EnvironmentOptions("--autoplay-policy=no-user-gesture-required --disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows --disable-features=CalculateNativeWinOcclusion,IntensiveWakeUpThrottling")
                    {
                        AreBrowserExtensionsEnabled = true
                    };
                    task = CoreWebView2Environment.CreateAsync(LocalRuntimePath(), userData, options);
                    EnvironmentTasks[id] = task;
                }
            }

            return task;
        }

        public static string UserDataFolderForProfile(string profileId)
        {
            var id = NormalizeProfileId(profileId);
            if (String.Equals(id, "default", StringComparison.OrdinalIgnoreCase))
            {
                return UserDataFolder;
            }

            return Path.Combine(RootDataDirectory, "Profiles", id, "WebView2Profile");
        }

        private static string NormalizeProfileId(string value)
        {
            if (String.IsNullOrWhiteSpace(value))
            {
                return "default";
            }

            var text = value.Trim().ToLowerInvariant();
            text = Regex.Replace(text, "[^a-z0-9_-]", "-");
            text = Regex.Replace(text, "-+", "-").Trim('-');
            return text.Length == 0 ? "default" : text;
        }

        private static string LocalRuntimePath()
        {
            var runtimePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "WebView2Runtime");
            var executable = Path.Combine(runtimePath, "msedgewebview2.exe");
            if (File.Exists(executable))
            {
                return runtimePath;
            }

            if (!Directory.Exists(runtimePath))
            {
                return null;
            }

            try
            {
                var matches = Directory.GetFiles(runtimePath, "msedgewebview2.exe", SearchOption.AllDirectories);
                if (matches.Length > 0)
                {
                    return Path.GetDirectoryName(matches[0]);
                }
            }
            catch
            {
                // Fall back to the installed runtime below.
            }

            return null;
        }
    }

    internal static class WebViewCacheCleaner
    {
        private static readonly string[] CacheFolderRelativePaths = new[]
        {
            @"EBWebView\Default\Cache",
            @"EBWebView\Default\Code Cache",
            @"EBWebView\Default\GPUCache",
            @"EBWebView\Default\DawnGraphiteCache",
            @"EBWebView\Default\DawnWebGPUCache",
            @"EBWebView\Default\ShaderCache",
            @"EBWebView\Default\GrShaderCache",
            @"EBWebView\Default\Service Worker\CacheStorage"
        };

        public static async Task<string> ClearCacheAsync(CoreWebView2Profile profile)
        {
            var apiCleared = false;
            if (profile != null)
            {
                await profile.ClearBrowsingDataAsync(CoreWebView2BrowsingDataKinds.DiskCache | CoreWebView2BrowsingDataKinds.CacheStorage);
                apiCleared = true;
            }

            var deleted = new List<string>();
            foreach (var userDataFolder in EnumerateKnownUserDataFolders())
            {
                foreach (var relativePath in CacheFolderRelativePaths)
                {
                    if (TryDeleteCacheFolder(userDataFolder, relativePath))
                    {
                        deleted.Add(Path.Combine(Path.GetFileName(Path.GetDirectoryName(userDataFolder) ?? String.Empty), Path.GetFileName(userDataFolder), relativePath));
                    }
                }
            }

            if (deleted.Count > 0)
            {
                return String.Join(", ", deleted.ToArray());
            }

            return apiCleared ? "WebView2 API" : "未發現可清理的暫存資料夾";
        }

        private static IEnumerable<string> EnumerateKnownUserDataFolders()
        {
            yield return WebViewEnvironment.UserDataFolder;

            var profilesRoot = Path.Combine(WebViewEnvironment.RootDataDirectory, "Profiles");
            if (!Directory.Exists(profilesRoot))
            {
                yield break;
            }

            string[] profileDirectories;
            try
            {
                profileDirectories = Directory.GetDirectories(profilesRoot);
            }
            catch
            {
                yield break;
            }

            foreach (var profileDirectory in profileDirectories)
            {
                var userDataFolder = Path.Combine(profileDirectory, "WebView2Profile");
                if (Directory.Exists(userDataFolder))
                {
                    yield return userDataFolder;
                }
            }
        }

        private static bool TryDeleteCacheFolder(string userDataFolder, string relativePath)
        {
            try
            {
                var root = Path.GetFullPath(userDataFolder).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var target = Path.GetFullPath(Path.Combine(userDataFolder, relativePath));
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase) || !Directory.Exists(target))
                {
                    return false;
                }

                Directory.Delete(target, true);
                return true;
            }
            catch
            {
                return false;
            }
        }
    }

    internal static class SevenTvLocalization
    {
        private static readonly Lazy<string> Script = new Lazy<string>(delegate {
            var directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Extensions", "7TV", "twitchpin-locale");
            var dictionary = Path.Combine(directory, "dictionary.js");
            var translator = Path.Combine(directory, "translate.js");
            if (!File.Exists(dictionary) || !File.Exists(translator)) return String.Empty;
            return File.ReadAllText(dictionary, Encoding.UTF8) + "\n" + File.ReadAllText(translator, Encoding.UTF8);
        });

        internal static async Task InstallAsync(CoreWebView2 core)
        {
            // Existing profiles may still use 7TV from an older install directory. Preserve that registration and storage.
            try
            {
                if (!String.IsNullOrEmpty(Script.Value)) await core.AddScriptToExecuteOnDocumentCreatedAsync(Script.Value);
            }
            catch (Exception error) { Debug.WriteLine("7TV localization unavailable: " + error.Message); }
        }
    }

    internal static class BrowserExtensionLoader
    {
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, Task<List<BrowserExtensionLoadInfo>>> LoadTasks = new Dictionary<string, Task<List<BrowserExtensionLoadInfo>>>(StringComparer.OrdinalIgnoreCase);

        public static Task<List<BrowserExtensionLoadInfo>> TryLoadAllAsync(CoreWebView2Profile profile)
        {
            if (profile == null)
            {
                return Task.FromResult(new List<BrowserExtensionLoadInfo>());
            }

            lock (Sync)
            {
                Task<List<BrowserExtensionLoadInfo>> loadTask;
                if (!LoadTasks.TryGetValue(profile.ProfilePath, out loadTask))
                {
                    loadTask = LoadAllAsync(profile);
                    LoadTasks[profile.ProfilePath] = loadTask;
                }

                return loadTask;
            }
        }

        public static void Reload()
        {
            lock (Sync)
            {
                LoadTasks.Clear();
            }
        }

        public static string EnsureExtensionsDirectory()
        {
            var directory = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Extensions");
            Directory.CreateDirectory(directory);
            return directory;
        }

        public static string StatusText()
        {
            var directory = EnsureExtensionsDirectory();
            var manifests = FindExtensionManifests();
            var builder = new StringBuilder();
            builder.AppendLine("擴充功能載入器已啟用。");
            builder.AppendLine();
            builder.AppendLine("資料夾：" + directory);
            builder.AppendLine("偵測到 manifest：" + manifests.Count);
            if (manifests.Count > 0)
            {
                builder.AppendLine();
                foreach (var manifest in manifests)
                {
                    builder.AppendLine("- " + manifest.Name + " (" + manifest.DirectoryName + ")");
                }
            }

            builder.AppendLine();
            builder.AppendLine("僅支援已解壓縮的擴充功能資料夾，不支援 Chrome Web Store 一鍵安裝；各擴充功能頁面的相容性不同。");
            return builder.ToString();
        }

        private static string MatchJsonString(string json, string pattern)
        {
            var match = Regex.Match(json, pattern, RegexOptions.IgnoreCase);
            return match.Success ? Regex.Unescape(match.Groups[1].Value) : null;
        }

        private static async Task<List<BrowserExtensionLoadInfo>> LoadAllAsync(CoreWebView2Profile profile)
        {
            var loaded = new List<BrowserExtensionLoadInfo>();
            var manifests = FindExtensionManifests();
            if (manifests.Count == 0)
            {
                return loaded;
            }

            try
            {
                var extensions = await profile.GetBrowserExtensionsAsync();
                foreach (var manifest in manifests)
                {
                    var existing = FindExtensionByName(extensions, manifest.Name);
                    if (existing != null)
                    {
                        if (!existing.IsEnabled)
                        {
                            await existing.EnableAsync(true);
                        }

                        loaded.Add(new BrowserExtensionLoadInfo(existing.Name, existing.Id, manifest.Path, true, String.Empty));
                        continue;
                    }

                    try
                    {
                        var added = await profile.AddBrowserExtensionAsync(manifest.Path);
                        if (added != null && !added.IsEnabled)
                        {
                            await added.EnableAsync(true);
                        }

                        if (added != null)
                        {
                            loaded.Add(new BrowserExtensionLoadInfo(added.Name, added.Id, manifest.Path, true, String.Empty));
                        }
                    }
                    catch (Exception ex)
                    {
                        loaded.Add(new BrowserExtensionLoadInfo(manifest.Name, String.Empty, manifest.Path, false, ex.Message));
                    }
                }
            }
            catch (Exception ex)
            {
                foreach (var manifest in manifests)
                {
                    loaded.Add(new BrowserExtensionLoadInfo(manifest.Name, String.Empty, manifest.Path, false, ex.Message));
                }
            }

            return loaded;
        }

        private static CoreWebView2BrowserExtension FindExtensionByName(IReadOnlyList<CoreWebView2BrowserExtension> extensions, string name)
        {
            foreach (var extension in extensions)
            {
                if (String.Equals(extension.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    return extension;
                }
            }

            return null;
        }

        private static List<ExtensionManifestInfo> FindExtensionManifests()
        {
            var result = new List<ExtensionManifestInfo>();
            var root = EnsureExtensionsDirectory();
            foreach (var directory in Directory.GetDirectories(root))
            {
                var manifestPath = Path.Combine(directory, "manifest.json");
                if (!File.Exists(manifestPath))
                {
                    continue;
                }

                var name = Path.GetFileName(directory);
                try
                {
                    var json = File.ReadAllText(manifestPath, Encoding.UTF8);
                    var manifestName = MatchJsonString(json, @"""name""\s*:\s*""([^""]+)""");
                    if (!String.IsNullOrWhiteSpace(manifestName) && !manifestName.StartsWith("__MSG_", StringComparison.OrdinalIgnoreCase))
                    {
                        name = manifestName;
                    }
                }
                catch
                {
                    // Folder name is good enough for status if manifest parsing fails.
                }

                result.Add(new ExtensionManifestInfo(name, Path.GetFileName(directory), directory));
            }

            result.Sort(delegate(ExtensionManifestInfo left, ExtensionManifestInfo right)
            {
                return StringComparer.OrdinalIgnoreCase.Compare(left.DirectoryName, right.DirectoryName);
            });
            return result;
        }
    }

    internal sealed class BrowserExtensionLoadInfo
    {
        public BrowserExtensionLoadInfo(string name, string id, string path, bool loaded, string error)
        {
            Name = name;
            Id = id;
            Path = path;
            Loaded = loaded;
            Error = error;
        }

        public string Name { get; private set; }

        public string Id { get; private set; }

        public string Path { get; private set; }

        public bool Loaded { get; private set; }

        public string Error { get; private set; }
    }

    internal sealed class ExtensionManifestInfo
    {
        public ExtensionManifestInfo(string name, string directoryName, string path)
        {
            Name = name;
            DirectoryName = directoryName;
            Path = path;
        }

        public string Name { get; private set; }

        public string DirectoryName { get; private set; }

        public string Path { get; private set; }
    }

    internal sealed class TrayApplicationContext : ApplicationContext
    {
        private readonly LocalStaticServer server;
        private readonly NotifyIcon trayIcon;

        public TrayApplicationContext()
        {
            Program.ExitApplication = delegate { ExitThread(); };
            Program.SetUiContext(SynchronizationContext.Current);
            AppSettings.ApplyPendingCacheTransfer();
#if !SIGNPATH_BUILD
            try { BundledExtensions.EnsureInstalled(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Extensions")); }
            catch (Exception error)
            {
                MessageBox.Show("7TV 擴充功能未能更新，既有擴充功能與登入資料仍保留。\n\n" + error.Message,
                    Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }

#endif
            server = new LocalStaticServer(5173);
            server.Start();
            Program.SaveUrl(server.Url);

            var menu = new ContextMenuStrip();
            menu.Items.Add("開啟 Twitch 追台工具", null, delegate { OpenApp(); });
            menu.Items.Add("設定", null, delegate { Program.OpenSettingsWindow(server.Url); });
            menu.Items.Add("結束", null, delegate { ExitThread(); });

            trayIcon = new NotifyIcon
            {
                Icon = DesktopTheme.TrayIcon,
                Text = Program.AppDisplayName,
                ContextMenuStrip = menu,
                Visible = true
            };
            trayIcon.DoubleClick += delegate { OpenApp(); };
            Program.SetNotificationHandler(delegate(string title, string body)
            {
                trayIcon.BalloonTipTitle = String.IsNullOrWhiteSpace(title) ? Program.AppName : title;
                trayIcon.BalloonTipText = String.IsNullOrWhiteSpace(body) ? "追蹤台主正在直播。" : body;
                trayIcon.ShowBalloonTip(5000);
            });

            OpenApp();
        }

        private void OpenApp()
        {
            Program.OpenAppWindow(server.Url);
        }

        protected override void ExitThreadCore()
        {
            Program.ExitApplication = null;
            Program.SetNotificationHandler(null);
            Program.DisposeControlPanel();
            trayIcon.Visible = false;
            trayIcon.Dispose();
            server.Dispose();
            Program.ReleaseInstanceLock();
            base.ExitThreadCore();
        }
    }

    internal sealed class LocalStaticServer : IDisposable
    {
        private const int MaxRequestBytes = 8192;
        private static readonly Dictionary<string, StaticResource> Resources = CreateResources();

        private readonly int preferredPort;
        private readonly object disposeLock = new object();
        private volatile bool disposed;
        private TcpListener listener;
        private Thread listenThread;

        public LocalStaticServer(int preferredPort)
        {
            this.preferredPort = preferredPort;
            Url = "";
        }

        public string Url { get; private set; }

        public void Start()
        {
            for (var port = preferredPort; port <= preferredPort + 30; port++)
            {
                try
                {
                    listener = new TcpListener(IPAddress.Loopback, port);
                    listener.Start();
                    Url = "http://localhost:" + port + "/";

                    listenThread = new Thread(ListenLoop);
                    listenThread.IsBackground = true;
                    listenThread.Start();
                    return;
                }
                catch (SocketException)
                {
                    if (listener != null)
                    {
                        listener.Stop();
                        listener = null;
                    }
                }
            }

            throw new InvalidOperationException("No free localhost port found between " + preferredPort + " and " + (preferredPort + 30) + ".");
        }

        private static Dictionary<string, StaticResource> CreateResources()
        {
            var map = new Dictionary<string, StaticResource>(StringComparer.OrdinalIgnoreCase);
            map["/"] = new StaticResource("wwwroot.index.html", "text/html; charset=utf-8");
            map["/index.html"] = new StaticResource("wwwroot.index.html", "text/html; charset=utf-8");
            map["/auth-callback"] = new StaticResource("wwwroot.index.html", "text/html; charset=utf-8");
            map["/assets/TwitchPin.png"] = new StaticResource("wwwroot.TwitchPin.png", "image/png");
            map["/styles.css"] = new StaticResource("wwwroot.styles.css", "text/css; charset=utf-8");
            map["/app.js"] = new StaticResource("wwwroot.app.js", "text/javascript; charset=utf-8");
            return map;
        }

        private void ListenLoop()
        {
            while (!disposed)
            {
                try
                {
                    var client = listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate { HandleClient(client); });
                }
                catch (SocketException)
                {
                    if (!disposed)
                    {
                        Thread.Sleep(100);
                    }
                }
                catch (ObjectDisposedException)
                {
                    return;
                }
            }
        }

        private static void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    using (var stream = client.GetStream())
                    {
                        var request = ReadRequest(stream);
                        var requestLine = FirstLine(request);
                        if (string.IsNullOrWhiteSpace(requestLine))
                        {
                            WriteText(stream, 400, "Bad request", false);
                            return;
                        }

                        var parts = requestLine.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                        if (parts.Length < 2)
                        {
                            WriteText(stream, 400, "Bad request", false);
                            return;
                        }

                        var method = parts[0].ToUpperInvariant();
                        var headOnly = method == "HEAD";
                        if (method != "GET" && !headOnly)
                        {
                            WriteText(stream, 405, "Method not allowed", headOnly);
                            return;
                        }

                        var rawTarget = parts[1];
                        var path = NormalizePath(rawTarget);
                        if (path == "/show-window")
                        {
                            HandleShowWindow(stream, headOnly);
                            return;
                        }

                        if (path == "/twitch/channel-info")
                        {
                            HandleTwitchChannelInfo(stream, request, rawTarget, headOnly);
                            return;
                        }

                        string contentType;
                        byte[] bytes;
                        if (!TryReadAsset(path, out contentType, out bytes))
                        {
                            WriteText(stream, 404, "Not found", headOnly);
                            return;
                        }

                        WriteResponse(stream, 200, contentType, bytes, headOnly);
                    }
                }
                catch
                {
                    // Browsers commonly disconnect speculative requests. Nothing useful to report.
                }
            }
        }

        private static void HandleShowWindow(Stream stream, bool headOnly)
        {
            Program.OpenAppWindow(Program.ReadSavedUrl());
            WriteText(stream, 200, "OK", headOnly);
        }

        private static void HandleTwitchChannelInfo(Stream stream, string requestText, string rawTarget, bool headOnly)
        {
            var channels = ParseChannels(QueryValue(rawTarget, "logins"));
            if (channels.Count == 0)
            {
                WriteJson(stream, 400, "{\"ok\":false,\"message\":\"No channels\"}", headOnly);
                return;
            }

            if (channels.Count > 100)
            {
                WriteJson(stream, 400, "{\"ok\":false,\"message\":\"Too many channels; max 100 per request\"}", headOnly);
                return;
            }

            var token = ExtractBearerToken(HeaderValue(requestText, "Authorization"));
            if (token.Length == 0)
            {
                WriteJson(stream, 401, "{\"ok\":false,\"message\":\"Missing Twitch token\"}", headOnly);
                return;
            }

            try
            {
                var tokenInfo = ValidateTwitchToken(token);
                if (tokenInfo.ClientId.Length == 0)
                {
                    WriteJson(stream, 401, "{\"ok\":false,\"message\":\"Token validation did not return a client_id\"}", headOnly);
                    return;
                }

                var users = Task.Run(() => TwitchApiGet("https://api.twitch.tv/helix/users" + BuildRepeatedQuery("login", channels), token, tokenInfo.ClientId));
                var streams = Task.Run(() => TwitchApiGet("https://api.twitch.tv/helix/streams" + BuildRepeatedQuery("user_login", channels), token, tokenInfo.ClientId));
                var results = Task.WhenAll(users, streams).GetAwaiter().GetResult();
                var usersJson = results[0];
                var streamsJson = results[1];

                var responseJson = "{"
                    + "\"ok\":true,"
                    + "\"client_id\":\"" + JsonEscape(tokenInfo.ClientId) + "\","
                    + "\"token_login\":\"" + JsonEscape(tokenInfo.Login) + "\","
                    + "\"expires_in\":" + tokenInfo.ExpiresIn + ","
                    + "\"fetched_at\":\"" + DateTime.UtcNow.ToString("o") + "\","
                    + "\"users\":" + usersJson + ","
                    + "\"streams\":" + streamsJson
                    + "}";

                WriteJson(stream, 200, responseJson, headOnly);
            }
            catch (WebException ex)
            {
                WriteJson(stream, 502, "{\"ok\":false,\"message\":\"" + JsonEscape(TwitchErrorMessage(ex)) + "\"}", headOnly);
            }
            catch (Exception ex)
            {
                WriteJson(stream, 500, "{\"ok\":false,\"message\":\"" + JsonEscape(ex.Message) + "\"}", headOnly);
            }
        }

        private static TwitchTokenInfo ValidateTwitchToken(string token)
        {
            EnsureTls12();
            var request = (HttpWebRequest)WebRequest.Create("https://id.twitch.tv/oauth2/validate");
            request.Method = "GET";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.UserAgent = "TwitchPinTool";
            request.Accept = "application/json";
            request.KeepAlive = false;
            request.Headers["Authorization"] = "Bearer " + token;

            var json = ReadWebResponse(request);
            return new TwitchTokenInfo
            {
                ClientId = JsonStringValue(json, "client_id"),
                Login = JsonStringValue(json, "login"),
                ExpiresIn = JsonNumberValue(json, "expires_in")
            };
        }

        private static string TwitchApiGet(string url, string token, string clientId)
        {
            EnsureTls12();
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET";
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.UserAgent = "TwitchPinTool";
            request.Accept = "application/json";
            request.KeepAlive = false;
            request.Headers["Authorization"] = "Bearer " + token;
            request.Headers["Client-Id"] = clientId;
            return ReadWebResponse(request);
        }

        private static string ReadWebResponse(HttpWebRequest request)
        {
            using (var response = (HttpWebResponse)request.GetResponse())
            using (var responseStream = response.GetResponseStream())
            using (var reader = new StreamReader(responseStream, Encoding.UTF8))
            {
                return reader.ReadToEnd();
            }
        }

        private static string TwitchErrorMessage(WebException ex)
        {
            var response = ex.Response as HttpWebResponse;
            if (response == null)
            {
                return ex.Message;
            }

            using (response)
            using (var responseStream = response.GetResponseStream())
            using (var reader = new StreamReader(responseStream, Encoding.UTF8))
            {
                var body = reader.ReadToEnd();
                var message = JsonStringValue(body, "message");
                if (message.Length > 0)
                {
                    return message;
                }

                return response.StatusCode + " " + response.StatusDescription;
            }
        }

        private static string BuildRepeatedQuery(string name, List<string> values)
        {
            var builder = new StringBuilder();
            for (var index = 0; index < values.Count; index++)
            {
                builder.Append(index == 0 ? "?" : "&");
                builder.Append(Uri.EscapeDataString(name));
                builder.Append("=");
                builder.Append(Uri.EscapeDataString(values[index]));
            }

            return builder.ToString();
        }

        private static string HeaderValue(string requestText, string name)
        {
            if (requestText == null)
            {
                return "";
            }

            var lines = requestText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            foreach (var line in lines)
            {
                var colon = line.IndexOf(':');
                if (colon <= 0)
                {
                    continue;
                }

                var key = line.Substring(0, colon).Trim();
                if (string.Equals(key, name, StringComparison.OrdinalIgnoreCase))
                {
                    return line.Substring(colon + 1).Trim();
                }
            }

            return "";
        }

        private static string ExtractBearerToken(string authorization)
        {
            if (string.IsNullOrWhiteSpace(authorization))
            {
                return "";
            }

            var value = authorization.Trim();
            if (value.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                return value.Substring("Bearer ".Length).Trim();
            }

            if (value.StartsWith("OAuth ", StringComparison.OrdinalIgnoreCase))
            {
                return value.Substring("OAuth ".Length).Trim();
            }

            return value;
        }

        private static string JsonStringValue(string json, string name)
        {
            if (string.IsNullOrEmpty(json))
            {
                return "";
            }

            var match = Regex.Match(json, "\"" + Regex.Escape(name) + "\"\\s*:\\s*\"((?:\\\\.|[^\"])*)\"");
            return match.Success ? JsonUnescape(match.Groups[1].Value) : "";
        }

        private static int JsonNumberValue(string json, string name)
        {
            if (string.IsNullOrEmpty(json))
            {
                return 0;
            }

            var match = Regex.Match(json, "\"" + Regex.Escape(name) + "\"\\s*:\\s*(\\d+)");
            if (!match.Success)
            {
                return 0;
            }

            int value;
            return int.TryParse(match.Groups[1].Value, out value) ? value : 0;
        }

        private static string JsonEscape(string value)
        {
            if (value == null)
            {
                return "";
            }

            var builder = new StringBuilder();
            foreach (var c in value)
            {
                switch (c)
                {
                    case '\\':
                        builder.Append("\\\\");
                        break;
                    case '"':
                        builder.Append("\\\"");
                        break;
                    case '\b':
                        builder.Append("\\b");
                        break;
                    case '\f':
                        builder.Append("\\f");
                        break;
                    case '\n':
                        builder.Append("\\n");
                        break;
                    case '\r':
                        builder.Append("\\r");
                        break;
                    case '\t':
                        builder.Append("\\t");
                        break;
                    default:
                        if (c < 32)
                        {
                            builder.Append("\\u");
                            builder.Append(((int)c).ToString("x4"));
                        }
                        else
                        {
                            builder.Append(c);
                        }
                        break;
                }
            }

            return builder.ToString();
        }

        private static string JsonUnescape(string value)
        {
            if (value == null || value.IndexOf('\\') < 0)
            {
                return value ?? "";
            }

            return Regex.Replace(value, "\\\\(?:[\"\\\\/bfnrt]|u[0-9a-fA-F]{4})", delegate(Match match)
            {
                var token = match.Value;
                switch (token)
                {
                    case "\\\"":
                        return "\"";
                    case "\\\\":
                        return "\\";
                    case "\\/":
                        return "/";
                    case "\\b":
                        return "\b";
                    case "\\f":
                        return "\f";
                    case "\\n":
                        return "\n";
                    case "\\r":
                        return "\r";
                    case "\\t":
                        return "\t";
                    default:
                        if (token.StartsWith("\\u", StringComparison.OrdinalIgnoreCase))
                        {
                            return ((char)Convert.ToInt32(token.Substring(2), 16)).ToString();
                        }

                        return token;
                }
            });
        }

        private static void EnsureTls12()
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072;
        }

        private static List<string> ParseChannels(string rawChannels)
        {
            var channels = new List<string>();
            if (string.IsNullOrWhiteSpace(rawChannels))
            {
                return channels;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var parts = rawChannels.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var part in parts)
            {
                var channel = NormalizeChannel(part);
                if (channel.Length == 0 || seen.Contains(channel))
                {
                    continue;
                }

                seen.Add(channel);
                channels.Add(channel);
            }

            return channels;
        }

        private static string NormalizeChannel(string value)
        {
            if (value == null)
            {
                return "";
            }

            var builder = new StringBuilder();
            foreach (var c in value.Trim().ToLowerInvariant())
            {
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_')
                {
                    builder.Append(c);
                }
            }

            var channel = builder.ToString();
            if (channel.Length < 3 || channel.Length > 25)
            {
                return "";
            }

            return channel;
        }

        private static string QueryValue(string rawTarget, string name)
        {
            var question = rawTarget.IndexOf('?');
            if (question < 0 || question == rawTarget.Length - 1)
            {
                return "";
            }

            var query = rawTarget.Substring(question + 1);
            var pairs = query.Split('&');
            foreach (var pair in pairs)
            {
                var equals = pair.IndexOf('=');
                var key = equals >= 0 ? pair.Substring(0, equals) : pair;
                if (!string.Equals(Uri.UnescapeDataString(key), name, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var value = equals >= 0 ? pair.Substring(equals + 1) : "";
                return Uri.UnescapeDataString(value.Replace("+", " "));
            }

            return "";
        }

        private static string ReadRequest(NetworkStream stream)
        {
            var bytes = new List<byte>();
            var buffer = new byte[1024];

            while (bytes.Count < MaxRequestBytes)
            {
                var read = stream.Read(buffer, 0, buffer.Length);
                if (read <= 0)
                {
                    break;
                }

                for (var i = 0; i < read; i++)
                {
                    bytes.Add(buffer[i]);
                }

                var text = Encoding.ASCII.GetString(bytes.ToArray());
                if (text.Contains("\r\n\r\n") || text.Contains("\n\n"))
                {
                    return text;
                }
            }

            return Encoding.ASCII.GetString(bytes.ToArray());
        }

        private static string FirstLine(string request)
        {
            if (request == null)
            {
                return "";
            }

            var index = request.IndexOf('\n');
            if (index < 0)
            {
                return request.Trim();
            }

            return request.Substring(0, index).Trim();
        }

        private static string NormalizePath(string rawPath)
        {
            Uri absolute;
            if (Uri.TryCreate(rawPath, UriKind.Absolute, out absolute))
            {
                rawPath = absolute.PathAndQuery;
            }

            var pathOnly = rawPath.Split('?')[0];
            if (string.IsNullOrWhiteSpace(pathOnly) || pathOnly == "/")
            {
                return "/";
            }

            return Uri.UnescapeDataString(pathOnly);
        }

        internal static bool TryReadAsset(string path, out string contentType, out byte[] bytes)
        {
            StaticResource resource;
            contentType = null;
            bytes = null;
            if (!Resources.TryGetValue(path, out resource)) return false;
            contentType = resource.ContentType;
            bytes = LoadResource(resource.Name);
            return true;
        }

        private static byte[] LoadResource(string name)
        {
            var assembly = Assembly.GetExecutingAssembly();
            using (var resource = assembly.GetManifestResourceStream(name))
            {
                if (resource == null)
                {
                    throw new InvalidOperationException("Missing embedded resource: " + name);
                }

                using (var buffer = new MemoryStream())
                {
                    resource.CopyTo(buffer);
                    return buffer.ToArray();
                }
            }
        }

        private static void WriteText(Stream stream, int status, string text, bool headOnly)
        {
            WriteResponse(stream, status, "text/plain; charset=utf-8", Encoding.UTF8.GetBytes(text), headOnly);
        }

        private static void WriteJson(Stream stream, int status, string json, bool headOnly)
        {
            WriteResponse(stream, status, "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), headOnly);
        }

        private static void WriteResponse(Stream stream, int status, string contentType, byte[] body, bool headOnly)
        {
            var headers = string.Join("\r\n", new[]
            {
                "HTTP/1.1 " + status + " " + ReasonPhrase(status),
                "Content-Type: " + contentType,
                "Content-Length: " + body.Length,
                "Cache-Control: no-store",
                "Connection: close",
                "",
                ""
            });

            var headerBytes = Encoding.ASCII.GetBytes(headers);
            stream.Write(headerBytes, 0, headerBytes.Length);
            if (!headOnly)
            {
                stream.Write(body, 0, body.Length);
            }
        }

        private static string ReasonPhrase(int status)
        {
            switch (status)
            {
                case 200:
                    return "OK";
                case 400:
                    return "Bad Request";
                case 404:
                    return "Not Found";
                case 405:
                    return "Method Not Allowed";
                default:
                    return "Internal Server Error";
            }
        }

        public void Dispose()
        {
            lock (disposeLock)
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                if (listener != null)
                {
                    listener.Stop();
                }
            }
        }

        private sealed class StaticResource
        {
            public StaticResource(string name, string contentType)
            {
                Name = name;
                ContentType = contentType;
            }

            public string Name { get; private set; }
            public string ContentType { get; private set; }
        }

        private sealed class TwitchTokenInfo
        {
            public string ClientId { get; set; }
            public string Login { get; set; }
            public int ExpiresIn { get; set; }
        }
    }
}
