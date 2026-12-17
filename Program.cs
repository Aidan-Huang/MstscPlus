using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using MSTSCLib;

namespace MstscPlus
{
    internal static class Program
    {
        private static Assembly embeddedMstscLib;
        private static readonly object resolveLock = new object();

        [DllImport("user32.dll")]
        private static extern bool SetProcessDpiAwarenessContext(IntPtr value);

        [DllImport("user32.dll")]
        private static extern bool SetProcessDPIAware();

        [STAThread]
        private static int Main(string[] args)
        {
            AppDomain.CurrentDomain.AssemblyResolve += OnAssemblyResolve;
            return RunApp(args);
        }

        private static Assembly OnAssemblyResolve(object sender, ResolveEventArgs args)
        {
            AssemblyName requested = new AssemblyName(args.Name);
            if (!string.Equals(requested.Name, "MSTSCLib", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            lock (resolveLock)
            {
                if (embeddedMstscLib != null)
                {
                    return embeddedMstscLib;
                }

                Assembly executing = Assembly.GetExecutingAssembly();
                using (Stream stream = executing.GetManifestResourceStream("MSTSCLib.dll"))
                {
                    if (stream == null)
                    {
                        return null;
                    }
                    byte[] buffer = new byte[stream.Length];
                    int offset = 0;
                    while (offset < buffer.Length)
                    {
                        int read = stream.Read(buffer, offset, buffer.Length - offset);
                        if (read <= 0)
                        {
                            break;
                        }
                        offset += read;
                    }
                    embeddedMstscLib = Assembly.Load(buffer);
                    return embeddedMstscLib;
                }
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int RunApp(string[] args)
        {
            EnablePerMonitorV2Dpi();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            bool selfTest = false;
            string logPath = null;
            List<string> positionalArgs = new List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.Equals(arg, "--self-test", StringComparison.OrdinalIgnoreCase))
                {
                    selfTest = true;
                }
                else if (string.Equals(arg, "--log", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    logPath = args[++i];
                }
                else
                {
                    positionalArgs.Add(arg);
                }
            }

            if (selfTest)
            {
                return RunSelfTest(logPath);
            }

            AppSettingsStore settings = AppSettingsStore.Load();
            RdpConnectionConfig config = null;

            if (positionalArgs.Count > 0)
            {
                string target = positionalArgs[0].Trim();
                if (target.EndsWith(".rdp", StringComparison.OrdinalIgnoreCase) && File.Exists(target))
                {
                    try
                    {
                        config = RdpConnectionConfig.LoadFromRdpFile(target);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show("读取 .rdp 文件失败：\n" + ex.Message, "MstscPlus", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return 1;
                    }
                }
                else
                {
                    string serverArg = target;
                    if (serverArg.StartsWith("/v:", StringComparison.OrdinalIgnoreCase) || serverArg.StartsWith("-v:", StringComparison.OrdinalIgnoreCase))
                    {
                        serverArg = serverArg.Substring(3);
                    }
                    else if (string.Equals(serverArg, "/v", StringComparison.OrdinalIgnoreCase) && positionalArgs.Count > 1)
                    {
                        serverArg = positionalArgs[1].Trim();
                    }

                    config = new RdpConnectionConfig();
                    settings.ApplyToConfig(config);
                    string h;
                    int p;
                    RdpConnectionConfig.ParseHostAndPort(serverArg, out h, out p);
                    config.Server = h;
                    config.Port = p;
                }
            }

            if (config == null || string.IsNullOrEmpty(config.Server))
            {
                RdpConnectionConfig initial = new RdpConnectionConfig();
                settings.ApplyToConfig(initial);
                using (ConnectDialog dlg = new ConnectDialog(settings, initial))
                {
                    if (dlg.ShowDialog() != DialogResult.OK)
                    {
                        return 0;
                    }
                    config = dlg.ResultConfig;
                }
            }

            settings.RecordFromConfig(config);
            settings.Save();

            using (RdpSessionForm form = new RdpSessionForm(config, settings))
            {
                Application.Run(form);
            }
            return 0;
        }

        private static void EnablePerMonitorV2Dpi()
        {
            try
            {
                // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2 = -4
                if (SetProcessDpiAwarenessContext(new IntPtr(-4)))
                {
                    return;
                }
            }
            catch
            {
                // Fallback for older Windows builds.
            }

            try
            {
                SetProcessDPIAware();
            }
            catch
            {
                // Ignore if DPI API is unavailable.
            }
        }

        private static int RunSelfTest(string logPath)
        {
            List<string> logs = new List<string>();
            bool allPassed = true;

            Action<string, bool, string> record = delegate(string name, bool ok, string detail)
            {
                logs.Add(string.Format("[{0}] {1}: {2}", ok ? "PASS" : "FAIL", name, detail));
                if (!ok)
                {
                    allPassed = false;
                }
            };

            // 1. Verify embedded MSTSCLib loaded without loose DLL in bin\
            try
            {
                Assembly mstsclibAsm = typeof(IMsRdpClient9).Assembly;
                string exeDir = Path.GetDirectoryName(Application.ExecutablePath);
                string looseDll = Path.Combine(exeDir, "MSTSCLib.dll");
                bool noLooseDll = !File.Exists(looseDll);
                bool isInMemory = string.IsNullOrEmpty(mstsclibAsm.Location);
                record("Embedded MSTSCLib", noLooseDll && isInMemory,
                    string.Format("Assembly={0}, LocationEmpty={1}, NoLooseDll={2}", mstsclibAsm.FullName, isInMemory, noLooseDll));
            }
            catch (Exception ex)
            {
                record("Embedded MSTSCLib", false, ex.ToString());
            }

            // 2. Unit tests for RdpConnectionConfig
            try
            {
                string host;
                int port;
                RdpConnectionConfig.ParseHostAndPort("172.31.10.201:3390", out host, out port);
                bool hostOk = (host == "172.31.10.201" && port == 3390);

                string dom;
                string usr;
                RdpConnectionConfig.ParseDomainAndUser("CORP\\admin", out dom, out usr);
                bool userOk = (dom == "CORP" && usr == "admin");

                bool normOk = (RdpConnectionConfig.NormalizeDimension(1921) == 1920)
                    && (RdpConnectionConfig.NormalizeDimension(100) == 200)
                    && (RdpConnectionConfig.NormalizeDimension(9000) == 8192);
                bool snapOk = (RdpConnectionConfig.SnapScaleFactor(148) == 150);

                string tempRdp = Path.Combine(Path.GetTempPath(), "MstscPlus_Test_" + Guid.NewGuid().ToString("N") + ".rdp");
                bool rdpRoundTripOk = false;
                try
                {
                    RdpConnectionConfig src = new RdpConnectionConfig();
                    src.Server = "172.31.10.201";
                    src.Port = 3390;
                    src.Domain = "CORP";
                    src.UserName = "admin";
                    src.ScaleFactor = 150;
                    src.AutoResize = true;
                    src.SmartSizing = false;
                    src.RedirectClipboard = true;
                    src.RedirectDrives = true;
                    src.WindowWidth = 1600;
                    src.WindowHeight = 900;
                    RdpConnectionConfig.SaveToRdpFile(tempRdp, src);

                    RdpConnectionConfig loaded = RdpConnectionConfig.LoadFromRdpFile(tempRdp);
                    rdpRoundTripOk = (loaded.Server == "172.31.10.201"
                        && loaded.Port == 3390
                        && loaded.Domain == "CORP"
                        && loaded.UserName == "admin"
                        && loaded.ScaleFactor == 150
                        && loaded.AutoResize
                        && !loaded.SmartSizing
                        && loaded.RedirectClipboard
                        && loaded.RedirectDrives
                        && loaded.WindowWidth == 1600
                        && loaded.WindowHeight == 900);
                }
                finally
                {
                    if (File.Exists(tempRdp))
                    {
                        File.Delete(tempRdp);
                    }
                }

                record("RdpConnectionConfig & RdpFileParser", hostOk && userOk && normOk && snapOk && rdpRoundTripOk,
                    string.Format("hostOk={0}, userOk={1}, normOk={2}, snapOk={3}, rdpRoundTripOk={4}",
                        hostOk, userOk, normOk, snapOk, rdpRoundTripOk));
            }
            catch (Exception ex)
            {
                record("RdpConnectionConfig & RdpFileParser", false, ex.ToString());
            }

            // 3 & 4. CLSID resolution + direct COM instantiation and interface casts
            string resolvedClsid = string.Empty;
            try
            {
                resolvedClsid = RdpHostControl.ResolveBestRdpClsid();
                Type comType = Type.GetTypeFromCLSID(new Guid(resolvedClsid), true);
                object comObj = Activator.CreateInstance(comType);
                try
                {
                    IMsRdpClient9 c9 = comObj as IMsRdpClient9;
                    IMsRdpExtendedSettings ext = comObj as IMsRdpExtendedSettings;
                    IMsRdpClientNonScriptable5 ns5 = comObj as IMsRdpClientNonScriptable5;
                    bool secOk = false;
                    bool barDisableOk = false;
                    bool micOk = false;
                    if (c9 != null && c9.SecuredSettings2 != null)
                    {
                        c9.SecuredSettings2.KeyboardHookMode = 0;
                        secOk = (c9.SecuredSettings2.KeyboardHookMode == 0);
                    }
                    if (c9 != null && c9.AdvancedSettings9 != null)
                    {
                        c9.AdvancedSettings9.AudioCaptureRedirectionMode = true;
                        bool micOn = c9.AdvancedSettings9.AudioCaptureRedirectionMode;
                        c9.AdvancedSettings9.AudioCaptureRedirectionMode = false;
                        bool micOff = !c9.AdvancedSettings9.AudioCaptureRedirectionMode;
                        micOk = micOn && micOff;
                    }
                    if (ns5 != null)
                    {
                        ns5.DisableConnectionBar = true;
                        barDisableOk = true;
                    }
                    bool ok = (c9 != null && ext != null && ns5 != null && secOk && barDisableOk && micOk);
                    record("COM IMsRdpClient9/ExtendedSettings/NonScriptable5", ok,
                        string.Format("CLSID={0}, Client9={1}, ExtendedSettings={2}, NonScriptable5={3}, KeyboardHookLocal={4}, DisableNativeBar={5}, MicToggle={6}",
                            resolvedClsid, c9 != null, ext != null, ns5 != null, secOk, barDisableOk, micOk));
                }
                finally
                {
                    if (comObj != null && Marshal.IsComObject(comObj))
                    {
                        Marshal.FinalReleaseComObject(comObj);
                    }
                }
            }
            catch (Exception ex)
            {
                record("COM IMsRdpClient9/ExtendedSettings/NonScriptable5", false, ex.ToString());
            }

            // 5. WinForms AxHost instantiation + AttachInterfaces + CreateSink
            try
            {
                using (Form hiddenForm = new Form())
                {
                    hiddenForm.ShowInTaskbar = false;
                    hiddenForm.FormBorderStyle = FormBorderStyle.None;
                    hiddenForm.Opacity = 0;
                    hiddenForm.StartPosition = FormStartPosition.Manual;
                    hiddenForm.Location = new System.Drawing.Point(-32000, -32000);
                    hiddenForm.Size = new System.Drawing.Size(800, 600);

                    using (RdpHostControl host = new RdpHostControl())
                    {
                        ((System.ComponentModel.ISupportInitialize)host).BeginInit();
                        host.Dock = DockStyle.Fill;
                        hiddenForm.Controls.Add(host);
                        ((System.ComponentModel.ISupportInitialize)host).EndInit();
                        hiddenForm.Show();
                        Application.DoEvents();

                        bool axOk = (host.Client9 != null && host.ExtendedSettings != null && host.NonScriptable != null);
                        record("AxHost CreateControl/CreateSink", axOk,
                            string.Format("Client10={0}, Client9={1}, ExtendedSettings={2}, NonScriptable={3}",
                                host.Client10 != null, host.Client9 != null, host.ExtendedSettings != null, host.NonScriptable != null));
                        hiddenForm.Close();
                    }
                }
            }
            catch (Exception ex)
            {
                record("AxHost CreateControl/CreateSink", false, ex.ToString());
            }

            // 6. FullScreenBarForm smoke check
            try
            {
                using (Form ownerForm = new Form())
                {
                    ownerForm.ShowInTaskbar = false;
                    ownerForm.FormBorderStyle = FormBorderStyle.None;
                    ownerForm.Opacity = 0;
                    ownerForm.StartPosition = FormStartPosition.Manual;
                    ownerForm.Location = new System.Drawing.Point(-32000, -32000);
                    ownerForm.Size = new System.Drawing.Size(800, 600);
                    ownerForm.Show();

                    using (FullScreenBarForm bar = new FullScreenBarForm(ownerForm))
                    {
                        bar.AttachToScreen(new System.Drawing.Rectangle(0, 0, 1920, 1080), "172.31.10.201", "1920x1080 @ 150%", 144u);
                        bool sizeOk = (bar.Width > 200 && bar.Width < 700 && bar.Height > 20 && bar.Height < 80);
                        bar.IsPinned = true;
                        bool pinTrue = bar.IsPinned;
                        bar.IsPinned = false;
                        bool pinFalse = !bar.IsPinned;
                        bar.HideImmediately();
                        bool hiddenOk = !bar.Visible;

                        bool barOk = sizeOk && pinTrue && pinFalse && hiddenOk;
                        record("FullScreenBarForm", barOk,
                            string.Format("Size={0}x{1}, sizeOk={2}, pinToggle={3}, hiddenOk={4}",
                                bar.Width, bar.Height, sizeOk, pinTrue && pinFalse, hiddenOk));
                    }
                    ownerForm.Close();
                }
            }
            catch (Exception ex)
            {
                record("FullScreenBarForm", false, ex.ToString());
            }

            // 7. CredentialStore DPAPI save/load/remove round-trip
            try
            {
                string tempCred = Path.Combine(Path.GetTempPath(), "MstscPlus_Cred_" + Guid.NewGuid().ToString("N") + ".dat");
                try
                {
                    CredentialStore.Save("172.31.10.68:3389", "CORP\\admin", "P@ssw0rd!中文", tempCred);
                    string rawText = File.ReadAllText(tempCred, Encoding.UTF8);
                    bool notPlaintext = !rawText.Contains("P@ssw0rd!");
                    string u;
                    string p;
                    bool loaded = CredentialStore.TryLoad("172.31.10.68:3389", out u, out p, tempCred);
                    bool match = loaded && (u == "CORP\\admin") && (p == "P@ssw0rd!中文");
                    CredentialStore.Remove("172.31.10.68:3389", tempCred);
                    string u2;
                    string p2;
                    bool gone = !CredentialStore.TryLoad("172.31.10.68:3389", out u2, out p2, tempCred);
                    bool credOk = notPlaintext && match && gone;
                    record("CredentialStore DPAPI", credOk,
                        string.Format("NotPlaintext={0}, RoundTripMatch={1}, Removed={2}", notPlaintext, match, gone));
                }
                finally
                {
                    if (File.Exists(tempCred))
                    {
                        File.Delete(tempCred);
                    }
                }
            }
            catch (Exception ex)
            {
                record("CredentialStore DPAPI", false, ex.ToString());
            }

            // 8. VirtualDesktopHelper COM & desktop enumeration
            try
            {
                bool mgrOk = VirtualDesktopHelper.CanInstantiateManager();
                List<DesktopInfo> desktops = VirtualDesktopHelper.GetDesktops(IntPtr.Zero);
                bool listOk = (desktops != null && desktops.Count >= 1);
                record("VirtualDesktopHelper", mgrOk && listOk,
                    string.Format("ManagerCOM={0}, DesktopCount={1}, First={2}",
                        mgrOk, desktops != null ? desktops.Count : 0, listOk ? desktops[0].DisplayName : "none"));
            }
            catch (Exception ex)
            {
                record("VirtualDesktopHelper", false, ex.ToString());
            }

            // 9. ConnectDialog layout bounds & embedded EXE icon
            try
            {
                System.Drawing.Icon exeIcon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                bool iconOk = (exeIcon != null && exeIcon.Width > 0);
                if (exeIcon != null)
                {
                    exeIcon.Dispose();
                }

                AppSettingsStore dummySettings = new AppSettingsStore();
                RdpConnectionConfig dummyCfg = new RdpConnectionConfig();
                dummyCfg.Server = "172.31.10.68";
                dummyCfg.UserName = "admin";
                using (ConnectDialog dlg = new ConnectDialog(dummySettings, dummyCfg))
                {
                    dlg.ShowInTaskbar = false;
                    dlg.StartPosition = FormStartPosition.Manual;
                    dlg.Opacity = 0;
                    dlg.Location = new System.Drawing.Point(-32000, -32000);
                    dlg.Show();
                    Application.DoEvents();

                    bool boundsOk = true;
                    string overflowDetail = string.Empty;
                    for (int i = 0; i < dlg.Controls.Count; i++)
                    {
                        Control c = dlg.Controls[i];
                        if (c.Right > dlg.ClientSize.Width + 1 || c.Bottom > dlg.ClientSize.Height + 1)
                        {
                            boundsOk = false;
                            overflowDetail = string.Format("TopControl overflow: {0} ({1},{2}) vs Client ({3},{4})",
                                c.GetType().Name, c.Right, c.Bottom, dlg.ClientSize.Width, dlg.ClientSize.Height);
                            break;
                        }
                        for (int j = 0; j < c.Controls.Count; j++)
                        {
                            Control child = c.Controls[j];
                            if (child.Right > c.ClientSize.Width + 1 || child.Bottom > c.ClientSize.Height + 1)
                            {
                                boundsOk = false;
                                overflowDetail = string.Format("Child overflow: {0} ({1},{2}) in {3} ({4},{5})",
                                    child.Text, child.Right, child.Bottom, c.GetType().Name, c.ClientSize.Width, c.ClientSize.Height);
                                break;
                            }
                        }
                        if (!boundsOk)
                        {
                            break;
                        }
                    }

                    dlg.Close();
                    record("ConnectDialog Layout & Icon", iconOk && boundsOk,
                        string.Format("IconOk={0}, BoundsOk={1}, ClientSize={2}x{3}{4}",
                            iconOk, boundsOk, dlg.ClientSize.Width, dlg.ClientSize.Height,
                            string.IsNullOrEmpty(overflowDetail) ? string.Empty : " | " + overflowDetail));
                }
            }
            catch (Exception ex)
            {
                record("ConnectDialog Layout & Icon", false, ex.ToString());
            }

            string output = string.Join(Environment.NewLine, logs.ToArray());
            if (!string.IsNullOrEmpty(logPath))
            {
                string dir = Path.GetDirectoryName(logPath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                File.WriteAllText(logPath, output + Environment.NewLine, new UTF8Encoding(false));
            }
            else
            {
                Console.WriteLine(output);
            }

            return allPassed ? 0 : 1;
        }
    }
}
