using System;
using System.Drawing;
using System.Windows.Forms;

namespace Length
{
    internal sealed class ScreenDimmer : Form
    {
        internal const int HardwareMinimum = 25;

        internal ScreenDimmer()
        {
            AutoScaleMode = AutoScaleMode.None;
            BackColor = Color.Black;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                var parameters = base.CreateParams;
                // A layered, transparent tool window lets input reach the desktop underneath.
                parameters.ExStyle |= 0x00080000 | 0x00000020 | 0x08000000 | 0x00000080;
                return parameters;
            }
        }

        internal void SetLevel(string source, int level)
        {
            if (level >= HardwareMinimum)
            {
                Hide();
                return;
            }

            var screen = Array.Find(Screen.AllScreens, candidate =>
                String.Equals(candidate.DeviceName, source, StringComparison.OrdinalIgnoreCase));
            if (screen == null)
                throw new InvalidOperationException("Не удалось найти внешний экран для затемнения.");

            Bounds = screen.Bounds;
            // Give the darkest part of the range smaller steps.
            Opacity = 0.96 * (1 - Math.Pow((double)level / HardwareMinimum, 1.8));
            if (!Visible)
                Show();
        }
    }
}
