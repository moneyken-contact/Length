using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Length
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            bool first;
            using (var reopen = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Length.Brightness.Reopen", out first))
            {
                if (!first)
                {
                    reopen.Set();
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var popup = new BrightnessPopup())
                {
                    popup.ShowSlider(false);
                    var listener = ThreadPool.RegisterWaitForSingleObject(reopen, (state, timedOut) =>
                    {
                        try { popup.BeginInvoke(new Action(() => popup.ShowSlider(false))); }
                        catch (InvalidOperationException) { }
                    }, null, Timeout.Infinite, false);
                    try { Application.Run(popup); }
                    finally { listener.Unregister(null); }
                }
            }
        }
    }

    internal sealed class BrightnessPopup : Form
    {
        private readonly BrightnessSlider slider;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly Icon icon;
        private readonly ScreenDimmer dimmer;
        private MonitorBrightness.Reading monitor;
        private int? pendingValue;
        private bool refreshPending;
        private bool busy;
        private bool exiting;
        private bool useRoundedRegion;
        private int displayGeneration;
        private int? dimmedLevel;
        private DateTime hiddenAt;

        internal BrightnessPopup()
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(373, 66);
            Padding = new Padding(4, 8, 4, 8);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Text = "Length";
            BackColor = Color.FromArgb(32, 32, 32);
            DoubleBuffered = true;

            icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Icon = icon;
            dimmer = new ScreenDimmer();

            slider = new BrightnessSlider
            {
                AccessibleName = "Яркость внешнего монитора",
                Name = "BrightnessSlider",
                Dock = DockStyle.Fill,
                Enabled = false,
                BackColor = BackColor
            };
            Controls.Add(slider);
            slider.BrightnessChanged += (sender, args) =>
            {
                if (monitor == null)
                    return;
                // While a hardware write is in flight, keep only the latest requested value.
                pendingValue = slider.Value;
                ProcessRequests();
            };

            menu = new ContextMenuStrip();
            menu.Items.Add("Открыть", null, (sender, args) => ShowSlider(true));
            menu.Items.Add("Выход", null, (sender, args) => ExitLength());

            tray = new NotifyIcon { Icon = icon, Text = Text, ContextMenuStrip = menu, Visible = true };
            tray.MouseClick += (sender, args) =>
            {
                if (args.Button != MouseButtons.Left)
                    return;
                if (Visible)
                    HideSlider();
                else if (DateTime.UtcNow - hiddenAt > TimeSpan.FromMilliseconds(250))
                    ShowSlider(true);
            };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                parameters.ClassStyle |= 0x00020000; // CS_DROPSHADOW
                parameters.ExStyle |= 0x00000080; // WS_EX_TOOLWINDOW
                return parameters;
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int roundCorners = 2;
            useRoundedRegion = DwmSetWindowAttribute(Handle, 33, ref roundCorners, sizeof(int)) != 0;
            int borderColor = ColorTranslator.ToWin32(BackColor);
            DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
            UpdateRoundedRegion();
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            UpdateRoundedRegion();
        }

        private void UpdateRoundedRegion()
        {
            if (!useRoundedRegion || ClientSize.IsEmpty)
                return;

            float diameter = Math.Min(16f * DeviceDpi / 96f, Math.Min(ClientSize.Width, ClientSize.Height));
            float right = ClientSize.Width - diameter;
            float bottom = ClientSize.Height - diameter;
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, diameter, diameter, 180, 90);
                path.AddArc(right, 0, diameter, diameter, 270, 90);
                path.AddArc(right, bottom, diameter, diameter, 0, 90);
                path.AddArc(0, bottom, diameter, diameter, 90, 90);
                path.CloseFigure();
                Region = new Region(path);
            }
        }

        internal void ShowSlider(bool fromTray)
        {
            if (exiting)
                return;
            if (!Visible)
            {
                var pointer = Cursor.Position;
                var screen = fromTray ? Screen.FromPoint(pointer) : Screen.PrimaryScreen;
                var area = screen.WorkingArea;
                const int gap = 8;
                int left = fromTray ? pointer.X - Width / 2 : area.Right - Width - gap;
                int top = fromTray && pointer.Y < area.Top + Height + gap ? area.Top + gap
                    : fromTray ? pointer.Y - Height - gap : area.Bottom - Height - gap;
                Location = new Point(
                    Math.Max(area.Left + gap, Math.Min(left, area.Right - Width - gap)),
                    Math.Max(area.Top + gap, Math.Min(top, area.Bottom - Height - gap)));
                Show();
                if (Right > area.Right - gap || Bottom > area.Bottom - gap)
                    Location = new Point(Math.Min(Left, area.Right - Width - gap), Math.Min(Top, area.Bottom - Height - gap));
            }
            Activate();
            RequestRefresh();
        }

        private void RequestRefresh()
        {
            slider.Enabled = false;
            refreshPending = true;
            ProcessRequests();
        }

        private async void ProcessRequests()
        {
            if (busy || IsDisposed)
                return;

            busy = true;
            try
            {
                while (!IsDisposed)
                {
                    if (pendingValue.HasValue)
                    {
                        int value = pendingValue.Value;
                        var target = monitor;
                        pendingValue = null;
                        int generation = displayGeneration;
                        int threshold = ScreenDimmer.HardwareMinimum;
                        int hardware = Math.Max(0, (int)Math.Round((value - threshold) * 100.0 / (100 - threshold)));
                        string source = await Task.Run(() => MonitorBrightness.Apply(target, hardware));
                        if (generation != displayGeneration || exiting)
                            continue;

                        bool previouslyDimmed = dimmer.Visible;
                        dimmer.SetLevel(source, value);
                        dimmedLevel = dimmer.Visible ? (int?)value : null;
                        if (!previouslyDimmed && dimmer.Visible && Visible)
                            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0013); // Topmost without moving or activating.
                    }
                    else if (exiting)
                    {
                        Close();
                        break;
                    }
                    else if (refreshPending)
                    {
                        refreshPending = false;
                        var current = await Task.Run(() => MonitorBrightness.Read());
                        if (refreshPending || exiting)
                            continue;
                        if (monitor == null || current.DevicePath != monitor.DevicePath || current.Current != current.Minimum)
                            ClearDimming();
                        monitor = current;
                        int threshold = ScreenDimmer.HardwareMinimum;
                        slider.Value = dimmedLevel ?? (threshold + (int)Math.Round(current.Percent * (100 - threshold) / 100.0));
                        slider.Enabled = true;
                        if (ContainsFocus)
                            slider.Focus();
                        var title = String.IsNullOrEmpty(monitor.Name) ? Text : "Length · " + monitor.Name;
                        tray.Text = title.Length <= 63 ? title : title.Substring(0, 62) + "…";
                    }
                    else
                        break;
                }
            }
            catch (Exception ex)
            {
                if (!(ex is Win32Exception || ex is InvalidOperationException))
                    throw;
                ClearDimming();
                monitor = null;
                pendingValue = null;
                bool retry = refreshPending;
                refreshPending = false;
                if (exiting)
                    Close();
                else if (retry)
                    BeginInvoke(new Action(RequestRefresh));
                else
                {
                    slider.Enabled = false;
                    tray.Text = "Length · яркость HDMI недоступна";
                    tray.ShowBalloonTip(4000, Text, ex.Message, ToolTipIcon.Warning);
                }
            }
            finally { busy = false; }
        }

        private void HideSlider()
        {
            hiddenAt = DateTime.UtcNow;
            Hide();
        }

        protected override void OnDeactivate(EventArgs e)
        {
            base.OnDeactivate(e);
            if (Visible)
                HideSlider();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            if (keys == Keys.Escape)
            {
                HideSlider();
                return true;
            }
            return base.ProcessCmdKey(ref message, keys);
        }

        protected override void WndProc(ref Message message)
        {
            base.WndProc(ref message);
            if (message.Msg == 0x007e && slider != null && !exiting) // WM_DISPLAYCHANGE
            {
                displayGeneration++;
                pendingValue = null;
                ClearDimming();
                if (Visible)
                    RequestRefresh();
            }
        }

        private void ClearDimming()
        {
            dimmer.Hide();
            dimmedLevel = null;
        }

        private void ExitLength()
        {
            exiting = true;
            ClearDimming();
            HideSlider();
            ProcessRequests();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tray.Dispose();
                dimmer.Dispose();
                menu.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
