using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MstscPlus
{
    /// <summary>
    /// Modern, DPI-aware connection dialog with card layout, saved credentials,
    /// virtual desktop targeting, microphone redirection, and .rdp import/export.
    /// </summary>
    public class ConnectDialog : Form
    {
        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private Panel headerPanel;
        private Panel footerPanel;
        private Panel cardConn;
        private Panel cardDisplay;

        private ComboBox cmbServer;
        private TextBox txtUserName;
        private TextBox txtPassword;
        private Button btnTogglePassword;
        private CheckBox chkRememberPassword;

        private ComboBox cmbScale;
        private CheckBox chkTargetDesktop;
        private ComboBox cmbTargetDesktop;
        private CheckBox chkAutoResize;
        private CheckBox chkStartFullScreen;
        private CheckBox chkClipboard;
        private CheckBox chkDrives;
        private CheckBox chkMicrophone;
        private CheckBox chkSmartSizing;

        private Button btnOpenRdp;
        private Button btnSaveRdp;
        private Button btnConnect;
        private Button btnCancel;

        private readonly AppSettingsStore settings;
        private RdpConnectionConfig workingConfig;
        private uint currentDpi = 96;
        private Icon appIcon;
        private string lastLoadedCredHost = string.Empty;

        public RdpConnectionConfig ResultConfig { get; private set; }

        private sealed class ScaleChoice
        {
            public int Value { get; private set; }
            public string Text { get; private set; }

            public ScaleChoice(int value, string text)
            {
                Value = value;
                Text = text;
            }

            public override string ToString()
            {
                return Text;
            }
        }

        private sealed class DesktopChoice
        {
            public int Index { get; private set; }
            public string Text { get; private set; }

            public DesktopChoice(int index, string text)
            {
                Index = index;
                Text = text;
            }

            public override string ToString()
            {
                return Text;
            }
        }

        public ConnectDialog(AppSettingsStore settings, RdpConnectionConfig initialConfig)
        {
            this.settings = settings ?? new AppSettingsStore();
            this.workingConfig = initialConfig ?? new RdpConnectionConfig();

            currentDpi = DetectInitialDpi();
            try
            {
                appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (appIcon != null)
                {
                    Icon = appIcon;
                }
            }
            catch
            {
                appIcon = null;
            }

            InitializeUi();
            PopulateFromConfig(this.workingConfig);
        }

        private uint DetectInitialDpi()
        {
            try
            {
                CreateHandle();
                uint d = GetDpiForWindow(Handle);
                if (d >= 96)
                {
                    return d;
                }
            }
            catch
            {
                // Fallback to Graphics.DpiX.
            }

            using (Graphics g = CreateGraphics())
            {
                return (uint)Math.Max(96, (int)Math.Round(g.DpiX));
            }
        }

        private int S(int px96)
        {
            return Math.Max(1, (int)Math.Round(px96 * (currentDpi / 96.0)));
        }

        private Font PxFont(float px96, FontStyle style)
        {
            float px = Math.Max(9F, px96 * (currentDpi / 96.0F));
            return new Font("Microsoft YaHei UI", px, style, GraphicsUnit.Pixel);
        }

        private void InitializeUi()
        {
            Text = "远程桌面连接 (MstscPlus)";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(243, 246, 250);
            Font = PxFont(12.5F, FontStyle.Regular);
            ClientSize = new Size(S(540), S(556));

            Font labelFont = PxFont(12.5F, FontStyle.Regular);
            Font hintFont = PxFont(11.0F, FontStyle.Regular);
            Font sectionFont = PxFont(12.5F, FontStyle.Bold);
            Font btnFont = PxFont(12.5F, FontStyle.Regular);
            Font primaryBtnFont = PxFont(12.5F, FontStyle.Bold);

            // Header banner
            headerPanel = new Panel();
            headerPanel.Dock = DockStyle.Top;
            headerPanel.Height = S(68);
            headerPanel.Paint += OnHeaderPaint;
            Controls.Add(headerPanel);

            // Footer action bar
            footerPanel = new Panel();
            footerPanel.Dock = DockStyle.Bottom;
            footerPanel.Height = S(56);
            footerPanel.BackColor = Color.White;
            footerPanel.Paint += OnFooterPaint;
            Controls.Add(footerPanel);

            btnOpenRdp = CreateSecondaryButton("打开 .rdp", S(18), S(12), S(92), S(32), btnFont);
            btnOpenRdp.Click += OnOpenRdpClick;
            footerPanel.Controls.Add(btnOpenRdp);

            btnSaveRdp = CreateSecondaryButton("保存 .rdp", S(118), S(12), S(92), S(32), btnFont);
            btnSaveRdp.Click += OnSaveRdpClick;
            footerPanel.Controls.Add(btnSaveRdp);

            btnConnect = new Button();
            btnConnect.Text = "连接";
            btnConnect.Font = primaryBtnFont;
            btnConnect.Location = new Point(S(334), S(12));
            btnConnect.Size = new Size(S(92), S(32));
            btnConnect.FlatStyle = FlatStyle.Flat;
            btnConnect.FlatAppearance.BorderSize = 0;
            btnConnect.BackColor = Color.FromArgb(29, 95, 167);
            btnConnect.ForeColor = Color.White;
            btnConnect.Cursor = Cursors.Hand;
            btnConnect.Click += OnConnectClick;
            footerPanel.Controls.Add(btnConnect);

            btnCancel = CreateSecondaryButton("取消", S(434), S(12), S(88), S(32), btnFont);
            btnCancel.DialogResult = DialogResult.Cancel;
            footerPanel.Controls.Add(btnCancel);

            int cardX = S(18);
            int cardW = S(504);

            // Card 1: Connection & Credentials
            cardConn = CreateCardPanel(cardX, S(82), cardW, S(198));
            Controls.Add(cardConn);

            Label lblSec1 = new Label();
            lblSec1.Text = "连接与凭据";
            lblSec1.Font = sectionFont;
            lblSec1.ForeColor = Color.FromArgb(24, 72, 134);
            lblSec1.Location = new Point(S(16), S(10));
            lblSec1.Size = new Size(S(200), S(20));
            cardConn.Controls.Add(lblSec1);

            int lx = S(16);
            int lw = S(78);
            int ix = S(98);
            int iw = S(390);

            Label lblServer = new Label();
            lblServer.Text = "计算机:";
            lblServer.Font = labelFont;
            lblServer.Location = new Point(lx, S(39));
            lblServer.Size = new Size(lw, S(22));
            cardConn.Controls.Add(lblServer);

            cmbServer = new ComboBox();
            cmbServer.Font = labelFont;
            cmbServer.Location = new Point(ix, S(36));
            cmbServer.Size = new Size(iw, S(26));
            cmbServer.DropDownStyle = ComboBoxStyle.DropDown;
            for (int i = 0; i < settings.RecentServers.Count; i++)
            {
                cmbServer.Items.Add(settings.RecentServers[i]);
            }
            cmbServer.SelectedIndexChanged += OnServerChanged;
            cmbServer.Leave += OnServerChanged;
            cardConn.Controls.Add(cmbServer);

            Label lblUser = new Label();
            lblUser.Text = "用户名:";
            lblUser.Font = labelFont;
            lblUser.Location = new Point(lx, S(75));
            lblUser.Size = new Size(lw, S(22));
            cardConn.Controls.Add(lblUser);

            txtUserName = new TextBox();
            txtUserName.Font = labelFont;
            txtUserName.Location = new Point(ix, S(72));
            txtUserName.Size = new Size(iw, S(24));
            txtUserName.BorderStyle = BorderStyle.FixedSingle;
            cardConn.Controls.Add(txtUserName);

            Label lblUserHint = new Label();
            lblUserHint.Text = "支持 DOMAIN\\user 或 UPN，留空则使用 Windows 凭据弹窗";
            lblUserHint.Font = hintFont;
            lblUserHint.ForeColor = Color.FromArgb(115, 126, 142);
            lblUserHint.Location = new Point(ix, S(100));
            lblUserHint.Size = new Size(iw, S(18));
            cardConn.Controls.Add(lblUserHint);

            Label lblPwd = new Label();
            lblPwd.Text = "密码:";
            lblPwd.Font = labelFont;
            lblPwd.Location = new Point(lx, S(127));
            lblPwd.Size = new Size(lw, S(22));
            cardConn.Controls.Add(lblPwd);

            txtPassword = new TextBox();
            txtPassword.Font = labelFont;
            txtPassword.Location = new Point(ix, S(124));
            txtPassword.Size = new Size(S(324), S(24));
            txtPassword.BorderStyle = BorderStyle.FixedSingle;
            txtPassword.UseSystemPasswordChar = true;
            cardConn.Controls.Add(txtPassword);

            btnTogglePassword = CreateSecondaryButton("显示", ix + S(330), S(123), S(60), S(25), hintFont);
            btnTogglePassword.Click += OnTogglePasswordClick;
            cardConn.Controls.Add(btnTogglePassword);

            chkRememberPassword = new CheckBox();
            chkRememberPassword.Text = "记住密码（本机 DPAPI 加密保存）";
            chkRememberPassword.Font = labelFont;
            chkRememberPassword.Location = new Point(ix, S(158));
            chkRememberPassword.Size = new Size(iw, S(24));
            cardConn.Controls.Add(chkRememberPassword);

            // Card 2: Display & Device Options
            cardDisplay = CreateCardPanel(cardX, S(292), cardW, S(194));
            Controls.Add(cardDisplay);

            Label lblSec2 = new Label();
            lblSec2.Text = "显示与设备选项";
            lblSec2.Font = sectionFont;
            lblSec2.ForeColor = Color.FromArgb(24, 72, 134);
            lblSec2.Location = new Point(S(16), S(10));
            lblSec2.Size = new Size(S(200), S(20));
            cardDisplay.Controls.Add(lblSec2);

            Label lblScale = new Label();
            lblScale.Text = "固定缩放:";
            lblScale.Font = labelFont;
            lblScale.Location = new Point(lx, S(39));
            lblScale.Size = new Size(lw, S(22));
            cardDisplay.Controls.Add(lblScale);

            cmbScale = new ComboBox();
            cmbScale.Font = labelFont;
            cmbScale.Location = new Point(ix, S(36));
            cmbScale.Size = new Size(iw, S(26));
            cmbScale.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbScale.Items.Add(new ScaleChoice(0, "自动匹配本机 DPI (固定)"));
            cmbScale.Items.Add(new ScaleChoice(100, "100%"));
            cmbScale.Items.Add(new ScaleChoice(125, "125%"));
            cmbScale.Items.Add(new ScaleChoice(150, "150%"));
            cmbScale.Items.Add(new ScaleChoice(175, "175%"));
            cmbScale.Items.Add(new ScaleChoice(200, "200%"));
            cardDisplay.Controls.Add(cmbScale);

            chkTargetDesktop = new CheckBox();
            chkTargetDesktop.Text = "显示在 Windows 虚拟桌面:";
            chkTargetDesktop.Font = labelFont;
            chkTargetDesktop.Location = new Point(S(16), S(72));
            chkTargetDesktop.Size = new Size(S(198), S(24));
            chkTargetDesktop.CheckedChanged += OnTargetDesktopCheckedChanged;
            cardDisplay.Controls.Add(chkTargetDesktop);

            cmbTargetDesktop = new ComboBox();
            cmbTargetDesktop.Font = labelFont;
            cmbTargetDesktop.Location = new Point(S(218), S(70));
            cmbTargetDesktop.Size = new Size(S(270), S(26));
            cmbTargetDesktop.DropDownStyle = ComboBoxStyle.DropDownList;
            cardDisplay.Controls.Add(cmbTargetDesktop);

            int col1X = S(16);
            int col1W = S(238);
            int col2X = S(264);
            int col2W = S(224);

            chkAutoResize = new CheckBox();
            chkAutoResize.Text = "调整窗口时自动适应分辨率";
            chkAutoResize.Font = labelFont;
            chkAutoResize.Location = new Point(col1X, S(104));
            chkAutoResize.Size = new Size(col1W, S(24));
            cardDisplay.Controls.Add(chkAutoResize);

            chkStartFullScreen = new CheckBox();
            chkStartFullScreen.Text = "启动时全屏最大化";
            chkStartFullScreen.Font = labelFont;
            chkStartFullScreen.Location = new Point(col2X, S(104));
            chkStartFullScreen.Size = new Size(col2W, S(24));
            cardDisplay.Controls.Add(chkStartFullScreen);

            chkClipboard = new CheckBox();
            chkClipboard.Text = "共享剪贴板";
            chkClipboard.Font = labelFont;
            chkClipboard.Location = new Point(col1X, S(132));
            chkClipboard.Size = new Size(col1W, S(24));
            cardDisplay.Controls.Add(chkClipboard);

            chkDrives = new CheckBox();
            chkDrives.Text = "映射本地磁盘";
            chkDrives.Font = labelFont;
            chkDrives.Location = new Point(col2X, S(132));
            chkDrives.Size = new Size(col2W, S(24));
            cardDisplay.Controls.Add(chkDrives);

            chkMicrophone = new CheckBox();
            chkMicrophone.Text = "带入麦克风 (Mic)";
            chkMicrophone.Font = labelFont;
            chkMicrophone.Location = new Point(col1X, S(160));
            chkMicrophone.Size = new Size(col1W, S(24));
            cardDisplay.Controls.Add(chkMicrophone);

            chkSmartSizing = new CheckBox();
            chkSmartSizing.Text = "智能拉伸 (兼容旧版系统)";
            chkSmartSizing.Font = labelFont;
            chkSmartSizing.Location = new Point(col2X, S(160));
            chkSmartSizing.Size = new Size(col2W, S(24));
            cardDisplay.Controls.Add(chkSmartSizing);

            AcceptButton = btnConnect;
            CancelButton = btnCancel;
        }

        private Panel CreateCardPanel(int x, int y, int w, int h)
        {
            Panel panel = new Panel();
            panel.Location = new Point(x, y);
            panel.Size = new Size(w, h);
            panel.BackColor = Color.White;
            panel.Paint += OnCardPaint;
            return panel;
        }

        private Button CreateSecondaryButton(string text, int x, int y, int w, int h, Font font)
        {
            Button btn = new Button();
            btn.Text = text;
            btn.Font = font;
            btn.Location = new Point(x, y);
            btn.Size = new Size(w, h);
            btn.FlatStyle = FlatStyle.Flat;
            btn.FlatAppearance.BorderSize = 1;
            btn.FlatAppearance.BorderColor = Color.FromArgb(205, 214, 226);
            btn.BackColor = Color.FromArgb(248, 250, 252);
            btn.ForeColor = Color.FromArgb(40, 50, 65);
            btn.Cursor = Cursors.Hand;
            return btn;
        }

        private void OnHeaderPaint(object sender, PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.HighQuality;
            Rectangle rc = headerPanel.ClientRectangle;
            if (rc.Width <= 0 || rc.Height <= 0)
            {
                return;
            }

            using (LinearGradientBrush brush = new LinearGradientBrush(
                rc,
                Color.FromArgb(23, 72, 134),
                Color.FromArgb(37, 102, 181),
                0F))
            {
                g.FillRectangle(brush, rc);
            }

            if (appIcon != null)
            {
                int iconSize = S(36);
                Rectangle iconRect = new Rectangle(S(20), S(16), iconSize, iconSize);
                try
                {
                    using (Icon sizedIcon = new Icon(appIcon, new Size(iconSize, iconSize)))
                    {
                        g.DrawIcon(sizedIcon, iconRect);
                    }
                }
                catch
                {
                    g.DrawIcon(appIcon, iconRect);
                }
            }

            using (Font titleFont = PxFont(16.0F, FontStyle.Bold))
            using (Font subFont = PxFont(11.5F, FontStyle.Regular))
            {
                TextRenderer.DrawText(
                    g,
                    "MstscPlus 远程桌面连接",
                    titleFont,
                    new Rectangle(S(68), S(12), rc.Width - S(84), S(26)),
                    Color.White,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

                TextRenderer.DrawText(
                    g,
                    "原生 mstsc 引擎 · 窗口自适应分辨率 · 固定高清缩放",
                    subFont,
                    new Rectangle(S(68), S(38), rc.Width - S(84), S(20)),
                    Color.FromArgb(212, 230, 251),
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }

        private void OnCardPaint(object sender, PaintEventArgs e)
        {
            Panel p = sender as Panel;
            if (p == null)
            {
                return;
            }
            using (Pen pen = new Pen(Color.FromArgb(218, 226, 236), 1F))
            {
                e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1);
            }
        }

        private void OnFooterPaint(object sender, PaintEventArgs e)
        {
            using (Pen pen = new Pen(Color.FromArgb(222, 228, 237), 1F))
            {
                e.Graphics.DrawLine(pen, 0, 0, footerPanel.Width, 0);
            }
        }

        private void PopulateDesktopChoices(int selectedIndex)
        {
            cmbTargetDesktop.Items.Clear();
            List<DesktopInfo> desktops = VirtualDesktopHelper.GetDesktops(Handle);
            int maxIndex = Math.Max(desktops.Count, selectedIndex >= 1 ? selectedIndex : 1);

            for (int i = 1; i <= maxIndex; i++)
            {
                string label;
                if (i <= desktops.Count)
                {
                    label = desktops[i - 1].DisplayName;
                }
                else
                {
                    label = string.Format("桌面 {0} (当前未创建)", i);
                }
                cmbTargetDesktop.Items.Add(new DesktopChoice(i, label));
            }

            int pick = 0;
            for (int i = 0; i < cmbTargetDesktop.Items.Count; i++)
            {
                DesktopChoice item = cmbTargetDesktop.Items[i] as DesktopChoice;
                if (item != null && item.Index == selectedIndex)
                {
                    pick = i;
                    break;
                }
            }
            if (cmbTargetDesktop.Items.Count > 0)
            {
                cmbTargetDesktop.SelectedIndex = pick;
            }
        }

        private void PopulateFromConfig(RdpConnectionConfig cfg)
        {
            cmbServer.Text = cfg.GetDisplayHost();
            if (!string.IsNullOrEmpty(cfg.Domain) && !string.IsNullOrEmpty(cfg.UserName))
            {
                txtUserName.Text = string.Format("{0}\\{1}", cfg.Domain, cfg.UserName);
            }
            else
            {
                txtUserName.Text = cfg.UserName ?? string.Empty;
            }

            int selectedScaleIdx = 0;
            for (int i = 0; i < cmbScale.Items.Count; i++)
            {
                ScaleChoice choice = cmbScale.Items[i] as ScaleChoice;
                if (choice != null && choice.Value == cfg.ScaleFactor)
                {
                    selectedScaleIdx = i;
                    break;
                }
            }
            cmbScale.SelectedIndex = selectedScaleIdx;

            PopulateDesktopChoices(cfg.TargetDesktopIndex);
            chkTargetDesktop.Checked = cfg.UseTargetDesktop;
            cmbTargetDesktop.Enabled = cfg.UseTargetDesktop;

            chkAutoResize.Checked = cfg.AutoResize;
            chkStartFullScreen.Checked = cfg.StartFullScreen;
            chkClipboard.Checked = cfg.RedirectClipboard;
            chkDrives.Checked = cfg.RedirectDrives;
            chkMicrophone.Checked = cfg.RedirectMicrophone;
            chkSmartSizing.Checked = cfg.SmartSizing;

            if (!string.IsNullOrEmpty(cfg.Password))
            {
                txtPassword.Text = cfg.Password;
                chkRememberPassword.Checked = cfg.RememberPassword;
            }
            else
            {
                TryLoadSavedCredentialsForHost(cfg.GetDisplayHost(), true);
            }
        }

        private void TryLoadSavedCredentialsForHost(string hostDisplay, bool initialLoad)
        {
            string normalized = (hostDisplay ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(normalized))
            {
                return;
            }
            if (!initialLoad && string.Equals(normalized, lastLoadedCredHost, StringComparison.Ordinal))
            {
                return;
            }
            lastLoadedCredHost = normalized;

            string savedUser;
            string savedPwd;
            if (CredentialStore.TryLoad(normalized, out savedUser, out savedPwd))
            {
                if (!string.IsNullOrEmpty(savedUser))
                {
                    txtUserName.Text = savedUser;
                }
                txtPassword.Text = savedPwd;
                chkRememberPassword.Checked = true;
            }
            else if (!initialLoad)
            {
                txtPassword.Text = string.Empty;
                chkRememberPassword.Checked = false;
            }
            else
            {
                chkRememberPassword.Checked = workingConfig.RememberPassword;
            }
        }

        private void OnServerChanged(object sender, EventArgs e)
        {
            string host;
            int port;
            RdpConnectionConfig.ParseHostAndPort(cmbServer.Text, out host, out port);
            if (!string.IsNullOrEmpty(host))
            {
                RdpConnectionConfig tmp = new RdpConnectionConfig();
                tmp.Server = host;
                tmp.Port = port;
                TryLoadSavedCredentialsForHost(tmp.GetDisplayHost(), false);
            }
        }

        private void OnTogglePasswordClick(object sender, EventArgs e)
        {
            txtPassword.UseSystemPasswordChar = !txtPassword.UseSystemPasswordChar;
            btnTogglePassword.Text = txtPassword.UseSystemPasswordChar ? "显示" : "隐藏";
        }

        private void OnTargetDesktopCheckedChanged(object sender, EventArgs e)
        {
            cmbTargetDesktop.Enabled = chkTargetDesktop.Checked;
        }

        private bool TryBuildConfig(out RdpConnectionConfig cfg)
        {
            cfg = null;
            string rawServer = cmbServer.Text.Trim();
            if (string.IsNullOrEmpty(rawServer))
            {
                MessageBox.Show(this, "请输入要连接的远程计算机 IP 或主机名。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cmbServer.Focus();
                return false;
            }

            cfg = new RdpConnectionConfig();
            string host;
            int port;
            RdpConnectionConfig.ParseHostAndPort(rawServer, out host, out port);
            if (string.IsNullOrEmpty(host))
            {
                MessageBox.Show(this, "计算机地址格式无效，请检查后重试。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                cmbServer.Focus();
                return false;
            }
            cfg.Server = host;
            cfg.Port = port;

            string domain;
            string user;
            RdpConnectionConfig.ParseDomainAndUser(txtUserName.Text, out domain, out user);
            cfg.Domain = domain;
            cfg.UserName = user;
            cfg.Password = txtPassword.Text;

            ScaleChoice scaleChoice = cmbScale.SelectedItem as ScaleChoice;
            cfg.ScaleFactor = scaleChoice != null ? scaleChoice.Value : 0;

            DesktopChoice desktopChoice = cmbTargetDesktop.SelectedItem as DesktopChoice;
            cfg.UseTargetDesktop = chkTargetDesktop.Checked;
            cfg.TargetDesktopIndex = desktopChoice != null ? desktopChoice.Index : 1;

            cfg.AutoResize = chkAutoResize.Checked;
            cfg.StartFullScreen = chkStartFullScreen.Checked;
            cfg.RedirectClipboard = chkClipboard.Checked;
            cfg.RedirectDrives = chkDrives.Checked;
            cfg.RedirectMicrophone = chkMicrophone.Checked;
            cfg.SmartSizing = chkSmartSizing.Checked;
            cfg.RememberPassword = chkRememberPassword.Checked;

            cfg.WindowWidth = workingConfig.WindowWidth;
            cfg.WindowHeight = workingConfig.WindowHeight;
            cfg.AudioMode = workingConfig.AudioMode;
            return true;
        }

        private void OnOpenRdpClick(object sender, EventArgs e)
        {
            using (OpenFileDialog ofd = new OpenFileDialog())
            {
                ofd.Filter = "远程桌面文件 (*.rdp)|*.rdp|所有文件 (*.*)|*.*";
                ofd.Title = "打开 .rdp 配置文件";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        RdpConnectionConfig loaded = RdpConnectionConfig.LoadFromRdpFile(ofd.FileName);
                        workingConfig = loaded;
                        lastLoadedCredHost = string.Empty;
                        PopulateFromConfig(loaded);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "读取 .rdp 文件失败：\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void OnSaveRdpClick(object sender, EventArgs e)
        {
            RdpConnectionConfig cfg;
            if (!TryBuildConfig(out cfg))
            {
                return;
            }

            using (SaveFileDialog sfd = new SaveFileDialog())
            {
                sfd.Filter = "远程桌面文件 (*.rdp)|*.rdp";
                sfd.Title = "保存 .rdp 配置文件";
                sfd.FileName = cfg.Server.Replace(':', '_') + ".rdp";
                if (sfd.ShowDialog(this) == DialogResult.OK)
                {
                    try
                    {
                        RdpConnectionConfig.SaveToRdpFile(sfd.FileName, cfg);
                        MessageBox.Show(this, "已保存配置文件：\n" + sfd.FileName, Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "保存 .rdp 文件失败：\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void OnConnectClick(object sender, EventArgs e)
        {
            RdpConnectionConfig cfg;
            if (!TryBuildConfig(out cfg))
            {
                return;
            }

            string hostKey = cfg.GetDisplayHost();
            if (cfg.RememberPassword && !string.IsNullOrEmpty(cfg.Password))
            {
                string fullUser = !string.IsNullOrEmpty(cfg.Domain) && !string.IsNullOrEmpty(cfg.UserName)
                    ? string.Format("{0}\\{1}", cfg.Domain, cfg.UserName)
                    : (cfg.UserName ?? string.Empty);
                CredentialStore.Save(hostKey, fullUser, cfg.Password);
            }
            else if (!cfg.RememberPassword)
            {
                CredentialStore.Remove(hostKey);
            }

            ResultConfig = cfg;
            DialogResult = DialogResult.OK;
            Close();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && appIcon != null)
            {
                appIcon.Dispose();
                appIcon = null;
            }
            base.Dispose(disposing);
        }
    }
}
