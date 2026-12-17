using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using MSTSCLib;

namespace MstscPlus
{
    /// <summary>
    /// Minimalist mstsc-style RDP window that automatically adapts remote session resolution
    /// on window resize, maximize, restore, and Aero Snap while keeping DPI scale fixed.
    /// </summary>
    public class RdpSessionForm : Form
    {
        private const uint MF_STRING = 0x0000;
        private const uint MF_SEPARATOR = 0x0800;
        private const uint MF_POPUP = 0x0010;
        private const uint MF_CHECKED = 0x0008;
        private const uint MF_UNCHECKED = 0x0000;
        private const uint MF_BYCOMMAND = 0x0000;
        private const int WM_SYSCOMMAND = 0x0112;
        private const uint SC_MAXIMIZE = 0xF030;

        private const uint CMD_AUTO_RESIZE = 0x1001;
        private const uint CMD_SYNC_NOW = 0x1002;
        private const uint CMD_SMART_SIZING = 0x1003;
        private const uint CMD_FULLSCREEN = 0x1004;
        private const uint CMD_NEW_CONN = 0x1005;
        private const uint CMD_SCALE_100 = 0x1010;
        private const uint CMD_SCALE_125 = 0x1011;
        private const uint CMD_SCALE_150 = 0x1012;
        private const uint CMD_SCALE_175 = 0x1013;
        private const uint CMD_SCALE_200 = 0x1014;

        [DllImport("user32.dll")]
        private static extern IntPtr GetSystemMenu(IntPtr hWnd, bool bRevert);

        [DllImport("user32.dll")]
        private static extern IntPtr CreatePopupMenu();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string lpNewItem);

        [DllImport("user32.dll")]
        private static extern uint CheckMenuItem(IntPtr hMenu, uint uIDCheckItem, uint uCheck);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        private readonly RdpConnectionConfig config;
        private readonly AppSettingsStore settings;
        private RdpHostControl rdpHost;

        private Timer debounceTimer;
        private Timer readyFallbackTimer;

        private IntPtr systemMenu = IntPtr.Zero;
        private IntPtr scaleSubMenu = IntPtr.Zero;

        private bool isConnected;
        private bool isReadyForResize;
        private bool isDragging;
        private bool autoResizeEnabled;
        private bool smartSizingEnabled;
        private uint fixedScaleFactor = 100;
        private int lastAppliedW;
        private int lastAppliedH;
        private uint lastAppliedScale;
        private int retryCount;
        private bool connectStarted;

        private bool isFullScreen;
        private bool wasMinimizedInFullScreen;
        private bool targetDesktopApplied;
        private FormBorderStyle savedBorderStyle;
        private FormWindowState savedWindowState;
        private Rectangle savedBounds;
        private FullScreenBarForm fullScreenBar;
        private ContextMenuStrip fullScreenContextMenu;
        private ToolStripMenuItem menuAutoResize;
        private ToolStripMenuItem menuSmartSizing;
        private ToolStripMenuItem menuMoveDesktopRoot;
        private ToolStripMenuItem menuScale100;
        private ToolStripMenuItem menuScale125;
        private ToolStripMenuItem menuScale150;
        private ToolStripMenuItem menuScale175;
        private ToolStripMenuItem menuScale200;

        public RdpSessionForm(RdpConnectionConfig config, AppSettingsStore settings)
        {
            this.config = config;
            this.settings = settings ?? new AppSettingsStore();
            this.autoResizeEnabled = config.AutoResize;
            this.smartSizingEnabled = config.SmartSizing;

            InitializeForm();
        }

        private void InitializeForm()
        {
            Text = string.Format("{0} - MstscPlus (正在连接...)", config.GetDisplayHost());
            StartPosition = FormStartPosition.CenterScreen;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            MinimumSize = new Size(480, 320);

            try
            {
                Icon exeIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (exeIcon != null)
                {
                    Icon = exeIcon;
                }
            }
            catch
            {
                // Ignore if executable icon cannot be extracted.
            }

            Rectangle workArea = Screen.PrimaryScreen.WorkingArea;
            int initW = Math.Min(Math.Max(config.WindowWidth, 640), workArea.Width);
            int initH = Math.Min(Math.Max(config.WindowHeight, 480), workArea.Height);
            ClientSize = new Size(initW, initH);

            rdpHost = new RdpHostControl();
            rdpHost.Dock = DockStyle.Fill;
            rdpHost.RdpConnected += OnRdpConnected;
            rdpHost.RdpLoginComplete += OnRdpLoginComplete;
            rdpHost.RdpDisconnected += OnRdpDisconnected;
            rdpHost.RdpFatalError += OnRdpFatalError;
            rdpHost.RdpRequestGoFullScreen += OnRdpRequestGoFullScreen;
            rdpHost.RdpRequestLeaveFullScreen += OnRdpRequestLeaveFullScreen;
            rdpHost.RdpRequestContainerMinimize += OnRdpRequestContainerMinimize;
            Controls.Add(rdpHost);

            debounceTimer = new Timer();
            debounceTimer.Tick += OnDebounceTimerTick;

            readyFallbackTimer = new Timer();
            readyFallbackTimer.Interval = 2500;
            readyFallbackTimer.Tick += OnReadyFallbackTick;

            Shown += OnSessionFormShown;
            ResizeBegin += OnFormResizeBegin;
            ResizeEnd += OnFormResizeEnd;
            SizeChanged += OnFormSizeChanged;
            FormClosing += OnSessionFormClosing;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            BuildNativeSystemMenu();
        }

        private void BuildNativeSystemMenu()
        {
            systemMenu = GetSystemMenu(Handle, false);
            if (systemMenu == IntPtr.Zero)
            {
                return;
            }

            AppendMenu(systemMenu, MF_SEPARATOR, UIntPtr.Zero, string.Empty);
            AppendMenu(systemMenu, MF_STRING, new UIntPtr(CMD_AUTO_RESIZE), "窗口缩放时自动调整分辨率");
            AppendMenu(systemMenu, MF_STRING, new UIntPtr(CMD_SYNC_NOW), "立即同步当前窗口分辨率");

            scaleSubMenu = CreatePopupMenu();
            if (scaleSubMenu != IntPtr.Zero)
            {
                AppendMenu(scaleSubMenu, MF_STRING, new UIntPtr(CMD_SCALE_100), "100%");
                AppendMenu(scaleSubMenu, MF_STRING, new UIntPtr(CMD_SCALE_125), "125%");
                AppendMenu(scaleSubMenu, MF_STRING, new UIntPtr(CMD_SCALE_150), "150%");
                AppendMenu(scaleSubMenu, MF_STRING, new UIntPtr(CMD_SCALE_175), "175%");
                AppendMenu(scaleSubMenu, MF_STRING, new UIntPtr(CMD_SCALE_200), "200%");
                AppendMenu(systemMenu, MF_POPUP, new UIntPtr((ulong)scaleSubMenu.ToInt64()), "固定缩放比例");
            }

            AppendMenu(systemMenu, MF_STRING, new UIntPtr(CMD_SMART_SIZING), "智能拉伸 (Smart Sizing)");
            AppendMenu(systemMenu, MF_STRING, new UIntPtr(CMD_FULLSCREEN), "切换全屏 (Ctrl+Alt+Break)");
            AppendMenu(systemMenu, MF_SEPARATOR, UIntPtr.Zero, string.Empty);
            AppendMenu(systemMenu, MF_STRING, new UIntPtr(CMD_NEW_CONN), "新建连接...");

            UpdateSystemMenuChecks();
        }

        private void UpdateSystemMenuChecks()
        {
            if (systemMenu == IntPtr.Zero)
            {
                return;
            }

            CheckMenuItem(systemMenu, CMD_AUTO_RESIZE, MF_BYCOMMAND | (autoResizeEnabled ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(systemMenu, CMD_SMART_SIZING, MF_BYCOMMAND | (smartSizingEnabled ? MF_CHECKED : MF_UNCHECKED));
            CheckMenuItem(systemMenu, CMD_FULLSCREEN, MF_BYCOMMAND | (isFullScreen ? MF_CHECKED : MF_UNCHECKED));

            if (scaleSubMenu != IntPtr.Zero)
            {
                CheckMenuItem(scaleSubMenu, CMD_SCALE_100, MF_BYCOMMAND | (fixedScaleFactor == 100 ? MF_CHECKED : MF_UNCHECKED));
                CheckMenuItem(scaleSubMenu, CMD_SCALE_125, MF_BYCOMMAND | (fixedScaleFactor == 125 ? MF_CHECKED : MF_UNCHECKED));
                CheckMenuItem(scaleSubMenu, CMD_SCALE_150, MF_BYCOMMAND | (fixedScaleFactor == 150 ? MF_CHECKED : MF_UNCHECKED));
                CheckMenuItem(scaleSubMenu, CMD_SCALE_175, MF_BYCOMMAND | (fixedScaleFactor == 175 ? MF_CHECKED : MF_UNCHECKED));
                CheckMenuItem(scaleSubMenu, CMD_SCALE_200, MF_BYCOMMAND | (fixedScaleFactor == 200 ? MF_CHECKED : MF_UNCHECKED));
            }
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == WM_SYSCOMMAND)
            {
                uint cmd = (uint)(m.WParam.ToInt64() & 0xFFFF);
                if (HandleCustomSysCommand(cmd))
                {
                    return;
                }
                uint sysCmd = (uint)(m.WParam.ToInt64() & 0xFFF0);
                if (!isFullScreen && sysCmd == SC_MAXIMIZE)
                {
                    EnterFullScreen();
                    return;
                }
            }
            base.WndProc(ref m);
        }

        private bool HandleCustomSysCommand(uint cmd)
        {
            switch (cmd)
            {
                case CMD_AUTO_RESIZE:
                    autoResizeEnabled = !autoResizeEnabled;
                    config.AutoResize = autoResizeEnabled;
                    UpdateSystemMenuChecks();
                    if (autoResizeEnabled)
                    {
                        ApplyDisplayUpdate(true);
                    }
                    return true;

                case CMD_SYNC_NOW:
                    ApplyDisplayUpdate(true);
                    return true;

                case CMD_SMART_SIZING:
                    smartSizingEnabled = !smartSizingEnabled;
                    config.SmartSizing = smartSizingEnabled;
                    if (rdpHost != null && rdpHost.Client9 != null)
                    {
                        try
                        {
                            rdpHost.Client9.AdvancedSettings9.SmartSizing = smartSizingEnabled;
                        }
                        catch
                        {
                            // Ignore if SmartSizing cannot be toggled in current state.
                        }
                    }
                    UpdateSystemMenuChecks();
                    return true;

                case CMD_FULLSCREEN:
                    if (isFullScreen)
                    {
                        LeaveFullScreen();
                    }
                    else
                    {
                        EnterFullScreen();
                    }
                    return true;

                case CMD_NEW_CONN:
                    try
                    {
                        Process.Start(Application.ExecutablePath);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, "无法启动新连接窗口：\n" + ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return true;

                case CMD_SCALE_100:
                    SetScaleFactor(100);
                    return true;
                case CMD_SCALE_125:
                    SetScaleFactor(125);
                    return true;
                case CMD_SCALE_150:
                    SetScaleFactor(150);
                    return true;
                case CMD_SCALE_175:
                    SetScaleFactor(175);
                    return true;
                case CMD_SCALE_200:
                    SetScaleFactor(200);
                    return true;
            }
            return false;
        }

        private void SetScaleFactor(uint scale)
        {
            fixedScaleFactor = scale;
            config.ScaleFactor = (int)scale;
            UpdateSystemMenuChecks();
            ApplyDisplayUpdate(true);
        }

        private uint GetCurrentWindowDpi()
        {
            try
            {
                uint dpi = GetDpiForWindow(Handle);
                if (dpi >= 96)
                {
                    return dpi;
                }
            }
            catch
            {
                // Fallback to Graphics.DpiX on older builds.
            }

            using (Graphics g = CreateGraphics())
            {
                return (uint)Math.Max(96, (int)Math.Round(g.DpiX));
            }
        }

        private uint DetectMonitorScalePercent()
        {
            uint dpi = GetCurrentWindowDpi();
            int pct = (int)Math.Round(dpi * 100.0 / 96.0);
            return (uint)RdpConnectionConfig.SnapScaleFactor(pct);
        }

        private void OnSessionFormShown(object sender, EventArgs e)
        {
            if (connectStarted)
            {
                return;
            }
            connectStarted = true;

            if (config.ScaleFactor >= 100)
            {
                fixedScaleFactor = (uint)RdpConnectionConfig.SnapScaleFactor(config.ScaleFactor);
            }
            else
            {
                fixedScaleFactor = DetectMonitorScalePercent();
            }
            UpdateSystemMenuChecks();

            if (!string.IsNullOrEmpty(config.Password))
            {
                ApplyTargetVirtualDesktopIfConfigured();
            }

            if (config.StartFullScreen)
            {
                EnterFullScreen();
            }

            BeginRdpConnect();
        }

        private void BeginRdpConnect()
        {
            try
            {
                rdpHost.CreateControl();
                IMsRdpClient9 client = rdpHost.Client9;
                if (client == null)
                {
                    MessageBox.Show(this, "未能初始化系统远程桌面组件 (IMsRdpClient9)。", "MstscPlus", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    Close();
                    return;
                }

                int initW = RdpConnectionConfig.NormalizeDimension(rdpHost.ClientSize.Width);
                int initH = RdpConnectionConfig.NormalizeDimension(rdpHost.ClientSize.Height);

                client.Server = config.Server;
                if (!string.IsNullOrEmpty(config.Domain))
                {
                    client.Domain = config.Domain;
                }
                if (!string.IsNullOrEmpty(config.UserName))
                {
                    client.UserName = config.UserName;
                }
                client.ColorDepth = 32;
                client.DesktopWidth = initW;
                client.DesktopHeight = initH;
                client.FullScreenTitle = string.Format("{0} - MstscPlus", config.GetDisplayHost());

                IMsRdpClientAdvancedSettings8 adv = client.AdvancedSettings9;
                adv.RDPPort = config.Port > 0 ? config.Port : 3389;
                adv.EnableCredSspSupport = true;
                adv.NegotiateSecurityLayer = true;
                adv.AuthenticationLevel = 2u;
                adv.EnableAutoReconnect = true;
                adv.MaxReconnectAttempts = 5;
                adv.RedirectClipboard = config.RedirectClipboard;
                adv.RedirectDrives = config.RedirectDrives;
                adv.AudioRedirectionMode = (uint)config.AudioMode;
                adv.AudioCaptureRedirectionMode = config.RedirectMicrophone;
                adv.ContainerHandledFullScreen = 1;
                adv.DisplayConnectionBar = false;
                adv.PinConnectionBar = false;
                adv.SmartSizing = smartSizingEnabled;
                adv.GrabFocusOnConnect = true;

                IMsRdpClientNonScriptable5 ns = rdpHost.NonScriptable;
                if (ns != null)
                {
                    ns.EnableCredSspSupport = true;
                    ns.NegotiateSecurityLayer = true;
                    ns.AllowCredentialSaving = true;
                    ns.AllowPromptingForCredentials = true;
                    ns.WarnAboutClipboardRedirection = false;
                    ns.WarnAboutSendingCredentials = false;
                    ns.ShowRedirectionWarningDialog = false;
                    ns.DisableConnectionBar = true;
                    ns.ConnectionBarText = config.GetDisplayHost();
                    if (!string.IsNullOrEmpty(config.Password))
                    {
                        ns.ClearTextPassword = config.Password;
                        ns.PromptForCredentials = false;
                    }
                    else
                    {
                        ns.PromptForCredentials = true;
                    }
                }

                IMsRdpExtendedSettings ext = rdpHost.ExtendedSettings;
                if (ext != null)
                {
                    try
                    {
                        object desktopScale = (uint)fixedScaleFactor;
                        ext.set_Property("DesktopScaleFactor", ref desktopScale);
                    }
                    catch
                    {
                        // Non-fatal if pre-connect extended scale property is unsupported.
                    }
                    try
                    {
                        object deviceScale = (uint)100;
                        ext.set_Property("DeviceScaleFactor", ref deviceScale);
                    }
                    catch
                    {
                        // Non-fatal if pre-connect extended scale property is unsupported.
                    }
                }

                lastAppliedW = initW;
                lastAppliedH = initH;
                lastAppliedScale = fixedScaleFactor;

                try
                {
                    client.SecuredSettings2.KeyboardHookMode = 0; // 0 = apply Windows key combos on local computer
                }
                catch
                {
                    // Non-fatal if SecuredSettings2 is unavailable.
                }

                client.Connect();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "启动远程桌面连接失败：\n" + ex.Message, "MstscPlus", MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        private void OnRdpConnected(object sender, EventArgs e)
        {
            isConnected = true;
            ApplyTargetVirtualDesktopIfConfigured();
            UpdateTitleBar(null);
            readyFallbackTimer.Stop();
            readyFallbackTimer.Start();
        }

        private void ApplyTargetVirtualDesktopIfConfigured()
        {
            if (targetDesktopApplied || !config.UseTargetDesktop || config.TargetDesktopIndex < 1)
            {
                return;
            }
            targetDesktopApplied = true;
            MoveSessionToDesktop(config.TargetDesktopIndex);
        }

        private void MoveSessionToDesktop(int oneBasedDesktopIndex)
        {
            if (!IsHandleCreated || oneBasedDesktopIndex < 1)
            {
                return;
            }
            VirtualDesktopHelper.MoveWindowToDesktopIndex(Handle, oneBasedDesktopIndex);
            if (fullScreenBar != null && fullScreenBar.IsHandleCreated)
            {
                VirtualDesktopHelper.MoveWindowToDesktopIndex(fullScreenBar.Handle, oneBasedDesktopIndex);
            }
        }

        private void OnReadyFallbackTick(object sender, EventArgs e)
        {
            readyFallbackTimer.Stop();
            if (isConnected && !isReadyForResize)
            {
                isReadyForResize = true;
                if (autoResizeEnabled)
                {
                    ScheduleDisplayUpdate(200);
                }
            }
        }

        private void OnRdpLoginComplete(object sender, EventArgs e)
        {
            readyFallbackTimer.Stop();
            isReadyForResize = true;
            UpdateTitleBar(null);
            if (autoResizeEnabled)
            {
                ScheduleDisplayUpdate(500);
            }
        }

        private void OnFormResizeBegin(object sender, EventArgs e)
        {
            isDragging = true;
            debounceTimer.Stop();
        }

        private void OnFormResizeEnd(object sender, EventArgs e)
        {
            isDragging = false;
            if (autoResizeEnabled)
            {
                ScheduleDisplayUpdate(150);
            }
        }

        private void OnFormSizeChanged(object sender, EventArgs e)
        {
            if (isFullScreen)
            {
                if (WindowState == FormWindowState.Minimized)
                {
                    wasMinimizedInFullScreen = true;
                    if (fullScreenBar != null)
                    {
                        fullScreenBar.HideImmediately();
                    }
                }
                else if (wasMinimizedInFullScreen)
                {
                    wasMinimizedInFullScreen = false;
                    Screen screen = Screen.FromControl(this);
                    Bounds = screen.Bounds;
                    if (fullScreenBar != null)
                    {
                        fullScreenBar.AttachToScreen(screen.Bounds, config.GetDisplayHost(), BuildShortStatusTooltip(), GetCurrentWindowDpi());
                    }
                }
            }
            if (!isDragging && WindowState != FormWindowState.Minimized && autoResizeEnabled)
            {
                ScheduleDisplayUpdate(350);
            }
        }

        private void ScheduleDisplayUpdate(int delayMs)
        {
            if (!isConnected || !isReadyForResize)
            {
                return;
            }
            debounceTimer.Stop();
            debounceTimer.Interval = delayMs > 0 ? delayMs : 150;
            debounceTimer.Start();
        }

        private void OnDebounceTimerTick(object sender, EventArgs e)
        {
            debounceTimer.Stop();
            ApplyDisplayUpdate(false);
        }

        private void ApplyDisplayUpdate(bool force)
        {
            if (!isConnected || !isReadyForResize || rdpHost == null || rdpHost.Client9 == null || WindowState == FormWindowState.Minimized)
            {
                return;
            }
            if (!force && !autoResizeEnabled)
            {
                return;
            }

            uint w = (uint)RdpConnectionConfig.NormalizeDimension(rdpHost.ClientSize.Width);
            uint h = (uint)RdpConnectionConfig.NormalizeDimension(rdpHost.ClientSize.Height);

            if (!force && w == (uint)lastAppliedW && h == (uint)lastAppliedH && fixedScaleFactor == lastAppliedScale)
            {
                return;
            }

            try
            {
                rdpHost.Client9.UpdateSessionDisplaySettings(w, h, w, h, 0u, fixedScaleFactor, 100u);
                lastAppliedW = (int)w;
                lastAppliedH = (int)h;
                lastAppliedScale = fixedScaleFactor;
                retryCount = 0;
                UpdateTitleBar(null);
            }
            catch (COMException)
            {
                if (retryCount < 3)
                {
                    retryCount++;
                    ScheduleDisplayUpdate(1000);
                }
                else
                {
                    UpdateTitleBar("动态分辨率暂不可用");
                }
            }
            catch
            {
                UpdateTitleBar("动态分辨率暂不可用");
            }
        }

        private string BuildShortStatusTooltip()
        {
            int w = lastAppliedW > 0 ? lastAppliedW : RdpConnectionConfig.NormalizeDimension(rdpHost.ClientSize.Width);
            int h = lastAppliedH > 0 ? lastAppliedH : RdpConnectionConfig.NormalizeDimension(rdpHost.ClientSize.Height);
            return string.Format("{0} ({1}×{2} @ {3}%)", config.GetDisplayHost(), w, h, fixedScaleFactor);
        }

        private void UpdateTitleBar(string note)
        {
            int w = lastAppliedW > 0 ? lastAppliedW : RdpConnectionConfig.NormalizeDimension(rdpHost.ClientSize.Width);
            int h = lastAppliedH > 0 ? lastAppliedH : RdpConnectionConfig.NormalizeDimension(rdpHost.ClientSize.Height);
            if (!string.IsNullOrEmpty(note))
            {
                Text = string.Format("{0} - MstscPlus ({1}×{2} @ {3}% · {4})", config.GetDisplayHost(), w, h, fixedScaleFactor, note);
            }
            else
            {
                Text = string.Format("{0} - MstscPlus ({1}×{2} @ {3}%)", config.GetDisplayHost(), w, h, fixedScaleFactor);
            }

            if (fullScreenBar != null)
            {
                string tip = string.IsNullOrEmpty(note)
                    ? BuildShortStatusTooltip()
                    : string.Format("{0} · {1}", BuildShortStatusTooltip(), note);
                fullScreenBar.UpdateDisplayInfo(config.GetDisplayHost(), tip);
            }
        }

        private void OnRdpRequestContainerMinimize(object sender, EventArgs e)
        {
            WindowState = FormWindowState.Minimized;
        }

        private void EnsureFullScreenBar()
        {
            if (fullScreenBar == null)
            {
                fullScreenBar = new FullScreenBarForm(this);
                fullScreenBar.MinimizeRequested += OnBarMinimizeRequested;
                fullScreenBar.RestoreRequested += OnBarRestoreRequested;
                fullScreenBar.CloseRequested += OnBarCloseRequested;
                fullScreenBar.MenuRequested += OnBarMenuRequested;
            }
            if (fullScreenContextMenu == null)
            {
                BuildFullScreenContextMenu();
            }
        }

        private void BuildFullScreenContextMenu()
        {
            fullScreenContextMenu = new ContextMenuStrip();

            menuAutoResize = new ToolStripMenuItem("窗口缩放时自动调整分辨率");
            menuAutoResize.Click += delegate { HandleCustomSysCommand(CMD_AUTO_RESIZE); };
            fullScreenContextMenu.Items.Add(menuAutoResize);

            ToolStripMenuItem menuSync = new ToolStripMenuItem("立即同步当前窗口分辨率");
            menuSync.Click += delegate { HandleCustomSysCommand(CMD_SYNC_NOW); };
            fullScreenContextMenu.Items.Add(menuSync);

            ToolStripMenuItem menuScaleRoot = new ToolStripMenuItem("固定缩放比例");
            menuScale100 = new ToolStripMenuItem("100%");
            menuScale100.Click += delegate { HandleCustomSysCommand(CMD_SCALE_100); };
            menuScale125 = new ToolStripMenuItem("125%");
            menuScale125.Click += delegate { HandleCustomSysCommand(CMD_SCALE_125); };
            menuScale150 = new ToolStripMenuItem("150%");
            menuScale150.Click += delegate { HandleCustomSysCommand(CMD_SCALE_150); };
            menuScale175 = new ToolStripMenuItem("175%");
            menuScale175.Click += delegate { HandleCustomSysCommand(CMD_SCALE_175); };
            menuScale200 = new ToolStripMenuItem("200%");
            menuScale200.Click += delegate { HandleCustomSysCommand(CMD_SCALE_200); };
            menuScaleRoot.DropDownItems.AddRange(new ToolStripItem[]
            {
                menuScale100, menuScale125, menuScale150, menuScale175, menuScale200
            });
            fullScreenContextMenu.Items.Add(menuScaleRoot);

            menuSmartSizing = new ToolStripMenuItem("智能拉伸 (Smart Sizing)");
            menuSmartSizing.Click += delegate { HandleCustomSysCommand(CMD_SMART_SIZING); };
            fullScreenContextMenu.Items.Add(menuSmartSizing);

            menuMoveDesktopRoot = new ToolStripMenuItem("移动到虚拟桌面");
            fullScreenContextMenu.Items.Add(menuMoveDesktopRoot);

            fullScreenContextMenu.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem menuExitFs = new ToolStripMenuItem("退出全屏 (Ctrl+Alt+Break)");
            menuExitFs.Click += delegate { LeaveFullScreen(); };
            fullScreenContextMenu.Items.Add(menuExitFs);

            ToolStripMenuItem menuNewConn = new ToolStripMenuItem("新建连接...");
            menuNewConn.Click += delegate { HandleCustomSysCommand(CMD_NEW_CONN); };
            fullScreenContextMenu.Items.Add(menuNewConn);

            fullScreenContextMenu.Opening += delegate
            {
                menuAutoResize.Checked = autoResizeEnabled;
                menuSmartSizing.Checked = smartSizingEnabled;
                menuScale100.Checked = (fixedScaleFactor == 100);
                menuScale125.Checked = (fixedScaleFactor == 125);
                menuScale150.Checked = (fixedScaleFactor == 150);
                menuScale175.Checked = (fixedScaleFactor == 175);
                menuScale200.Checked = (fixedScaleFactor == 200);

                menuMoveDesktopRoot.DropDownItems.Clear();
                List<DesktopInfo> desktops = VirtualDesktopHelper.GetDesktops(Handle);
                Guid currentDesktopId;
                VirtualDesktopHelper.TryGetWindowDesktopId(Handle, out currentDesktopId);
                for (int i = 0; i < desktops.Count; i++)
                {
                    DesktopInfo d = desktops[i];
                    int targetIdx = d.Index;
                    ToolStripMenuItem item = new ToolStripMenuItem(d.DisplayName);
                    if (currentDesktopId != Guid.Empty && d.Id == currentDesktopId)
                    {
                        item.Checked = true;
                    }
                    item.Click += delegate
                    {
                        MoveSessionToDesktop(targetIdx);
                    };
                    menuMoveDesktopRoot.DropDownItems.Add(item);
                }
            };
            fullScreenContextMenu.Opened += delegate
            {
                if (fullScreenBar != null)
                {
                    fullScreenBar.IsMenuOpen = true;
                }
            };
            fullScreenContextMenu.Closed += delegate
            {
                if (fullScreenBar != null)
                {
                    fullScreenBar.IsMenuOpen = false;
                }
            };
        }

        private void OnBarMinimizeRequested(object sender, EventArgs e)
        {
            WindowState = FormWindowState.Minimized;
        }

        private void OnBarRestoreRequested(object sender, EventArgs e)
        {
            LeaveFullScreen();
        }

        private void OnBarCloseRequested(object sender, EventArgs e)
        {
            Close();
        }

        private void OnBarMenuRequested(object sender, MenuRequestedEventArgs e)
        {
            if (fullScreenContextMenu != null)
            {
                fullScreenContextMenu.Show(e.ScreenLocation);
            }
        }

        private void OnRdpRequestGoFullScreen(object sender, EventArgs e)
        {
            if (isFullScreen)
            {
                LeaveFullScreen();
            }
            else
            {
                EnterFullScreen();
            }
        }

        private void OnRdpRequestLeaveFullScreen(object sender, EventArgs e)
        {
            LeaveFullScreen();
        }

        private void EnterFullScreen()
        {
            if (isFullScreen)
            {
                return;
            }
            savedBorderStyle = FormBorderStyle.Sizable;
            savedBounds = (WindowState == FormWindowState.Normal) ? Bounds : RestoreBounds;
            savedWindowState = FormWindowState.Normal;

            Screen screen = Screen.FromControl(this);
            isFullScreen = true;
            wasMinimizedInFullScreen = false;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Normal;
            Bounds = screen.Bounds;
            TopMost = false;

            EnsureFullScreenBar();
            fullScreenBar.AttachToScreen(screen.Bounds, config.GetDisplayHost(), BuildShortStatusTooltip(), GetCurrentWindowDpi());
            if (config.UseTargetDesktop && config.TargetDesktopIndex >= 1 && targetDesktopApplied && fullScreenBar.IsHandleCreated)
            {
                VirtualDesktopHelper.MoveWindowToDesktopIndex(fullScreenBar.Handle, config.TargetDesktopIndex);
            }

            UpdateSystemMenuChecks();
            if (autoResizeEnabled)
            {
                ScheduleDisplayUpdate(200);
            }
        }

        private void LeaveFullScreen()
        {
            if (!isFullScreen)
            {
                return;
            }
            isFullScreen = false;
            wasMinimizedInFullScreen = false;

            if (fullScreenBar != null)
            {
                fullScreenBar.HideImmediately();
            }

            FormBorderStyle = savedBorderStyle;
            WindowState = savedWindowState;
            Bounds = savedBounds;

            GetSystemMenu(Handle, true);
            BuildNativeSystemMenu();

            if (autoResizeEnabled)
            {
                ScheduleDisplayUpdate(200);
            }
        }

        private void OnRdpDisconnected(object sender, DisconnectedEventArgs e)
        {
            isConnected = false;
            isReadyForResize = false;
            debounceTimer.Stop();
            readyFallbackTimer.Stop();
            if (fullScreenBar != null)
            {
                fullScreenBar.HideImmediately();
            }

            int reason = e.Reason;
            // 0 = no info, 1 = local disconnect, 2 = remote disconnect by user, 3 = remote disconnect by tool/logoff
            if (reason == 0 || reason == 1 || reason == 2 || reason == 3)
            {
                Close();
                return;
            }

            string desc = string.Empty;
            if (rdpHost != null && rdpHost.Client9 != null)
            {
                try
                {
                    uint extReason = (uint)rdpHost.Client9.ExtendedDisconnectReason;
                    desc = rdpHost.Client9.GetErrorDescription((uint)reason, extReason);
                }
                catch
                {
                    desc = string.Empty;
                }
            }

            string message = string.IsNullOrEmpty(desc)
                ? string.Format("远程桌面连接已断开 (错误代码: {0})。", reason)
                : string.Format("远程桌面连接已断开 (代码: {0})：\n{1}", reason, desc);

            MessageBox.Show(this, message, "MstscPlus - 连接已断开", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Close();
        }

        private void OnRdpFatalError(object sender, FatalErrorEventArgs e)
        {
            isConnected = false;
            isReadyForResize = false;
            MessageBox.Show(this, string.Format("远程桌面控件发生严重错误 (代码: {0})。", e.ErrorCode), "MstscPlus", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close();
        }

        private void OnSessionFormClosing(object sender, FormClosingEventArgs e)
        {
            debounceTimer.Stop();
            readyFallbackTimer.Stop();

            if (fullScreenBar != null)
            {
                fullScreenBar.HideImmediately();
                fullScreenBar.Dispose();
                fullScreenBar = null;
            }
            if (fullScreenContextMenu != null)
            {
                fullScreenContextMenu.Dispose();
                fullScreenContextMenu = null;
            }

            if (!isFullScreen && WindowState == FormWindowState.Normal)
            {
                config.WindowWidth = ClientSize.Width;
                config.WindowHeight = ClientSize.Height;
            }
            else if (savedBounds.Width >= 400 && savedBounds.Height >= 300)
            {
                config.WindowWidth = savedBounds.Width;
                config.WindowHeight = savedBounds.Height;
            }

            settings.RecordFromConfig(config);
            settings.Save();

            if (rdpHost != null && rdpHost.Client9 != null)
            {
                try
                {
                    if (rdpHost.Client9.Connected == 1)
                    {
                        rdpHost.Client9.Disconnect();
                    }
                }
                catch
                {
                    // Ignore disconnect exceptions during shutdown.
                }
            }
        }
    }
}
