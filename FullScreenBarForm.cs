using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MstscPlus
{
    public class MenuRequestedEventArgs : EventArgs
    {
        public Point ScreenLocation { get; private set; }

        public MenuRequestedEventArgs(Point screenLocation)
        {
            ScreenLocation = screenLocation;
        }
    }

    /// <summary>
    /// Compact, auto-hiding floating connection bar for fullscreen RDP sessions,
    /// modeled after the classic mstsc.exe top connection bar.
    /// </summary>
    public class FullScreenBarForm : Form
    {
        private const int SW_SHOWNOACTIVATE = 4;
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr hWnd);

        private enum BarState
        {
            Hidden,
            SlidingDown,
            Shown,
            SlidingUp
        }

        private enum HitZone
        {
            None,
            Pin,
            DragArea,
            Menu,
            Minimize,
            Restore,
            Close
        }

        private readonly int currentProcessId;
        private readonly Timer pollTimer;
        private readonly ToolTip toolTip;

        private Rectangle monitorBounds;
        private uint currentDpi = 96;
        private string hostText = string.Empty;
        private string statusTooltip = string.Empty;
        private string lastAppliedTooltip = string.Empty;

        private bool isActive;
        private bool isPinned;
        private bool isMenuOpen;
        private bool isDraggingBar;
        private int dragStartMouseX;
        private int dragStartLeft;
        private bool hasCustomOffset;
        private int customOffsetX;
        private Rectangle lastMonitorBounds;

        private BarState state = BarState.Hidden;
        private int topEdgeHoverMs;
        private int leaveShownMs;
        private int initialShowRemainingMs;

        private HitZone hoverZone = HitZone.None;
        private HitZone pressedZone = HitZone.None;

        private Rectangle rcPin;
        private Rectangle rcDrag;
        private Rectangle rcMenu;
        private Rectangle rcMin;
        private Rectangle rcRestore;
        private Rectangle rcClose;

        public event EventHandler MinimizeRequested;
        public event EventHandler RestoreRequested;
        public event EventHandler CloseRequested;
        public event EventHandler<MenuRequestedEventArgs> MenuRequested;

        public bool IsPinned
        {
            get { return isPinned; }
            set
            {
                if (isPinned != value)
                {
                    isPinned = value;
                    if (isPinned && isActive && state != BarState.Shown)
                    {
                        BeginSlideDown();
                    }
                    Invalidate();
                }
            }
        }

        public bool IsMenuOpen
        {
            get { return isMenuOpen; }
            set { isMenuOpen = value; }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        public FullScreenBarForm(Form ownerForm)
        {
            currentProcessId = Process.GetCurrentProcess().Id;
            Owner = ownerForm;

            DoubleBuffered = true;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.FromArgb(29, 78, 137);
            Cursor = Cursors.Default;

            toolTip = new ToolTip();
            toolTip.InitialDelay = 450;
            toolTip.ReshowDelay = 200;
            toolTip.AutoPopDelay = 4000;

            pollTimer = new Timer();
            pollTimer.Interval = 50;
            pollTimer.Tick += OnPollTick;
        }

        private int ScalePx(int base96Px)
        {
            return Math.Max(1, (int)Math.Round(base96Px * (currentDpi / 96.0)));
        }

        public void AttachToScreen(Rectangle targetMonitorBounds, string displayHost, string tooltipText, uint dpi)
        {
            currentDpi = dpi >= 96 ? dpi : 96;
            monitorBounds = targetMonitorBounds;
            hostText = displayHost ?? string.Empty;
            statusTooltip = tooltipText ?? string.Empty;

            int barWidth = Math.Min(ScalePx(320), Math.Max(ScalePx(220), monitorBounds.Width - ScalePx(40)));
            int barHeight = ScalePx(28);
            Size = new Size(barWidth, barHeight);
            RecalculateLayout();
            UpdateRoundedRegion();

            int targetLeft;
            if (hasCustomOffset && monitorBounds == lastMonitorBounds)
            {
                targetLeft = monitorBounds.Left + customOffsetX;
            }
            else
            {
                targetLeft = monitorBounds.Left + (monitorBounds.Width - barWidth) / 2;
                hasCustomOffset = false;
            }
            targetLeft = ClampLeft(targetLeft);
            lastMonitorBounds = monitorBounds;

            isActive = true;
            topEdgeHoverMs = 0;
            leaveShownMs = 0;
            initialShowRemainingMs = isPinned ? 0 : 2000;
            state = BarState.Shown;

            if (!IsHandleCreated)
            {
                CreateHandle();
            }
            Location = new Point(targetLeft, monitorBounds.Top);
            ShowWindow(Handle, SW_SHOWNOACTIVATE);
            Visible = true;
            UpdateToolTipText();
            Invalidate();

            pollTimer.Start();
        }

        public void UpdateDisplayInfo(string displayHost, string tooltipText)
        {
            hostText = displayHost ?? string.Empty;
            statusTooltip = tooltipText ?? string.Empty;
            UpdateToolTipText();
            if (Visible)
            {
                Invalidate();
            }
        }

        public void HideImmediately()
        {
            isActive = false;
            isDraggingBar = false;
            hoverZone = HitZone.None;
            pressedZone = HitZone.None;
            topEdgeHoverMs = 0;
            leaveShownMs = 0;
            initialShowRemainingMs = 0;
            state = BarState.Hidden;
            pollTimer.Stop();
            if (IsHandleCreated)
            {
                Visible = false;
            }
        }

        private void UpdateToolTipText()
        {
            if (!string.Equals(lastAppliedTooltip, statusTooltip, StringComparison.Ordinal))
            {
                lastAppliedTooltip = statusTooltip;
                toolTip.SetToolTip(this, statusTooltip);
            }
        }

        private int ClampLeft(int left)
        {
            int minLeft = monitorBounds.Left;
            int maxLeft = Math.Max(minLeft, monitorBounds.Right - Width);
            if (left < minLeft)
            {
                return minLeft;
            }
            if (left > maxLeft)
            {
                return maxLeft;
            }
            return left;
        }

        private void RecalculateLayout()
        {
            int pad = ScalePx(4);
            int btnH = Height - pad * 2;
            int pinW = ScalePx(26);
            int rightBtnW = ScalePx(26);
            int gap = ScalePx(1);

            rcPin = new Rectangle(pad, pad, pinW, btnH);

            int x = Width - pad - rightBtnW;
            rcClose = new Rectangle(x, pad, rightBtnW, btnH);
            x -= (rightBtnW + gap);
            rcRestore = new Rectangle(x, pad, rightBtnW, btnH);
            x -= (rightBtnW + gap);
            rcMin = new Rectangle(x, pad, rightBtnW, btnH);
            x -= (rightBtnW + gap);
            rcMenu = new Rectangle(x, pad, rightBtnW, btnH);

            int dragLeft = rcPin.Right + ScalePx(4);
            int dragWidth = Math.Max(ScalePx(40), rcMenu.Left - ScalePx(4) - dragLeft);
            rcDrag = new Rectangle(dragLeft, 0, dragWidth, Height);
        }

        private void UpdateRoundedRegion()
        {
            int r = ScalePx(6);
            int d = r * 2;
            int w = Width;
            int h = Height;
            if (w <= 0 || h <= 0)
            {
                return;
            }

            Region previous = Region;
            using (GraphicsPath path = new GraphicsPath())
            {
                path.AddLine(0, 0, w, 0);
                path.AddLine(w, 0, w, h - r);
                path.AddArc(w - d, h - d, d, d, 0, 90);
                path.AddLine(w - r, h, r, h);
                path.AddArc(0, h - d, d, d, 90, 90);
                path.CloseFigure();
                Region = new Region(path);
            }
            if (previous != null)
            {
                previous.Dispose();
            }
        }

        private bool IsAppForeground()
        {
            IntPtr fg = GetForegroundWindow();
            if (fg == IntPtr.Zero)
            {
                return false;
            }
            uint fgPid;
            GetWindowThreadProcessId(fg, out fgPid);
            return fgPid == (uint)currentProcessId;
        }

        private void BeginSlideDown()
        {
            if (!IsHandleCreated)
            {
                CreateHandle();
            }
            if (!Visible || state == BarState.Hidden)
            {
                Location = new Point(ClampLeft(Location.X), monitorBounds.Top - Height);
                ShowWindow(Handle, SW_SHOWNOACTIVATE);
                Visible = true;
            }
            state = BarState.SlidingDown;
            leaveShownMs = 0;
        }

        private void OnPollTick(object sender, EventArgs e)
        {
            if (!isActive)
            {
                pollTimer.Stop();
                return;
            }

            if (!IsAppForeground() && !isMenuOpen)
            {
                if (state != BarState.Hidden)
                {
                    Visible = false;
                    state = BarState.Hidden;
                    topEdgeHoverMs = 0;
                    leaveShownMs = 0;
                    initialShowRemainingMs = 0;
                }
                return;
            }

            Point cursor = Cursor.Position;
            int triggerPad = ScalePx(60);
            bool inTopEdgeX = (cursor.X >= Left - triggerPad && cursor.X <= Right + triggerPad);
            bool inTopEdge = inTopEdgeX && (cursor.Y <= monitorBounds.Top + ScalePx(3) && cursor.Y >= monitorBounds.Top - 2);
            bool inTopEdgeReverse = inTopEdgeX && (cursor.Y <= monitorBounds.Top + Math.Max(4, ScalePx(4)) && cursor.Y >= monitorBounds.Top - 2);

            Rectangle barHitRect = new Rectangle(
                Left - ScalePx(8),
                monitorBounds.Top - 2,
                Width + ScalePx(16),
                Height + ScalePx(10));
            bool cursorInBarWithMargin = barHitRect.Contains(cursor);

            int slideStep = Math.Max(4, (int)Math.Ceiling(Height / 4.0));

            switch (state)
            {
                case BarState.Hidden:
                    if (isPinned)
                    {
                        BeginSlideDown();
                        break;
                    }
                    if (inTopEdge)
                    {
                        topEdgeHoverMs += pollTimer.Interval;
                        if (topEdgeHoverMs >= 100)
                        {
                            topEdgeHoverMs = 0;
                            BeginSlideDown();
                        }
                    }
                    else
                    {
                        topEdgeHoverMs = 0;
                    }
                    break;

                case BarState.SlidingDown:
                    int downTop = Math.Min(monitorBounds.Top, Top + slideStep);
                    Top = downTop;
                    if (downTop >= monitorBounds.Top)
                    {
                        Top = monitorBounds.Top;
                        state = BarState.Shown;
                        leaveShownMs = 0;
                    }
                    break;

                case BarState.Shown:
                    if (initialShowRemainingMs > 0)
                    {
                        initialShowRemainingMs = Math.Max(0, initialShowRemainingMs - pollTimer.Interval);
                    }
                    if (isPinned || isDraggingBar || isMenuOpen || cursorInBarWithMargin)
                    {
                        leaveShownMs = 0;
                    }
                    else if (initialShowRemainingMs <= 0)
                    {
                        leaveShownMs += pollTimer.Interval;
                        if (leaveShownMs >= 700)
                        {
                            leaveShownMs = 0;
                            state = BarState.SlidingUp;
                        }
                    }
                    break;

                case BarState.SlidingUp:
                    if (isPinned || isDraggingBar || isMenuOpen || inTopEdgeReverse || cursorInBarWithMargin)
                    {
                        state = BarState.SlidingDown;
                        break;
                    }
                    int upTop = Math.Max(monitorBounds.Top - Height, Top - slideStep);
                    Top = upTop;
                    if (upTop <= monitorBounds.Top - Height)
                    {
                        Visible = false;
                        state = BarState.Hidden;
                        topEdgeHoverMs = 0;
                    }
                    break;
            }
        }

        private HitZone HitTestZone(Point pt)
        {
            if (rcPin.Contains(pt)) return HitZone.Pin;
            if (rcMenu.Contains(pt)) return HitZone.Menu;
            if (rcMin.Contains(pt)) return HitZone.Minimize;
            if (rcRestore.Contains(pt)) return HitZone.Restore;
            if (rcClose.Contains(pt)) return HitZone.Close;
            if (rcDrag.Contains(pt)) return HitZone.DragArea;
            return HitZone.None;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (isDraggingBar)
            {
                int deltaX = Cursor.Position.X - dragStartMouseX;
                int newLeft = ClampLeft(dragStartLeft + deltaX);
                Left = newLeft;
                hasCustomOffset = true;
                customOffsetX = newLeft - monitorBounds.Left;
                return;
            }

            HitZone z = HitTestZone(e.Location);
            if (z != hoverZone)
            {
                hoverZone = z;
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (!isDraggingBar && hoverZone != HitZone.None)
            {
                hoverZone = HitZone.None;
                Invalidate();
            }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            HitZone z = HitTestZone(e.Location);

            if (e.Button == MouseButtons.Right)
            {
                RaiseMenuRequested(PointToScreen(new Point(rcMenu.Left, Height)));
                return;
            }

            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            pressedZone = z;
            if (z == HitZone.DragArea || z == HitZone.None)
            {
                isDraggingBar = true;
                dragStartMouseX = Cursor.Position.X;
                dragStartLeft = Left;
                Capture = true;
            }
            Invalidate();
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            if (isDraggingBar)
            {
                isDraggingBar = false;
                Capture = false;
                pressedZone = HitZone.None;
                Invalidate();
                return;
            }

            HitZone releasedZone = HitTestZone(e.Location);
            HitZone clicked = (releasedZone == pressedZone) ? releasedZone : HitZone.None;
            pressedZone = HitZone.None;
            Invalidate();

            switch (clicked)
            {
                case HitZone.Pin:
                    IsPinned = !IsPinned;
                    break;
                case HitZone.Menu:
                    RaiseMenuRequested(PointToScreen(new Point(rcMenu.Left, Height)));
                    break;
                case HitZone.Minimize:
                    EventHandler minHandler = MinimizeRequested;
                    if (minHandler != null) minHandler(this, EventArgs.Empty);
                    break;
                case HitZone.Restore:
                    EventHandler restoreHandler = RestoreRequested;
                    if (restoreHandler != null) restoreHandler(this, EventArgs.Empty);
                    break;
                case HitZone.Close:
                    EventHandler closeHandler = CloseRequested;
                    if (closeHandler != null) closeHandler(this, EventArgs.Empty);
                    break;
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && HitTestZone(e.Location) == HitZone.DragArea)
            {
                isDraggingBar = false;
                Capture = false;
                EventHandler restoreHandler = RestoreRequested;
                if (restoreHandler != null) restoreHandler(this, EventArgs.Empty);
            }
        }

        private void RaiseMenuRequested(Point screenLocation)
        {
            if (IsHandleCreated)
            {
                SetForegroundWindow(Handle);
            }
            EventHandler<MenuRequestedEventArgs> handler = MenuRequested;
            if (handler != null)
            {
                handler(this, new MenuRequestedEventArgs(screenLocation));
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            Color bg = Color.FromArgb(29, 78, 137);
            Color border = Color.FromArgb(62, 118, 184);
            Color hoverBg = Color.FromArgb(47, 105, 173);
            Color pressedBg = Color.FromArgb(23, 62, 112);
            Color activePinBg = Color.FromArgb(56, 116, 186);
            Color closeHoverBg = Color.FromArgb(212, 48, 48);
            Color closePressedBg = Color.FromArgb(170, 34, 34);

            using (SolidBrush bgBrush = new SolidBrush(bg))
            {
                g.FillRectangle(bgBrush, ClientRectangle);
            }

            // Draw button backgrounds
            DrawButtonBackground(g, rcPin, HitZone.Pin, isPinned ? activePinBg : hoverBg, pressedBg, isPinned);
            DrawButtonBackground(g, rcMenu, HitZone.Menu, hoverBg, pressedBg, false);
            DrawButtonBackground(g, rcMin, HitZone.Minimize, hoverBg, pressedBg, false);
            DrawButtonBackground(g, rcRestore, HitZone.Restore, hoverBg, pressedBg, false);
            DrawButtonBackground(g, rcClose, HitZone.Close, closeHoverBg, closePressedBg, false);

            // Draw subtle grip dots + host text
            DrawGripAndHostText(g);

            // Draw crisp vector icons
            DrawPinIcon(g, rcPin, isPinned);
            DrawMenuDotsIcon(g, rcMenu);
            DrawMinimizeIcon(g, rcMin);
            DrawRestoreIcon(g, rcRestore);
            DrawCloseIcon(g, rcClose);

            // Draw outer border matching rounded bottom contour
            int r = ScalePx(6);
            int d = r * 2;
            int w = Width - 1;
            int h = Height - 1;
            using (Pen borderPen = new Pen(border, 1F))
            using (GraphicsPath borderPath = new GraphicsPath())
            {
                borderPath.AddLine(0, 0, 0, h - r);
                borderPath.AddArc(0, h - d, d, d, 180, -90);
                borderPath.AddLine(r, h, w - r, h);
                borderPath.AddArc(w - d, h - d, d, d, 90, -90);
                borderPath.AddLine(w, h - r, w, 0);
                g.DrawPath(borderPen, borderPath);
            }
        }

        private void DrawButtonBackground(Graphics g, Rectangle rect, HitZone zone, Color hoverColor, Color pressedColor, bool activeState)
        {
            Color? fill = null;
            if (pressedZone == zone)
            {
                fill = pressedColor;
            }
            else if (hoverZone == zone || activeState)
            {
                fill = hoverColor;
            }

            if (fill.HasValue)
            {
                using (SolidBrush br = new SolidBrush(fill.Value))
                {
                    g.FillRectangle(br, rect);
                }
            }
        }

        private void DrawGripAndHostText(Graphics g)
        {
            int dotSize = Math.Max(2, ScalePx(2));
            int gap = ScalePx(2);
            int gripX = rcDrag.Left + ScalePx(2);
            int centerY = rcDrag.Top + rcDrag.Height / 2;

            using (SolidBrush dotBrush = new SolidBrush(Color.FromArgb(145, 190, 235)))
            {
                for (int row = -1; row <= 1; row++)
                {
                    int y = centerY + row * (dotSize + gap) - dotSize / 2;
                    g.FillRectangle(dotBrush, gripX, y, dotSize, dotSize);
                }
            }

            Rectangle textRect = new Rectangle(
                gripX + dotSize + ScalePx(6),
                rcDrag.Top + 1,
                Math.Max(10, rcDrag.Right - (gripX + dotSize + ScalePx(8))),
                rcDrag.Height - 2);

            float pxSize = Math.Max(10F, ScalePx(12));
            using (Font pxFont = new Font("Microsoft YaHei UI", pxSize, FontStyle.Regular, GraphicsUnit.Pixel))
            {
                TextRenderer.DrawText(
                    g,
                    hostText,
                    pxFont,
                    textRect,
                    Color.White,
                    TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }

        private void DrawPinIcon(Graphics g, Rectangle rect, bool pinned)
        {
            float cx = rect.Left + rect.Width / 2.0F;
            float cy = rect.Top + rect.Height / 2.0F;
            float u = ScalePx(1);
            float stroke = Math.Max(1.2F, 1.3F * (currentDpi / 96.0F));

            GraphicsState saved = g.Save();
            g.TranslateTransform(cx, cy);
            if (!pinned)
            {
                g.RotateTransform(-35F);
            }

            using (Pen p = new Pen(Color.White, stroke))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                // Pin head bar
                g.DrawLine(p, -3.5F * u, -4.5F * u, 3.5F * u, -4.5F * u);
                // Pin body
                g.DrawLine(p, -2.0F * u, -4.5F * u, -2.0F * u, 0.5F * u);
                g.DrawLine(p, 2.0F * u, -4.5F * u, 2.0F * u, 0.5F * u);
                // Pin shoulder
                g.DrawLine(p, -4.0F * u, 0.5F * u, 4.0F * u, 0.5F * u);
                // Pin needle
                g.DrawLine(p, 0F, 0.5F * u, 0F, 5.0F * u);
            }
            g.Restore(saved);
        }

        private void DrawMenuDotsIcon(Graphics g, Rectangle rect)
        {
            float cx = rect.Left + rect.Width / 2.0F;
            float cy = rect.Top + rect.Height / 2.0F;
            float r = Math.Max(1.2F, 1.3F * (currentDpi / 96.0F));
            float step = Math.Max(3.5F, 4.0F * (currentDpi / 96.0F));

            using (SolidBrush br = new SolidBrush(Color.White))
            {
                for (int i = -1; i <= 1; i++)
                {
                    g.FillEllipse(br, cx + i * step - r, cy - r, r * 2F, r * 2F);
                }
            }
        }

        private void DrawMinimizeIcon(Graphics g, Rectangle rect)
        {
            float cx = rect.Left + rect.Width / 2.0F;
            float cy = rect.Top + rect.Height / 2.0F + ScalePx(1);
            float halfW = Math.Max(4F, 4.5F * (currentDpi / 96.0F));
            float stroke = Math.Max(1.2F, 1.3F * (currentDpi / 96.0F));

            using (Pen p = new Pen(Color.White, stroke))
            {
                g.DrawLine(p, cx - halfW, cy, cx + halfW, cy);
            }
        }

        private void DrawRestoreIcon(Graphics g, Rectangle rect)
        {
            float cx = rect.Left + rect.Width / 2.0F;
            float cy = rect.Top + rect.Height / 2.0F;
            float s = Math.Max(6F, 7F * (currentDpi / 96.0F));
            float off = Math.Max(2F, 2F * (currentDpi / 96.0F));
            float stroke = Math.Max(1.2F, 1.2F * (currentDpi / 96.0F));

            float xFront = cx - s / 2.0F - off / 2.0F;
            float yFront = cy - s / 2.0F + off / 2.0F;
            float xBack = xFront + off;
            float yBack = yFront - off;

            using (Pen p = new Pen(Color.White, stroke))
            {
                // Back square top & right edges
                g.DrawLine(p, xBack, yBack, xBack + s, yBack);
                g.DrawLine(p, xBack + s, yBack, xBack + s, yBack + s);
                // Front square
                g.DrawRectangle(p, xFront, yFront, s, s);
            }
        }

        private void DrawCloseIcon(Graphics g, Rectangle rect)
        {
            float cx = rect.Left + rect.Width / 2.0F;
            float cy = rect.Top + rect.Height / 2.0F;
            float half = Math.Max(3.5F, 4.0F * (currentDpi / 96.0F));
            float stroke = Math.Max(1.3F, 1.4F * (currentDpi / 96.0F));

            using (Pen p = new Pen(Color.White, stroke))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                g.DrawLine(p, cx - half, cy - half, cx + half, cy + half);
                g.DrawLine(p, cx + half, cy - half, cx - half, cy + half);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                pollTimer.Stop();
                pollTimer.Dispose();
                toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }
}
