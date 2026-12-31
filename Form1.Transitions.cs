using MonkeModManager.Internals;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MonkeModManager
{
    // Switching menus like 2015 Windows 10 apps (Groove Music): the old page fades out where it is,
    // then the new one appears slightly low and glides up, slowing down sharply.
    // To stay smooth, each page is photographed once and the picture is moved, not the buttons.
    public partial class Form1
    {
        // Measured from a 60 fps recording of Groove Music: one value per 1/60 second.
        private static readonly double[] FadeOut = { 1, 0.96, 0.93, 0.90, 0.82, 0.74, 0.65 };
        private static readonly double[] Rise = { 140, 97, 58, 37, 25, 20, 14, 10, 8, 5, 4, 3, 2, 1, 1, 0 }; // pixels below, at 100% scaling

        // The value at a moment in time, blended between the recorded frames (for faster monitors).
        private static double Sample(double[] curve, double milliseconds)
        {
            double frame = milliseconds * 60 / 1000;
            int i = (int)frame;
            if (i >= curve.Length - 1) return curve[curve.Length - 1];
            return curve[i] + (curve[i + 1] - curve[i]) * (frame - i);
        }
        private int slideId;
        private SlideView slideView;

        [DllImport("dwmapi.dll")] private static extern int DwmFlush();

        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("msimg32.dll")] private static extern bool AlphaBlend(IntPtr target, int x, int y, int width, int height,
            IntPtr source, int sourceX, int sourceY, int sourceWidth, int sourceHeight, int blend);

        // Draws the still background with one page picture on top, at any position and transparency.
        private sealed class SlideView : Control
        {
            public Bitmap Background;
            public int Offset, Alpha = 255;
            private IntPtr pageDc, pageBitmap, previous;
            private Size pageSize;

            public SlideView() => SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.Opaque, true);

            // Hands the picture to Windows once; blending it afterwards is very cheap. The picture is disposed here.
            public void SetPage(Bitmap page)
            {
                FreePage();
                using (page)
                {
                    pageSize = page.Size;
                    pageBitmap = page.GetHbitmap(Color.FromArgb(0));
                }
                pageDc = CreateCompatibleDC(IntPtr.Zero);
                previous = SelectObject(pageDc, pageBitmap);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.DrawImageUnscaled(Background, 0, 0);
                if (pageDc == IntPtr.Zero || Alpha <= 0) return;
                var dc = e.Graphics.GetHdc();
                try
                {
                    // 0x01000000 = use the picture's own transparency as well as the overall fade.
                    AlphaBlend(dc, 0, Offset, pageSize.Width, pageSize.Height, pageDc, 0, 0, pageSize.Width, pageSize.Height,
                        0x01000000 | (Alpha << 16));
                }
                finally { e.Graphics.ReleaseHdc(dc); }
            }

            private void FreePage()
            {
                if (pageDc == IntPtr.Zero) return;
                SelectObject(pageDc, previous);
                DeleteObject(pageBitmap);
                DeleteDC(pageDc);
                pageDc = IntPtr.Zero;
            }

            protected override void Dispose(bool disposing)
            {
                FreePage();
                if (disposing) Background?.Dispose();
                base.Dispose(disposing);
            }
        }

        private const double MinimumFps = 15;
        private bool animationsTooSlow; // never saved, so a restart turns animations back on

        private bool AnimationsOn => Properties.Settings.Default.AnimationsEnabled && !animationsTooSlow;

        // Called after each animation with the frames drawn after its first one.
        private void CheckFrameRate(int frames, Stopwatch sinceFirstFrame)
        {
            if (animationsTooSlow || frames < 1 || sinceFirstFrame.Elapsed.TotalMilliseconds < 50) return; // too short to judge
            double fps = frames / sinceFirstFrame.Elapsed.TotalSeconds;
            if (fps >= MinimumFps) return;
            animationsTooSlow = true;
            Logger.Info($"Animations ran at {fps:N0} fps, so they're off until you restart the app.");
        }

        private void SelectPage(int selected)
        {
            CloseModDialog();

            // The first page appears before the window exists, so there is nothing to animate.
            if (!IsHandleCreated) { ShowOnly(selected); return; }
            if (selected == current) { onShown[selected]?.Invoke(); return; }

            FinishSlide(); // a quick second click cuts the running animation short
            if (!AnimationsOn || pageHost.Width <= 0 || pageHost.Height <= 0)
            {
                ShowOnly(selected);
                return;
            }

            var preparing = Stopwatch.StartNew();
            Bitmap incoming = null;
            try
            {
                var size = pageHost.ClientSize;
                var background = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(background))
                {
                    g.TranslateTransform(-pageHost.Left, -pageHost.Top);
                    PaintAppBackground(g);
                }
                // Laid over the pages (not inside them), so animating never repaints the real controls.
                slideView = new SlideView { Bounds = pageHost.Bounds, Background = background };
                slideView.SetPage(Snapshot(pages[current], background));
                Controls.Add(slideView);
                slideView.BringToFront();
                slideView.Refresh();

                ShowOnly(selected); // the real page is prepared underneath the picture
                pages[selected].PerformLayout();
                incoming = Snapshot(pages[selected], background);
            }
            catch (Exception ex) // no animation this time, but still switch menus
            {
                Logger.Error($"Couldn't animate the menu: {ex.Message}");
                FinishSlide();
                ShowOnly(selected);
                return;
            }
            Animate(slideView, incoming, ++slideId, preparing.ElapsedMilliseconds);
        }

        private void ShowOnly(int selected)
        {
            current = selected;
            for (int i = 0; i < pages.Count; i++) pages[i].Visible = i == selected;
            rail.Render();
            player.Render(); // Uninstall only shows on Manage Add-ons
            onShown[selected]?.Invoke();
        }

        // One step per screen refresh.
        private async void Animate(SlideView view, Bitmap incoming, int id, long preparedMs)
        {
            var total = Stopwatch.StartNew();
            var clock = Stopwatch.StartNew();
            bool entering = false, done = false;
            int frames = 0;
            Stopwatch meter = null;
            double scale;
            using (var g = CreateGraphics()) scale = g.DpiY / 96.0;
            while (!done)
            {
                await Task.Run(() => WaitForRefresh());
                if (id != slideId || IsDisposed) // another click took over
                {
                    if (!entering) incoming.Dispose();
                    return;
                }

                double time = clock.Elapsed.TotalMilliseconds;
                if (!entering && time >= FadeOut.Length * 1000.0 / 60)
                {
                    view.SetPage(incoming);
                    entering = true;
                    clock.Restart();
                    time = 0;
                }
                if (entering)
                {
                    view.Alpha = 255; // Groove shows the new page solid straight away
                    view.Offset = (int)Math.Round(Sample(Rise, time) * scale);
                    done = time >= (Rise.Length - 1) * 1000.0 / 60;
                }
                else view.Alpha = (int)(255 * Sample(FadeOut, time)); // stays put while it fades

                view.Refresh(); // paints now, before waiting for the next screen refresh
                if (meter == null) meter = Stopwatch.StartNew();
                else frames++;
            }
            CheckFrameRate(frames, meter);
            FinishSlide();
        }

        // Stops any animation and reveals the real page.
        private void FinishSlide()
        {
            if (slideView == null) return;
            slideId++;
            slideView.Dispose();
            slideView = null;
        }

        private static void WaitForRefresh()
        {
            if (DwmFlush() != 0) Thread.Sleep(10);
        }

        // A picture of a page where everything that is just background has been made see-through.
        private Bitmap Snapshot(Control page, Bitmap background)
        {
            var area = new Rectangle(0, 0, page.Width, page.Height);
            var image = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppPArgb);
            using (var drawn = new Bitmap(area.Width, area.Height, PixelFormat.Format32bppArgb))
            {
                page.DrawToBitmap(drawn, area);
                using (var g = Graphics.FromImage(drawn))
                    foreach (var box in TextBoxesIn(page)) DrawRichText(g, page, box);

                var pixels = Pixels(drawn, area);
                var empty = Pixels(background, area);
                for (int i = 0; i < pixels.Length; i += 4)
                {
                    bool same = pixels[i] == empty[i] && pixels[i + 1] == empty[i + 1] && pixels[i + 2] == empty[i + 2];
                    if (same) pixels[i] = pixels[i + 1] = pixels[i + 2] = pixels[i + 3] = 0;
                    else pixels[i + 3] = 255;
                }
                var data = image.LockBits(area, ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb);
                Marshal.Copy(pixels, 0, data.Scan0, pixels.Length);
                image.UnlockBits(data);
            }
            return image;
        }

        private static byte[] Pixels(Bitmap image, Rectangle area)
        {
            var data = image.LockBits(area, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            var bytes = new byte[data.Stride * data.Height];
            Marshal.Copy(data.Scan0, bytes, 0, bytes.Length);
            image.UnlockBits(data);
            return bytes;
        }

        private static IEnumerable<RichTextBox> TextBoxesIn(Control parent) =>
            parent.Controls.OfType<RichTextBox>().Concat(parent.Controls.Cast<Control>().SelectMany(TextBoxesIn));

        // Rich text boxes come out blank in pictures, so their visible text is drawn by hand.
        private static void DrawRichText(Graphics g, Control page, RichTextBox box)
        {
            var area = new Rectangle(page.PointToClient(box.PointToScreen(Point.Empty)), box.ClientSize);
            using var back = new SolidBrush(box.BackColor);
            g.FillRectangle(back, area);
            if (box.TextLength == 0) return;
            int first = box.GetCharIndexFromPosition(new Point(1, 1));
            TextRenderer.DrawText(g, box.Text.Substring(first, Math.Min(4000, box.TextLength - first)), box.Font, area,
                box.ForeColor, box.BackColor, TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }
}
