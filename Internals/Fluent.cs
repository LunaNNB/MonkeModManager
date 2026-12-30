using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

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
}
