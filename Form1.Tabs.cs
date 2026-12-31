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
        private const int TabSlideMs = 450, TabGap = 14;
        private int tabAnimation;
        private bool tabsMoving;

        private Action<Graphics> movingTabs; // draws the titles while they animate

        // Redraws without flickering.
        private sealed class SmoothPanel : Panel
        {
            public SmoothPanel() => DoubleBuffered = true;
        }

        private void PaintMovingTabs(Graphics g)
        {
            if (tabsMoving) movingTabs?.Invoke(g);
        }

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
                UseCompatibleTextRendering = true // looks the same as the animated copy
            };
            // Hovering brightens the letters only, with no box behind them.
            tab.MouseEnter += (s, e) => tab.ForeColor = Theme.Hot;
            tab.MouseLeave += (s, e) => tab.ForeColor = TabColor(tab);
            tabs.Controls.Add(tab);
            return tab;
        }

        private Color TabColor(Label tab) => tab.Text == currentGroup ? Theme.Text : Theme.Muted;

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

        // Going in: the title slides left while the others fade out, and Import and Back
        // fade in as it arrives. Back plays it in reverse.
        // The labels are hidden meanwhile and drawn by hand: a Label can't fade,
        // and the sliding one would pass behind the others.
        private async void AnimateTabs(bool download, int id)
        {
            tabsMoving = true;
            var places = TabPlaces();
            var home = places[downloadTab];
            PlaceDownloadButtons();
            foreach (var tab in tabs.Controls.OfType<Label>()) tab.Visible = false;

            // 0 = every category showing, 1 = the download screen.
            double progress = download ? 0 : 1;
            movingTabs = g =>
            {
                void Text(Label tab, PointF at, Color color, double amount)
                {
                    int alpha = (int)(255 * Math.Max(0, Math.Min(1, amount)));
                    if (alpha == 0) return;
                    using var brush = new SolidBrush(Color.FromArgb(alpha, color));
                    g.DrawString(tab.Text, tab.Font, brush, at);
                }

                foreach (var pair in places)
                    if (pair.Key != downloadTab) Text(pair.Key, pair.Value, TabColor(pair.Key), 1 - progress / 0.4);

                double buttons = (progress - 0.7) / 0.3; // starts once the title is nearly there
                Text(importTab, importTab.Location, Theme.Muted, buttons);
                Text(backTab, backTab.Location, Theme.Muted, buttons);

                // Smooth in, smooth out: starts gently, speeds up, then settles.
                double eased = progress < 0.5 ? 4 * progress * progress * progress : 1 - Math.Pow(2 - 2 * progress, 3) / 2;
                float left = (float)(1 - eased);
                Text(downloadTab, new PointF(home.X * left, home.Y * left), TabColor(downloadTab), 1); // last, so it's on top
            };
            tabs.Invalidate();
            tabs.Update();

            var clock = Stopwatch.StartNew();
            Stopwatch meter = null;
            int frames = 0;
            double t = 0;
            while (t < 1)
            {
                await Task.Run(() => WaitForRefresh());
                if (id != tabAnimation || IsDisposed) return; // another click took over
                t = Math.Min(1.0, clock.Elapsed.TotalMilliseconds / TabSlideMs);
                progress = download ? t : 1 - t;
                tabs.Invalidate();
                tabs.Update();
                if (meter == null) meter = Stopwatch.StartNew();
                else frames++;
            }
            CheckFrameRate(frames, meter);
            tabsMoving = false;
            LayoutTabs();
            tabs.Invalidate();
        }
    }
}
