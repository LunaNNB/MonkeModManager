using MonkeModManager.Internals;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonkeModManager
{
    // Mod tile grid and the custom title bar.
    public partial class Form1
    {
        private readonly HashSet<string> picked = [];

        private static bool IsBepInEx(ReleaseInfo r) => r.Name.Contains("BepInEx");

        // Selected = what the person picked, BepInEx, and everything those depend on.
        private void ResolveSelection()
        {
            foreach (var r in releases) r.Install = false;
            var queue = new Queue<ReleaseInfo>(releases.Where(r => IsBepInEx(r) || picked.Contains(r.Name)));
            while (queue.Count > 0)
            {
                var r = queue.Dequeue();
                if (r.Install) continue;
                r.Install = true;
                foreach (var d in releases.Where(x => r.Dependencies.Contains(x.Name))) queue.Enqueue(d);
            }
        }

        private const string DownloadTab = "Download Add-ons";
        private string currentGroup = "All", previousGroup = "All";
        private Label backTab, downloadTab, importTab;
        private bool releasesLoaded;

        // Called once the mod list has arrived from the internet.
        private void BuildTiles()
        {
            releasesLoaded = true;
            ResolveSelection();
            BuildTabs();
            installedSignature = null;
            GetInstalledMods();
        }

        private string GroupOf(ReleaseInfo r) => r.Group != null && groups.ContainsKey(r.Group) ? r.Group : "Uncategorized";

        private void FillDownloads()
        {
            if (!releasesLoaded) return; // the spinner stays until the list arrives
            var built = installedVersion + searchText;
            if (downloadsSearch == built && downloadsBuilt == installedVersion) return; // nothing changed since last time
            downloadsBuilt = installedVersion;
            downloadsSearch = built;
            var have = InstalledReleaseNames();
            tiles.SuspendLayout();
            foreach (var old in tiles.Controls.Cast<Control>().ToList()) old.Dispose();
            foreach (var r in releases.Where(r => !have.Contains(r.Name) && Matches(r.Name, r.Author))) tiles.Controls.Add(Tile(r));
            if (tiles.Controls.Count == 0)
                tiles.Controls.Add(new Label { Text = searchText.Length > 0 ? "No matches." : "Everything is already installed.", AutoSize = true, ForeColor = Theme.Muted });
            tiles.ResumeLayout();
        }

        // A download entry is just text; banners are only shown in Manage Add-ons. Clicking it asks what to do.
        private Control Tile(ReleaseInfo r)
        {
            var big = new Font("Segoe UI Light", 19f);
            var small = new Font("Segoe UI Light", 12.5f);
            var tile = new Panel { Size = new Size(390, 96), Margin = new Padding(0, 0, 16, 16), Cursor = Cursors.Hand };
            bool hover = false;
            tile.Paint += (s, e) =>
            {
                const TextFormatFlags flat = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                TextRenderer.DrawText(e.Graphics, r.Name, big, new Rectangle(0, 0, tile.Width, 38), hover ? Theme.Accent : Theme.Text, flat);
                TextRenderer.DrawText(e.Graphics, "By " + r.Author, small, new Rectangle(2, 40, tile.Width - 2, 24), Theme.Muted, flat);
                TextRenderer.DrawText(e.Graphics, string.IsNullOrEmpty(r.Version) ? r.Tag : "version " + r.Version, small,
                    new Rectangle(2, 64, tile.Width - 2, 24), Theme.Muted, flat);
            };
            tile.MouseEnter += (s, e) => { hover = true; tile.Invalidate(); };
            tile.MouseLeave += (s, e) => { hover = false; tile.Invalidate(); };
            tile.Click += (s, e) => OpenModDialog(r);
            tile.Disposed += (s, e) => { big.Dispose(); small.Dispose(); };
            return tile;
        }

        // Installs one mod plus what it depends on; BepInEx is skipped if it's already there.
        private async System.Threading.Tasks.Task DownloadOne(ReleaseInfo r)
        {
            picked.Clear();
            picked.Add(r.Name);
            ResolveSelection();
            // Don't reinstall dependencies that are already there (they may be disabled on purpose).
            var have = InstalledReleaseNames();
            foreach (var other in releases.Where(x => x != r && have.Contains(x.Name))) other.Install = false;

            tiles.Enabled = false; // one download at a time
            try { await Install(); }
            finally { tiles.Enabled = true; }
        }

        protected override void OnPaintBackground(PaintEventArgs e) => PaintAppBackground(e.Graphics);

        private Bitmap appBackground;

        // Every see-through control redraws the background behind it, so it is drawn once and then only copied.
        private void PaintAppBackground(Graphics g)
        {
            if (ClientSize.Width == 0 || ClientSize.Height == 0) return;
            if (customBackground == null && !GradientOn) { g.Clear(Theme.Solid); return; }
            if (appBackground == null || appBackground.Size != ClientSize)
            {
                appBackground?.Dispose();
                appBackground = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var target = Graphics.FromImage(appBackground);
                if (customBackground != null) DrawCustomBackground(target);
                else
                {
                    using var fade = new System.Drawing.Drawing2D.LinearGradientBrush(ClientRectangle,
                        Theme.Dark ? Color.FromArgb(10, 10, 10) : Color.White, Theme.Dark ? Color.FromArgb(88, 88, 88) : Color.FromArgb(214, 214, 214), 90f);
                    target.FillRectangle(fade, ClientRectangle);
                }
            }
            g.DrawImageUnscaled(appBackground, 0, 0);
        }

        private void ApplyBackground()
        {
            bool gradient = GradientOn;
            // Only the gradient is see-through; your own picture and plain black are solid.
            Opacity = gradient && customBackground == null ? 0.93 : 1.0;
            releaseNotes.BackColor = gradient || customBackground != null ? Theme.Window : Theme.Solid;
            appBackground?.Dispose();
            appBackground = null;
            Invalidate(true);
        }

        [DllImport("user32.dll")] private static extern bool ReleaseCapture();
        [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);

        private Control BuildTitleBar()
        {
            var bar = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Color.Transparent };
            bar.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                if (e.Clicks == 2) { ToggleMaximize(); return; }
                ReleaseCapture();
                SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // drag as if on a caption
            };

            return bar;
        }

        private void ToggleMaximize()
        {
            var screen = Screen.FromHandle(Handle);
            var area = screen.WorkingArea;
            // Leave room for the glass strips.
            MaximizedBounds = new Rectangle(area.X - screen.Bounds.X + RailWidth, area.Y - screen.Bounds.Y, area.Width - RailWidth, area.Height - 90);
            WindowState = WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.Style |= 0x20000; // allow minimising from the taskbar
                return p;
            }
        }

        // Resizing from the edges of the borderless window.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x84 || WindowState != FormWindowState.Normal) return;
            long l = m.LParam.ToInt64();
            var p = PointToClient(new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF)));
            int col = p.X < 8 ? 0 : p.X >= ClientSize.Width - 8 ? 2 : 1;
            int row = p.Y < 8 ? 0 : p.Y >= ClientSize.Height - 8 ? 2 : 1;
            int[] hit = [13, 12, 14, 10, 1, 11, 16, 15, 17];
            m.Result = (IntPtr)hit[row * 3 + col];
        }
    }
}
