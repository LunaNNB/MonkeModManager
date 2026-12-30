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
    // The category titles on the Manage Add-ons page, and how they move for the download screen.
    public partial class Form1
    {
        private const int FadeMs = 150, TabSlideMs = 280, TabGap = 14;
        private int tabAnimation;
        private bool tabsMoving;

        private void BuildTabs()
        {
            tabAnimation++; // stops an animation that is still using the old labels
            tabsMoving = false;
            foreach (var old in tabs.Controls.Cast<Control>().ToList()) old.Dispose();
            var names = new List<string> { "All" };
            if (releasesLoaded)
                names.AddRange(groups.OrderBy(g => g.Value).Select(g => g.Key)
                    .Where(n => n != "Uncategorized" || releases.Any(r => GroupOf(r) == n)));
            names.Add(DownloadTab);
            foreach (var name in names)
            {
                var tab = Tab(name);
                tab.Click += (s, e) => ShowGroup(name);
                if (name == DownloadTab) downloadTab = tab;
            }
            importTab = Tab("Import");
            importTab.Click += (s, e) => ImportMods();
            // Only shown on the download screen, to the right of its title.
            backTab = Tab("Back");
            backTab.Click += (s, e) => ShowGroup(previousGroup);
            ShowGroup(currentGroup);
            LayoutTabs();
        }

        private Label Tab(string text)
        {
            var tab = new Label
            {
                Text = text, AutoSize = true, Cursor = Cursors.Hand, UseMnemonic = false,
                Font = TabNormal, ForeColor = Theme.Muted,
                UseCompatibleTextRendering = true // lets the text fade
            };
            // Hovering brightens the letters only, with no box behind them.
            tab.MouseEnter += (s, e) => tab.ForeColor = Theme.Hot;
            tab.MouseLeave += (s, e) => tab.ForeColor = TabColor(tab);
            tabs.Controls.Add(tab);
            return tab;
        }

        private Color TabColor(Label tab) => tab.Text == currentGroup ? Theme.Text : Theme.Muted;

        private static void Fade(Label tab, double amount, Color color) =>
            tab.ForeColor = Color.FromArgb((int)(255 * Math.Max(0, Math.Min(1, amount))), color);

        // Either the installed add-ons (filtered by category) or the download grid, never both.
        private void ShowGroup(string group)
        {
            bool wasDownload = currentGroup == DownloadTab, download = group == DownloadTab;
            if (!download) previousGroup = group; // where Back returns to
            currentGroup = group;
            foreach (Label tab in tabs.Controls)
            {
                if (tab == backTab || tab == importTab) continue;
                tab.Font = tab.Text == group ? TabSelected : TabNormal;
                if (!tabsMoving) tab.ForeColor = TabColor(tab);
            }

            downloadView.Visible = download;
            installedView.Visible = !download;
            if (download) FillDownloads();
            else FillInstalled();

            if (download != wasDownload && IsHandleCreated && AnimationsOn)
                AnimateTabs(download, ++tabAnimation);
            else if (download != wasDownload || !tabsMoving)
            {
                tabAnimation++;
                tabsMoving = false;
                LayoutTabs();
            }
        }

        // Where each title sits when all of them are showing (wrapping if the window is narrow).
        private Dictionary<Label, Point> TabPlaces()
        {
            var places = new Dictionary<Label, Point>();
            int x = 0, y = 0;
            foreach (var tab in tabs.Controls.OfType<Label>().Where(t => t != backTab && t != importTab))
            {
                int width = tab.PreferredWidth;
                if (x > 0 && x + width > tabs.Width) { x = 0; y += 42; }
                places[tab] = new Point(x, y);
                x += width + TabGap;
            }
            return places;
        }

        // Puts everything straight into its resting place.
        private void LayoutTabs()
        {
            if (tabsMoving || downloadTab == null || importTab == null || backTab == null) return;
            bool download = currentGroup == DownloadTab;
            var places = TabPlaces();
            foreach (var pair in places)
            {
                pair.Key.Location = download && pair.Key == downloadTab ? Point.Empty : pair.Value;
                pair.Key.Visible = !download || pair.Key == downloadTab;
                pair.Key.ForeColor = TabColor(pair.Key);
            }
            PlaceDownloadButtons();
            importTab.ForeColor = backTab.ForeColor = Theme.Muted;
            importTab.Visible = backTab.Visible = download;
            tabs.Height = (download ? 0 : places.Values.Max(p => p.Y)) + 56;
        }

        // Import sits right after the title, then Back.
        private void PlaceDownloadButtons()
        {
            importTab.Location = new Point(downloadTab.PreferredWidth + TabGap + 8, 0);
            backTab.Location = new Point(importTab.Left + importTab.PreferredWidth + TabGap + 8, 0);
        }

        // Going in: the others fade, the download title slides left, then Import and Back appear. Back plays it in reverse.
        private async void AnimateTabs(bool download, int id)
        {
            tabsMoving = true;
            var places = TabPlaces();
            var home = places[downloadTab];
            var others = places.Keys.Where(t => t != downloadTab).ToList();

            async Task<bool> Run(int milliseconds, Action<double> step)
            {
                var clock = Stopwatch.StartNew();
                double t = 0;
                Stopwatch meter = null;
                int frames = 0;
                while (t < 1)
                {
                    await Task.Run(() => WaitForRefresh());
                    if (id != tabAnimation || IsDisposed) return false; // another click took over
                    t = Math.Min(1.0, clock.ElapsedMilliseconds / (double)milliseconds);
                    step(t);
                    tabs.Invalidate(true);
                    tabs.Update();
                    if (meter == null) meter = Stopwatch.StartNew();
                    else frames++;
                }
                CheckFrameRate(frames, meter);
                return true;
            }

            void FadeOthers(double amount) { foreach (var tab in others) Fade(tab, amount, TabColor(tab)); }
            void Slide(double atHome)
            {
                // Eased, so it starts and stops gently.
                double eased = atHome * atHome * (3 - 2 * atHome);
                downloadTab.Location = new Point((int)(home.X * eased), (int)(home.Y * eased));
            }

            void FadeButtons(double amount)
            {
                Fade(importTab, amount, Theme.Muted);
                Fade(backTab, amount, Theme.Muted);
            }

            downloadTab.Visible = true;
            if (download)
            {
                importTab.Visible = backTab.Visible = false;
                downloadTab.Location = home;
                if (!await Run(FadeMs, t => FadeOthers(1 - t))) return;
                foreach (var tab in others) tab.Visible = false;
                if (!await Run(TabSlideMs, t => Slide(1 - t))) return;
                PlaceDownloadButtons();
                FadeButtons(0);
                importTab.Visible = backTab.Visible = true;
                if (!await Run(FadeMs, FadeButtons)) return;
            }
            else
            {
                foreach (var tab in others) { tab.Location = places[tab]; tab.Visible = false; }
                if (!await Run(FadeMs, t => FadeButtons(1 - t))) return;
                importTab.Visible = backTab.Visible = false;
                if (!await Run(TabSlideMs, t => Slide(t))) return;
                FadeOthers(0);
                foreach (var tab in others) tab.Visible = true;
                if (!await Run(FadeMs, FadeOthers)) return;
            }
            tabsMoving = false;
            LayoutTabs();
        }
    }
}
