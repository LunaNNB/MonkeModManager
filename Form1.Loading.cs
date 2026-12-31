using MonkeModManager.Internals;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MonkeModManager
{
    // Hides the mod list at launch until its pictures are ready, with a progress bar in the middle.
    public partial class Form1
    {
        private const int MinimumLoadingMs = 2000; // set to 0 to show the list the moment it's ready

        private Panel loadingPanel, manageContent;
        private string loadingText = "Getting the mod list…";
        private int loadingPercent = 5;
        private readonly Stopwatch loadingClock = Stopwatch.StartNew();

        private Panel BuildLoadingPanel()
        {
            loadingPanel = new ScrollingFlow { Dock = DockStyle.Fill }; // double-buffered
            loadingPanel.Resize += (s, e) => loadingPanel.Invalidate();
            loadingPanel.Paint += (s, e) =>
            {
                int width = Math.Min(420, loadingPanel.Width - 40);
                int x = (loadingPanel.Width - width) / 2, y = loadingPanel.Height / 2;
                using var track = new SolidBrush(Color.FromArgb(90, 90, 90));
                using var fill = new SolidBrush(Theme.Accent);
                const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                TextRenderer.DrawText(e.Graphics, loadingText, Theme.Strong, new Rectangle(x, y - 30, width, 22), Theme.Text, flags);
                e.Graphics.FillRectangle(track, x, y, width, 6);
                e.Graphics.FillRectangle(fill, x, y, width * loadingPercent / 100, 6);
                TextRenderer.DrawText(e.Graphics, loadingPercent + "%", Theme.Body, new Rectangle(x, y + 14, width, 20), Theme.Muted, flags);
            };
            return loadingPanel;
        }

        private void ShowProgress(string text, int percent)
        {
            loadingText = text;
            loadingPercent = percent;
            loadingPanel.Invalidate();
            loadingPanel.Update(); // paint now, before the next slow step
        }

        // Where a step falls inside its share of the bar.
        private static int Between(int from, int to, int done, int total) => from + (to - from) * done / Math.Max(1, total);

        private async Task PreloadAssets()
        {
            try
            {
                ShowProgress("Checking for new banners…", 30);
                var sync = SyncBanners((name, done, total) => ShowProgress($"Downloading banner: {name}", Between(30, 60, done, total)));
                await Task.WhenAny(sync, Task.Delay(30000)); // a slow connection mustn't hold the list forever

                var mods = releases.ToList();
                for (int i = 0; i < mods.Count; i++)
                {
                    ShowProgress($"Loading {mods[i].Name}", Between(60, 80, i, mods.Count));
                    Banner(mods[i].Name);
                    await Task.Delay(1); // lets the window stay responsive
                }

                var owners = mods.Select(m => m.GitPath?.Split('/')[0]).Where(o => !string.IsNullOrEmpty(o)).Distinct().ToList();
                for (int i = 0; i < owners.Count; i++)
                {
                    ShowProgress($"Loading {owners[i]}'s picture", Between(80, 100, i, owners.Count));
                    await Task.WhenAny(LoadAvatar(owners[i]), Task.Delay(5000));
                }

                ShowProgress("Ready", 100);
                int left = MinimumLoadingMs - (int)loadingClock.ElapsedMilliseconds;
                if (left > 0) await Task.Delay(left);
            }
            catch (Exception ex) { Internals.Logger.Error($"Couldn't load some pictures: {ex.Message}"); }
            finally { FinishLoading(); }
        }

        private void FinishLoading()
        {
            if (IsDisposed || !loadingPanel.Visible) return;
            loadingPanel.Visible = false;
            manageContent.Visible = true;
            downloadsSearch = null; // rebuild the cards with the pictures that just arrived
            installedSignature = null;
            GetInstalledMods();
            ShowGroup(currentGroup);
            loadingDone = true;
            CheckPatchGate();
        }
    }
}
