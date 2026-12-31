using MonkeModManager.Internals;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading.Tasks;

namespace MonkeModManager
{
    // Sidebar effects: a spotlight under the cursor, a small press, and a circle that spreads on click.
    public partial class Form1
    {
        // Tweak these to taste.
        private const int SpotRadius = 75;        // size of the glow around the cursor
        private const int RippleStart = 28, RippleEnd = 240;
        private const double RippleHeld = 2200;   // milliseconds: the slow drift while the button is held
        private const double RippleReleased = 600; // and how quickly it finishes after letting go

        private Point pointer, rippleAt;
        private int pressed = -1, rippleItem = -1, rippleId;
        private double rippleProgress;

        private void DrawHover(Graphics g, Rectangle row, bool down)
        {
            // Measured from the UWP build: about 30 -> 72 on hover and 96 when held.
            using (var light = new SolidBrush(Color.FromArgb(down ? 72 : 46, Theme.Hot)))
                g.FillRectangle(light, row);
            MonkeModManager.Internals.Reveal.Edges(g, row, pointer.X);
        }

        private void DrawRipple(Graphics g)
        {
            if (rippleItem == -1) return;
            double left = 1 - rippleProgress;
            float radius = (float)(RippleStart + (RippleEnd - RippleStart) * (1 - left * left)); // fast, then slows
            DrawGlow(g, RowOf(rippleItem), rippleAt, radius, (int)(60 * left), 0.55f);
        }

        // A soft circle, kept inside its row. "solid" is how much of the middle is evenly lit.
        private static void DrawGlow(Graphics g, Rectangle row, Point center, float radius, int alpha, float solid)
        {
            if (alpha <= 0) return;
            var state = g.Save();
            g.SetClip(row, CombineMode.Intersect);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var circle = new GraphicsPath())
            {
                circle.AddEllipse(center.X - radius, center.Y - radius, radius * 2, radius * 2);
                using var brush = new PathGradientBrush(circle)
                {
                    CenterPoint = center,
                    CenterColor = Color.FromArgb(alpha, Theme.Hot),
                    SurroundColors = new[] { Color.FromArgb(0, Theme.Hot) },
                    FocusScales = new PointF(solid, solid),
                };
                g.FillPath(brush, circle);
            }
            g.Restore(state);
        }

        // Draws a row's icon or title slightly smaller while the mouse is held on it.
        private void Pressable(Graphics g, Rectangle row, Action draw)
        {
            if (pressed == -1 || RowOf(pressed) != row) { draw(); return; }
            var state = g.Save();
            float x = row.X + row.Width / 2f, y = row.Y + row.Height / 2f;
            g.TranslateTransform(x, y);
            g.ScaleTransform(0.97f, 0.97f);
            g.TranslateTransform(-x, -y);
            draw();
            g.Restore(state);
        }

        // One step per screen refresh, like the other animations.
        private async void StartRipple(int item, Point at)
        {
            int id = ++rippleId; // a new click replaces the old circle
            if (!AnimationsOn) { rippleItem = -1; rail.Render(); return; }
            rippleItem = item;
            rippleAt = at;
            rippleProgress = 0;
            var step = Stopwatch.StartNew();
            Stopwatch meter = null;
            int frames = 0;
            while (rippleProgress < 1)
            {
                await Task.Run(() => WaitForRefresh());
                if (id != rippleId || IsDisposed) return;
                // Capped, so a busy moment (such as a page change) can't skip the ring to its end.
                double passed = Math.Min(33, step.Elapsed.TotalMilliseconds);
                step.Restart();
                rippleProgress = pressed == item
                    ? Math.Min(0.75, rippleProgress + passed / RippleHeld)
                    : Math.Min(1, rippleProgress + passed / RippleReleased);
                rail.Render();
                if (meter == null) meter = Stopwatch.StartNew();
                else frames++;
            }
            CheckFrameRate(frames, meter);
            rippleItem = -1;
            rail.Render();
        }
    }
}
