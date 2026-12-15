using System;
using System.Drawing;
using System.Windows.Forms;

namespace MstscPlus
{
    /// <summary>
    /// Compact mstsc-style connection dialog for entering remote host, credentials, and display settings.
    /// </summary>
    public class ConnectDialog : Form
    {
        private ComboBox cmbServer;
        private TextBox txtUserName;
        private TextBox txtPassword;
        private ComboBox cmbScale;
        private CheckBox chkAutoResize;
        private CheckBox chkClipboard;
        private CheckBox chkDrives;
        private CheckBox chkSmartSizing;
        private Button btnOpenRdp;
        private Button btnSaveRdp;
        private Button btnConnect;
        private Button btnCancel;

        private readonly AppSettingsStore settings;
        private RdpConnectionConfig workingConfig;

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

        public ConnectDialog(AppSettingsStore settings, RdpConnectionConfig initialConfig)
        {
            this.settings = settings ?? new AppSettingsStore();
            this.workingConfig = initialConfig ?? new RdpConnectionConfig();
            InitializeUi();
            PopulateFromConfig(this.workingConfig);
        }

        private void InitializeUi()
        {
            Text = "远程桌面连接 (MstscPlus)";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = true;
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Regular);
            ClientSize = new Size(468, 344);

            Label lblBanner = new Label();
            lblBanner.Text = "基于系统原生 mstsc 引擎 · 支持拖动窗口自适应分辨率与固定高清缩放";
            lblBanner.ForeColor = Color.FromArgb(64, 80, 100);
            lblBanner.Location = new Point(18, 14);
            lblBanner.Size = new Size(432, 22);
            Controls.Add(lblBanner);

            int labelX = 18;
            int inputX = 114;
            int inputW = 334;
            int y = 46;
            int rowH = 34;

            Label lblServer = new Label();
            lblServer.Text = "计算机(C):";
            lblServer.Location = new Point(labelX, y + 4);
            lblServer.Size = new Size(92, 20);
            Controls.Add(lblServer);

            cmbServer = new ComboBox();
            cmbServer.Location = new Point(inputX, y);
            cmbServer.Size = new Size(inputW, 24);
            cmbServer.DropDownStyle = ComboBoxStyle.DropDown;
            for (int i = 0; i < settings.RecentServers.Count; i++)
            {
                cmbServer.Items.Add(settings.RecentServers[i]);
            }
            Controls.Add(cmbServer);
            y += rowH;

            Label lblUser = new Label();
            lblUser.Text = "用户名(U):";
            lblUser.Location = new Point(labelX, y + 4);
            lblUser.Size = new Size(92, 20);
            Controls.Add(lblUser);

            txtUserName = new TextBox();
            txtUserName.Location = new Point(inputX, y);
            txtUserName.Size = new Size(inputW, 24);
            Controls.Add(txtUserName);
            y += 24;

            Label lblUserHint = new Label();
            lblUserHint.Text = "支持 DOMAIN\\user 或留空使用 Windows 凭据弹窗";
            lblUserHint.ForeColor = Color.Gray;
            lblUserHint.Font = new Font("Microsoft YaHei UI", 8F, FontStyle.Regular);
            lblUserHint.Location = new Point(inputX, y);
            lblUserHint.Size = new Size(inputW, 18);
            Controls.Add(lblUserHint);
            y += 22;

            Label lblPassword = new Label();
            lblPassword.Text = "密码(P):";
            lblPassword.Location = new Point(labelX, y + 4);
            lblPassword.Size = new Size(92, 20);
            Controls.Add(lblPassword);

            txtPassword = new TextBox();
            txtPassword.Location = new Point(inputX, y);
            txtPassword.Size = new Size(inputW, 24);
            txtPassword.UseSystemPasswordChar = true;
            Controls.Add(txtPassword);
            y += rowH;

            Label lblScale = new Label();
            lblScale.Text = "固定缩放(S):";
            lblScale.Location = new Point(labelX, y + 4);
            lblScale.Size = new Size(92, 20);
            Controls.Add(lblScale);

            cmbScale = new ComboBox();
            cmbScale.Location = new Point(inputX, y);
            cmbScale.Size = new Size(inputW, 24);
            cmbScale.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbScale.Items.Add(new ScaleChoice(0, "自动匹配本机 DPI (固定)"));
            cmbScale.Items.Add(new ScaleChoice(100, "100%"));
            cmbScale.Items.Add(new ScaleChoice(125, "125%"));
            cmbScale.Items.Add(new ScaleChoice(150, "150%"));
            cmbScale.Items.Add(new ScaleChoice(175, "175%"));
            cmbScale.Items.Add(new ScaleChoice(200, "200%"));
            Controls.Add(cmbScale);
            y += rowH + 2;

            chkAutoResize = new CheckBox();
            chkAutoResize.Text = "调整窗口大小时自动适应分辨率";
            chkAutoResize.Location = new Point(inputX, y);
            chkAutoResize.Size = new Size(inputW, 22);
            Controls.Add(chkAutoResize);
            y += 26;

            chkClipboard = new CheckBox();
            chkClipboard.Text = "共享剪贴板";
            chkClipboard.Location = new Point(inputX, y);
            chkClipboard.Size = new Size(150, 22);
            Controls.Add(chkClipboard);

            chkDrives = new CheckBox();
            chkDrives.Text = "映射本地磁盘";
            chkDrives.Location = new Point(inputX + 160, y);
            chkDrives.Size = new Size(160, 22);
            Controls.Add(chkDrives);
            y += 26;

            chkSmartSizing = new CheckBox();
            chkSmartSizing.Text = "智能拉伸 (Smart Sizing，兼容旧版系统)";
            chkSmartSizing.Location = new Point(inputX, y);
            chkSmartSizing.Size = new Size(inputW, 22);
            Controls.Add(chkSmartSizing);
            y += 38;

            btnOpenRdp = new Button();
            btnOpenRdp.Text = "打开 .rdp...";
            btnOpenRdp.Location = new Point(18, y);
            btnOpenRdp.Size = new Size(88, 28);
            btnOpenRdp.Click += OnOpenRdpClick;
            Controls.Add(btnOpenRdp);

            btnSaveRdp = new Button();
            btnSaveRdp.Text = "保存 .rdp...";
            btnSaveRdp.Location = new Point(112, y);
            btnSaveRdp.Size = new Size(88, 28);
            btnSaveRdp.Click += OnSaveRdpClick;
            Controls.Add(btnSaveRdp);

            btnConnect = new Button();
            btnConnect.Text = "连接(N)";
            btnConnect.Location = new Point(272, y);
            btnConnect.Size = new Size(84, 28);
            btnConnect.Click += OnConnectClick;
            Controls.Add(btnConnect);

            btnCancel = new Button();
            btnCancel.Text = "取消";
            btnCancel.Location = new Point(364, y);
            btnCancel.Size = new Size(84, 28);
            btnCancel.DialogResult = DialogResult.Cancel;
            Controls.Add(btnCancel);

            AcceptButton = btnConnect;
            CancelButton = btnCancel;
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
            txtPassword.Text = cfg.Password ?? string.Empty;

            int selectedIndex = 0;
            for (int i = 0; i < cmbScale.Items.Count; i++)
            {
                ScaleChoice choice = cmbScale.Items[i] as ScaleChoice;
                if (choice != null && choice.Value == cfg.ScaleFactor)
                {
                    selectedIndex = i;
                    break;
                }
            }
            cmbScale.SelectedIndex = selectedIndex;

            chkAutoResize.Checked = cfg.AutoResize;
            chkClipboard.Checked = cfg.RedirectClipboard;
            chkDrives.Checked = cfg.RedirectDrives;
            chkSmartSizing.Checked = cfg.SmartSizing;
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

            ScaleChoice choice = cmbScale.SelectedItem as ScaleChoice;
            cfg.ScaleFactor = choice != null ? choice.Value : 0;
            cfg.AutoResize = chkAutoResize.Checked;
            cfg.RedirectClipboard = chkClipboard.Checked;
            cfg.RedirectDrives = chkDrives.Checked;
            cfg.SmartSizing = chkSmartSizing.Checked;
            cfg.WindowWidth = workingConfig.WindowWidth;
            cfg.WindowHeight = workingConfig.WindowHeight;
            cfg.AudioMode = workingConfig.AudioMode;
            cfg.StartFullScreen = workingConfig.StartFullScreen;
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
            ResultConfig = cfg;
            DialogResult = DialogResult.OK;
            Close();
        }
    }
}
