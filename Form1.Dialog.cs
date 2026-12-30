using MonkeModManager.Internals;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace MonkeModManager
{
    // The Windows 11 style "Apply Add-on" pop-up, drawn over the dimmed app.
    public partial class Form1
    {
        private GlassWindow modDialog;
        private ReleaseInfo dialogMod;
        private int dialogHover = -1;
        private float dialogScale = 1;

        private static readonly Size DialogSize = new(540, 250);
        private bool dialogWarning; // the "needs other libraries" question
        private string[] DialogButtons => dialogWarning ? ["Continue?", "Cancel"] : ["Download", "Src", "Cancel"];

        // Shares the width of the box equally between however many buttons there are.
        private Rectangle DialogButton(int i)
        {
            int width = (492 - 9 * (DialogButtons.Length - 1)) / DialogButtons.Length;
            return new Rectangle(24 + i * (width + 9), 188, width, 38);
        }

        private void OpenModDialog(ReleaseInfo mod, bool warning = false)
        {
            CloseModDialog();
            dialogWarning = warning;
            dialogMod = mod;
            dialogHover = -1;
            modDialog = new GlassWindow { Blur = false, Tint = Color.FromArgb(150, 0, 0, 0) };
            modDialog.Draw = DrawModDialog;
            modDialog.MouseMove += (s, e) =>
            {
                int now = DialogButtonAt(e.Location);
                if (now == dialogHover) return;
                dialogHover = now;
                modDialog.Cursor = now < 0 ? Cursors.Default : Cursors.Hand;
                modDialog.Render();
            };
            modDialog.MouseClick += (s, e) => PressDialogButton(DialogButtonAt(e.Location));
            bool animate = AnimationsOn;
            modDialog.Alpha = animate ? (byte)0 : (byte)255; // start invisible, so there's no flash
            dialogScale = animate ? 0.85f : 1;
            modDialog.Show(this);
            PlaceModDialog();
            if (animate) AnimateModDialog();
        }

        // Fades the dimming and box in while the box pops up with a slight overshoot.
        // Paced by the screen's refresh (like the other animations), so the frame rate is measured fairly.
        private async void AnimateModDialog()
        {
            const double milliseconds = 240;
            var window = modDialog;
            var clock = Stopwatch.StartNew();
            Stopwatch meter = null;
            int frames = 0;
            double t = 0;
            while (t < 1)
            {
                await System.Threading.Tasks.Task.Run(() => WaitForRefresh());
                if (window != modDialog || window.IsDisposed) return; // closed or replaced
                t = Math.Min(1, clock.ElapsedMilliseconds / milliseconds);
                double back = t - 1;
                dialogScale = (float)(0.85 + 0.15 * (1 + 2.4 * back * back * back + 1.4 * back * back));
                window.Alpha = (byte)(255 * (1 - Math.Pow(1 - t, 3)));
                window.Render();
                if (meter == null) meter = Stopwatch.StartNew();
                else frames++;
            }
            CheckFrameRate(frames, meter);
        }

        private void CloseModDialog()
        {
            modDialog?.Dispose();
            modDialog = null;
        }

        private void PlaceModDialog()
        {
            if (modDialog == null) return;
            modDialog.Bounds = RectangleToScreen(new Rectangle(0, 40, ClientSize.Width, ClientSize.Height - 40));
            modDialog.Render();
        }

        private Point DialogOrigin() => new((modDialog.Width - DialogSize.Width) / 2, (modDialog.Height - DialogSize.Height) / 2);

        private int DialogButtonAt(Point p)
        {
            var origin = DialogOrigin();
            p.Offset(-origin.X, -origin.Y);
            for (int i = 0; i < DialogButtons.Length; i++)
                if (DialogButton(i).Contains(p)) return i;
            return -1;
        }

        private async void PressDialogButton(int button)
        {
            if (button < 0 || modDialog == null) return;
            var mod = dialogMod;
            var choice = DialogButtons[button];
            CloseModDialog();
            Activate();
            if (choice == "Download" && NeedsLibraries(mod)) OpenModDialog(mod, true);
            else if (choice == "Download" || choice == "Continue?") await DownloadOne(mod);
            else if (choice == "Src") Process.Start($"https://github.com/{mod.GitPath}");
        }

        // True if downloading this would also bring in something that isn't installed yet.
        private bool NeedsLibraries(ReleaseInfo mod)
        {
            if (IsBepInEx(mod)) return false;
            var have = InstalledReleaseNames();
            if (!System.IO.File.Exists(System.IO.Path.Combine(InstallDirectory, "BepInEx", "core", "BepInEx.dll"))) return true;

            var seen = new System.Collections.Generic.HashSet<string> { mod.Name };
            var queue = new System.Collections.Generic.Queue<ReleaseInfo>();
            queue.Enqueue(mod);
            while (queue.Count > 0)
            {
                foreach (var name in queue.Dequeue().Dependencies)
                {
                    var library = releases.Find(r => r.Name == name);
                    if (library == null || IsBepInEx(library) || !seen.Add(name)) continue;
                    if (!have.Contains(name)) return true;
                    queue.Enqueue(library);
                }
            }
            return false;
        }

        private static GraphicsPath Rounded(Rectangle r, int radius)
        {
            var path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void DrawModDialog(Graphics g)
        {
            bool dark = Theme.Dark;
            var origin = DialogOrigin();
            // Scaled around the middle of the box while it pops in.
            g.TranslateTransform(origin.X + DialogSize.Width / 2f, origin.Y + DialogSize.Height / 2f);
            g.ScaleTransform(dialogScale, dialogScale);
            g.TranslateTransform(-DialogSize.Width / 2f, -DialogSize.Height / 2f);
            if (dialogScale != 1) g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAlias; // no jitter
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var box = new Rectangle(Point.Empty, DialogSize);
            using (var shape = Rounded(box, 8))
            {
                using var top = new SolidBrush(dark ? Color.FromArgb(44, 44, 44) : Color.White);
                using var bottom = new SolidBrush(dark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243));
                using var edge = new Pen(dark ? Color.FromArgb(80, 80, 80) : Color.FromArgb(200, 200, 200));
                g.FillPath(top, shape);
                var state = g.Save();
                g.SetClip(shape);
                g.FillRectangle(bottom, 0, 164, box.Width, box.Height - 164);
                g.Restore(state);
                g.DrawPath(edge, shape);
            }

            // Sizes in pixels, so the text fits the box at any Windows scaling.
            using var title = new Font("Segoe UI Semibold", 24f, GraphicsUnit.Pixel);
            using var body = new Font("Segoe UI", 16f, GraphicsUnit.Pixel);
            Draw(g, dialogWarning ? "Whoa, hold on!" : "Apply Add-on", title, Theme.Text, new RectangleF(22, 22, 490, 36));
            var version = string.IsNullOrEmpty(dialogMod.Version) ? "" : ", version " + dialogMod.Version;
            using (var ink = new SolidBrush(Theme.Text))
                g.DrawString(dialogWarning
                        ? "This Add-on requires some additional Libraries to function, we can automatically download them but It's up to you to continue this installation."
                        : $"{dialogMod.Name} by {dialogMod.Author}{version}. Anything it needs is downloaded with it.",
                    body, ink, new RectangleF(24, 74, 492, 76));

            for (int i = 0; i < DialogButtons.Length; i++)
            {
                var area = DialogButton(i);
                bool over = i == dialogHover, primary = i == 0;
                var fill = primary ? (over ? Theme.AccentHover : Theme.Accent)
                    : dark ? Color.FromArgb(over ? 82 : 62, over ? 82 : 62, over ? 82 : 62)
                    : Color.FromArgb(over ? 225 : 252, over ? 225 : 252, over ? 225 : 252);
                using var shape = Rounded(area, 5);
                using var brush = new SolidBrush(fill);
                using var edge = new Pen(Color.FromArgb(40, Theme.Hot));
                g.FillPath(brush, shape);
                g.DrawPath(edge, shape);
                Draw(g, DialogButtons[i], body, primary ? Color.White : Theme.Text, area, StringAlignment.Center);
            }
        }
    }
}
