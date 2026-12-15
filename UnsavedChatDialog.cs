using System;
using System.Drawing;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace WhatsLite
{
    public class UnsavedChatDialog : Form
    {
        private TextBox _txtPhone;
        private TextBox _txtMessage;
        private Button _btnOpen;
        private Button _btnCancel;

        public string TargetUrl { get; private set; }

        public UnsavedChatDialog()
        {
            bool isDark = ThemeHelper.IsWindowsDarkTheme();
            Color bg = isDark ? Color.FromArgb(32, 44, 51) : Color.FromArgb(255, 255, 255);
            Color fg = isDark ? Color.FromArgb(233, 237, 239) : Color.FromArgb(17, 27, 33);
            Color mutedFg = isDark ? Color.FromArgb(134, 150, 160) : Color.FromArgb(84, 101, 111);
            Color inputBg = isDark ? Color.FromArgb(42, 57, 66) : Color.FromArgb(240, 242, 245);
            Color cancelBg = isDark ? Color.FromArgb(42, 57, 66) : Color.FromArgb(233, 237, 239);

            this.Text = "Message Unsaved Number";
            this.FormBorderStyle = FormBorderStyle.FixedDialog;
            this.StartPosition = FormStartPosition.CenterParent;
            this.MaximizeBox = false;
            this.MinimizeBox = false;
            this.ClientSize = new Size(420, 255);
            this.BackColor = bg;
            this.ForeColor = fg;

            Label lblPhone = new Label();
            lblPhone.Text = "Phone Number (include country code):";
            lblPhone.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            lblPhone.ForeColor = fg;
            lblPhone.Location = new Point(20, 18);
            lblPhone.AutoSize = true;

            Label lblHint = new Label();
            lblHint.Text = "Example: +91 98765 43210  or  +1 555 123 4567";
            lblHint.Font = new Font("Segoe UI", 8.25f, FontStyle.Regular);
            lblHint.ForeColor = mutedFg;
            lblHint.Location = new Point(20, 40);
            lblHint.AutoSize = true;

            _txtPhone = new TextBox();
            _txtPhone.Font = new Font("Segoe UI", 10.5f);
            _txtPhone.BackColor = inputBg;
            _txtPhone.ForeColor = fg;
            _txtPhone.BorderStyle = BorderStyle.FixedSingle;
            _txtPhone.Location = new Point(20, 62);
            _txtPhone.Size = new Size(380, 28);

            Label lblMsg = new Label();
            lblMsg.Text = "Initial Message (optional):";
            lblMsg.Font = new Font("Segoe UI", 9.0f, FontStyle.Regular);
            lblMsg.ForeColor = fg;
            lblMsg.Location = new Point(20, 104);
            lblMsg.AutoSize = true;

            _txtMessage = new TextBox();
            _txtMessage.Font = new Font("Segoe UI", 9.5f);
            _txtMessage.BackColor = inputBg;
            _txtMessage.ForeColor = fg;
            _txtMessage.BorderStyle = BorderStyle.FixedSingle;
            _txtMessage.Multiline = true;
            _txtMessage.Location = new Point(20, 126);
            _txtMessage.Size = new Size(380, 62);

            _btnOpen = new Button();
            _btnOpen.Text = "Open Chat";
            _btnOpen.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            _btnOpen.BackColor = Color.FromArgb(0, 168, 132); // WhatsApp Green
            _btnOpen.ForeColor = Color.White;
            _btnOpen.FlatStyle = FlatStyle.Flat;
            _btnOpen.FlatAppearance.BorderSize = 0;
            _btnOpen.Cursor = Cursors.Hand;
            _btnOpen.Location = new Point(202, 204);
            _btnOpen.Size = new Size(105, 34);
            _btnOpen.Click += delegate { SubmitNumber(); };

            _btnCancel = new Button();
            _btnCancel.Text = "Cancel";
            _btnCancel.Font = new Font("Segoe UI", 9.5f);
            _btnCancel.BackColor = cancelBg;
            _btnCancel.ForeColor = fg;
            _btnCancel.FlatStyle = FlatStyle.Flat;
            _btnCancel.FlatAppearance.BorderSize = 0;
            _btnCancel.Cursor = Cursors.Hand;
            _btnCancel.Location = new Point(315, 204);
            _btnCancel.Size = new Size(85, 34);
            _btnCancel.DialogResult = DialogResult.Cancel;
            _btnCancel.Click += delegate { this.Close(); };

            this.AcceptButton = _btnOpen;
            this.CancelButton = _btnCancel;

            this.Controls.Add(lblPhone);
            this.Controls.Add(lblHint);
            this.Controls.Add(_txtPhone);
            this.Controls.Add(lblMsg);
            this.Controls.Add(_txtMessage);
            this.Controls.Add(_btnOpen);
            this.Controls.Add(_btnCancel);
        }

        private void SubmitNumber()
        {
            string raw = _txtPhone.Text ?? "";
            string digits = Regex.Replace(raw, @"[^\d]", "");
            if (digits.StartsWith("00"))
            {
                digits = digits.TrimStart('0');
            }

            if (digits.Length < 7 || digits.Length > 15)
            {
                MessageBox.Show(
                    "Please enter a valid phone number including its country code (7 to 15 digits).",
                    "WhatsLite",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning
                );
                _txtPhone.Focus();
                return;
            }

            string url = "https://web.whatsapp.com/send?phone=" + Uri.EscapeDataString(digits);
            string msg = (_txtMessage.Text ?? "").Trim();
            if (!string.IsNullOrEmpty(msg))
            {
                url += "&text=" + Uri.EscapeDataString(msg);
            }

            TargetUrl = url;
            this.DialogResult = DialogResult.OK;
            this.Close();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            _txtPhone.Focus();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ThemeHelper.ApplyTitleBarTheme(this.Handle, ThemeHelper.IsWindowsDarkTheme());
        }
    }
}
