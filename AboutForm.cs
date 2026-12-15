using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;

namespace WhatsLite
{
    public class AboutForm : Form
    {
        private Button _btnCheckUpdates;
        private WindowSettings _settings;
        private Action _onExitForUpdate;

        public AboutForm(Bitmap appIconBmp, WindowSettings settings = null, Action onExitForUpdate = null)
        {
            _settings = settings;
            _onExitForUpdate = onExitForUpdate;

            this.Text = "About WhatsLite";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ClientSize = new Size(500, 490);
            this.BackColor = Color.FromArgb(17, 27, 33); // #111b21 WhatsApp dark
            this.ForeColor = Color.FromArgb(233, 237, 239); // #e9edef

            // 1. Header with Icon and App Name
            PictureBox picIcon = new PictureBox();
            picIcon.Location = new Point(24, 20);
            picIcon.Size = new Size(56, 56);
            picIcon.SizeMode = PictureBoxSizeMode.Zoom;
            if (appIconBmp != null)
            {
                picIcon.Image = appIconBmp;
            }

            Label lblTitle = new Label();
            lblTitle.Text = "WhatsLite";
            lblTitle.Font = new Font("Segoe UI", 16.5f, FontStyle.Bold);
            lblTitle.ForeColor = Color.FromArgb(233, 237, 239);
            lblTitle.Location = new Point(92, 18);
            lblTitle.AutoSize = true;

            Label lblVersion = new Label();
            lblVersion.Text = "Version 1.4 — Native Desktop Client";
            lblVersion.Font = new Font("Segoe UI", 9.5f, FontStyle.Regular);
            lblVersion.ForeColor = Color.FromArgb(0, 168, 132); // #00a884 WhatsApp green
            lblVersion.Location = new Point(94, 54);
            lblVersion.AutoSize = true;

            // 2. Creator Card
            Panel pnlCreator = new Panel();
            pnlCreator.Location = new Point(24, 94);
            pnlCreator.Size = new Size(452, 74);
            pnlCreator.BackColor = Color.FromArgb(32, 44, 51); // #202c33
            pnlCreator.Paint += delegate(object s, PaintEventArgs e) {
                using (Pen borderPen = new Pen(Color.FromArgb(42, 57, 66), 1))
                {
                    e.Graphics.DrawRectangle(borderPen, 0, 0, pnlCreator.Width - 1, pnlCreator.Height - 1);
                }
            };

            Label lblCreatedBy = new Label();
            lblCreatedBy.Text = "CREATED & DEVELOPED BY";
            lblCreatedBy.UseMnemonic = false; // Show literal '&' without Windows mnemonic hiding
            lblCreatedBy.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold);
            lblCreatedBy.ForeColor = Color.FromArgb(134, 150, 160); // #8696a0
            lblCreatedBy.Location = new Point(16, 12);
            lblCreatedBy.AutoSize = true;

            Label lblAuthor = new Label();
            lblAuthor.Text = "Mr. Dipendu Das";
            lblAuthor.Font = new Font("Segoe UI", 13.5f, FontStyle.Bold);
            lblAuthor.ForeColor = Color.FromArgb(0, 168, 132); // WhatsApp Green
            lblAuthor.Location = new Point(15, 32);
            lblAuthor.AutoSize = true;

            pnlCreator.Controls.Add(lblCreatedBy);
            pnlCreator.Controls.Add(lblAuthor);

            // 3. Description Card
            Panel pnlDesc = new Panel();
            pnlDesc.Location = new Point(24, 184);
            pnlDesc.Size = new Size(452, 226);
            pnlDesc.BackColor = Color.FromArgb(32, 44, 51);
            pnlDesc.Paint += delegate(object s, PaintEventArgs e) {
                using (Pen borderPen = new Pen(Color.FromArgb(42, 57, 66), 1))
                {
                    e.Graphics.DrawRectangle(borderPen, 0, 0, pnlDesc.Width - 1, pnlDesc.Height - 1);
                }
            };

            Label lblDescHeader = new Label();
            lblDescHeader.Text = "ABOUT THIS APP";
            lblDescHeader.Font = new Font("Segoe UI", 8.0f, FontStyle.Bold);
            lblDescHeader.ForeColor = Color.FromArgb(134, 150, 160);
            lblDescHeader.Location = new Point(16, 12);
            lblDescHeader.AutoSize = true;

            Label lblDescText = new Label();
            lblDescText.Text = "WhatsLite is an ultra-fast, native Windows desktop client for WhatsApp Web built using Microsoft's evergreen WebView2 engine.\n\n• True multi-account isolation & privacy blur mode\n• Direct unsaved number messaging & whatsapp:// links\n• Automatic GitHub Releases updates & offline screen\n• Sub-second startup & zero bundled Electron bloat";
            lblDescText.Font = new Font("Segoe UI", 9.25f);
            lblDescText.ForeColor = Color.FromArgb(209, 215, 219);
            lblDescText.Location = new Point(16, 36);
            lblDescText.Size = new Size(420, 175);

            pnlDesc.Controls.Add(lblDescHeader);
            pnlDesc.Controls.Add(lblDescText);

            // 4. Check for Updates Button & Back Button
            _btnCheckUpdates = new Button();
            _btnCheckUpdates.Text = "🔄  Check for Updates";
            _btnCheckUpdates.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _btnCheckUpdates.BackColor = Color.FromArgb(32, 44, 51);
            _btnCheckUpdates.ForeColor = Color.FromArgb(233, 237, 239);
            _btnCheckUpdates.FlatStyle = FlatStyle.Flat;
            _btnCheckUpdates.FlatAppearance.BorderSize = 1;
            _btnCheckUpdates.FlatAppearance.BorderColor = Color.FromArgb(42, 57, 66);
            _btnCheckUpdates.Location = new Point(24, 426);
            _btnCheckUpdates.Size = new Size(196, 42);
            _btnCheckUpdates.Cursor = Cursors.Hand;
            _btnCheckUpdates.Click += delegate { RunUpdateCheck(); };

            Button btnBack = new Button();
            btnBack.Text = "←  Back";
            btnBack.Font = new Font("Segoe UI", 10.0f, FontStyle.Bold);
            btnBack.BackColor = Color.FromArgb(0, 168, 132); // #00a884 WhatsApp Green
            btnBack.ForeColor = Color.White;
            btnBack.FlatStyle = FlatStyle.Flat;
            btnBack.FlatAppearance.BorderSize = 0;
            btnBack.Location = new Point(346, 426);
            btnBack.Size = new Size(130, 42);
            btnBack.Cursor = Cursors.Hand;
            btnBack.DialogResult = DialogResult.OK;
            btnBack.Click += delegate { this.Close(); };

            this.AcceptButton = btnBack;
            this.CancelButton = btnBack;

            this.Controls.Add(picIcon);
            this.Controls.Add(lblTitle);
            this.Controls.Add(lblVersion);
            this.Controls.Add(pnlCreator);
            this.Controls.Add(pnlDesc);
            this.Controls.Add(_btnCheckUpdates);
            this.Controls.Add(btnBack);
        }

        private void RunUpdateCheck()
        {
            _btnCheckUpdates.Enabled = false;
            _btnCheckUpdates.Text = "⏳  Checking...";

            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    if (!NetworkInterface.GetIsNetworkAvailable())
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
                        return;
                    }

                    string err;
                    UpdateInfo info = UpdateHelper.CheckForUpdate(out err);

                    if (_settings != null)
                    {
                        _settings.LastUpdateCheckTicks = DateTime.UtcNow.Ticks;
                        _settings.Save();
                    }

                    if (info == null || info.Version == null)
                    {
                        this.BeginInvoke(new Action(delegate {
                            string detail = string.IsNullOrEmpty(err)
                                ? "Could not retrieve release details from GitHub Releases (dasdip/WhatsLite)."
                                : err;
                            StyledStatusDialog.ShowInfo(
                                this,
                                "WhatsLite Updates",
                                "Update Check Failed",
                                detail,
                                "GitHub Releases",
                                StyledStatusKind.Warning
                            );
                        }));
                        return;
                    }

                    Version current = UpdateHelper.GetCurrentVersion();
                    if (info.Version > current)
                    {
                        this.BeginInvoke(new Action(delegate {
                            using (UpdatePromptDialog dlg = new UpdatePromptDialog(info, _onExitForUpdate))
                            {
                                dlg.ShowDialog(this);
                                if (dlg.SkipRequested && _settings != null)
                                {
                                    _settings.SkippedUpdateVersion = info.TagName;
                                    _settings.Save();
                                }
                            }
                        }));
                    }
                    else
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
                    try
                    {
                        if (!this.IsDisposed)
                        {
                            this.BeginInvoke(new Action(delegate {
                                _btnCheckUpdates.Enabled = true;
                                _btnCheckUpdates.Text = "🔄  Check for Updates";
                            }));
                        }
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
}
