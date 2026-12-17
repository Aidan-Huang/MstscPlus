using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace MstscPlus
{
    /// <summary>
    /// Holds connection parameters and display preferences for an RDP session.
    /// </summary>
    public class RdpConnectionConfig
    {
        public string Server { get; set; }
        public int Port { get; set; }
        public string UserName { get; set; }
        public string Domain { get; set; }
        public string Password { get; set; }
        /// <summary>
        /// 0 = Auto match local monitor DPI (fixed on connect), or explicit 100/125/150/175/200/225/250/300.
        /// </summary>
        public int ScaleFactor { get; set; }
        public bool AutoResize { get; set; }
        public bool SmartSizing { get; set; }
        public bool RedirectClipboard { get; set; }
        public bool RedirectDrives { get; set; }
        public int AudioMode { get; set; }
        public bool RedirectMicrophone { get; set; }
        public bool RememberPassword { get; set; }
        public bool UseTargetDesktop { get; set; }
        public int TargetDesktopIndex { get; set; }
        public bool StartFullScreen { get; set; }
        public int WindowWidth { get; set; }
        public int WindowHeight { get; set; }

        private static readonly int[] ValidScaleSteps = new int[] { 100, 125, 150, 175, 200, 225, 250, 300 };

        public RdpConnectionConfig()
        {
            Server = string.Empty;
            Port = 3389;
            UserName = string.Empty;
            Domain = string.Empty;
            Password = string.Empty;
            ScaleFactor = 0;
            AutoResize = true;
            SmartSizing = false;
            RedirectClipboard = true;
            RedirectDrives = false;
            AudioMode = 0;
            RedirectMicrophone = false;
            RememberPassword = false;
            UseTargetDesktop = false;
            TargetDesktopIndex = 1;
            StartFullScreen = false;
            WindowWidth = 1440;
            WindowHeight = 900;
        }

        /// <summary>
        /// Returns display text combining host and non-default port.
        /// </summary>
        public string GetDisplayHost()
        {
            if (string.IsNullOrEmpty(Server))
            {
                return string.Empty;
            }
            if (Port > 0 && Port != 3389)
            {
                if (Server.IndexOf(':') >= 0 && !Server.StartsWith("[", StringComparison.Ordinal))
                {
                    return string.Format("[{0}]:{1}", Server, Port);
                }
                return string.Format("{0}:{1}", Server, Port);
            }
            return Server;
        }

        /// <summary>
        /// Parses host and optional port from formats like IP, IP:port, or [IPv6]:port.
        /// </summary>
        public static void ParseHostAndPort(string input, out string host, out int port)
        {
            host = string.Empty;
            port = 3389;
            if (string.IsNullOrWhiteSpace(input))
            {
                return;
            }

            string trimmed = input.Trim();
            if (trimmed.StartsWith("[", StringComparison.Ordinal))
            {
                int closeBracket = trimmed.IndexOf(']');
                if (closeBracket > 1)
                {
                    host = trimmed.Substring(1, closeBracket - 1).Trim();
                    if (closeBracket + 1 < trimmed.Length && trimmed[closeBracket + 1] == ':')
                    {
                        int parsedPort;
                        if (int.TryParse(trimmed.Substring(closeBracket + 2), out parsedPort) && parsedPort > 0 && parsedPort <= 65535)
                        {
                            port = parsedPort;
                        }
                    }
                    return;
                }
            }

            int firstColon = trimmed.IndexOf(':');
            int lastColon = trimmed.LastIndexOf(':');
            if (firstColon > 0 && firstColon == lastColon)
            {
                int parsedPort;
                string portPart = trimmed.Substring(lastColon + 1).Trim();
                if (int.TryParse(portPart, out parsedPort) && parsedPort > 0 && parsedPort <= 65535)
                {
                    host = trimmed.Substring(0, lastColon).Trim();
                    port = parsedPort;
                    return;
                }
            }

            host = trimmed;
        }

        /// <summary>
        /// Splits DOMAIN\user into domain and user; leaves UPN (user@domain) intact in user.
        /// </summary>
        public static void ParseDomainAndUser(string input, out string domain, out string user)
        {
            domain = string.Empty;
            user = string.Empty;
            if (string.IsNullOrWhiteSpace(input))
            {
                return;
            }

            string trimmed = input.Trim();
            int slashIndex = trimmed.IndexOf('\\');
            if (slashIndex > 0 && slashIndex < trimmed.Length - 1)
            {
                domain = trimmed.Substring(0, slashIndex).Trim();
                user = trimmed.Substring(slashIndex + 1).Trim();
            }
            else
            {
                user = trimmed;
            }
        }

        /// <summary>
        /// Clamps desktop pixel dimensions to [200, 8192] and forces an even integer as required by RDP.
        /// </summary>
        public static int NormalizeDimension(int pixels)
        {
            if (pixels < 200)
            {
                pixels = 200;
            }
            else if (pixels > 8192)
            {
                pixels = 8192;
            }
            return pixels & ~1;
        }

        /// <summary>
        /// Snaps a raw DPI scale percentage to the nearest standard RDP desktop scale step.
        /// </summary>
        public static int SnapScaleFactor(int rawPercent)
        {
            int best = ValidScaleSteps[0];
            int bestDiff = Math.Abs(rawPercent - best);
            for (int i = 1; i < ValidScaleSteps.Length; i++)
            {
                int diff = Math.Abs(rawPercent - ValidScaleSteps[i]);
                if (diff < bestDiff)
                {
                    best = ValidScaleSteps[i];
                    bestDiff = diff;
                }
            }
            return best;
        }

        /// <summary>
        /// Loads connection settings from a standard Windows .rdp file.
        /// </summary>
        public static RdpConnectionConfig LoadFromRdpFile(string path)
        {
            RdpConnectionConfig cfg = new RdpConnectionConfig();
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0)
                {
                    continue;
                }

                int firstColon = line.IndexOf(':');
                if (firstColon <= 0)
                {
                    continue;
                }
                int secondColon = line.IndexOf(':', firstColon + 1);
                if (secondColon <= firstColon + 1)
                {
                    continue;
                }

                string key = line.Substring(0, firstColon).Trim().ToLowerInvariant();
                string value = line.Substring(secondColon + 1).Trim();

                if (key == "full address")
                {
                    string h;
                    int p;
                    ParseHostAndPort(value, out h, out p);
                    cfg.Server = h;
                    cfg.Port = p;
                }
                else if (key == "server port")
                {
                    int p;
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out p) && p > 0 && p <= 65535)
                    {
                        cfg.Port = p;
                    }
                }
                else if (key == "username")
                {
                    string d;
                    string u;
                    ParseDomainAndUser(value, out d, out u);
                    if (!string.IsNullOrEmpty(d))
                    {
                        cfg.Domain = d;
                    }
                    cfg.UserName = u;
                }
                else if (key == "domain")
                {
                    cfg.Domain = value;
                }
                else if (key == "desktopscalefactor")
                {
                    int scale;
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out scale) && scale >= 100)
                    {
                        cfg.ScaleFactor = SnapScaleFactor(scale);
                    }
                }
                else if (key == "smart sizing")
                {
                    cfg.SmartSizing = (value == "1");
                }
                else if (key == "redirectclipboard")
                {
                    cfg.RedirectClipboard = (value != "0");
                }
                else if (key == "redirectdrives")
                {
                    cfg.RedirectDrives = (value == "1");
                }
                else if (key == "audiomode")
                {
                    int am;
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out am))
                    {
                        cfg.AudioMode = am;
                    }
                }
                else if (key == "audiocapturemode")
                {
                    cfg.RedirectMicrophone = (value == "1");
                }
                else if (key == "screen mode id")
                {
                    cfg.StartFullScreen = (value == "2");
                }
                else if (key == "desktopwidth")
                {
                    int w;
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out w) && w >= 400)
                    {
                        cfg.WindowWidth = w;
                    }
                }
                else if (key == "desktopheight")
                {
                    int h;
                    if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out h) && h >= 300)
                    {
                        cfg.WindowHeight = h;
                    }
                }
                else if (key == "dynamic resolution")
                {
                    cfg.AutoResize = (value != "0");
                }
            }
            return cfg;
        }

        /// <summary>
        /// Saves connection settings to a standard .rdp file compatible with both mstsc.exe and MstscPlus.
        /// Passwords are never written to disk.
        /// </summary>
        public static void SaveToRdpFile(string path, RdpConnectionConfig cfg)
        {
            List<string> lines = new List<string>();
            lines.Add(string.Format("full address:s:{0}", cfg.GetDisplayHost()));
            if (cfg.Port > 0 && cfg.Port != 3389)
            {
                lines.Add(string.Format("server port:i:{0}", cfg.Port));
            }
            if (!string.IsNullOrEmpty(cfg.Domain))
            {
                lines.Add(string.Format("domain:s:{0}", cfg.Domain));
            }
            if (!string.IsNullOrEmpty(cfg.UserName))
            {
                lines.Add(string.Format("username:s:{0}", cfg.UserName));
            }
            lines.Add(string.Format("screen mode id:i:{0}", cfg.StartFullScreen ? 2 : 1));
            lines.Add(string.Format("desktopwidth:i:{0}", NormalizeDimension(cfg.WindowWidth)));
            lines.Add(string.Format("desktopheight:i:{0}", NormalizeDimension(cfg.WindowHeight)));
            if (cfg.ScaleFactor >= 100)
            {
                lines.Add(string.Format("desktopscalefactor:i:{0}", SnapScaleFactor(cfg.ScaleFactor)));
            }
            lines.Add(string.Format("dynamic resolution:i:{0}", cfg.AutoResize ? 1 : 0));
            lines.Add(string.Format("smart sizing:i:{0}", cfg.SmartSizing ? 1 : 0));
            lines.Add(string.Format("redirectclipboard:i:{0}", cfg.RedirectClipboard ? 1 : 0));
            lines.Add(string.Format("redirectdrives:i:{0}", cfg.RedirectDrives ? 1 : 0));
            lines.Add(string.Format("audiomode:i:{0}", cfg.AudioMode));
            lines.Add(string.Format("audiocapturemode:i:{0}", cfg.RedirectMicrophone ? 1 : 0));
            lines.Add("session bpp:i:32");
            lines.Add("compression:i:1");
            lines.Add("authentication level:i:2");
            lines.Add("autoreconnection enabled:i:1");

            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(true));
        }
    }

    /// <summary>
    /// Persists MRU servers and UI preferences in %APPDATA%\MstscPlus\settings.ini. Passwords are never saved.
    /// </summary>
    public class AppSettingsStore
    {
        private const int MaxMruCount = 15;

        public List<string> RecentServers { get; private set; }
        public string LastUserName { get; set; }
        public int LastScaleFactor { get; set; }
        public bool LastAutoResize { get; set; }
        public bool LastSmartSizing { get; set; }
        public bool LastRedirectClipboard { get; set; }
        public bool LastRedirectDrives { get; set; }
        public bool LastStartFullScreen { get; set; }
        public bool LastRedirectMicrophone { get; set; }
        public bool LastRememberPassword { get; set; }
        public bool LastUseTargetDesktop { get; set; }
        public int LastTargetDesktopIndex { get; set; }
        public int LastWindowWidth { get; set; }
        public int LastWindowHeight { get; set; }

        public AppSettingsStore()
        {
            RecentServers = new List<string>();
            LastUserName = string.Empty;
            LastScaleFactor = 0;
            LastAutoResize = true;
            LastSmartSizing = false;
            LastRedirectClipboard = true;
            LastRedirectDrives = false;
            LastStartFullScreen = false;
            LastRedirectMicrophone = false;
            LastRememberPassword = false;
            LastUseTargetDesktop = false;
            LastTargetDesktopIndex = 1;
            LastWindowWidth = 1440;
            LastWindowHeight = 900;
        }

        private static string GetSettingsFilePath()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            return Path.Combine(Path.Combine(appData, "MstscPlus"), "settings.ini");
        }

        public static AppSettingsStore Load()
        {
            AppSettingsStore store = new AppSettingsStore();
            try
            {
                string path = GetSettingsFilePath();
                if (!File.Exists(path))
                {
                    return store;
                }

                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal) || line.StartsWith(";", StringComparison.Ordinal))
                    {
                        continue;
                    }
                    int eq = line.IndexOf('=');
                    if (eq <= 0)
                    {
                        continue;
                    }
                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    if (key == "RecentServers")
                    {
                        if (val.Length > 0)
                        {
                            string[] parts = val.Split('|');
                            for (int j = 0; j < parts.Length; j++)
                            {
                                string s = parts[j].Trim();
                                if (s.Length > 0 && !store.RecentServers.Contains(s))
                                {
                                    store.RecentServers.Add(s);
                                }
                            }
                        }
                    }
                    else if (key == "LastUserName")
                    {
                        store.LastUserName = val;
                    }
                    else if (key == "LastScaleFactor")
                    {
                        int n;
                        if (int.TryParse(val, out n))
                        {
                            store.LastScaleFactor = n;
                        }
                    }
                    else if (key == "LastAutoResize")
                    {
                        store.LastAutoResize = (val != "0");
                    }
                    else if (key == "LastSmartSizing")
                    {
                        store.LastSmartSizing = (val == "1");
                    }
                    else if (key == "LastRedirectClipboard")
                    {
                        store.LastRedirectClipboard = (val != "0");
                    }
                    else if (key == "LastRedirectDrives")
                    {
                        store.LastRedirectDrives = (val == "1");
                    }
                    else if (key == "LastStartFullScreen")
                    {
                        store.LastStartFullScreen = (val == "1");
                    }
                    else if (key == "LastRedirectMicrophone")
                    {
                        store.LastRedirectMicrophone = (val == "1");
                    }
                    else if (key == "LastRememberPassword")
                    {
                        store.LastRememberPassword = (val == "1");
                    }
                    else if (key == "LastUseTargetDesktop")
                    {
                        store.LastUseTargetDesktop = (val == "1");
                    }
                    else if (key == "LastTargetDesktopIndex")
                    {
                        int dIdx;
                        if (int.TryParse(val, out dIdx) && dIdx >= 1)
                        {
                            store.LastTargetDesktopIndex = dIdx;
                        }
                    }
                    else if (key == "LastWindowWidth")
                    {
                        int w;
                        if (int.TryParse(val, out w) && w >= 400)
                        {
                            store.LastWindowWidth = w;
                        }
                    }
                    else if (key == "LastWindowHeight")
                    {
                        int h;
                        if (int.TryParse(val, out h) && h >= 300)
                        {
                            store.LastWindowHeight = h;
                        }
                    }
                }
            }
            catch
            {
                // Ignore corrupted settings file and return defaults.
            }
            return store;
        }

        public void AddRecentServer(string serverDisplay)
        {
            if (string.IsNullOrWhiteSpace(serverDisplay))
            {
                return;
            }
            string cleaned = serverDisplay.Trim().Replace("|", string.Empty);
            for (int i = RecentServers.Count - 1; i >= 0; i--)
            {
                if (string.Equals(RecentServers[i], cleaned, StringComparison.OrdinalIgnoreCase))
                {
                    RecentServers.RemoveAt(i);
                }
            }
            RecentServers.Insert(0, cleaned);
            while (RecentServers.Count > MaxMruCount)
            {
                RecentServers.RemoveAt(RecentServers.Count - 1);
            }
        }

        public void ApplyToConfig(RdpConnectionConfig cfg)
        {
            if (RecentServers.Count > 0 && string.IsNullOrEmpty(cfg.Server))
            {
                string h;
                int p;
                RdpConnectionConfig.ParseHostAndPort(RecentServers[0], out h, out p);
                cfg.Server = h;
                cfg.Port = p;
            }
            if (!string.IsNullOrEmpty(LastUserName) && string.IsNullOrEmpty(cfg.UserName))
            {
                string d;
                string u;
                RdpConnectionConfig.ParseDomainAndUser(LastUserName, out d, out u);
                cfg.Domain = d;
                cfg.UserName = u;
            }
            cfg.ScaleFactor = LastScaleFactor;
            cfg.AutoResize = LastAutoResize;
            cfg.SmartSizing = LastSmartSizing;
            cfg.RedirectClipboard = LastRedirectClipboard;
            cfg.RedirectDrives = LastRedirectDrives;
            cfg.StartFullScreen = LastStartFullScreen;
            cfg.RedirectMicrophone = LastRedirectMicrophone;
            cfg.RememberPassword = LastRememberPassword;
            cfg.UseTargetDesktop = LastUseTargetDesktop;
            cfg.TargetDesktopIndex = LastTargetDesktopIndex >= 1 ? LastTargetDesktopIndex : 1;
            cfg.WindowWidth = LastWindowWidth;
            cfg.WindowHeight = LastWindowHeight;
        }

        public void RecordFromConfig(RdpConnectionConfig cfg)
        {
            AddRecentServer(cfg.GetDisplayHost());
            if (!string.IsNullOrEmpty(cfg.Domain) && !string.IsNullOrEmpty(cfg.UserName))
            {
                LastUserName = string.Format("{0}\\{1}", cfg.Domain, cfg.UserName);
            }
            else
            {
                LastUserName = cfg.UserName ?? string.Empty;
            }
            LastScaleFactor = cfg.ScaleFactor;
            LastAutoResize = cfg.AutoResize;
            LastSmartSizing = cfg.SmartSizing;
            LastRedirectClipboard = cfg.RedirectClipboard;
            LastRedirectDrives = cfg.RedirectDrives;
            LastStartFullScreen = cfg.StartFullScreen;
            LastRedirectMicrophone = cfg.RedirectMicrophone;
            LastRememberPassword = cfg.RememberPassword;
            LastUseTargetDesktop = cfg.UseTargetDesktop;
            LastTargetDesktopIndex = cfg.TargetDesktopIndex >= 1 ? cfg.TargetDesktopIndex : 1;
            if (cfg.WindowWidth >= 400)
            {
                LastWindowWidth = cfg.WindowWidth;
            }
            if (cfg.WindowHeight >= 300)
            {
                LastWindowHeight = cfg.WindowHeight;
            }
        }

        public void Save()
        {
            try
            {
                string path = GetSettingsFilePath();
                string dir = Path.GetDirectoryName(path);
                if (!Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                List<string> lines = new List<string>();
                lines.Add(string.Format("RecentServers={0}", string.Join("|", RecentServers.ToArray())));
                lines.Add(string.Format("LastUserName={0}", LastUserName ?? string.Empty));
                lines.Add(string.Format("LastScaleFactor={0}", LastScaleFactor));
                lines.Add(string.Format("LastAutoResize={0}", LastAutoResize ? 1 : 0));
                lines.Add(string.Format("LastSmartSizing={0}", LastSmartSizing ? 1 : 0));
                lines.Add(string.Format("LastRedirectClipboard={0}", LastRedirectClipboard ? 1 : 0));
                lines.Add(string.Format("LastRedirectDrives={0}", LastRedirectDrives ? 1 : 0));
                lines.Add(string.Format("LastStartFullScreen={0}", LastStartFullScreen ? 1 : 0));
                lines.Add(string.Format("LastRedirectMicrophone={0}", LastRedirectMicrophone ? 1 : 0));
                lines.Add(string.Format("LastRememberPassword={0}", LastRememberPassword ? 1 : 0));
                lines.Add(string.Format("LastUseTargetDesktop={0}", LastUseTargetDesktop ? 1 : 0));
                lines.Add(string.Format("LastTargetDesktopIndex={0}", LastTargetDesktopIndex));
                lines.Add(string.Format("LastWindowWidth={0}", LastWindowWidth));
                lines.Add(string.Format("LastWindowHeight={0}", LastWindowHeight));
                File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
            }
            catch
            {
                // Ignore non-fatal settings persistence errors.
            }
        }
    }
}
