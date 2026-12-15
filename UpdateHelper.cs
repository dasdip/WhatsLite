using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;

namespace WhatsLite
{
    public class UpdateInfo
    {
        public string TagName { get; set; }
        public Version Version { get; set; }
        public string ReleaseNotes { get; set; }
        public string SetupDownloadUrl { get; set; }
        public string ExeDownloadUrl { get; set; }
        public string ReleasePageUrl { get; set; }
    }

    public static class UpdateHelper
    {
        public const string RepoOwner = "dasdip";
        public const string RepoName = "WhatsLite";
        private const string ApiLatestUrl = "https://api.github.com/repos/" + RepoOwner + "/" + RepoName + "/releases/latest";
        private const string WebLatestUrl = "https://github.com/" + RepoOwner + "/" + RepoName + "/releases/latest";

        public static Version GetCurrentVersion()
        {
            Version v = Assembly.GetExecutingAssembly().GetName().Version;
            return NormalizeVersion(v);
        }

        public static string GetCurrentVersionDisplay()
        {
            Version v = GetCurrentVersion();
            if (v.Build > 0)
                return string.Format("v{0}.{1}.{2}", v.Major, v.Minor, v.Build);
            return string.Format("v{0}.{1}", v.Major, v.Minor);
        }

        public static Version ParseVersionTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) return null;
            Match m = Regex.Match(tag.Trim(), @"(\d+(?:\.\d+){1,3})");
            if (!m.Success) return null;

            Version parsed;
            if (Version.TryParse(m.Groups[1].Value, out parsed))
            {
                return NormalizeVersion(parsed);
            }
            return null;
        }

        private static Version NormalizeVersion(Version v)
        {
            if (v == null) return new Version(1, 4, 0, 0);
            int major = v.Major < 0 ? 0 : v.Major;
            int minor = v.Minor < 0 ? 0 : v.Minor;
            int build = v.Build < 0 ? 0 : v.Build;
            int rev = v.Revision < 0 ? 0 : v.Revision;
            return new Version(major, minor, build, rev);
        }

        private static void EnsureTls12()
        {
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            }
            catch {}
        }

        public static UpdateInfo CheckForUpdate(out string errorMessage)
        {
            errorMessage = null;
            EnsureTls12();

            // 1. Primary: GitHub Releases API
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(ApiLatestUrl);
                req.Method = "GET";
                req.UserAgent = "WhatsLite/" + GetCurrentVersion().ToString();
                req.Accept = "application/vnd.github.v3+json";
                req.Timeout = 8000;
                req.ReadWriteTimeout = 8000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader reader = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = reader.ReadToEnd();
                    UpdateInfo info = ParseReleaseApiJson(json);
                    if (info != null && info.Version != null)
                    {
                        return info;
                    }
                }
            }
            catch (WebException wex)
            {
                // Fall back to GitHub web redirect on rate-limit or API hiccup
                UpdateInfo fallback = CheckViaRedirect(out errorMessage);
                if (fallback != null)
                {
                    errorMessage = null;
                    return fallback;
                }
                if (string.IsNullOrEmpty(errorMessage))
                {
                    errorMessage = wex.Message;
                }
                return null;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return null;
            }

            return CheckViaRedirect(out errorMessage);
        }

        private static UpdateInfo CheckViaRedirect(out string errorMessage)
        {
            errorMessage = null;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(WebLatestUrl);
                req.Method = "HEAD";
                req.UserAgent = "WhatsLite/" + GetCurrentVersion().ToString();
                req.AllowAutoRedirect = true;
                req.Timeout = 8000;

                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                {
                    string finalUrl = resp.ResponseUri != null ? resp.ResponseUri.AbsoluteUri : "";
                    Match m = Regex.Match(finalUrl, @"/releases/tag/([^/?#]+)");
                    if (m.Success)
                    {
                        string tag = Uri.UnescapeDataString(m.Groups[1].Value);
                        Version ver = ParseVersionTag(tag);
                        if (ver != null)
                        {
                            string baseDownload = "https://github.com/" + RepoOwner + "/" + RepoName + "/releases/download/" + Uri.EscapeDataString(tag) + "/";
                            return new UpdateInfo {
                                TagName = tag,
                                Version = ver,
                                ReleaseNotes = "",
                                SetupDownloadUrl = baseDownload + "WhatsLiteSetup.exe",
                                ExeDownloadUrl = baseDownload + "WhatsLite.exe",
                                ReleasePageUrl = finalUrl
                            };
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
            }
            return null;
        }

        private static UpdateInfo ParseReleaseApiJson(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;

            Match mTag = Regex.Match(json, "\"tag_name\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (!mTag.Success) return null;

            string tag = UnescapeJson(mTag.Groups[1].Value);
            Version ver = ParseVersionTag(tag);
            if (ver == null) return null;

            UpdateInfo info = new UpdateInfo {
                TagName = tag,
                Version = ver,
                ReleasePageUrl = "https://github.com/" + RepoOwner + "/" + RepoName + "/releases/tag/" + Uri.EscapeDataString(tag)
            };

            Match mHtml = Regex.Match(json, "\"html_url\"\\s*:\\s*\"(https://github\\.com/[^\"/]+/[^\"/]+/releases/tag/[^\"]+)\"");
            if (mHtml.Success)
            {
                info.ReleasePageUrl = UnescapeJson(mHtml.Groups[1].Value);
            }

            Match mBody = Regex.Match(json, "\"body\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");
            if (mBody.Success)
            {
                info.ReleaseNotes = UnescapeJson(mBody.Groups[1].Value).Trim();
            }

            MatchCollection mAssets = Regex.Matches(json, "\"browser_download_url\"\\s*:\\s*\"([^\"]+)\"");
            foreach (Match am in mAssets)
            {
                string url = UnescapeJson(am.Groups[1].Value);
                if (url.EndsWith("/WhatsLiteSetup.exe", StringComparison.OrdinalIgnoreCase))
                {
                    info.SetupDownloadUrl = url;
                }
                else if (url.EndsWith("/WhatsLite.exe", StringComparison.OrdinalIgnoreCase))
                {
                    info.ExeDownloadUrl = url;
                }
            }

            // Fallback asset URLs if tag exists without matching asset names
            string fallbackBase = "https://github.com/" + RepoOwner + "/" + RepoName + "/releases/download/" + Uri.EscapeDataString(tag) + "/";
            if (string.IsNullOrEmpty(info.SetupDownloadUrl)) info.SetupDownloadUrl = fallbackBase + "WhatsLiteSetup.exe";
            if (string.IsNullOrEmpty(info.ExeDownloadUrl)) info.ExeDownloadUrl = fallbackBase + "WhatsLite.exe";

            return info;
        }

        private static string UnescapeJson(string s)
        {
            if (string.IsNullOrEmpty(s) || s.IndexOf('\\') < 0) return s ?? "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char next = s[++i];
                    switch (next)
                    {
                        case '\\': sb.Append('\\'); break;
                        case '"': sb.Append('"'); break;
                        case '/': sb.Append('/'); break;
                        case 'n': sb.Append('\n'); break;
                        case 'r': sb.Append('\r'); break;
                        case 't': sb.Append('\t'); break;
                        default: sb.Append(next); break;
                    }
                }
                else
                {
                    sb.Append(c);
                }
            }
            return sb.ToString();
        }

        public static bool IsInstalledCopy()
        {
            try
            {
                string dir = AppDomain.CurrentDomain.BaseDirectory;
                return File.Exists(Path.Combine(dir, "Uninstall.exe"));
            }
            catch
            {
                return false;
            }
        }

        public static bool IsAllowedGitHubUrl(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri)) return false;
            if (!uri.Scheme.Equals("https", StringComparison.OrdinalIgnoreCase)) return false;
            string host = uri.Host.ToLowerInvariant();
            return host == "github.com" || host.EndsWith(".githubusercontent.com");
        }

        public static void DownloadFile(string url, string destPath, Action<int> onProgress)
        {
            if (!IsAllowedGitHubUrl(url))
            {
                throw new InvalidOperationException("Untrusted download URL: " + url);
            }

            EnsureTls12();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "WhatsLite/" + GetCurrentVersion().ToString();
            req.AllowAutoRedirect = true;
            req.Timeout = 15000;

            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            {
                if (resp.ResponseUri != null && !IsAllowedGitHubUrl(resp.ResponseUri.AbsoluteUri))
                {
                    throw new InvalidOperationException("Redirected to untrusted host.");
                }

                long total = resp.ContentLength;
                using (Stream inStream = resp.GetResponseStream())
                using (FileStream outStream = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                {
                    byte[] buffer = new byte[32768];
                    long downloaded = 0;
                    int read;
                    int lastPct = -1;
                    while ((read = inStream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        outStream.Write(buffer, 0, read);
                        downloaded += read;
                        if (total > 0 && onProgress != null)
                        {
                            int pct = (int)Math.Min(100, (downloaded * 100L) / total);
                            if (pct != lastPct)
                            {
                                lastPct = pct;
                                onProgress(pct);
                            }
                        }
                    }
                }
            }

            FileInfo fi = new FileInfo(destPath);
            if (!fi.Exists || fi.Length < 30000)
            {
                throw new Exception("Downloaded file appears incomplete or invalid.");
            }
        }
    }

    public class UpdatePromptDialog : Form
    {
        private UpdateInfo _info;
        private Action _onExitForUpdate;
        private Button _btnUpdate;
        private Button _btnLater;
        private Button _btnSkip;
        private ProgressBar _progress;
        private Label _lblStatus;

        public bool SkipRequested { get; private set; }

        public UpdatePromptDialog(UpdateInfo info, Action onExitForUpdate)
        {
            _info = info;
            _onExitForUpdate = onExitForUpdate;

            bool isDark = ThemeHelper.IsWindowsDarkTheme();
            Color bg = isDark ? Color.FromArgb(32, 44, 51) : Color.FromArgb(255, 255, 255);
            Color cardBg = isDark ? Color.FromArgb(24, 34, 41) : Color.FromArgb(240, 242, 245);
            Color fg = isDark ? Color.FromArgb(233, 237, 239) : Color.FromArgb(17, 27, 33);
            Color mutedFg = isDark ? Color.FromArgb(134, 150, 160) : Color.FromArgb(84, 101, 111);
            Color secBtnBg = isDark ? Color.FromArgb(42, 57, 66) : Color.FromArgb(233, 237, 239);

            this.Text = "WhatsLite Update Available";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ClientSize = new Size(460, 295);
            this.BackColor = bg;
            this.ForeColor = fg;

            Label lblTitle = new Label();
            lblTitle.Text = string.Format("New Version Available: {0}", _info.TagName);
            lblTitle.Font = new Font("Segoe UI", 12.0f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(0, 168, 132);
            lblTitle.Location = new Point(20, 18);
            lblTitle.AutoSize = true;

            Label lblCurrent = new Label();
            lblCurrent.Text = string.Format("Installed: {0}   →   Latest: {1}", UpdateHelper.GetCurrentVersionDisplay(), _info.TagName);
            lblCurrent.Font = new Font("Segoe UI", 9.0f);
            lblCurrent.ForeColor = mutedFg;
            lblCurrent.Location = new Point(20, 46);
            lblCurrent.AutoSize = true;

            TextBox txtNotes = new TextBox();
            txtNotes.Multiline = true;
            txtNotes.ReadOnly = true;
            txtNotes.ScrollBars = ScrollBars.Vertical;
            txtNotes.BorderStyle = BorderStyle.FixedSingle;
            txtNotes.BackColor = cardBg;
            txtNotes.ForeColor = fg;
            txtNotes.Font = new Font("Segoe UI", 9.0f);
            txtNotes.Location = new Point(20, 74);
            txtNotes.Size = new Size(420, 122);
            txtNotes.Text = string.IsNullOrEmpty(_info.ReleaseNotes)
                ? "A new release of WhatsLite is ready on GitHub Releases. Click 'Update Now' to download and install automatically without losing your WhatsApp sessions."
                : _info.ReleaseNotes.Replace("\r\n", "\n").Replace("\n", "\r\n");

            _progress = new ProgressBar();
            _progress.Location = new Point(20, 208);
            _progress.Size = new Size(420, 14);
            _progress.Visible = false;

            _lblStatus = new Label();
            _lblStatus.Text = "";
            _lblStatus.Font = new Font("Segoe UI", 8.5f);
            _lblStatus.ForeColor = mutedFg;
            _lblStatus.Location = new Point(20, 226);
            _lblStatus.Size = new Size(420, 18);

            _btnSkip = new Button();
            _btnSkip.Text = "Skip Version";
            _btnSkip.Font = new Font("Segoe UI", 9.0f);
            _btnSkip.BackColor = secBtnBg;
            _btnSkip.ForeColor = fg;
            _btnSkip.FlatStyle = FlatStyle.Flat;
            _btnSkip.FlatAppearance.BorderSize = 0;
            _btnSkip.Cursor = Cursors.Hand;
            _btnSkip.Location = new Point(20, 246);
            _btnSkip.Size = new Size(105, 34);
            _btnSkip.Click += delegate {
                SkipRequested = true;
                this.DialogResult = DialogResult.Ignore;
                this.Close();
            };

            _btnLater = new Button();
            _btnLater.Text = "Later";
            _btnLater.Font = new Font("Segoe UI", 9.0f);
            _btnLater.BackColor = secBtnBg;
            _btnLater.ForeColor = fg;
            _btnLater.FlatStyle = FlatStyle.Flat;
            _btnLater.FlatAppearance.BorderSize = 0;
            _btnLater.Cursor = Cursors.Hand;
            _btnLater.Location = new Point(236, 246);
            _btnLater.Size = new Size(84, 34);
            _btnLater.DialogResult = DialogResult.Cancel;
            _btnLater.Click += delegate { this.Close(); };

            _btnUpdate = new Button();
            _btnUpdate.Text = "Update Now";
            _btnUpdate.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _btnUpdate.BackColor = Color.FromArgb(0, 168, 132);
            _btnUpdate.ForeColor = Color.White;
            _btnUpdate.FlatStyle = FlatStyle.Flat;
            _btnUpdate.FlatAppearance.BorderSize = 0;
            _btnUpdate.Cursor = Cursors.Hand;
            _btnUpdate.Location = new Point(328, 246);
            _btnUpdate.Size = new Size(112, 34);
            _btnUpdate.Click += delegate { StartDownloadAndUpdate(); };

            this.AcceptButton = _btnUpdate;
            this.CancelButton = _btnLater;

            this.Controls.Add(lblTitle);
            this.Controls.Add(lblCurrent);
            this.Controls.Add(txtNotes);
            this.Controls.Add(_progress);
            this.Controls.Add(_lblStatus);
            this.Controls.Add(_btnSkip);
            this.Controls.Add(_btnLater);
            this.Controls.Add(_btnUpdate);
        }

        private void StartDownloadAndUpdate()
        {
            _btnUpdate.Enabled = false;
            _btnLater.Enabled = false;
            _btnSkip.Enabled = false;
            _progress.Visible = true;
            _progress.Value = 0;
            _lblStatus.Text = "Downloading update from GitHub Releases...";

            bool isInstalled = UpdateHelper.IsInstalledCopy();
            string downloadUrl = isInstalled ? _info.SetupDownloadUrl : _info.ExeDownloadUrl;

            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    if (isInstalled)
                    {
                        string tempSetup = Path.Combine(Path.GetTempPath(), "WhatsLiteSetup_Update.exe");
                        UpdateHelper.DownloadFile(downloadUrl, tempSetup, delegate(int pct) {
                            try
                            {
                                this.BeginInvoke(new Action(delegate {
                                    _progress.Value = pct;
                                    _lblStatus.Text = string.Format("Downloading installer... {0}%", pct);
                                }));
                            }
                            catch {}
                        });

                        this.BeginInvoke(new Action(delegate {
                            _lblStatus.Text = "Installing update and restarting...";
                            ProcessStartInfo psi = new ProcessStartInfo();
                            psi.FileName = tempSetup;
                            psi.Arguments = "/S /launch";
                            psi.UseShellExecute = true;
                            Process.Start(psi);

                            if (_onExitForUpdate != null) _onExitForUpdate();
                        }));
                    }
                    else
                    {
                        string tempExe = Path.Combine(Path.GetTempPath(), "WhatsLite_Update.exe");
                        UpdateHelper.DownloadFile(downloadUrl, tempExe, delegate(int pct) {
                            try
                            {
                                this.BeginInvoke(new Action(delegate {
                                    _progress.Value = pct;
                                    _lblStatus.Text = string.Format("Downloading executable... {0}%", pct);
                                }));
                            }
                            catch {}
                        });

                        this.BeginInvoke(new Action(delegate {
                            _lblStatus.Text = "Applying update and restarting...";
                            string currentExe = Application.ExecutablePath;
                            ProcessStartInfo psi = new ProcessStartInfo();
                            psi.FileName = "cmd.exe";
                            psi.Arguments = string.Format("/c ping 127.0.0.1 -n 2 > nul & copy /y \"{0}\" \"{1}\" > nul & del /q \"{0}\" & start \"\" \"{1}\"", tempExe, currentExe);
                            psi.WindowStyle = ProcessWindowStyle.Hidden;
                            psi.CreateNoWindow = true;
                            psi.UseShellExecute = true;
                            Process.Start(psi);

                            if (_onExitForUpdate != null) _onExitForUpdate();
                        }));
                    }
                }
                catch (Exception ex)
                {
                    try
                    {
                        this.BeginInvoke(new Action(delegate {
                            _progress.Visible = false;
                            _lblStatus.Text = "";
                            _btnUpdate.Enabled = true;
                            _btnLater.Enabled = true;
                            _btnSkip.Enabled = true;

                            bool openRelease = StyledStatusDialog.ShowAction(
                                this,
                                "Download Failed",
                                "Could not download the update automatically.",
                                ex.Message,
                                StyledStatusKind.Warning,
                                "Open GitHub",
                                "Close"
                            );
                            if (openRelease && !string.IsNullOrEmpty(_info.ReleasePageUrl))
                            {
                                try { Process.Start(new ProcessStartInfo(_info.ReleasePageUrl) { UseShellExecute = true }); } catch {}
                            }
                        }));
                    }
                    catch {}
                }
            });
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeHelper.ApplyTitleBarTheme(this.Handle, ThemeHelper.IsWindowsDarkTheme());
        }
    }

    public enum StyledStatusKind
    {
        Success,
        Info,
        Warning
    }

    public class StyledStatusDialog : Form
    {
        public static void ShowInfo(IWin32Window owner, string title, string headline, string body, string badgeText, StyledStatusKind kind)
        {
            using (StyledStatusDialog dlg = new StyledStatusDialog(title, headline, body, badgeText, kind, "OK", null))
            {
                if (owner != null) dlg.ShowDialog(owner);
                else dlg.ShowDialog();
            }
        }

        public static bool ShowAction(IWin32Window owner, string title, string headline, string body, StyledStatusKind kind, string primaryBtnText, string secondaryBtnText)
        {
            using (StyledStatusDialog dlg = new StyledStatusDialog(title, headline, body, null, kind, primaryBtnText, secondaryBtnText))
            {
                DialogResult dr = (owner != null) ? dlg.ShowDialog(owner) : dlg.ShowDialog();
                return dr == DialogResult.Yes;
            }
        }

        private StyledStatusDialog(string title, string headline, string body, string badgeText, StyledStatusKind kind, string primaryBtnText, string secondaryBtnText)
        {
            bool isDark = ThemeHelper.IsWindowsDarkTheme();
            Color bg = isDark ? Color.FromArgb(17, 27, 33) : Color.FromArgb(245, 247, 249);
            Color cardBg = isDark ? Color.FromArgb(32, 44, 51) : Color.FromArgb(255, 255, 255);
            Color borderColor = isDark ? Color.FromArgb(42, 57, 66) : Color.FromArgb(218, 224, 228);
            Color fg = isDark ? Color.FromArgb(233, 237, 239) : Color.FromArgb(17, 27, 33);
            Color mutedFg = isDark ? Color.FromArgb(134, 150, 160) : Color.FromArgb(84, 101, 111);
            Color secBtnBg = isDark ? Color.FromArgb(42, 57, 66) : Color.FromArgb(228, 232, 235);

            Color accent = Color.FromArgb(0, 168, 132); // WhatsApp Green
            string glyph = "✓";
            if (kind == StyledStatusKind.Warning)
            {
                accent = Color.FromArgb(245, 166, 35); // Warm Amber
                glyph = "!";
            }
            else if (kind == StyledStatusKind.Info)
            {
                accent = Color.FromArgb(83, 189, 235); // WhatsApp Blue
                glyph = "i";
            }

            this.Text = title;
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ClientSize = new Size(430, 240);
            this.BackColor = bg;
            this.ForeColor = fg;

            // Main inner card
            Panel card = new Panel();
            card.Location = new Point(18, 16);
            card.Size = new Size(394, 156);
            card.BackColor = cardBg;
            card.Paint += delegate(object s, PaintEventArgs e) {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen borderPen = new Pen(borderColor, 1))
                {
                    e.Graphics.DrawRectangle(borderPen, 0, 0, card.Width - 1, card.Height - 1);
                }
                using (SolidBrush topStrip = new SolidBrush(accent))
                {
                    e.Graphics.FillRectangle(topStrip, 0, 0, card.Width, 4);
                }
            };

            // Circular Status Badge
            Panel badgeCircle = new Panel();
            badgeCircle.Location = new Point(20, 26);
            badgeCircle.Size = new Size(48, 48);
            badgeCircle.BackColor = cardBg;
            badgeCircle.Paint += delegate(object s, PaintEventArgs e) {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush circleBrush = new SolidBrush(accent))
                {
                    e.Graphics.FillEllipse(circleBrush, 2, 2, 44, 44);
                }
                using (Font gf = new Font("Segoe UI", 18.0f, FontStyle.Bold))
                using (SolidBrush wb = new SolidBrush(Color.White))
                {
                    StringFormat sf = new StringFormat();
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    e.Graphics.DrawString(glyph, gf, wb, new RectangleF(2, 2, 44, 44), sf);
                }
            };

            Label lblHeadline = new Label();
            lblHeadline.Text = headline;
            lblHeadline.Font = new Font("Segoe UI", 12.5f, FontStyle.Bold);
            lblHeadline.ForeColor = fg;
            lblHeadline.Location = new Point(82, 24);
            lblHeadline.MaximumSize = new Size(295, 0);
            lblHeadline.AutoSize = true;

            Label lblBadge = null;
            int bodyTop = 56;
            if (!string.IsNullOrEmpty(badgeText))
            {
                lblBadge = new Label();
                lblBadge.Text = "  " + badgeText + "  ";
                lblBadge.Font = new Font("Segoe UI", 8.25f, FontStyle.Bold);
                lblBadge.BackColor = Color.FromArgb(isDark ? 10 : 225, isDark ? 60 : 247, isDark ? 50 : 240);
                lblBadge.ForeColor = Color.FromArgb(0, 168, 132);
                lblBadge.Location = new Point(82, 53);
                lblBadge.AutoSize = true;
                lblBadge.Padding = new Padding(2, 2, 2, 2);
                bodyTop = 82;
            }

            Label lblBody = new Label();
            lblBody.Text = body;
            lblBody.Font = new Font("Segoe UI", 9.25f, FontStyle.Regular);
            lblBody.ForeColor = mutedFg;
            lblBody.Location = new Point(82, bodyTop);
            lblBody.Size = new Size(296, 146 - bodyTop);

            card.Controls.Add(badgeCircle);
            card.Controls.Add(lblHeadline);
            if (lblBadge != null) card.Controls.Add(lblBadge);
            card.Controls.Add(lblBody);

            Button btnPrimary = new Button();
            btnPrimary.Text = primaryBtnText ?? "OK";
            btnPrimary.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            btnPrimary.BackColor = accent;
            btnPrimary.ForeColor = Color.White;
            btnPrimary.FlatStyle = FlatStyle.Flat;
            btnPrimary.FlatAppearance.BorderSize = 0;
            btnPrimary.Cursor = Cursors.Hand;
            btnPrimary.Size = new Size(116, 36);
            btnPrimary.Location = new Point(296, 188);
            btnPrimary.DialogResult = string.IsNullOrEmpty(secondaryBtnText) ? DialogResult.OK : DialogResult.Yes;
            btnPrimary.Click += delegate { this.Close(); };

            this.AcceptButton = btnPrimary;
            this.Controls.Add(card);
            this.Controls.Add(btnPrimary);

            if (!string.IsNullOrEmpty(secondaryBtnText))
            {
                Button btnSecondary = new Button();
                btnSecondary.Text = secondaryBtnText;
                btnSecondary.Font = new Font("Segoe UI", 9.5f);
                btnSecondary.BackColor = secBtnBg;
                btnSecondary.ForeColor = fg;
                btnSecondary.FlatStyle = FlatStyle.Flat;
                btnSecondary.FlatAppearance.BorderSize = 0;
                btnSecondary.Cursor = Cursors.Hand;
                btnSecondary.Size = new Size(96, 36);
                btnSecondary.Location = new Point(190, 188);
                btnSecondary.DialogResult = DialogResult.Cancel;
                btnSecondary.Click += delegate { this.Close(); };
                this.CancelButton = btnSecondary;
                this.Controls.Add(btnSecondary);
            }
            else
            {
                this.CancelButton = btnPrimary;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeHelper.ApplyTitleBarTheme(this.Handle, ThemeHelper.IsWindowsDarkTheme());
        }
    }
}
