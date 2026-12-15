using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using MSTSCLib;

namespace MstscPlus
{
    public class DisconnectedEventArgs : EventArgs
    {
        public int Reason { get; private set; }
        public DisconnectedEventArgs(int reason)
        {
            Reason = reason;
        }
    }

    public class FatalErrorEventArgs : EventArgs
    {
        public int ErrorCode { get; private set; }
        public FatalErrorEventArgs(int errorCode)
        {
            ErrorCode = errorCode;
        }
    }

    public class RemoteDesktopSizeEventArgs : EventArgs
    {
        public int Width { get; private set; }
        public int Height { get; private set; }
        public RemoteDesktopSizeEventArgs(int width, int height)
        {
            Width = width;
            Height = height;
        }
    }

    /// <summary>
    /// Hosts the Windows built-in mstscax.dll RDP ActiveX control without requiring Aximp.exe.
    /// </summary>
    public class RdpHostControl : AxHost
    {
        private static readonly string[] CandidateClsids = new string[]
        {
            "1df7c823-b2d4-4b54-975a-f2ac5d7cf8b8", // MsRdpClient11NotSafeForScriptingClass
            "a0c63c30-f08d-4ab4-907c-34905d770c7d", // MsRdpClient10NotSafeForScriptingClass
            "8b918b82-7985-4c24-89df-c33ad2bbfbcd"  // MsRdpClient9NotSafeForScriptingClass
        };

        private RdpEventSink eventSink;
        private AxHost.ConnectionPointCookie cookie;

        public IMsRdpClient10 Client10 { get; private set; }
        public IMsRdpClient9 Client9 { get; private set; }
        public IMsRdpExtendedSettings ExtendedSettings { get; private set; }
        public IMsRdpClientNonScriptable5 NonScriptable { get; private set; }

        public event EventHandler RdpConnected;
        public event EventHandler RdpLoginComplete;
        public event EventHandler<DisconnectedEventArgs> RdpDisconnected;
        public event EventHandler RdpRequestGoFullScreen;
        public event EventHandler RdpRequestLeaveFullScreen;
        public event EventHandler RdpRequestContainerMinimize;
        public event EventHandler<FatalErrorEventArgs> RdpFatalError;
        public event EventHandler<RemoteDesktopSizeEventArgs> RdpRemoteDesktopSizeChange;

        public RdpHostControl()
            : base(ResolveBestRdpClsid())
        {
        }

        /// <summary>
        /// Probes HKCR\CLSID for the newest registered MsRdpClient*NotSafeForScripting control.
        /// </summary>
        public static string ResolveBestRdpClsid()
        {
            for (int i = 0; i < CandidateClsids.Length; i++)
            {
                string clsid = CandidateClsids[i];
                using (RegistryKey key = Registry.ClassesRoot.OpenSubKey("CLSID\\{" + clsid + "}"))
                {
                    if (key != null)
                    {
                        return clsid;
                    }
                }
            }
            return CandidateClsids[CandidateClsids.Length - 1];
        }

        protected override void AttachInterfaces()
        {
            object ocx = GetOcx();
            Client10 = ocx as IMsRdpClient10;
            Client9 = ocx as IMsRdpClient9;
            ExtendedSettings = ocx as IMsRdpExtendedSettings;
            NonScriptable = ocx as IMsRdpClientNonScriptable5;
        }

        protected override void CreateSink()
        {
            try
            {
                eventSink = new RdpEventSink(this);
                cookie = new AxHost.ConnectionPointCookie(GetOcx(), eventSink, typeof(IMsTscAxEvents));
            }
            catch
            {
                eventSink = null;
                cookie = null;
                throw;
            }
        }

        protected override void DetachSink()
        {
            if (cookie != null)
            {
                try
                {
                    cookie.Disconnect();
                }
                catch
                {
                    // Ignore disconnect errors during teardown.
                }
                cookie = null;
            }
            eventSink = null;
        }

        internal void RaiseConnected()
        {
            EventHandler handler = RdpConnected;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        internal void RaiseLoginComplete()
        {
            EventHandler handler = RdpLoginComplete;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        internal void RaiseDisconnected(int reason)
        {
            EventHandler<DisconnectedEventArgs> handler = RdpDisconnected;
            if (handler != null)
            {
                handler(this, new DisconnectedEventArgs(reason));
            }
        }

        internal void RaiseRequestGoFullScreen()
        {
            EventHandler handler = RdpRequestGoFullScreen;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        internal void RaiseRequestLeaveFullScreen()
        {
            EventHandler handler = RdpRequestLeaveFullScreen;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        internal void RaiseRequestContainerMinimize()
        {
            EventHandler handler = RdpRequestContainerMinimize;
            if (handler != null)
            {
                handler(this, EventArgs.Empty);
            }
        }

        internal void RaiseFatalError(int errorCode)
        {
            EventHandler<FatalErrorEventArgs> handler = RdpFatalError;
            if (handler != null)
            {
                handler(this, new FatalErrorEventArgs(errorCode));
            }
        }

        internal void RaiseRemoteDesktopSizeChange(int width, int height)
        {
            EventHandler<RemoteDesktopSizeEventArgs> handler = RdpRemoteDesktopSizeChange;
            if (handler != null)
            {
                handler(this, new RemoteDesktopSizeEventArgs(width, height));
            }
        }

        [ClassInterface(ClassInterfaceType.None)]
        private sealed class RdpEventSink : IMsTscAxEvents
        {
            private readonly RdpHostControl host;

            public RdpEventSink(RdpHostControl host)
            {
                this.host = host;
            }

            public void OnConnecting() { }

            public void OnConnected()
            {
                host.RaiseConnected();
            }

            public void OnLoginComplete()
            {
                host.RaiseLoginComplete();
            }

            public void OnDisconnected(int discReason)
            {
                host.RaiseDisconnected(discReason);
            }

            public void OnEnterFullScreenMode() { }

            public void OnLeaveFullScreenMode() { }

            public void OnChannelReceivedData(string chanName, string data) { }

            public void OnRequestGoFullScreen()
            {
                host.RaiseRequestGoFullScreen();
            }

            public void OnRequestLeaveFullScreen()
            {
                host.RaiseRequestLeaveFullScreen();
            }

            public void OnFatalError(int errorCode)
            {
                host.RaiseFatalError(errorCode);
            }

            public void OnWarning(int warningCode) { }

            public void OnRemoteDesktopSizeChange(int width, int height)
            {
                host.RaiseRemoteDesktopSizeChange(width, height);
            }

            public void OnIdleTimeoutNotification() { }

            public void OnRequestContainerMinimize()
            {
                host.RaiseRequestContainerMinimize();
            }

            public void OnConfirmClose(out bool pfAllowClose)
            {
                pfAllowClose = true;
            }

            public void OnReceivedTSPublicKey(string publicKey, out bool pfContinueLogon)
            {
                pfContinueLogon = true;
            }

            public void OnAutoReconnecting(int disconnectReason, int attemptCount, out AutoReconnectContinueState pArcContinueStatus)
            {
                pArcContinueStatus = AutoReconnectContinueState.autoReconnectContinueAutomatic;
            }

            public void OnAuthenticationWarningDisplayed() { }

            public void OnAuthenticationWarningDismissed() { }

            public void OnRemoteProgramResult(string bstrRemoteProgram, RemoteProgramResult lError, bool vbIsExecutable) { }

            public void OnRemoteProgramDisplayed(bool vbDisplayed, uint uDisplayInformation) { }

            public void OnRemoteWindowDisplayed(bool vbDisplayed, ref _RemotableHandle hwnd, RemoteWindowDisplayedAttribute windowAttribute) { }

            public void OnLogonError(int lError) { }

            public void OnFocusReleased(int iDirection) { }

            public void OnUserNameAcquired(string bstrUserName) { }

            public void OnMouseInputModeChanged(bool fMouseModeRelative) { }

            public void OnServiceMessageReceived(string serviceMessage) { }

            public void OnConnectionBarPullDown() { }

            public void OnNetworkStatusChanged(uint qualityLevel, int bandwidth, int rtt) { }

            public void OnDevicesButtonPressed() { }

            public void OnAutoReconnected() { }

            public void OnAutoReconnecting2(int disconnectReason, bool networkAvailable, int attemptCount, int maxAttemptCount) { }
        }
    }
}
