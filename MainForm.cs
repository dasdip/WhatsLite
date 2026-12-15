using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace WhatsLite
{
    public class MainForm : Form
    {
        public static MainForm Instance { get; private set; }

        private const string AppTitle = "WhatsLite";
        private const string WhatsAppUrl = "https://web.whatsapp.com/";
        private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "WhatsLite";

        // Inter-process message for single-instance activation
        public static readonly uint WM_SHOW_WHATSLITE = RegisterWindowMessage("WhatsLite_ShowExistingInstance_Msg");

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern uint RegisterWindowMessage(string lpString);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern bool ShowWindowAsync(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern bool BringWindowToTop(IntPtr hWnd);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, IntPtr ProcessId);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();

        [DllImport("user32.dll")]
        private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);

        private const int SW_RESTORE = 9;

        // UI & Account Controls
        private MenuStrip _mainMenu;
        private ToolStripMenuItem _menuAccounts;
        private ToolStripMenuItem _menuNewChat;
        private ToolStripMenuItem _headerBlurBtn;
        private ToolStripMenuItem _headerMuteBtn;
        private Panel _webContainer;
        private Dictionary<string, WebView2> _accountWebViews;
        private AccountManager _accountManager;

        private NotifyIcon _notifyIcon;
        private ContextMenuStrip _trayMenu;
        private ToolStripMenuItem _trayMenuOpen;
        private ToolStripMenuItem _trayMenuAccounts;
        private ToolStripMenuItem _trayMenuNewChat;
        private ToolStripMenuItem _trayMenuReload;
        private ToolStripMenuItem _trayMenuMuteSound;
        private ToolStripMenuItem _trayMenuPrivacyBlur;
        private ToolStripMenuItem _trayMenuStartWithWindows;
        private ToolStripMenuItem _trayMenuLowMemory;
        private ToolStripMenuItem _trayMenuProtocolHandler;
        private ToolStripMenuItem _trayMenuQuit;

        private Icon _baseIcon;
        private Bitmap _baseBitmap;
        private Icon _currentTrayIcon;
        private WindowSettings _settings;
        private int _currentUnreadCount = 0;
        private bool _isQuitting = false;
        private bool _startHidden = false;
        private bool _hasShown = false;
        private string _pendingProtocolUrl = null;
        private bool _isCheckingUpdates = false;

        public MainForm(bool startHidden, string initialProtocolUrl = null)
        {
            Instance = this;
            _startHidden = startHidden;
            if (!string.IsNullOrEmpty(initialProtocolUrl))
            {
                _pendingProtocolUrl = TranslateWhatsAppUri(initialProtocolUrl);
            }
            _settings = WindowSettings.Load();
            _accountManager = AccountManager.Load();
            _accountWebViews = new Dictionary<string, WebView2>();

            InitializeComponent();
            ApplyWindowSettings();
        }

        private void InitializeComponent()
        {
            this.SuspendLayout();

            this.Text = AppTitle;
            this.StartPosition = FormStartPosition.Manual;
            this.MinimumSize = new Size(950, 600);
            this.AllowDrop = true;
            this.BackColor = Color.FromArgb(17, 27, 33); // WhatsApp Dark

            // Load application icon
            string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
            if (File.Exists(icoPath))
            {
                try
                {
                    _baseIcon = new Icon(icoPath, 32, 32);
                    _baseBitmap = _baseIcon.ToBitmap();
                    this.Icon = _baseIcon;
                }
                catch {}
            }
            if (_baseIcon == null)
            {
                _baseIcon = SystemIcons.Application;
                _baseBitmap = _baseIcon.ToBitmap();
                this.Icon = _baseIcon;
            }

            // 1. In-App Dark Menu Bar (Option 2)
            _mainMenu = new MenuStrip();
            _mainMenu.Renderer = new DarkMenuRenderer();
            _mainMenu.BackColor = Color.FromArgb(24, 34, 41);
            _mainMenu.ForeColor = Color.FromArgb(233, 237, 239);
            _mainMenu.Font = new Font("Segoe UI", 9.0f);
            _mainMenu.ShowItemToolTips = true;

            _menuAccounts = new ToolStripMenuItem("Switch Account");
            _menuAccounts.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            _mainMenu.Items.Add(_menuAccounts);

            _menuNewChat = new ToolStripMenuItem("💬  New Chat");
            _menuNewChat.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
            _menuNewChat.ToolTipText = "Message an unsaved phone number (Ctrl+N)";
            _menuNewChat.Click += delegate { OpenUnsavedChatDialog(); };
            _mainMenu.Items.Add(_menuNewChat);

            // Right-aligned Mute/Unmute Header Button (left side of minimize button)
            _headerMuteBtn = new ToolStripMenuItem();
            _headerMuteBtn.Alignment = ToolStripItemAlignment.Right;
            _headerMuteBtn.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            _headerMuteBtn.Click += delegate {
                _settings.MuteNotificationSound = !_settings.MuteNotificationSound;
                _settings.Save();
                ApplyMuteNotificationSound();
                UpdateMuteButtonsUI();
            };
            _mainMenu.Items.Add(_headerMuteBtn);

            // Right-aligned Privacy Blur Toggle Button (just left of Mute button)
            _headerBlurBtn = new ToolStripMenuItem();
            _headerBlurBtn.Alignment = ToolStripItemAlignment.Right;
            _headerBlurBtn.Font = new Font("Segoe UI", 9.0f, FontStyle.Bold);
            _headerBlurBtn.Click += delegate { TogglePrivacyBlur(); };
            _mainMenu.Items.Add(_headerBlurBtn);

            this.MainMenuStrip = _mainMenu;
            this.Controls.Add(_mainMenu);

            // 2. Container Panel for WebViews
            _webContainer = new Panel();
            _webContainer.Dock = DockStyle.Fill;
            this.Controls.Add(_webContainer);
            _webContainer.BringToFront();

            // 3. System Tray Menu
            _trayMenu = new ContextMenuStrip();
            _trayMenu.Renderer = new DarkMenuRenderer();
            _trayMenu.ShowImageMargin = true;

            _trayMenuOpen = new ToolStripMenuItem("Open WhatsLite");
            _trayMenuOpen.Image = new Bitmap(_baseBitmap, new Size(16, 16));
            _trayMenuOpen.Font = new Font(_trayMenu.Font, FontStyle.Bold);
            _trayMenuOpen.Click += delegate { ShowFromTray(); };

            _trayMenuAccounts = new ToolStripMenuItem("Switch Account");

            _trayMenuNewChat = new ToolStripMenuItem("💬  Message Unsaved Number...");
            _trayMenuNewChat.Click += delegate { ShowFromTray(); OpenUnsavedChatDialog(); };

            _trayMenuReload = new ToolStripMenuItem("Reload");
            _trayMenuReload.Click += delegate {
                WebView2 activeWv = GetActiveWebView();
                if (activeWv != null && activeWv.CoreWebView2 != null)
                {
                    activeWv.CoreWebView2.Reload();
                }
            };

            _trayMenuMuteSound = new ToolStripMenuItem("Mute Notification Sound");
            _trayMenuMuteSound.CheckOnClick = true;
            _trayMenuMuteSound.Checked = _settings.MuteNotificationSound;
            _trayMenuMuteSound.Click += delegate {
                _settings.MuteNotificationSound = _trayMenuMuteSound.Checked;
                _settings.Save();
                ApplyMuteNotificationSound();
                UpdateMuteButtonsUI();
            };

            _trayMenuPrivacyBlur = new ToolStripMenuItem("Privacy Blur Mode (Ctrl+Shift+B)");
            _trayMenuPrivacyBlur.CheckOnClick = true;
            _trayMenuPrivacyBlur.Checked = _settings.PrivacyBlur;
            _trayMenuPrivacyBlur.Click += delegate {
                _settings.PrivacyBlur = _trayMenuPrivacyBlur.Checked;
                _settings.Save();
                ApplyPrivacyBlur();
                UpdatePrivacyBlurButtonsUI();
            };

            _trayMenuStartWithWindows = new ToolStripMenuItem("Start with Windows");
            _trayMenuStartWithWindows.CheckOnClick = true;
            _trayMenuStartWithWindows.Checked = IsStartWithWindowsEnabled();
            _trayMenuStartWithWindows.Click += delegate {
                ToggleStartWithWindows(_trayMenuStartWithWindows.Checked);
            };

            _trayMenuLowMemory = new ToolStripMenuItem("Automatic Low-Memory Mode");
            _trayMenuLowMemory.CheckOnClick = true;
            _trayMenuLowMemory.Checked = _settings.LowMemoryMode;
            _trayMenuLowMemory.Click += delegate {
                _settings.LowMemoryMode = _trayMenuLowMemory.Checked;
                _settings.Save();
            };

            _trayMenuProtocolHandler = new ToolStripMenuItem("Handle whatsapp:// Links");
            _trayMenuProtocolHandler.CheckOnClick = true;
            _trayMenuProtocolHandler.Checked = IsProtocolHandlerRegistered();
            _trayMenuProtocolHandler.Click += delegate {
                ToggleProtocolHandler(_trayMenuProtocolHandler.Checked);
            };

            _trayMenuQuit = new ToolStripMenuItem("Quit WhatsLite");
            _trayMenuQuit.Click += delegate { ExitApplication(); };

            _trayMenu.Items.Add(_trayMenuOpen);
            _trayMenu.Items.Add(_trayMenuAccounts);
            _trayMenu.Items.Add(_trayMenuNewChat);
            _trayMenu.Items.Add(_trayMenuReload);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_trayMenuMuteSound);
            _trayMenu.Items.Add(_trayMenuPrivacyBlur);
            _trayMenu.Items.Add(_trayMenuStartWithWindows);
            _trayMenu.Items.Add(_trayMenuLowMemory);
            _trayMenu.Items.Add(_trayMenuProtocolHandler);
            _trayMenu.Items.Add(new ToolStripSeparator());
            _trayMenu.Items.Add(_trayMenuQuit);

            // 4. System Tray Icon
            _notifyIcon = new NotifyIcon();
            _notifyIcon.Text = AppTitle;
            _notifyIcon.Icon = _baseIcon;
            _notifyIcon.ContextMenuStrip = _trayMenu;
            _notifyIcon.Visible = true; // Always visible in system tray until manually closed
            _notifyIcon.MouseClick += NotifyIcon_MouseClick;
            _notifyIcon.DoubleClick += delegate { ShowFromTray(); };

            // Form Events
            this.FormClosing += MainForm_FormClosing;
            this.Activated += MainForm_Activated;
            this.Resize += MainForm_Resize;
            this.LocationChanged += MainForm_LocationChanged;

            // Network change detection for instant offline/online switching
            System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += delegate(object s, System.Net.NetworkInformation.NetworkAvailabilityEventArgs ne) {
                try
                {
                    this.BeginInvoke(new Action(delegate {
                        WebView2 activeWv = GetActiveWebView();
                        if (activeWv != null && activeWv.CoreWebView2 != null)
                        {
                            if (!ne.IsAvailable)
                            {
                                activeWv.CoreWebView2.NavigateToString(GetOfflineHtml());
                            }
                            else
                            {
                                activeWv.CoreWebView2.Navigate(WhatsAppUrl);
                            }
                        }
                    }));
                }
                catch {}
            };

            this.ResumeLayout(false);
            this.PerformLayout();

            // Apply theme as per Windows color mode (Light/Dark)
            ApplyThemeBasedOnWindowsSettings();

            // Populate Accounts menu and launch active account
            RefreshAccountsMenu();
            InitializeActiveAccount();

            // Synchronize mute/unmute & privacy blur buttons across header and tray menu
            UpdateMuteButtonsUI();
            UpdatePrivacyBlurButtonsUI();
        }

        private void InitializeActiveAccount()
        {
            AccountInfo activeAcc = _accountManager.GetActiveAccount();
            if (activeAcc != null)
            {
                GetOrCreateWebView(activeAcc);
                UpdateWindowTitle();
            }
        }

        private WebView2 GetOrCreateWebView(AccountInfo acc)
        {
            if (_accountWebViews.ContainsKey(acc.Id))
            {
                return _accountWebViews[acc.Id];
            }

            WebView2 wv = new WebView2();
            bool isDark = ThemeHelper.IsWindowsDarkTheme();
            wv.DefaultBackgroundColor = isDark ? Color.FromArgb(17, 27, 33) : Color.FromArgb(240, 242, 245);
            wv.Dock = DockStyle.Fill;
            bool isActive = (acc.Id == _accountManager.ActiveAccountId);
            wv.Visible = isActive;
            _webContainer.Controls.Add(wv);
            if (isActive) wv.BringToFront();

            _accountWebViews[acc.Id] = wv;
            InitializeWebViewForAccount(acc, wv);
            return wv;
        }

        private async void InitializeWebViewForAccount(AccountInfo acc, WebView2 wv)
        {
            try
            {
                string dataFolder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "WhatsLite",
                    acc.Folder
                );
                if (!Directory.Exists(dataFolder)) Directory.CreateDirectory(dataFolder);

                string arguments = string.Join(" ", new string[] {
                    "--disable-features=Translate,OptimizationHints,MediaRouter,DialMediaRouteProvider,CalculateNativeWinOcclusion",
                    "--enable-features=MemorySaverMode,FluentOverlayScrollbars,ParallelDownloading,WebRtcHideLocalIpsWithMdns",
                    "--renderer-process-limit=3",
                    "--disable-background-networking=false",
                    "--enable-gpu-rasterization",
                    "--enable-zero-copy"
                });

                CoreWebView2EnvironmentOptions options = new CoreWebView2EnvironmentOptions();
                options.AdditionalBrowserArguments = arguments;

                CoreWebView2Environment env = await CoreWebView2Environment.CreateAsync(null, dataFolder, options);
                await wv.EnsureCoreWebView2Async(env);

                ConfigureWebViewSettings(acc, wv);

                if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                {
                    wv.CoreWebView2.NavigateToString(GetOfflineHtml());
                }
                else
                {
                    string initialTarget = WhatsAppUrl;
                    if (acc.Id == _accountManager.ActiveAccountId && !string.IsNullOrEmpty(_pendingProtocolUrl))
                    {
                        initialTarget = _pendingProtocolUrl;
                        _pendingProtocolUrl = null;
                    }
                    wv.CoreWebView2.Navigate(initialTarget);
                    if (acc.Id == _accountManager.ActiveAccountId)
                    {
                        ConsumePendingProtocolUri();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to load WhatsApp for " + acc.Name + ":\n" + ex.Message, "WhatsLite Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ConfigureWebViewSettings(AccountInfo acc, WebView2 wv)
        {
            CoreWebView2 core = wv.CoreWebView2;
            if (core == null) return;

            bool isActive = (acc.Id == _accountManager.ActiveAccountId);

            core.Settings.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36 Edg/130.0.0.0";
            core.Settings.AreDevToolsEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = true;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreBrowserAcceleratorKeysEnabled = true;
            core.Settings.IsBuiltInErrorPageEnabled = false;

            // Mute inactive account immediately to suppress background sounds, or active account if muted by user
            core.IsMuted = !isActive || _settings.MuteNotificationSound;

            // Permissions handling
            core.PermissionRequested += delegate(object sender, CoreWebView2PermissionRequestedEventArgs e) {
                WebView_PermissionRequested(acc, e);
            };

            // Clean context menu
            core.ContextMenuRequested += WebView_ContextMenuRequested;

            // External links
            core.NewWindowRequested += WebView_NewWindowRequested;
            core.NavigationStarting += WebView_NavigationStarting;

            // Navigation error -> show custom offline page
            core.NavigationCompleted += delegate(object sender, CoreWebView2NavigationCompletedEventArgs e) {
                if (!e.IsSuccess && e.WebErrorStatus != CoreWebView2WebErrorStatus.OperationCanceled)
                {
                    core.NavigateToString(GetOfflineHtml());
                }
            };

            // Document title change (Unread counter)
            core.DocumentTitleChanged += delegate(object sender, object e) {
                if (acc.Id == _accountManager.ActiveAccountId)
                {
                    string docTitle = core.DocumentTitle ?? "";
                    UpdateUnreadCountFromTitle(docTitle);
                }
            };

            // Notification clicks & Auth status
            core.WebMessageReceived += delegate(object sender, CoreWebView2WebMessageReceivedEventArgs e) {
                try
                {
                    string raw = e.TryGetWebMessageAsString();
                    if (string.IsNullOrEmpty(raw)) return;

                    if (raw.Contains("notification_click"))
                    {
                        if (acc.Id == _accountManager.ActiveAccountId)
                        {
                            ShowFromTray();
                        }
                    }
                    else if (raw.Contains("toggle_blur"))
                    {
                        this.BeginInvoke(new Action(delegate {
                            TogglePrivacyBlur();
                        }));
                    }
                    else if (raw.Contains("open_new_chat"))
                    {
                        this.BeginInvoke(new Action(delegate {
                            OpenUnsavedChatDialog();
                        }));
                    }
                    else if (raw.Contains("unsaved_chat_fallback"))
                    {
                        Match mUrl = Regex.Match(raw, "\"url\"\\s*:\\s*\"([^\"]+)\"");
                        if (mUrl.Success)
                        {
                            string fbUrl = mUrl.Groups[1].Value;
                            this.BeginInvoke(new Action(delegate {
                                if (System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                                {
                                    core.Navigate(fbUrl);
                                }
                                else
                                {
                                    core.NavigateToString(GetOfflineHtml());
                                }
                            }));
                        }
                    }
                    else if (raw.Contains("reload_request"))
                    {
                        if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                        {
                            core.NavigateToString(GetOfflineHtml());
                        }
                        else
                        {
                            core.Navigate(WhatsAppUrl);
                        }
                    }
                    else if (raw.Contains("network_offline"))
                    {
                        core.NavigateToString(GetOfflineHtml());
                    }
                    else if (raw.Contains("auth_status"))
                    {
                        Match mStatus = Regex.Match(raw, "\"status\"\\s*:\\s*\"([^\"]+)\"");
                        if (mStatus.Success)
                        {
                            string status = mStatus.Groups[1].Value;
                            if (status == "logged_out")
                            {
                                if (!acc.IsLoggedIn || acc.Name.Equals("No Account Logged In", StringComparison.OrdinalIgnoreCase))
                                {
                                    acc.IsLoggedIn = false;
                                    acc.Name = "No Account Logged In";
                                    _accountManager.Save();
                                    if (acc.Id == _accountManager.ActiveAccountId)
                                    {
                                        RefreshAccountsMenu();
                                        UpdateWindowTitle();
                                    }
                                }
                            }
                            else if (status == "logged_in")
                            {
                                bool wasNotLoggedIn = (!acc.IsLoggedIn || acc.Name.Equals("No Account Logged In", StringComparison.OrdinalIgnoreCase));
                                acc.IsLoggedIn = true;

                                if (wasNotLoggedIn)
                                {
                                    this.BeginInvoke(new Action(delegate {
                                        PromptNameOnLogin(acc);
                                    }));
                                }
                                else
                                {
                                    _accountManager.Save();
                                    if (acc.Id == _accountManager.ActiveAccountId)
                                    {
                                        RefreshAccountsMenu();
                                        UpdateWindowTitle();
                                    }
                                }
                            }
                        }
                    }
                }
                catch {}
            };

            // Injected script: Suppress notifications for inactive accounts, Privacy Blur CSS, keyboard shortcuts & login detector
            string blurCssJs = GetPrivacyBlurCss().Replace("\\", "\\\\").Replace("'", "\\'").Replace("\r", "").Replace("\n", " ");
            string initScript = @"
                (function() {
                    window.__whatslite_is_active = " + (isActive ? "true" : "false") + @";

                    // Privacy Blur CSS injector
                    function ensureBlurStyle() {
                        try {
                            if (!document.getElementById('whatslite-privacy-style')) {
                                var st = document.createElement('style');
                                st.id = 'whatslite-privacy-style';
                                st.textContent = '" + blurCssJs + @"';
                                (document.head || document.documentElement).appendChild(st);
                            }
                            if (" + (_settings.PrivacyBlur ? "true" : "false") + @") {
                                document.documentElement.classList.add('whatslite-blur');
                            }
                        } catch(e) {}
                    }
                    if (document.documentElement) {
                        ensureBlurStyle();
                    } else {
                        document.addEventListener('DOMContentLoaded', ensureBlurStyle);
                    }

                    // Global in-page shortcuts: Ctrl+Shift+B (Privacy Blur), Ctrl+N (New Chat)
                    document.addEventListener('keydown', function(e) {
                        try {
                            if (e.ctrlKey && e.shiftKey && (e.key === 'B' || e.key === 'b')) {
                                e.preventDefault();
                                if (window.chrome && window.chrome.webview) {
                                    window.chrome.webview.postMessage(JSON.stringify({ type: 'toggle_blur' }));
                                }
                            } else if (e.ctrlKey && !e.shiftKey && !e.altKey && (e.key === 'N' || e.key === 'n')) {
                                e.preventDefault();
                                if (window.chrome && window.chrome.webview) {
                                    window.chrome.webview.postMessage(JSON.stringify({ type: 'open_new_chat' }));
                                }
                            }
                        } catch(err) {}
                    }, true);

                    if (window.Notification) {
                        var OrigNotif = window.Notification;
                        window.Notification = function(title, options) {
                            if (window.__whatslite_is_active === false) {
                                return {
                                    addEventListener: function() {},
                                    removeEventListener: function() {},
                                    close: function() {}
                                };
                            }
                            var notif = new OrigNotif(title, options);
                            notif.addEventListener('click', function() {
                                window.focus();
                                try {
                                    if (window.chrome && window.chrome.webview) {
                                        window.chrome.webview.postMessage(JSON.stringify({ type: 'notification_click' }));
                                    }
                                } catch (e) {}
                            });
                            return notif;
                        };
                        window.Notification.permission = OrigNotif.permission;
                        window.Notification.requestPermission = OrigNotif.requestPermission;
                    }

                    // Login State Detector
                    var lastAuthStatus = 'unknown';
                    function checkAuth() {
                        try {
                            var hasQR = !!(document.querySelector('canvas') ||
                                           document.querySelector('div[data-ref]') ||
                                           document.querySelector('[data-testid=""qrcode""]') ||
                                           (document.body && document.body.innerText && document.body.innerText.indexOf('Scan to log in') !== -1));

                            var hasChats = !!(document.querySelector('#pane-side') ||
                                             document.querySelector('[data-testid=""chat-list""]') ||
                                             document.querySelector('[data-testid=""cell-frame-container""]') ||
                                             document.querySelector('div[role=""navigation""]'));

                            if (hasChats && !hasQR) {
                                if (lastAuthStatus !== 'logged_in') {
                                    lastAuthStatus = 'logged_in';
                                    if (window.chrome && window.chrome.webview) {
                                        window.chrome.webview.postMessage(JSON.stringify({ type: 'auth_status', status: 'logged_in' }));
                                    }
                                }
                            } else if (hasQR) {
                                if (lastAuthStatus !== 'logged_out') {
                                    lastAuthStatus = 'logged_out';
                                    if (window.chrome && window.chrome.webview) {
                                        window.chrome.webview.postMessage(JSON.stringify({ type: 'auth_status', status: 'logged_out' }));
                                    }
                                }
                            }
                        } catch(e) {}
                    }

                    setInterval(checkAuth, 1000);
                    setTimeout(checkAuth, 1500);
                    setTimeout(checkAuth, 3500);

                    // Detect when browser goes offline
                    window.addEventListener('offline', function() {
                        try {
                            if (window.chrome && window.chrome.webview) {
                                window.chrome.webview.postMessage(JSON.stringify({ type: 'network_offline' }));
                            }
                        } catch(e) {}
                    });
                })();
            ";
            core.AddScriptToExecuteOnDocumentCreatedAsync(initScript);
        }

        private void RefreshAccountsMenu()
        {
            _menuAccounts.DropDownItems.Clear();
            _trayMenuAccounts.DropDownItems.Clear();

            // Second Header: strictly "Switch Account" - no user name!
            _menuAccounts.Text = "Switch Account ▾";
            _trayMenuAccounts.Text = "Switch Account";

            // 1. List accounts for switching
            foreach (AccountInfo acc in _accountManager.Accounts)
            {
                AccountInfo target = acc;
                bool isActive = (target.Id == _accountManager.ActiveAccountId);

                // MenuStrip item
                ToolStripMenuItem item = new ToolStripMenuItem(target.Name);
                if (isActive)
                {
                    item.Checked = true;
                    item.Font = new Font(_mainMenu.Font, FontStyle.Bold);
                }
                item.Click += delegate { SwitchToAccount(target.Id); };
                _menuAccounts.DropDownItems.Add(item);

                // Tray Menu item
                ToolStripMenuItem trayItem = new ToolStripMenuItem(target.Name);
                if (isActive)
                {
                    trayItem.Checked = true;
                }
                trayItem.Click += delegate { SwitchToAccount(target.Id); ShowFromTray(); };
                _trayMenuAccounts.DropDownItems.Add(trayItem);
            }

            // Check if at least one account is logged in
            bool hasLoggedInAccount = false;
            foreach (AccountInfo a in _accountManager.Accounts)
            {
                if (a.IsLoggedIn && !a.Name.Equals("No Account Logged In", StringComparison.OrdinalIgnoreCase))
                {
                    hasLoggedInAccount = true;
                    break;
                }
            }

            _menuAccounts.DropDownItems.Add(new ToolStripSeparator());
            _trayMenuAccounts.DropDownItems.Add(new ToolStripSeparator());

            // 2. ➕ Add Account... (ONLY shown if at least one account is logged in!)
            if (hasLoggedInAccount)
            {
                ToolStripMenuItem itemAdd = new ToolStripMenuItem("➕  Add Account...");
                itemAdd.Click += delegate { PromptAddAccount(); };
                _menuAccounts.DropDownItems.Add(itemAdd);

                ToolStripMenuItem trayItemAdd = new ToolStripMenuItem("➕  Add Account...");
                trayItemAdd.Click += delegate { ShowFromTray(); PromptAddAccount(); };
                _trayMenuAccounts.DropDownItems.Add(trayItemAdd);
            }

            // 3. ✏️ Edit user name
            if (_accountManager.Accounts.Count == 1)
            {
                AccountInfo singleAcc = _accountManager.Accounts[0];
                ToolStripMenuItem itemEdit = new ToolStripMenuItem(string.Format("✏️  Edit User Name ('{0}')...", singleAcc.Name));
                itemEdit.Click += delegate { PromptRenameSpecificAccount(singleAcc); };
                _menuAccounts.DropDownItems.Add(itemEdit);

                ToolStripMenuItem trayItemEdit = new ToolStripMenuItem(string.Format("✏️  Edit User Name ('{0}')...", singleAcc.Name));
                trayItemEdit.Click += delegate { ShowFromTray(); PromptRenameSpecificAccount(singleAcc); };
                _trayMenuAccounts.DropDownItems.Add(trayItemEdit);
            }
            else
            {
                ToolStripMenuItem itemEditGroup = new ToolStripMenuItem("✏️  Edit User Name");
                ToolStripMenuItem trayItemEditGroup = new ToolStripMenuItem("✏️  Edit User Name");

                foreach (AccountInfo acc in _accountManager.Accounts)
                {
                    AccountInfo targetAcc = acc;
                    bool isAct = (targetAcc.Id == _accountManager.ActiveAccountId);
                    string label = string.Format("✏️  Edit '{0}'{1}...", targetAcc.Name, isAct ? " (Active)" : "");

                    ToolStripMenuItem subEdit = new ToolStripMenuItem(label);
                    subEdit.Click += delegate { PromptRenameSpecificAccount(targetAcc); };
                    itemEditGroup.DropDownItems.Add(subEdit);

                    ToolStripMenuItem traySubEdit = new ToolStripMenuItem(label);
                    traySubEdit.Click += delegate { ShowFromTray(); PromptRenameSpecificAccount(targetAcc); };
                    trayItemEditGroup.DropDownItems.Add(traySubEdit);
                }
                _menuAccounts.DropDownItems.Add(itemEditGroup);
                _trayMenuAccounts.DropDownItems.Add(trayItemEditGroup);
            }

            // 4. 🗑️ Delete Account (for single account as well as multiple accounts)
            if (_accountManager.Accounts.Count == 1)
            {
                AccountInfo singleAcc = _accountManager.Accounts[0];
                ToolStripMenuItem itemDelete = new ToolStripMenuItem(string.Format("🗑️  Delete Account ('{0}')...", singleAcc.Name));
                itemDelete.Click += delegate { PromptDeleteSpecificAccount(singleAcc); };
                _menuAccounts.DropDownItems.Add(itemDelete);

                ToolStripMenuItem trayItemDelete = new ToolStripMenuItem(string.Format("🗑️  Delete Account ('{0}')...", singleAcc.Name));
                trayItemDelete.Click += delegate { ShowFromTray(); PromptDeleteSpecificAccount(singleAcc); };
                _trayMenuAccounts.DropDownItems.Add(trayItemDelete);
            }
            else
            {
                ToolStripMenuItem itemDeleteGroup = new ToolStripMenuItem("🗑️  Delete Account");
                ToolStripMenuItem trayItemDeleteGroup = new ToolStripMenuItem("🗑️  Delete Account");

                foreach (AccountInfo acc in _accountManager.Accounts)
                {
                    AccountInfo targetAcc = acc;
                    bool isAct = (targetAcc.Id == _accountManager.ActiveAccountId);
                    string label = string.Format("🗑️  Delete '{0}'{1}...", targetAcc.Name, isAct ? " (Active)" : "");

                    ToolStripMenuItem subDelete = new ToolStripMenuItem(label);
                    subDelete.Click += delegate { PromptDeleteSpecificAccount(targetAcc); };
                    itemDeleteGroup.DropDownItems.Add(subDelete);

                    ToolStripMenuItem traySubDelete = new ToolStripMenuItem(label);
                    traySubDelete.Click += delegate { ShowFromTray(); PromptDeleteSpecificAccount(targetAcc); };
                    trayItemDeleteGroup.DropDownItems.Add(traySubDelete);
                }
                _menuAccounts.DropDownItems.Add(itemDeleteGroup);
                _trayMenuAccounts.DropDownItems.Add(trayItemDeleteGroup);
            }

            // 5. About App section (positioned below all user names and Delete Account button)
            _menuAccounts.DropDownItems.Add(new ToolStripSeparator());
            _trayMenuAccounts.DropDownItems.Add(new ToolStripSeparator());

            ToolStripMenuItem itemAbout = new ToolStripMenuItem("ℹ️   About WhatsLite...");
            itemAbout.Click += delegate { ShowAboutDialog(); };
            _menuAccounts.DropDownItems.Add(itemAbout);

            ToolStripMenuItem trayItemAbout = new ToolStripMenuItem("ℹ️   About WhatsLite...");
            trayItemAbout.Click += delegate { ShowFromTray(); ShowAboutDialog(); };
            _trayMenuAccounts.DropDownItems.Add(trayItemAbout);
        }

        private void ShowAboutDialog()
        {
            using (AboutForm dlg = new AboutForm(_baseBitmap, _settings, delegate { ExitApplication(); }))
            {
                dlg.ShowDialog(this);
            }
        }

        private string GetOfflineHtml()
        {
            return @"<!DOCTYPE html>
<html>
<head>
    <meta charset=""utf-8"" />
    <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"" />
    <title>Not Connected to the Internet</title>
    <style>
        * { box-sizing: border-box; margin: 0; padding: 0; user-select: none; }
        body {
            background-color: #111b21;
            background-image: radial-gradient(circle at 50% 35%, #182a32 0%, #111b21 72%);
            color: #e9edef;
            font-family: 'Segoe UI', -apple-system, BlinkMacSystemFont, Roboto, Helvetica, Arial, sans-serif;
            display: flex;
            align-items: center;
            justify-content: center;
            min-height: 100vh;
            margin: 0;
            overflow: hidden;
        }
        .container {
            text-align: center;
            padding: 40px 30px;
            max-width: 520px;
            animation: fadeIn 0.4s ease-out;
        }
        @keyframes fadeIn {
            from { opacity: 0; transform: translateY(10px); }
            to { opacity: 1; transform: translateY(0); }
        }
        .icon-wrapper {
            position: relative;
            width: 100px;
            height: 100px;
            margin: 0 auto 28px;
            display: flex;
            align-items: center;
            justify-content: center;
            background: rgba(32, 44, 51, 0.85);
            border: 2px solid #2a3942;
            border-radius: 50%;
            box-shadow: 0 8px 24px rgba(0, 0, 0, 0.4), 0 0 20px rgba(0, 168, 132, 0.15);
        }
        .icon-wifi {
            width: 52px;
            height: 52px;
            fill: #00a884;
        }
        .icon-badge {
            position: absolute;
            bottom: -2px;
            right: -2px;
            width: 32px;
            height: 32px;
            background: #ea4335;
            border: 3px solid #111b21;
            border-radius: 50%;
            display: flex;
            align-items: center;
            justify-content: center;
            color: #fff;
            font-size: 16px;
            font-weight: bold;
        }
        h1 {
            font-size: 23px;
            font-weight: 600;
            color: #e9edef;
            margin-bottom: 12px;
            letter-spacing: -0.2px;
        }
        p {
            font-size: 15px;
            color: #8696a0;
            line-height: 1.5;
            margin-bottom: 30px;
        }
        .btn-reload {
            display: inline-flex;
            align-items: center;
            justify-content: center;
            gap: 10px;
            background-color: #00a884;
            color: #ffffff;
            font-size: 15px;
            font-weight: 600;
            font-family: inherit;
            padding: 12px 32px;
            border: none;
            border-radius: 24px;
            cursor: pointer;
            outline: none;
            transition: all 0.2s ease;
            box-shadow: 0 4px 14px rgba(0, 168, 132, 0.35);
        }
        .btn-reload:hover {
            background-color: #02906f;
            transform: translateY(-1px);
            box-shadow: 0 6px 18px rgba(0, 168, 132, 0.45);
        }
        .btn-reload:active {
            background-color: #02785d;
            transform: translateY(1px);
            box-shadow: 0 2px 8px rgba(0, 168, 132, 0.3);
        }
        .btn-reload svg {
            width: 18px;
            height: 18px;
            fill: currentColor;
            transition: transform 0.4s ease;
        }
        .btn-reload:hover svg {
            transform: rotate(180deg);
        }
        .footer-note {
            margin-top: 24px;
            font-size: 12px;
            color: #667781;
        }
    </style>
</head>
<body>
    <div class=""container"">
        <div class=""icon-wrapper"">
            <svg class=""icon-wifi"" viewBox=""0 0 24 24"">
                <path d=""M12 4C7.31 4 3.07 5.9 0 8.98L12 21 24 8.98A16.88 16.88 0 0 0 12 4z"" opacity=""0.25""/>
                <path d=""M12 10c-3.03 0-5.78 1.23-7.76 3.22L12 21l7.76-7.78C17.78 11.23 15.03 10 12 10z"" opacity=""0.5""/>
                <circle cx=""12"" cy=""18"" r=""2""/>
            </svg>
            <div class=""icon-badge"">!</div>
        </div>
        <h1>Not Connected to the Internet</h1>
        <p>Click Reload when you Have Active Internet</p>
        <button id=""btnReload"" class=""btn-reload"" onclick=""doReload()"">
            <svg viewBox=""0 0 24 24"">
                <path d=""M17.65 6.35C16.2 4.9 14.21 4 12 4c-4.42 0-7.99 3.58-7.99 8s3.57 8 7.99 8c3.73 0 6.84-2.55 7.73-6h-2.08c-.82 2.33-3.04 4-5.65 4-3.31 0-6-2.69-6-6s2.69-6 6-6c1.66 0 3.14.69 4.22 1.78L13 11h7V4l-2.35 2.35z""/>
            </svg>
            <span>Reload</span>
        </button>
        <div class=""footer-note"">WhatsLite Desktop &bull; Automatically checks connection</div>
    </div>
    <script>
        function doReload() {
            var btn = document.getElementById('btnReload');
            if (btn) {
                btn.innerHTML = 'Reconnecting...';
                btn.style.opacity = '0.7';
                btn.disabled = true;
            }
            try {
                if (window.chrome && window.chrome.webview) {
                    window.chrome.webview.postMessage(JSON.stringify({ type: 'reload_request' }));
                    return;
                }
            } catch(e) {}
            window.location.href = 'https://web.whatsapp.com';
        }

        window.addEventListener('online', function() {
            doReload();
        });
    </script>
</body>
</html>";
        }

        public void SwitchToAccount(string accountId)
        {
            if (accountId == _accountManager.ActiveAccountId && _accountWebViews.ContainsKey(accountId))
            {
                return;
            }

            // 1. Deactivate current account: Mute sound, disable notifications
            AccountInfo oldAcc = _accountManager.GetActiveAccount();
            if (oldAcc != null && oldAcc.Id != accountId && _accountWebViews.ContainsKey(oldAcc.Id))
            {
                WebView2 oldWv = _accountWebViews[oldAcc.Id];
                oldWv.Visible = false;
                if (oldWv.CoreWebView2 != null)
                {
                    oldWv.CoreWebView2.IsMuted = true;
                    oldWv.CoreWebView2.ExecuteScriptAsync("window.__whatslite_is_active = false;");
                }
            }

            // 2. Set new active account
            _accountManager.ActiveAccountId = accountId;
            _accountManager.Save();

            // 3. Activate new account: Unmute, enable notifications, show single window
            AccountInfo newAcc = _accountManager.GetActiveAccount();
            if (newAcc != null)
            {
                WebView2 newWv = GetOrCreateWebView(newAcc);
                newWv.Visible = true;
                newWv.BringToFront();

                if (newWv.CoreWebView2 != null)
                {
                    newWv.CoreWebView2.IsMuted = _settings.MuteNotificationSound;
                    newWv.CoreWebView2.ExecuteScriptAsync("window.__whatslite_is_active = true;");
                    UpdateUnreadCountFromTitle(newWv.CoreWebView2.DocumentTitle ?? "");
                }
            }

            RefreshAccountsMenu();
            UpdateWindowTitle();
        }

        private void PromptAddAccount()
        {
            // If an unlogged account already exists, switch to it instead of making duplicates
            foreach (AccountInfo a in _accountManager.Accounts)
            {
                if (!a.IsLoggedIn || a.Name.Equals("No Account Logged In", StringComparison.OrdinalIgnoreCase))
                {
                    SwitchToAccount(a.Id);
                    return;
                }
            }

            AccountInfo newAcc = _accountManager.AddAccount();
            SwitchToAccount(newAcc.Id);
        }

        private void PromptNameOnLogin(AccountInfo acc)
        {
            if (acc == null) return;

            ShowFromTray();
            this.Activate();

            using (AccountNameDialog dlg = new AccountNameDialog(
                "WhatsApp Logged In",
                "WhatsApp linked successfully!\nPlease enter a name for this account:",
                ""))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    string chosen = dlg.AccountName.Trim();
                    if (!string.IsNullOrEmpty(chosen))
                    {
                        acc.Name = chosen;
                    }
                    else
                    {
                        acc.Name = "Account " + (_accountManager.Accounts.IndexOf(acc) + 1);
                    }
                }
                else
                {
                    if (acc.Name.Equals("No Account Logged In", StringComparison.OrdinalIgnoreCase))
                    {
                        acc.Name = "Account " + (_accountManager.Accounts.IndexOf(acc) + 1);
                    }
                }

                acc.IsLoggedIn = true;
                _accountManager.Save();
                RefreshAccountsMenu();
                UpdateWindowTitle();
            }
        }

        private void PromptRenameSpecificAccount(AccountInfo targetAcc)
        {
            if (targetAcc == null) return;

            using (AccountNameDialog dlg = new AccountNameDialog(
                "Edit User Name",
                string.Format("Enter new user name for '{0}':", targetAcc.Name),
                targetAcc.Name))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    string newName = dlg.AccountName;
                    if (!string.IsNullOrEmpty(newName))
                    {
                        _accountManager.RenameAccount(targetAcc.Id, newName);
                        RefreshAccountsMenu();
                        UpdateWindowTitle();
                    }
                }
            }
        }

        private async void PromptDeleteSpecificAccount(AccountInfo targetAcc)
        {
            if (targetAcc == null) return;

            DialogResult dr = MessageBox.Show(
                string.Format("Are you sure you want to delete account '{0}'?\n\nThis will log you out and completely clear its session data on this PC.", targetAcc.Name),
                "Delete Account",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning
            );

            if (dr == DialogResult.Yes)
            {
                string removeId = targetAcc.Id;
                bool wasActive = (removeId == _accountManager.ActiveAccountId);

                if (_accountManager.Accounts.Count > 1)
                {
                    if (_accountWebViews.ContainsKey(removeId))
                    {
                        WebView2 wv = _accountWebViews[removeId];
                        _accountWebViews.Remove(removeId);
                        _webContainer.Controls.Remove(wv);
                        wv.Dispose();
                    }

                    _accountManager.RemoveAccount(removeId);

                    if (wasActive)
                    {
                        AccountInfo nextAcc = _accountManager.GetActiveAccount();
                        if (nextAcc != null)
                        {
                            SwitchToAccount(nextAcc.Id);
                        }
                    }
                    else
                    {
                        RefreshAccountsMenu();
                        UpdateWindowTitle();
                    }
                }
                else
                {
                    // Single remaining account: clear browsing data and reset to fresh logged-out state
                    _accountManager.ResetAccountToLoggedOut(removeId);

                    if (_accountWebViews.ContainsKey(removeId))
                    {
                        WebView2 wv = _accountWebViews[removeId];
                        if (wv.CoreWebView2 != null)
                        {
                            try
                            {
                                await wv.CoreWebView2.Profile.ClearBrowsingDataAsync();
                            }
                            catch {}

                            if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                            {
                                wv.CoreWebView2.NavigateToString(GetOfflineHtml());
                            }
                            else
                            {
                                wv.CoreWebView2.Navigate(WhatsAppUrl);
                            }
                        }
                    }

                    RefreshAccountsMenu();
                    UpdateWindowTitle();
                }
            }
        }

        private WebView2 GetActiveWebView()
        {
            AccountInfo acc = _accountManager.GetActiveAccount();
            if (acc != null && _accountWebViews.ContainsKey(acc.Id))
            {
                return _accountWebViews[acc.Id];
            }
            return null;
        }

        private void WebView_PermissionRequested(AccountInfo acc, CoreWebView2PermissionRequestedEventArgs e)
        {
            try
            {
                Uri uri = new Uri(e.Uri);
                bool isWhatsApp = uri.Host.EndsWith("whatsapp.com", StringComparison.OrdinalIgnoreCase) ||
                                  uri.Host.EndsWith("whatsapp.net", StringComparison.OrdinalIgnoreCase);

                if (isWhatsApp)
                {
                    // NOTIFICATION RULE: Only active account gets notification permission granted!
                    if (e.PermissionKind == CoreWebView2PermissionKind.Notifications)
                    {
                        if (acc.Id == _accountManager.ActiveAccountId)
                        {
                            e.State = CoreWebView2PermissionState.Allow;
                            e.Handled = true;
                            return;
                        }
                        else
                        {
                            e.State = CoreWebView2PermissionState.Deny;
                            e.Handled = true;
                            return;
                        }
                    }

                    if (e.PermissionKind == CoreWebView2PermissionKind.Microphone ||
                        e.PermissionKind == CoreWebView2PermissionKind.Camera ||
                        e.PermissionKind == CoreWebView2PermissionKind.ClipboardRead ||
                        e.PermissionKind == CoreWebView2PermissionKind.FileReadWrite)
                    {
                        e.State = CoreWebView2PermissionState.Allow;
                        e.Handled = true;
                        return;
                    }
                }

                e.State = CoreWebView2PermissionState.Deny;
                e.Handled = true;
            }
            catch
            {
                e.State = CoreWebView2PermissionState.Deny;
                e.Handled = true;
            }
        }

        private void WebView_ContextMenuRequested(object sender, CoreWebView2ContextMenuRequestedEventArgs e)
        {
            IList<CoreWebView2ContextMenuItem> items = e.MenuItems;
            for (int i = items.Count - 1; i >= 0; i--)
            {
                CoreWebView2ContextMenuItem item = items[i];
                string name = (item.Name ?? "").ToLowerInvariant();
                string label = (item.Label ?? "").ToLowerInvariant();

                bool isBrowserEntry =
                    name.Contains("back") || label.Contains("back") ||
                    name.Contains("forward") || label.Contains("forward") ||
                    name.Contains("reload") || name.Contains("refresh") || label.Contains("reload") ||
                    name.Contains("saveas") || name.Contains("saveimage") || name.Contains("savelink") ||
                    name.Contains("print") || label.Contains("print") ||
                    name.Contains("share") || label.Contains("share") ||
                    name.Contains("openlink") || name.Contains("openimage") ||
                    name.Contains("inspect") || label.Contains("inspect") ||
                    name.Contains("websearch") || label.Contains("bing") || label.Contains("google") ||
                    name.Contains("viewsource");

                if (isBrowserEntry)
                {
                    items.RemoveAt(i);
                }
            }

            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Kind == CoreWebView2ContextMenuItemKind.Separator)
                {
                    if (i == 0 || i == items.Count - 1 || items[i - 1].Kind == CoreWebView2ContextMenuItemKind.Separator)
                    {
                        items.RemoveAt(i);
                    }
                }
            }

            if (items.Count == 0)
            {
                e.Handled = true;
            }
        }

        private void WebView_NewWindowRequested(object sender, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            if (!string.IsNullOrEmpty(e.Uri))
            {
                string internalUrl = TryConvertToInternalWhatsAppUrl(e.Uri);
                if (!string.IsNullOrEmpty(internalUrl))
                {
                    NavigateActiveToUrl(internalUrl);
                    return;
                }
                OpenExternalLink(e.Uri);
            }
        }

        private void WebView_NavigationStarting(object sender, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!string.IsNullOrEmpty(e.Uri) && e.Uri.StartsWith("whatsapp://", StringComparison.OrdinalIgnoreCase))
            {
                e.Cancel = true;
                string translated = TranslateWhatsAppUri(e.Uri);
                CoreWebView2 core = sender as CoreWebView2;
                if (core != null && !string.IsNullOrEmpty(translated))
                {
                    core.Navigate(translated);
                }
                return;
            }

            if (!string.IsNullOrEmpty(e.Uri) && (e.Uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || e.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                {
                    e.Cancel = true;
                    CoreWebView2 core = sender as CoreWebView2;
                    if (core != null)
                    {
                        core.NavigateToString(GetOfflineHtml());
                    }
                    return;
                }
            }

            if (e.IsUserInitiated && !string.IsNullOrEmpty(e.Uri))
            {
                string internalUrl = TryConvertToInternalWhatsAppUrl(e.Uri);
                if (!string.IsNullOrEmpty(internalUrl))
                {
                    e.Cancel = true;
                    CoreWebView2 core = sender as CoreWebView2;
                    if (core != null) core.Navigate(internalUrl);
                    return;
                }

                Uri uri;
                if (Uri.TryCreate(e.Uri, UriKind.Absolute, out uri))
                {
                    if (!uri.Host.EndsWith("whatsapp.com", StringComparison.OrdinalIgnoreCase) &&
                        !uri.Host.EndsWith("whatsapp.net", StringComparison.OrdinalIgnoreCase))
                    {
                        e.Cancel = true;
                        OpenExternalLink(e.Uri);
                    }
                }
            }
        }

        private void OpenExternalLink(string url)
        {
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch {}
        }

        private void UpdateUnreadCountFromTitle(string title)
        {
            int count = 0;
            Match m = Regex.Match(title, @"^\((\d+)\)");
            if (m.Success)
            {
                int.TryParse(m.Groups[1].Value, out count);
            }

            bool isNewMessage = (count > _currentUnreadCount);
            _currentUnreadCount = count;

            UpdateWindowTitle();

            // System tray icon badge
            UpdateTrayIcon(count);

            // Number badge on taskbar
            TaskbarHelper.SetOverlayBadge(this.Handle, count);

            // Taskbar button flashes when new message arrives on active account while in background
            if (isNewMessage)
            {
                bool isBackground = (!this.Visible || this.WindowState == FormWindowState.Minimized || GetForegroundWindow() != this.Handle);
                if (isBackground)
                {
                    TaskbarHelper.FlashWindow(this.Handle);
                }
            }
        }

        private void UpdateWindowTitle()
        {
            if (_currentUnreadCount > 0)
            {
                this.Text = string.Format("({0}) {1}", _currentUnreadCount, AppTitle);
                _notifyIcon.Text = string.Format("({0}) {1}", _currentUnreadCount, AppTitle);
            }
            else
            {
                this.Text = AppTitle;
                _notifyIcon.Text = AppTitle;
            }
        }

        private void UpdateTrayIcon(int count)
        {
            try
            {
                if (count <= 0)
                {
                    _notifyIcon.Icon = _baseIcon;
                }
                else
                {
                    Icon newIcon = TrayBadgeHelper.CreateTrayIconWithBadge(_baseBitmap, _baseIcon, count);
                    if (newIcon != null)
                    {
                        _notifyIcon.Icon = newIcon;
                        if (_currentTrayIcon != null && _currentTrayIcon != _baseIcon)
                        {
                            _currentTrayIcon.Dispose();
                        }
                        _currentTrayIcon = newIcon;
                    }
                }
            }
            catch {}
        }

        private void NotifyIcon_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (!this.Visible || this.WindowState == FormWindowState.Minimized || GetForegroundWindow() != this.Handle)
                {
                    ShowFromTray();
                }
                else
                {
                    HideToTray();
                }
            }
        }

        public void ShowFromTray()
        {
            if (!this.Visible)
            {
                this.Show();
            }

            if (this.WindowState == FormWindowState.Minimized)
            {
                this.WindowState = _settings.IsMaximized ? FormWindowState.Maximized : FormWindowState.Normal;
            }

            this.ShowInTaskbar = true;

            IntPtr hWnd = this.Handle;
            ShowWindowAsync(hWnd, SW_RESTORE);

            try
            {
                IntPtr fgWnd = GetForegroundWindow();
                uint fgThread = GetWindowThreadProcessId(fgWnd, IntPtr.Zero);
                uint curThread = GetCurrentThreadId();

                if (fgThread != curThread && fgThread != 0)
                {
                    AttachThreadInput(curThread, fgThread, true);
                    SetForegroundWindow(hWnd);
                    BringWindowToTop(hWnd);
                    AttachThreadInput(curThread, fgThread, false);
                }
                else
                {
                    SetForegroundWindow(hWnd);
                    BringWindowToTop(hWnd);
                }
            }
            catch
            {
                SetForegroundWindow(hWnd);
            }

            this.Activate();
            this.BringToFront();

            TaskbarHelper.StopFlashing(this.Handle);
        }

        public void HideToTray()
        {
            SaveCurrentBounds();
            this.Hide();
            this.ShowInTaskbar = false;
            _notifyIcon.Visible = true;

            if (_settings.LowMemoryMode)
            {
                Task.Factory.StartNew(delegate {
                    System.Threading.Thread.Sleep(500);
                    MemoryOptimizer.TrimMemory();
                });
            }
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!_isQuitting && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }

            Instance = null;
            SaveCurrentBounds();
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
        }

        private void MainForm_Activated(object sender, EventArgs e)
        {
            TaskbarHelper.StopFlashing(this.Handle);
        }

        private void MainForm_Resize(object sender, EventArgs e)
        {
            if (this.WindowState == FormWindowState.Normal)
            {
                _settings.IsMaximized = false;
                _settings.Width = this.Width;
                _settings.Height = this.Height;
            }
            else if (this.WindowState == FormWindowState.Maximized)
            {
                _settings.IsMaximized = true;
            }
        }

        private void MainForm_LocationChanged(object sender, EventArgs e)
        {
            if (this.WindowState == FormWindowState.Normal)
            {
                _settings.X = this.Left;
                _settings.Y = this.Top;
            }
        }

        private void SaveCurrentBounds()
        {
            if (this.WindowState == FormWindowState.Normal)
            {
                _settings.X = this.Left;
                _settings.Y = this.Top;
                _settings.Width = this.Width;
                _settings.Height = this.Height;
                _settings.IsMaximized = false;
            }
            else if (this.WindowState == FormWindowState.Maximized)
            {
                _settings.X = this.RestoreBounds.Left;
                _settings.Y = this.RestoreBounds.Top;
                _settings.Width = this.RestoreBounds.Width;
                _settings.Height = this.RestoreBounds.Height;
                _settings.IsMaximized = true;
            }
            _settings.Save();
        }

        private void ApplyWindowSettings()
        {
            Rectangle savedRect = new Rectangle(_settings.X, _settings.Y, _settings.Width, _settings.Height);
            bool isVisibleOnAnyScreen = false;
            foreach (Screen s in Screen.AllScreens)
            {
                if (s.WorkingArea.IntersectsWith(savedRect))
                {
                    isVisibleOnAnyScreen = true;
                    break;
                }
            }

            if (isVisibleOnAnyScreen && _settings.Width >= 1280)
            {
                this.Bounds = savedRect;
            }
            else
            {
                Rectangle wa = Screen.PrimaryScreen.WorkingArea;
                int targetW = Math.Min(1320, Math.Max(1000, (int)(wa.Width * 0.88)));
                int targetH = Math.Min(780, Math.Max(650, (int)(wa.Height * 0.94)));
                this.Size = new Size(targetW, targetH);
                this.Location = new Point(wa.X + (wa.Width - targetW) / 2, wa.Y + (wa.Height - targetH) / 2);
            }

            if (_settings.IsMaximized)
            {
                this.WindowState = FormWindowState.Maximized;
            }
        }

        protected override void SetVisibleCore(bool value)
        {
            if (_startHidden && !_hasShown)
            {
                value = false;
                if (!this.IsHandleCreated) CreateHandle();
            }
            base.SetVisibleCore(value);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _hasShown = true;
            if (_startHidden)
            {
                HideToTray();
                _startHidden = false;
            }

            // Silent background update check via GitHub Releases (at most once every 6 hours)
            try
            {
                DateTime lastCheck = new DateTime(_settings.LastUpdateCheckTicks, DateTimeKind.Utc);
                if (_settings.LastUpdateCheckTicks == 0 || (DateTime.UtcNow - lastCheck).TotalHours >= 6)
                {
                    System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                        System.Threading.Thread.Sleep(4000);
                        CheckForUpdatesAsync(false);
                    });
                }
            }
            catch {}
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.Shift | Keys.B))
            {
                TogglePrivacyBlur();
                return true;
            }
            if (keyData == (Keys.Control | Keys.N))
            {
                OpenUnsavedChatDialog();
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyThemeBasedOnWindowsSettings();
        }

        protected override void WndProc(ref Message m)
        {
            const int WM_SETTINGCHANGE = 0x001A;
            const int WM_THEMECHANGED = 0x031A;
            if (m.Msg == WM_SETTINGCHANGE || m.Msg == WM_THEMECHANGED)
            {
                ApplyThemeBasedOnWindowsSettings();
            }

            if (m.Msg == WM_SHOW_WHATSLITE)
            {
                ShowFromTray();
                ConsumePendingProtocolUri();
                return;
            }
            base.WndProc(ref m);
        }

        private void ApplyThemeBasedOnWindowsSettings()
        {
            try
            {
                bool isDark = ThemeHelper.IsWindowsDarkTheme();

                // 1. Native Windows Title Bar / Header (Dark when Windows is Dark, White/Light when Light)
                ThemeHelper.ApplyTitleBarTheme(this.Handle, isDark);

                // 2. In-App Menu Bar Header
                if (_mainMenu != null)
                {
                    if (isDark)
                    {
                        _mainMenu.Renderer = new DarkMenuRenderer();
                        _mainMenu.BackColor = Color.FromArgb(24, 34, 41);
                        _mainMenu.ForeColor = Color.FromArgb(233, 237, 239);
                    }
                    else
                    {
                        _mainMenu.Renderer = new LightMenuRenderer();
                        _mainMenu.BackColor = Color.FromArgb(240, 242, 245);
                        _mainMenu.ForeColor = Color.FromArgb(17, 27, 33);
                    }
                    UpdatePrivacyBlurButtonsUI();
                    _mainMenu.Invalidate();
                }

                // 3. System Tray Menu
                if (_trayMenu != null)
                {
                    _trayMenu.Renderer = isDark ? (ToolStripRenderer)new DarkMenuRenderer() : new LightMenuRenderer();
                    _trayMenu.Invalidate();
                }

                // 4. Container & WebView default background
                Color webBg = isDark ? Color.FromArgb(17, 27, 33) : Color.FromArgb(240, 242, 245);
                if (_webContainer != null)
                {
                    _webContainer.BackColor = webBg;
                }
                if (_accountWebViews != null)
                {
                    foreach (var kvp in _accountWebViews)
                    {
                        if (kvp.Value != null)
                        {
                            kvp.Value.DefaultBackgroundColor = webBg;
                        }
                    }
                }
            }
            catch {}
        }

        private void ApplyMuteNotificationSound()
        {
            try
            {
                AccountInfo activeAcc = _accountManager.GetActiveAccount();
                if (_accountWebViews != null)
                {
                    foreach (var kvp in _accountWebViews)
                    {
                        if (kvp.Value != null && kvp.Value.CoreWebView2 != null)
                        {
                            bool isAct = (activeAcc != null && kvp.Key == activeAcc.Id);
                            kvp.Value.CoreWebView2.IsMuted = !isAct || _settings.MuteNotificationSound;
                        }
                    }
                }
            }
            catch {}
        }

        private void UpdateMuteButtonsUI()
        {
            try
            {
                bool isMuted = _settings.MuteNotificationSound;

                if (_trayMenuMuteSound != null)
                {
                    _trayMenuMuteSound.Checked = isMuted;
                }

                if (_headerMuteBtn != null)
                {
                    if (isMuted)
                    {
                        _headerMuteBtn.Text = "🔇  Muted";
                        _headerMuteBtn.ToolTipText = "Notification sounds are muted. Click to unmute.";
                        _headerMuteBtn.Tag = Color.FromArgb(241, 92, 109);
                    }
                    else
                    {
                        _headerMuteBtn.Text = "🔊  Sound";
                        _headerMuteBtn.ToolTipText = "Notification sounds are active. Click to mute.";
                        _headerMuteBtn.Tag = Color.FromArgb(0, 168, 132);
                    }
                }

                if (_mainMenu != null) _mainMenu.Invalidate();
                if (_trayMenu != null) _trayMenu.Invalidate();
            }
            catch {}
        }

        private bool IsStartWithWindowsEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(RunValueName);
                        return val != null;
                    }
                }
            }
            catch {}
            return false;
        }

        private void ToggleStartWithWindows(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true))
                {
                    if (key != null)
                    {
                        if (enable)
                        {
                            string exePath = Application.ExecutablePath;
                            key.SetValue(RunValueName, "\"" + exePath + "\" --tray");
                            _settings.StartWithWindows = true;
                        }
                        else
                        {
                            key.DeleteValue(RunValueName, false);
                            _settings.StartWithWindows = false;
                        }
                        _settings.Save();
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not update startup registry key:\n" + ex.Message, "WhatsLite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ============================================================
        // Privacy Blur Mode (CSS Injection)
        // ============================================================
        private static string GetPrivacyBlurCss()
        {
            return
                "html.whatslite-blur #pane-side [role=\"listitem\"], " +
                "html.whatslite-blur #pane-side [role=\"row\"], " +
                "html.whatslite-blur #pane-side [data-testid=\"cell-frame-container\"] { " +
                "filter: blur(6px) !important; transition: filter 0.15s ease !important; } " +
                "html.whatslite-blur #pane-side [role=\"listitem\"]:hover, " +
                "html.whatslite-blur #pane-side [role=\"row\"]:hover, " +
                "html.whatslite-blur #pane-side [data-testid=\"cell-frame-container\"]:hover { " +
                "filter: none !important; } " +
                "html.whatslite-blur #main header img, " +
                "html.whatslite-blur #main header span[title], " +
                "html.whatslite-blur #main header span[dir=\"auto\"] { " +
                "filter: blur(6px) !important; transition: filter 0.15s ease !important; } " +
                "html.whatslite-blur #main header:hover img, " +
                "html.whatslite-blur #main header:hover span[title], " +
                "html.whatslite-blur #main header:hover span[dir=\"auto\"] { " +
                "filter: none !important; } " +
                "html.whatslite-blur #main [data-id], " +
                "html.whatslite-blur [data-testid=\"media-viewer\"] img, " +
                "html.whatslite-blur [data-testid=\"media-viewer\"] video { " +
                "filter: blur(7px) !important; transition: filter 0.15s ease !important; } " +
                "html.whatslite-blur #main [data-id]:hover, " +
                "html.whatslite-blur [data-testid=\"media-viewer\"] img:hover, " +
                "html.whatslite-blur [data-testid=\"media-viewer\"] video:hover { " +
                "filter: none !important; }";
        }

        private void TogglePrivacyBlur()
        {
            _settings.PrivacyBlur = !_settings.PrivacyBlur;
            _settings.Save();
            ApplyPrivacyBlur();
            UpdatePrivacyBlurButtonsUI();
        }

        private void ApplyPrivacyBlur()
        {
            try
            {
                bool enabled = _settings.PrivacyBlur;
                string cssJs = GetPrivacyBlurCss().Replace("\\", "\\\\").Replace("'", "\\'");
                string script = "(function(){" +
                    "if(!document.getElementById('whatslite-privacy-style')){" +
                    "var st=document.createElement('style');st.id='whatslite-privacy-style';st.textContent='" + cssJs + "';" +
                    "(document.head||document.documentElement).appendChild(st);}" +
                    "document.documentElement.classList." + (enabled ? "add" : "remove") + "('whatslite-blur');" +
                    "})();";

                if (_accountWebViews != null)
                {
                    foreach (var kvp in _accountWebViews)
                    {
                        if (kvp.Value != null && kvp.Value.CoreWebView2 != null)
                        {
                            kvp.Value.CoreWebView2.ExecuteScriptAsync(script);
                        }
                    }
                }
            }
            catch {}
        }

        private void UpdatePrivacyBlurButtonsUI()
        {
            try
            {
                bool isBlurred = _settings.PrivacyBlur;
                bool isDark = ThemeHelper.IsWindowsDarkTheme();

                if (_trayMenuPrivacyBlur != null)
                {
                    _trayMenuPrivacyBlur.Checked = isBlurred;
                }

                if (_headerBlurBtn != null)
                {
                    if (isBlurred)
                    {
                        _headerBlurBtn.Text = "🔒  Blur On";
                        _headerBlurBtn.ToolTipText = "Privacy blur is active (hover chats to reveal). Click or press Ctrl+Shift+B to disable.";
                        _headerBlurBtn.Tag = Color.FromArgb(245, 166, 35); // Warm Amber highlight
                    }
                    else
                    {
                        _headerBlurBtn.Text = "👁  Blur Off";
                        _headerBlurBtn.ToolTipText = "Enable Privacy Blur to hide chat names & messages (Ctrl+Shift+B).";
                        _headerBlurBtn.Tag = isDark ? Color.FromArgb(134, 150, 160) : Color.FromArgb(84, 101, 111);
                    }
                }

                if (_mainMenu != null) _mainMenu.Invalidate();
                if (_trayMenu != null) _trayMenu.Invalidate();
            }
            catch {}
        }

        // ============================================================
        // Message Unsaved Number & whatsapp:// Protocol Handler
        // ============================================================
        private void OpenUnsavedChatDialog()
        {
            try
            {
                using (UnsavedChatDialog dlg = new UnsavedChatDialog())
                {
                    if (dlg.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(dlg.TargetUrl))
                    {
                        NavigateActiveToUrl(dlg.TargetUrl);
                    }
                }
            }
            catch {}
        }

        private string TryConvertToInternalWhatsAppUrl(string rawUrl)
        {
            if (string.IsNullOrEmpty(rawUrl)) return null;
            if (rawUrl.StartsWith("whatsapp://", StringComparison.OrdinalIgnoreCase))
            {
                return TranslateWhatsAppUri(rawUrl);
            }

            Uri uri;
            if (Uri.TryCreate(rawUrl, UriKind.Absolute, out uri))
            {
                string host = uri.Host.ToLowerInvariant();
                if (host == "wa.me")
                {
                    string path = (uri.AbsolutePath ?? "").Trim('/');
                    string digits = Regex.Replace(path, @"[^\d]", "");
                    if (!string.IsNullOrEmpty(digits))
                    {
                        string q = (uri.Query ?? "").TrimStart('?');
                        string target = "https://web.whatsapp.com/send?phone=" + Uri.EscapeDataString(digits);
                        if (!string.IsNullOrEmpty(q)) target += "&" + q;
                        return target;
                    }
                    else if (!string.IsNullOrEmpty(uri.Query))
                    {
                        return "https://web.whatsapp.com/send" + uri.Query;
                    }
                }
                else if (host == "api.whatsapp.com" && uri.AbsolutePath.StartsWith("/send", StringComparison.OrdinalIgnoreCase))
                {
                    return "https://web.whatsapp.com/send" + uri.Query;
                }
            }
            return null;
        }

        private static string TranslateWhatsAppUri(string rawUri)
        {
            if (string.IsNullOrEmpty(rawUri)) return WhatsAppUrl;
            try
            {
                if (!rawUri.StartsWith("whatsapp://", StringComparison.OrdinalIgnoreCase))
                {
                    return WhatsAppUrl;
                }

                string rest = rawUri.Substring("whatsapp://".Length).TrimStart('/');
                int qIdx = rest.IndexOf('?');
                string action = (qIdx >= 0 ? rest.Substring(0, qIdx) : rest).Trim('/').ToLowerInvariant();
                string query = (qIdx >= 0) ? rest.Substring(qIdx) : "";

                if (action == "chat" && !string.IsNullOrEmpty(query))
                {
                    return "https://web.whatsapp.com/accept" + query;
                }
                if (!string.IsNullOrEmpty(query))
                {
                    return "https://web.whatsapp.com/send" + query;
                }
            }
            catch {}
            return WhatsAppUrl;
        }

        private void NavigateActiveToUrl(string url)
        {
            if (string.IsNullOrEmpty(url)) return;
            WebView2 activeWv = GetActiveWebView();
            if (activeWv != null && activeWv.CoreWebView2 != null)
            {
                if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                {
                    activeWv.CoreWebView2.NavigateToString(GetOfflineHtml());
                    return;
                }

                string phoneDigits;
                string messageText;
                if (TryExtractPhoneAndText(url, out phoneDigits, out messageText))
                {
                    OpenPhoneInPlace(activeWv.CoreWebView2, phoneDigits, messageText, url);
                }
                else
                {
                    activeWv.CoreWebView2.Navigate(url);
                }
            }
            else
            {
                _pendingProtocolUrl = url;
            }
        }

        private static bool TryExtractPhoneAndText(string url, out string digits, out string messageText)
        {
            digits = null;
            messageText = "";
            try
            {
                Uri uri;
                if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
                if (!uri.AbsolutePath.StartsWith("/send", StringComparison.OrdinalIgnoreCase)) return false;

                string query = (uri.Query ?? "").TrimStart('?');
                if (string.IsNullOrEmpty(query)) return false;

                foreach (string pair in query.Split('&'))
                {
                    int eq = pair.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = Uri.UnescapeDataString(pair.Substring(0, eq)).ToLowerInvariant();
                    string val = Uri.UnescapeDataString(pair.Substring(eq + 1).Replace("+", " "));
                    if (key == "phone")
                    {
                        digits = Regex.Replace(val, @"[^\d]", "");
                        if (digits.StartsWith("00")) digits = digits.TrimStart('0');
                    }
                    else if (key == "text")
                    {
                        messageText = val;
                    }
                }
                return !string.IsNullOrEmpty(digits);
            }
            catch
            {
                return false;
            }
        }

        private static string JsStringLiteral(string s)
        {
            if (s == null) return "\"\"";
            StringBuilder sb = new StringBuilder(s.Length + 8);
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '\\': sb.Append("\\\\"); break;
                    case '"': sb.Append("\\\""); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\t': sb.Append("\\t"); break;
                    case '<': sb.Append("\\u003C"); break;
                    case '>': sb.Append("\\u003E"); break;
                    default: sb.Append(c); break;
                }
            }
            sb.Append('"');
            return sb.ToString();
        }

        private void OpenPhoneInPlace(CoreWebView2 core, string phoneDigits, string messageText, string fallbackUrl)
        {
            string script = @"
                (function() {
                    var phone = " + JsStringLiteral("+" + phoneDigits) + @";
                    var msgText = " + JsStringLiteral(messageText ?? "") + @";
                    var fallbackUrl = " + JsStringLiteral(fallbackUrl) + @";

                    function triggerFallback() {
                        try {
                            if (window.chrome && window.chrome.webview) {
                                window.chrome.webview.postMessage(JSON.stringify({ type: 'unsaved_chat_fallback', url: fallbackUrl }));
                                return;
                            }
                        } catch(e) {}
                        window.location.href = fallbackUrl;
                    }

                    // Must be logged in with #pane-side loaded; otherwise use full navigation
                    if (!document.querySelector('#pane-side')) {
                        triggerFallback();
                        return;
                    }

                    function isOnTop(el) {
                        if (!el) return false;
                        var r = el.getBoundingClientRect();
                        if (r.width <= 0 || r.height <= 0) return false;
                        var cx = r.left + Math.min(r.width / 2, 80);
                        var cy = r.top + r.height / 2;
                        var topEl = document.elementFromPoint(cx, cy);
                        return topEl && (el === topEl || el.contains(topEl) || topEl.contains(el));
                    }

                    function simulateClick(target) {
                        if (!target) return;
                        var r = target.getBoundingClientRect();
                        var cx = r.left + Math.min(r.width / 2, 60);
                        var cy = r.top + r.height / 2;
                        var opts = { bubbles: true, cancelable: true, view: window, clientX: cx, clientY: cy, button: 0, buttons: 1 };
                        try { target.dispatchEvent(new PointerEvent('pointerdown', opts)); } catch(e) {}
                        try { target.dispatchEvent(new MouseEvent('mousedown', opts)); } catch(e) {}
                        try { target.dispatchEvent(new PointerEvent('pointerup', opts)); } catch(e) {}
                        try { target.dispatchEvent(new MouseEvent('mouseup', opts)); } catch(e) {}
                        try { target.dispatchEvent(new MouseEvent('click', opts)); } catch(e) {}
                        try { target.click(); } catch(e) {}
                    }

                    function findNewChatButton() {
                        var selectors = [
                            '[data-icon*=""new-chat""]',
                            '[data-icon*=""compose""]',
                            '[data-icon*=""chat-plus""]',
                            '[data-testid=""new-chat""]',
                            'button[aria-label*=""New chat"" i]',
                            'div[role=""button""][aria-label*=""New chat"" i]',
                            '[title*=""New chat"" i]'
                        ];
                        for (var i = 0; i < selectors.length; i++) {
                            var nodes = document.querySelectorAll(selectors[i]);
                            for (var j = 0; j < nodes.length; j++) {
                                var btn = nodes[j].closest('button, [role=""button""]') || nodes[j];
                                var r = btn.getBoundingClientRect();
                                if (r.width > 0 && r.height > 0 && r.left < 520 && r.top < 160 && isOnTop(btn)) {
                                    return btn;
                                }
                            }
                        }
                        return null;
                    }

                    function hasDrawerBackArrow() {
                        var backs = document.querySelectorAll('[data-icon*=""back""], button[aria-label*=""Back"" i], div[role=""button""][aria-label*=""Back"" i]');
                        for (var i = 0; i < backs.length; i++) {
                            var r = backs[i].getBoundingClientRect();
                            if (r.width > 0 && r.height > 0 && r.left < 160 && r.top < 110 && isOnTop(backs[i])) {
                                return true;
                            }
                        }
                        return false;
                    }

                    function findNewInput(prevInputs) {
                        var active = document.activeElement;
                        if (active && !active.closest('#main') && (!prevInputs || prevInputs.indexOf(active) === -1)) {
                            if (active.isContentEditable || active.tagName === 'INPUT') {
                                var ar = active.getBoundingClientRect();
                                if (ar.width > 80 && ar.left < 520 && ar.top >= 30 && ar.top < 280) {
                                    return active;
                                }
                            }
                        }

                        var edits = document.querySelectorAll('div[contenteditable=""true""], input[type=""text""]');
                        for (var i = edits.length - 1; i >= 0; i--) {
                            var el = edits[i];
                            if (prevInputs && prevInputs.indexOf(el) !== -1) continue;
                            if (el.closest('#main') || el.closest('#pane-side')) continue;
                            var r = el.getBoundingClientRect();
                            if (r.width > 80 && r.height > 12 && r.left < 520 && r.top >= 30 && r.top < 280 && isOnTop(el)) {
                                return el;
                            }
                        }
                        return null;
                    }

                    function insertIntoEditable(el, text) {
                        el.focus();
                        try {
                            if (el.tagName === 'INPUT' || el.tagName === 'TEXTAREA') {
                                var setter = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value').set;
                                setter.call(el, text);
                                el.dispatchEvent(new Event('input', { bubbles: true }));
                            } else {
                                var existing = (el.textContent || '').trim();
                                if (existing.length > 0) {
                                    var range = document.createRange();
                                    range.selectNodeContents(el);
                                    var sel = window.getSelection();
                                    sel.removeAllRanges();
                                    sel.addRange(range);
                                    document.execCommand('delete', false, null);
                                }
                                document.execCommand('insertText', false, text);
                            }
                        } catch(e) {}
                    }

                    function populateMessageBox() {
                        if (!msgText) return;
                        var msgAttempts = 0;
                        var msgTimer = setInterval(function() {
                            msgAttempts++;
                            var box = document.querySelector('#main footer div[contenteditable=""true""][role=""textbox""], #main footer div[contenteditable=""true""]');
                            if (box && isOnTop(box)) {
                                clearInterval(msgTimer);
                                insertIntoEditable(box, msgText);
                            } else if (msgAttempts >= 25) {
                                clearInterval(msgTimer);
                            }
                        }, 150);
                    }

                    function isIgnoredText(txt) {
                        var low = (txt || '').trim().toLowerCase();
                        if (!low) return true;
                        return low.indexOf('looking for') !== -1 ||
                               low.indexOf('searching') !== -1 ||
                               low.indexOf('new group') !== -1 ||
                               low.indexOf('new contact') !== -1 ||
                               low.indexOf('new community') !== -1 ||
                               low.indexOf('new broadcast') !== -1 ||
                               low === 'contacts on whatsapp' ||
                               low === 'not in your contacts' ||
                               low === 'frequently contacted' ||
                               low === 'chats';
                    }

                    function findResultCandidate(inputRect) {
                        var cleanDigits = phone.replace(/[^\d]/g, '');
                        var tail = cleanDigits.length > 6 ? cleanDigits.slice(-6) : cleanDigits;

                        // Priority 1: Exact digit match anywhere in a visible drawer row below search box
                        if (tail.length >= 4) {
                            var spans = document.querySelectorAll('div, span');
                            for (var s = 0; s < spans.length; s++) {
                                var sp = spans[s];
                                if (sp.closest('#main') || sp.closest('#pane-side')) continue;
                                var sr = sp.getBoundingClientRect();
                                if (sr.width < 60 || sr.height < 12 || sr.height > 115 || sr.left >= 520 || sr.top <= inputRect.bottom + 8) continue;
                                var stxt = (sp.innerText || '').trim();
                                if (!stxt || stxt.length > 160 || isIgnoredText(stxt)) continue;
                                var lowS = stxt.toLowerCase();
                                if (lowS.indexOf('not on whatsapp') !== -1 || lowS.indexOf('isn\'t on whatsapp') !== -1) continue;
                                var sDigits = stxt.replace(/[^\d]/g, '');
                                if (sDigits.indexOf(tail) !== -1 && isOnTop(sp)) {
                                    var row = sp.closest('[role=""listitem""], [role=""row""], [role=""button""], [data-testid=""cell-frame-container""]');
                                    if (!row || row.closest('#main') || row.getBoundingClientRect().height > 130) {
                                        row = sp;
                                    }
                                    return { row: row, inner: sp };
                                }
                            }
                        }

                        // Priority 2: Generic contact row match (e.g., saved contact name without digits shown)
                        var items = document.querySelectorAll('[role=""listitem""], [role=""row""], [role=""option""], [data-testid=""cell-frame-container""], div[role=""button""], div[tabindex=""0""], div[tabindex=""-1""]');
                        for (var i = 0; i < items.length; i++) {
                            var it = items[i];
                            if (it.closest('#main') || it.closest('#pane-side')) continue;
                            var r = it.getBoundingClientRect();
                            if (r.width >= 150 && r.height >= 45 && r.height <= 120 && r.left < 520 && r.top > inputRect.bottom + 8) {
                                if (!isOnTop(it) || it.querySelector('[role=""progressbar""]')) continue;
                                var txt = (it.innerText || '').trim();
                                if (isIgnoredText(txt)) continue;
                                var btn = it.querySelector('[role=""button""]') || it;
                                return { row: it, inner: btn };
                            }
                        }
                        return null;
                    }

                    function searchAndOpen(inputEl) {
                        var inputRect = inputEl.getBoundingClientRect();
                        insertIntoEditable(inputEl, phone);

                        var attempts = 0;
                        setTimeout(function() {
                            var poll = setInterval(function() {
                                attempts++;

                                // Stop cleanly if WhatsApp says number is not on WhatsApp
                                var leftNodes = document.querySelectorAll('span, div');
                                for (var k = 0; k < leftNodes.length; k++) {
                                    var lr = leftNodes[k].getBoundingClientRect();
                                    if (lr.left < 520 && lr.top > inputRect.bottom && lr.height > 0 && lr.height < 120) {
                                        var t = (leftNodes[k].innerText || '').toLowerCase();
                                        if (t.indexOf('no results found') !== -1 || t.indexOf('isn\'t on whatsapp') !== -1 || t.indexOf('not on whatsapp') !== -1) {
                                            clearInterval(poll);
                                            return;
                                        }
                                    }
                                }

                                var match = findResultCandidate(inputRect);
                                if (match) {
                                    clearInterval(poll);
                                    simulateClick(match.row);
                                    if (match.inner && match.inner !== match.row) {
                                        simulateClick(match.inner);
                                    }

                                    // Verify drawer actually closed; if not, try Enter + fallback
                                    setTimeout(function() {
                                        if (document.body.contains(inputEl) && isOnTop(inputEl)) {
                                            try {
                                                inputEl.focus();
                                                inputEl.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }));
                                                inputEl.dispatchEvent(new KeyboardEvent('keyup', { key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true }));
                                            } catch(e) {}
                                            setTimeout(function() {
                                                if (document.body.contains(inputEl) && isOnTop(inputEl)) {
                                                    triggerFallback();
                                                } else {
                                                    populateMessageBox();
                                                }
                                            }, 450);
                                        } else {
                                            populateMessageBox();
                                        }
                                    }, 350);
                                    return;
                                }

                                if (attempts >= 22) {
                                    clearInterval(poll);
                                    triggerFallback();
                                }
                            }, 180);
                        }, 450);
                    }

                    var newChatBtn = findNewChatButton();
                    if (newChatBtn) {
                        var prevInputs = Array.prototype.slice.call(document.querySelectorAll('div[contenteditable=""true""], input[type=""text""]'));
                        simulateClick(newChatBtn);
                        var drawerTries = 0;
                        var drawerPoll = setInterval(function() {
                            drawerTries++;
                            var box = findNewInput(prevInputs);
                            if (box) {
                                clearInterval(drawerPoll);
                                searchAndOpen(box);
                            } else if (drawerTries >= 20) {
                                clearInterval(drawerPoll);
                                triggerFallback();
                            }
                        }, 80);
                    } else if (hasDrawerBackArrow()) {
                        var existingDrawerBox = findNewInput(null);
                        if (existingDrawerBox) {
                            searchAndOpen(existingDrawerBox);
                        } else {
                            triggerFallback();
                        }
                    } else {
                        triggerFallback();
                    }
                })();
            ";
            core.ExecuteScriptAsync(script);
        }

        public void ConsumePendingProtocolUri()
        {
            try
            {
                string path = Program.PendingUriFilePath;
                if (File.Exists(path))
                {
                    string raw = File.ReadAllText(path).Trim();
                    try { File.Delete(path); } catch {}
                    if (!string.IsNullOrEmpty(raw))
                    {
                        string translated = TranslateWhatsAppUri(raw);
                        NavigateActiveToUrl(translated);
                    }
                }
            }
            catch {}
        }

        private bool IsProtocolHandlerRegistered()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Classes\whatsapp\shell\open\command", false))
                {
                    if (key != null)
                    {
                        string val = key.GetValue("") as string;
                        return !string.IsNullOrEmpty(val) &&
                               val.IndexOf("WhatsLite.exe", StringComparison.OrdinalIgnoreCase) >= 0;
                    }
                }
            }
            catch {}
            return false;
        }

        private void ToggleProtocolHandler(bool enable)
        {
            try
            {
                if (enable)
                {
                    string exePath = Application.ExecutablePath;
                    string icoPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico");
                    using (RegistryKey root = Registry.CurrentUser.CreateSubKey(@"Software\Classes\whatsapp"))
                    {
                        if (root != null)
                        {
                            root.SetValue("", "URL:WhatsApp Protocol");
                            root.SetValue("URL Protocol", "");
                        }
                    }
                    using (RegistryKey defIcon = Registry.CurrentUser.CreateSubKey(@"Software\Classes\whatsapp\DefaultIcon"))
                    {
                        if (defIcon != null) defIcon.SetValue("", "\"" + icoPath + "\",0");
                    }
                    using (RegistryKey cmd = Registry.CurrentUser.CreateSubKey(@"Software\Classes\whatsapp\shell\open\command"))
                    {
                        if (cmd != null) cmd.SetValue("", "\"" + exePath + "\" \"%1\"");
                    }
                }
                else
                {
                    Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\whatsapp", false);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not update whatsapp:// protocol registration:\n" + ex.Message, "WhatsLite", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            if (_trayMenuProtocolHandler != null)
            {
                _trayMenuProtocolHandler.Checked = IsProtocolHandlerRegistered();
            }
        }

        // ============================================================
        // GitHub Releases Auto-Updater
        // ============================================================
        private void CheckForUpdatesAsync(bool isManual)
        {
            if (_isCheckingUpdates) return;
            _isCheckingUpdates = true;

            System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable())
                    {
                        if (isManual)
                        {
                            this.BeginInvoke(new Action(delegate {
                                StyledStatusDialog.ShowInfo(
                                    this,
                                    "WhatsLite Updates",
                                    "No Internet Connection",
                                    "Please connect to the internet and try checking for updates again.",
                                    "Offline",
                                    StyledStatusKind.Warning
                                );
                            }));
                        }
                        return;
                    }

                    string err;
                    UpdateInfo info = UpdateHelper.CheckForUpdate(out err);

                    _settings.LastUpdateCheckTicks = DateTime.UtcNow.Ticks;
                    _settings.Save();

                    if (info == null || info.Version == null)
                    {
                        if (isManual)
                        {
                            this.BeginInvoke(new Action(delegate {
                                string msg = string.IsNullOrEmpty(err)
                                    ? "Could not retrieve release information from GitHub."
                                    : err;
                                StyledStatusDialog.ShowInfo(
                                    this,
                                    "WhatsLite Updates",
                                    "Update Check Failed",
                                    msg,
                                    "GitHub Releases",
                                    StyledStatusKind.Warning
                                );
                            }));
                        }
                        return;
                    }

                    Version current = UpdateHelper.GetCurrentVersion();
                    if (info.Version > current)
                    {
                        if (!isManual && !string.IsNullOrEmpty(_settings.SkippedUpdateVersion) &&
                            _settings.SkippedUpdateVersion.Equals(info.TagName, StringComparison.OrdinalIgnoreCase))
                        {
                            return;
                        }

                        this.BeginInvoke(new Action(delegate {
                            ShowFromTray();
                            using (UpdatePromptDialog dlg = new UpdatePromptDialog(info, delegate { ExitApplication(); }))
                            {
                                dlg.ShowDialog(this);
                                if (dlg.SkipRequested)
                                {
                                    _settings.SkippedUpdateVersion = info.TagName;
                                    _settings.Save();
                                }
                            }
                        }));
                    }
                    else if (isManual)
                    {
                        this.BeginInvoke(new Action(delegate {
                            StyledStatusDialog.ShowInfo(
                                this,
                                "WhatsLite Updates",
                                "You're Up to Date!",
                                "You are already running the latest version available on GitHub Releases (dasdip/WhatsLite).",
                                string.Format("WhatsLite {0}  •  Latest", UpdateHelper.GetCurrentVersionDisplay()),
                                StyledStatusKind.Success
                            );
                        }));
                    }
                }
                catch {}
                finally
                {
                    _isCheckingUpdates = false;
                }
            });
        }

        private void ExitApplication()
        {
            _isQuitting = true;
            if (_notifyIcon != null)
            {
                _notifyIcon.Visible = false;
                _notifyIcon.Dispose();
            }
            this.Close();
            Application.Exit();
        }
    }
}
