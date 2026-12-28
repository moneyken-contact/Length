using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Length
{
    internal sealed class BrightnessSlider : Control
    {
        private static readonly Color Turquoise = Color.FromArgb(43, 216, 199);
        private static readonly Color Track = Color.FromArgb(70, 81, 87);
        private static readonly Color BadgeBackground = Color.FromArgb(9, 24, 27);
        private int value;
        private bool dragging;
        private float dragOffset;

        internal BrightnessSlider()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint
                | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            TabStop = true;
            Cursor = Cursors.Hand;
        }

        internal event EventHandler BrightnessChanged;

        internal int Value
        {
            get { return value; }
            set
            {
                if (this.value == value)
                    return;
                this.value = value;
                Invalidate();
                if (IsHandleCreated)
                    AccessibilityNotifyClients(AccessibleEvents.ValueChange, -1);
            }
        }

        private float ScaleFactor { get { return DeviceDpi / 96f; } }
        private float TrackStart { get { return 22 * ScaleFactor; } }
        private float TrackEnd { get { return Width - TrackStart; } }
        private float ThumbPosition { get { return TrackStart + (TrackEnd - TrackStart) * Value / 100f; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = ScaleFactor;
            float middle = Height / 2f + 8 * scale;
            float thumb = ThumbPosition;
            float radius = (dragging ? 9f : 8f) * scale;
            Color fill = Enabled ? Turquoise : Track;
            Color outline = Enabled ? Color.White : Color.FromArgb(163, 173, 179);

            using (var track = new Pen(Track, 5 * scale))
            using (var progress = new Pen(fill, 5 * scale))
            using (var thumbBrush = new SolidBrush(fill))
            using (var ring = new Pen(outline, 2 * scale))
            {
                track.StartCap = track.EndCap = LineCap.Round;
                progress.StartCap = progress.EndCap = LineCap.Round;
                graphics.DrawLine(track, TrackStart, middle, TrackEnd, middle);
                if (Value > 0)
                    graphics.DrawLine(progress, TrackStart, middle, thumb, middle);

                var bounds = new RectangleF(thumb - radius, middle - radius, radius * 2, radius * 2);
                graphics.FillEllipse(thumbBrush, bounds);
                graphics.DrawEllipse(ring, bounds);
            }

            if (Focused && ShowFocusCues)
            {
                radius += 2.5f * scale;
                using (var focus = new Pen(Turquoise, scale))
                    graphics.DrawEllipse(focus, thumb - radius, middle - radius, radius * 2, radius * 2);
            }

            if (dragging)
                DrawPercentage(graphics, thumb, middle);
        }

        private void DrawPercentage(Graphics graphics, float thumb, float middle)
        {
            const TextFormatFlags flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding
                | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter;
            var font = SystemFonts.MessageBoxFont;
            var labelSize = TextRenderer.MeasureText(graphics, "100%", font, Size.Empty, flags);
            int width = labelSize.Width + (int)Math.Ceiling(10 * ScaleFactor);
            int height = Math.Max(labelSize.Height, (int)Math.Ceiling(18 * ScaleFactor));
            int left = Math.Max(0, Math.Min((int)Math.Round(thumb - width / 2f), Width - width));
            int top = Math.Max(0, (int)Math.Round(middle - 13 * ScaleFactor) - height);
            var bounds = new Rectangle(left, top, width, height);

            using (var pill = new GraphicsPath())
            using (var background = new SolidBrush(BadgeBackground))
            {
                pill.AddArc(left, top, height, height, 90, 180);
                pill.AddArc(bounds.Right - height, top, height, height, 270, 180);
                pill.CloseFigure();
                graphics.FillPath(background, pill);
            }
            TextRenderer.DrawText(graphics, Value + "%", font, bounds, Color.White, flags);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left)
                return;
            Focus();
            float distance = e.X - ThumbPosition;
            dragOffset = Math.Abs(distance) <= 10 * ScaleFactor ? distance : 0;
            dragging = true;
            Capture = true;
            SetFromPointer(e.X);
            Invalidate();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
                SetFromPointer(e.X);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging || e.Button != MouseButtons.Left)
                return;
            SetFromPointer(e.X);
            Capture = false;
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture)
            {
                dragging = false;
                Invalidate();
            }
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            base.OnEnabledChanged(e);
            if (!Enabled && dragging)
                Capture = false;
            Invalidate();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            Invalidate();
        }

        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            Invalidate();
        }

        protected override bool ProcessCmdKey(ref Message message, Keys keys)
        {
            int next;
            switch (keys)
            {
                case Keys.Up:
                case Keys.Right: next = Value + 1; break;
                case Keys.Down:
                case Keys.Left: next = Value - 1; break;
                case Keys.PageUp: next = Value + 10; break;
                case Keys.PageDown: next = Value - 10; break;
                case Keys.Home: next = 0; break;
                case Keys.End: next = 100; break;
                default: return base.ProcessCmdKey(ref message, keys);
            }
            ApplyInput(next);
            return true;
        }

        private void SetFromPointer(int x)
        {
            float position = (x - dragOffset - TrackStart) / (TrackEnd - TrackStart);
            ApplyInput((int)Math.Round(position * 100));
        }

        private void ApplyInput(int next)
        {
            next = Math.Max(0, Math.Min(next, 100));
            if (!Enabled || next == Value)
                return;
            Value = next;
            var handler = BrightnessChanged;
            if (handler != null)
                handler(this, EventArgs.Empty);
        }

        protected override AccessibleObject CreateAccessibilityInstance()
        {
            return new SliderAccessibility(this);
        }

        private sealed class SliderAccessibility : ControlAccessibleObject
        {
            private readonly BrightnessSlider slider;

            internal SliderAccessibility(BrightnessSlider slider) : base(slider)
            {
                this.slider = slider;
            }

            public override AccessibleRole Role { get { return AccessibleRole.Slider; } }

            public override string Value
            {
                get { return slider.Value + "%"; }
                set
                {
                    int next;
                    if (value != null && Int32.TryParse(value.TrimEnd('%'), out next))
                        slider.ApplyInput(next);
                }
            }
        }
    }
}
