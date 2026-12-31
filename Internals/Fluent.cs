using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using Timer = System.Windows.Forms.Timer;

namespace MonkeModManager.Internals
{
    // Windows 10 (2015) style controls.
    internal sealed class ToggleSwitch : CheckBox
    {
        public ToggleSwitch()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor, true);
            AutoSize = false;
            Size = new Size(110, 26);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            InvokePaintBackground(this, e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var track = new Rectangle(1, 3, 40, 20);
            using (var path = new GraphicsPath())
            {
                path.AddArc(track.X, track.Y, 20, 20, 90, 180);
                path.AddArc(track.Right - 20, track.Y, 20, 20, 270, 180);
                path.CloseFigure();
                if (Checked) { using var fill = new SolidBrush(Theme.Accent); g.FillPath(fill, path); }
                else { using var pen = new Pen(Theme.Text, 2); g.DrawPath(pen, path); }
            }
            using (var knob = new SolidBrush(Checked ? Color.White : Theme.Text))
                g.FillEllipse(knob, Checked ? track.Right - 15 : track.X + 5, track.Y + 5, 10, 10);
            TextRenderer.DrawText(g, Checked ? "On" : "Off", Font, new Point(52, 4), Theme.Text);
        }
    }

    internal sealed class FluentRadio : RadioButton
    {
        public FluentRadio()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor, true);
            AutoSize = false;
            Size = new Size(220, 30);
            BackColor = Color.Transparent;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            InvokePaintBackground(this, e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var ring = new Rectangle(1, 5, 19, 19);
            if (Checked)
            {
                using var fill = new SolidBrush(Theme.Accent);
                g.FillEllipse(fill, ring);
                g.FillEllipse(Brushes.White, ring.X + 5, ring.Y + 5, 9, 9);
            }
            else
            {
                using var pen = new Pen(Theme.Muted, 1.6f);
                g.DrawEllipse(pen, ring);
            }
            TextRenderer.DrawText(g, Text, Font, new Point(28, 6), Theme.Text);
        }
    }

    /// <summary>The thin light lines along the top and bottom that follow the mouse.</summary>
    internal static class Reveal
    {
        public static void Edges(Graphics g, Rectangle r, int mouseX)
        {
            const int reach = 110;
            var line = new Rectangle(mouseX - reach, r.Y, reach * 2, 1);
            using var shine = new LinearGradientBrush(line, Color.Transparent, Color.Transparent, 0f)
            {
                InterpolationColors = new ColorBlend
                {
                    Colors = [Color.FromArgb(3, Theme.Hot), Color.FromArgb(34, Theme.Hot), Color.FromArgb(3, Theme.Hot)],
                    Positions = [0f, 0.5f, 1f]
                },
                WrapMode = WrapMode.TileFlipX
            };
            var state = g.Save();
            g.SmoothingMode = SmoothingMode.None;
            g.FillRectangle(shine, r.X, r.Y, r.Width, 1);
            g.FillRectangle(shine, r.X, r.Bottom - 1, r.Width, 1);
            g.Restore(state);
        }
    }

    /// <summary>A button that hovers, presses and releases like a UWP one.</summary>
    internal sealed class RevealButton : Button
    {
        private bool over, down;
        private Point mouse, pressedAt;
        private readonly Timer timer = new() { Interval = 15 };
        private readonly System.Diagnostics.Stopwatch frame = new();
        private float ring = 1; // 0 = just pressed, 1 = gone
        private float scale = 1;

        public RevealButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                ControlStyles.SupportsTransparentBackColor, true);
            timer.Tick += (s, e) =>
            {
                // Ease the label towards its pressed or resting size; the glow fades over 450 ms.
                float target = down ? 0.97f : 1f;
                scale += (target - scale) * 0.35f;
                // The ring drifts out slowly while held and finishes faster once let go.
                float passed = Math.Min(33, frame.ElapsedMilliseconds);
                frame.Restart();
                ring = down ? Math.Min(0.75f, ring + passed / 2200f) : Math.Min(1f, ring + passed / 600f);
                if (Math.Abs(target - scale) < 0.001f) { scale = target; if (!down && ring >= 1) timer.Stop(); }
                Invalidate();
            };
        }

        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseMove(MouseEventArgs e) { mouse = e.Location; Invalidate(); base.OnMouseMove(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left) Press(true, e.Location);
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            Press(false, e.Location);
            base.OnMouseUp(e);
        }

        private void Press(bool now, Point at)
        {
            down = now;
            if (Properties.Settings.Default.AnimationsEnabled)
            {
                if (now) { pressedAt = at; ring = 0; }
                frame.Restart();
                timer.Start();
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            InvokePaintBackground(this, e);
            var r = ClientRectangle;
            using (var rest = new SolidBrush(BackColor)) g.FillRectangle(rest, r);
            if (Enabled && (over || down))
            {
                using var lift = new SolidBrush(Color.FromArgb(down ? 70 : 42, Theme.Hot));
                g.FillRectangle(lift, r);
            }
            if (ring < 1)
            {
                float t = ring, radius = 14 + Width * 1.2f * (1 - (1 - t) * (1 - t));
                using var circle = new GraphicsPath();
                circle.AddEllipse(pressedAt.X - radius, pressedAt.Y - radius, radius * 2, radius * 2);
                using var light = new PathGradientBrush(circle)
                {
                    CenterColor = Color.FromArgb((int)(65 * (1 - t)), Theme.Hot),
                    SurroundColors = [Color.Transparent]
                };
                g.FillPath(light, circle);
            }
            if (Enabled && over) Reveal.Edges(g, r, mouse.X);

            g.TranslateTransform(Width / 2f, Height / 2f);
            g.ScaleTransform(scale, scale);
            g.TranslateTransform(-Width / 2f, -Height / 2f);
            g.TextRenderingHint = scale == 1 ? System.Drawing.Text.TextRenderingHint.ClearTypeGridFit : System.Drawing.Text.TextRenderingHint.AntiAlias;
            using var ink = new SolidBrush(Enabled ? ForeColor : Theme.Muted);
            using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(Text, Font, ink, r, format);
        }

        public override Size GetPreferredSize(Size proposed)
        {
            var text = TextRenderer.MeasureText(Text, Font);
            return new Size(Math.Max(MinimumSize.Width, text.Width + 24), Math.Max(MinimumSize.Height, text.Height + 10));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
