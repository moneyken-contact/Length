using System;
using System.ComponentModel;
using System.Drawing;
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
        private MonitorBrightness.Reading monitor;
        private int? pendingValue;
        private bool refreshPending;
        private bool busy;
        private bool exiting;
        private DateTime hiddenAt;

        internal BrightnessPopup()
        {
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(266, 66);
            Padding = new Padding(4, 8, 4, 8);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.Manual;
            ShowInTaskbar = false;
            TopMost = true;
            Text = "Length";
            BackColor = Color.FromArgb(29, 36, 40);
            DoubleBuffered = true;

            icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            Icon = icon;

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
            DwmSetWindowAttribute(Handle, 33, ref roundCorners, sizeof(int));
            int borderColor = 0;
            DwmSetWindowAttribute(Handle, 34, ref borderColor, sizeof(int));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int edge = Math.Max(1, (int)Math.Round(2 * DeviceDpi / 96.0));
            e.Graphics.FillRectangle(Brushes.Black, 0, 0, ClientSize.Width, edge);
            e.Graphics.FillRectangle(Brushes.Black, 0, ClientSize.Height - edge, ClientSize.Width, edge);
            e.Graphics.FillRectangle(Brushes.Black, 0, 0, edge, ClientSize.Height);
            e.Graphics.FillRectangle(Brushes.Black, ClientSize.Width - edge, 0, edge, ClientSize.Height);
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
                        await Task.Run(() => MonitorBrightness.Write(target, value));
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
                        monitor = current;
                        slider.Value = monitor.Percent;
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
            if (message.Msg == 0x007e && Visible && slider != null && !exiting) // WM_DISPLAYCHANGE
                RequestRefresh();
        }

        private void ExitLength()
        {
            exiting = true;
            HideSlider();
            ProcessRequests();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                tray.Dispose();
                menu.Dispose();
                icon.Dispose();
            }
            base.Dispose(disposing);
        }

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
    }
}
