using MonkeModManager.Internals;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MonkeModManager
{
    // Nothing can be modded without BepInEx, so the whole app is covered until the game is patched.
    public partial class Form1
    {
        private GlassWindow patchGate;
        private bool patching, loadingDone;
        private int gateHover = -1;

        private static readonly Size GateSize = new(520, 236);
        private static readonly Rectangle[] GateButtons = { new(24, 172, 231, 40), new(265, 172, 231, 40) };

        // winhttp.dll is what starts BepInEx with the game, so both have to be there.
        private static bool GamePatched =>
            File.Exists(Path.Combine(InstallDirectory, "winhttp.dll")) &&
            File.Exists(Path.Combine(InstallDirectory, "BepInEx", "core", "BepInEx.dll"));

        private void CheckPatchGate()
        {
            if (!loadingDone || patching || downloading || IsDisposed || !Visible || !Directory.Exists(InstallDirectory)) return;
            if (GamePatched) ClosePatchGate();
            else OpenPatchGate();
        }

        private void OpenPatchGate()
        {
            if (patchGate != null) return;
            CloseModDialog();
            searchWindow?.Hide();
            gateHover = -1;
            patchGate = new GlassWindow { Tint = Color.FromArgb(175, 85, 85, 85) };
            patchGate.Draw = DrawPatchGate;
            patchGate.MouseMove += (s, e) =>
            {
                int now = GateButtonAt(e.Location);
                if (now == gateHover) return;
                gateHover = now;
                patchGate.Cursor = now < 0 ? Cursors.Default : Cursors.Hand;
                patchGate.Render();
            };
            patchGate.MouseClick += (s, e) =>
            {
                int button = GateButtonAt(e.Location);
                if (button == 0) PatchGame();
                else if (button == 1) Application.Exit();
            };
            patchGate.Show(this);
            PlacePatchGate();
            Activate();
        }

        private void ClosePatchGate()
        {
            if (patchGate == null) return;
            patchGate.Dispose();
            patchGate = null;
            PlaceSearch();
        }

        // Over the sidebar, the main window and the bottom bar.
        private void PlacePatchGate()
        {
            if (patchGate == null || WindowState == FormWindowState.Minimized) return;
            patchGate.Bounds = new Rectangle(Left - RailWidth, Top, Width + RailWidth, Height + 90);
            patchGate.Render();
        }

        private Point GateOrigin() => new((patchGate.Width - GateSize.Width) / 2, (patchGate.Height - GateSize.Height) / 2);

        private int GateButtonAt(Point p)
        {
            if (patching) return -1;
            var origin = GateOrigin();
            p.Offset(-origin.X, -origin.Y);
            return Array.FindIndex(GateButtons, b => b.Contains(p));
        }

        private async void PatchGame()
        {
            if (patching) return;
            var loader = releases.FirstOrDefault(IsBepInEx);
            if (loader == null)
            {
                ShowInstallError("BepInEx missing from the mod list");
                return;
            }

            patching = true;
            gateHover = -1;
            patchGate.Cursor = Cursors.Default;
            patchGate.Render();
            try { await DownloadOne(loader); }
            catch (Exception ex)
            {
                Logger.Error("Patching failed: " + ex.Message);
                ShowInstallError(ErrorCode(ex));
            }
            finally
            {
                patching = false;
                if (!IsDisposed)
                {
                    CheckPatchGate(); // closes it on success, otherwise the question stays
                    patchGate?.Render();
                }
            }
        }

        private void DrawPatchGate(Graphics g)
        {
            var origin = GateOrigin();
            g.TranslateTransform(origin.X, origin.Y);
            g.SmoothingMode = SmoothingMode.AntiAlias;

            var box = new Rectangle(Point.Empty, GateSize);
            using (var shape = Rounded(box, 8))
            {
                using var fill = new SolidBrush(Color.FromArgb(64, 64, 64));
                using var edge = new Pen(Color.FromArgb(105, 105, 105));
                g.FillPath(fill, shape);
                g.DrawPath(edge, shape);
            }

            using var title = new Font("Segoe UI Semibold", 24f, GraphicsUnit.Pixel);
            using var body = new Font("Segoe UI", 16f, GraphicsUnit.Pixel);
            Draw(g, "This requires patching!", title, Color.White, new RectangleF(22, 22, 476, 36));
            g.DrawString(patching ? "Patching your game. Please wait..."
                    : "You need to patch your game with BepInEx before modding. We can do that for you. Continue?",
                body, Brushes.White, new RectangleF(24, 72, 476, 80));
            if (patching) return;

            var labels = new[] { "Continue", "No, Exit." };
            for (int i = 0; i < GateButtons.Length; i++)
            {
                bool over = i == gateHover;
                var color = i == 0 ? (over ? Theme.AccentHover : Theme.Accent)
                    : over ? Color.FromArgb(232, 17, 35) : Color.FromArgb(196, 43, 28);
                using var shape = Rounded(GateButtons[i], 5);
                using var fill = new SolidBrush(color);
                g.FillPath(fill, shape);
                Draw(g, labels[i], body, Color.White, GateButtons[i], StringAlignment.Center);
            }
        }
    }
}
