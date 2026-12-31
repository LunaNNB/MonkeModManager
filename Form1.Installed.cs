using MonkeModManager.Internals;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MonkeModManager
{
    // The Manage Add-ons page: installed add-ons and dependencies, plus the download grid.
    public partial class Form1
    {
        private static readonly Font TabNormal = new("Segoe UI Light", 18f);
        private static readonly Font TabSelected = new("Segoe UI Semibold", 18f);
        private static readonly string ManifestPath = Path.Combine(Logger.DataDirectory, "installed.txt");

        private Control installedView, downloadView;
        private FlowLayoutPanel addonList, dependencyList;
        private string installedSignature;
        private int installedVersion, downloadsBuilt = -1; // rebuild the boxes only when something changed
        private string installedBuilt, downloadsSearch;
        private readonly Dictionary<string, Image> avatars = [];

        private sealed class InstalledMod
        {
            public string Name;
            public ReleaseInfo Release;
            public List<string> Files;
        }

        private Control BuildManagePage()
        {
            var page = new Panel { BackColor = Color.Transparent };
            tabs = new SmoothPanel { Dock = DockStyle.Top, Height = 56 };
            tabs.Paint += (s, e) => PaintMovingTabs(e.Graphics);
            tabs.Resize += (s, e) => LayoutTabs();
            buttonInstall = Theme.Button("Install / update", buttonInstall_Click); // not shown; tracks "list loaded"
            buttonInstall.Enabled = false;

            var columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 62));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 38));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            addonList = CardList();
            dependencyList = CardList();
            columns.Controls.Add(Box("Add-ons", addonList), 0, 0);
            columns.Controls.Add(Box("Libraries", dependencyList), 1, 0);
            installedView = columns;

            tiles = new ScrollingFlow { Dock = DockStyle.Fill, AutoScroll = true };
            downloadView = Box(null, tiles); // the tab above is already its title
            downloadView.Visible = false;

            manageContent = new Panel { Dock = DockStyle.Fill, Visible = false };
            manageContent.Controls.Add(columns);
            manageContent.Controls.Add(downloadView);
            manageContent.Controls.Add(tabs);
            page.Controls.Add(manageContent);
            page.Controls.Add(BuildLoadingPanel());
            BuildTabs();
            return page;
        }

        private static FlowLayoutPanel CardList()
        {
            var list = new ScrollingFlow { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };
            list.Resize += (s, e) => SizeCards(list);
            return list;
        }

        private static void SizeCards(FlowLayoutPanel list)
        {
            int width = Math.Max(230, list.ClientSize.Width - 2);
            foreach (var card in list.Controls.OfType<Panel>()) card.Width = width;
        }

        // A thin outlined box with a heading, as in the mockup.
        private static Panel Box(string title, Control content)
        {
            var box = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 8, 8), Margin = new Padding(0, 0, 8, 0) };
            box.Paint += (s, e) =>
            {
                if (title == null) return; // the download list has no outline
                using var pen = new Pen(Color.FromArgb(130, 130, 130));
                e.Graphics.DrawRectangle(pen, 0, 0, box.Width - 1, box.Height - 1);
            };
            box.Resize += (s, e) => box.Invalidate();
            box.Controls.Add(content);
            if (title != null) box.Controls.Add(new Label { Text = title, Font = new Font("Segoe UI Light", 18f), Dock = DockStyle.Top, Height = 48 });
            return box;
        }

        private static string[] PluginFiles()
        {
            var plugins = Path.Combine(InstallDirectory, "BepInEx", "plugins");
            if (!Directory.Exists(plugins)) return [];
            return Directory.GetFiles(plugins, "*.dll", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(plugins, "*.disable", SearchOption.AllDirectories)).ToArray();
        }

        public void GetInstalledMods()
        {
            if (InvokeRequired)
            {
                Invoke((MethodInvoker)GetInstalledMods);
                return;
            }

            string signature;
            try
            {
                signature = InstallDirectory + releasesLoaded + File.Exists(Path.Combine(InstallDirectory, "BepInEx", "core", "BepInEx.dll"))
                    + string.Join("|", PluginFiles().Select(f => f + File.GetLastWriteTimeUtc(f).Ticks));
            }
            catch (IOException) { return; } // files are changing; the next refresh picks them up
            catch (UnauthorizedAccessException) { return; }

            // Only rebuild when something changed, so the timer doesn't flicker or lose your scroll position.
            if (signature == installedSignature) return;
            installedSignature = signature;
            installedVersion++;
            installedCount = InstalledMods().Count;
            UpdateCosmetics();
            CheckPatchGate();
            ShowGroup(currentGroup);
        }

        // One entry per add-on, even when it is made of several files.
        private List<InstalledMod> InstalledMods()
        {
            try
            {
                var manifest = ReadManifest();
                return PluginFiles()
                    .Select(file => new { file, release = Match(file, manifest) })
                    .GroupBy(x => x.release?.Name ?? x.file)
                    .Select(g => new InstalledMod
                    {
                        Release = g.First().release,
                        Name = g.First().release?.Name ?? Path.GetFileNameWithoutExtension(g.First().file),
                        Files = g.Select(x => x.file).ToList()
                    })
                    .OrderBy(m => m.Name)
                    .ToList();
            }
            catch (IOException) { return []; }
            catch (UnauthorizedAccessException) { return []; }
        }

        private HashSet<string> InstalledReleaseNames()
        {
            var names = new HashSet<string>(InstalledMods().Where(m => m.Release != null).Select(m => m.Name));
            if (File.Exists(Path.Combine(InstallDirectory, "BepInEx", "core", "BepInEx.dll")))
                foreach (var loader in releases.Where(IsBepInEx)) names.Add(loader.Name);
            return names;
        }

        // Remembers which files each download created, since file names don't always match mod names.
        private static Dictionary<string, string> ReadManifest()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(ManifestPath)) return map;
            foreach (var line in File.ReadAllLines(ManifestPath))
            {
                var parts = line.Split('|');
                if (parts.Length == 2) map[parts[0]] = parts[1];
            }
            return map;
        }

        private static string Stem(string file) => Path.ChangeExtension(file, null);

        private static void Remember(ReleaseInfo release, Dictionary<string, DateTime> before)
        {
            try
            {
                var map = ReadManifest();
                foreach (var file in PluginFiles())
                    if (!before.TryGetValue(file, out var time) || time != File.GetLastWriteTimeUtc(file))
                        map[Stem(file)] = release.Name;
                Directory.CreateDirectory(Logger.DataDirectory);
                File.WriteAllLines(ManifestPath, map.Select(x => x.Key + "|" + x.Value));
            }
            catch (IOException ex) { Logger.Error($"Couldn't record {release.Name}: {ex.Message}"); }
            catch (UnauthorizedAccessException ex) { Logger.Error($"Couldn't record {release.Name}: {ex.Message}"); }
        }

        private ReleaseInfo Match(string file, Dictionary<string, string> manifest)
        {
            if (!releasesLoaded) return null;
            if (manifest.TryGetValue(Stem(file), out var known))
            {
                var saved = releases.FirstOrDefault(r => r.Name == known);
                if (saved != null) return saved;
            }
            static string Plain(string s) => Regex.Replace(s ?? "", @"\s+", "").ToLowerInvariant();
            var name = Plain(Path.GetFileNameWithoutExtension(file));
            var folder = Plain(Path.GetFileName(Path.GetDirectoryName(file)));
            return releases.FirstOrDefault(r => Plain(r.Name) == name || Plain(Path.GetFileNameWithoutExtension(r.Link)) == name)
                ?? releases.FirstOrDefault(r => Plain(r.Name) == folder);
        }

        private void FillInstalled()
        {
            var built = installedVersion + currentGroup + "|" + searchText;
            if (built == installedBuilt) return;
            installedBuilt = built;
            var shown = InstalledMods()
                .Where(m => Matches(m.Name, m.Release?.Author))
                .Where(m => currentGroup == "All" || (m.Release != null && GroupOf(m.Release) == currentGroup))
                .ToList();
            bool IsDependency(InstalledMod m) => m.Release != null &&
                (m.Release.Dependents.Count > 0 || string.Equals(m.Release.Group, "Core", StringComparison.OrdinalIgnoreCase));
            Fill(addonList, shown.Where(m => !IsDependency(m)).ToList(), "No add-ons here yet.");
            Fill(dependencyList, shown.Where(IsDependency).ToList(), "No libraries here.");
        }

        private void Fill(FlowLayoutPanel list, List<InstalledMod> mods, string empty)
        {
            list.SuspendLayout();
            foreach (var old in list.Controls.Cast<Control>().ToList()) old.Dispose();
            if (mods.Count == 0) list.Controls.Add(new Label { Text = empty, AutoSize = true, ForeColor = Theme.Muted });
            foreach (var mod in mods) list.Controls.Add(Card(mod));
            list.ResumeLayout();
            SizeCards(list);
        }

        private Control Card(InstalledMod mod)
        {
            var release = mod.Release;
            bool enabled = mod.Files.Any(f => Path.GetExtension(f) != ".disable");
            var own = FileVersionInfo.GetVersionInfo(mod.Files[0]).FileVersion;
            var version = !string.IsNullOrEmpty(own) && own != "1.0.0.0" && own != "0.0.0.0" ? "Version: " + own
                : release != null && !string.IsNullOrEmpty(release.Version) ? "Latest: " + release.Version : "Version unknown";
            var author = release?.Author ?? "Not in the mod list";
            var owner = release?.GitPath?.Split('/')[0];
            var banner = Banner(mod.Name);

            var card = new Panel { Height = 138, Width = 300, Margin = new Padding(0, 0, 0, 8) };
            card.Paint += (s, e) =>
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                const TextFormatFlags flat = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
                using var big = new Font("Segoe UI Light", 16f);
                using var mid = new Font("Segoe UI Light", 11f);
                using var line = new Pen(Color.FromArgb(130, 130, 130));
                int x = TextStart(card, banner);
                g.DrawRectangle(line, 0, 0, card.Width - 1, card.Height - 1);
                TextRenderer.DrawText(g, mod.Name, big, new Rectangle(x - 2, 4, card.Width - x - 46, 32), Theme.Text, flat);

                int authorWidth = Math.Max(20, Math.Min(card.Width - x - 34, TextRenderer.MeasureText(author, mid).Width));
                TextRenderer.DrawText(g, author, mid, new Rectangle(x, 40, authorWidth, 24), Theme.Muted, flat);
                if (owner != null && avatars.TryGetValue(owner, out var face) && face != null)
                {
                    var circle = new Rectangle(x + 4 + authorWidth, 40, 22, 22);
                    using var clip = new GraphicsPath();
                    clip.AddEllipse(circle);
                    var state = g.Save();
                    g.SetClip(clip);
                    g.DrawImage(face, circle);
                    g.Restore(state);
                }
                TextRenderer.DrawText(g, version, mid, new Rectangle(x, 68, card.Width - x - 6, 24), Theme.Muted, flat);

                if (banner != null) DrawFitted(g, banner, new Rectangle(6, 6, BannerWidth(card), card.Height - 12));
            };
            var delete = Theme.Button("Delete", (s, e) => DeleteMod(mod));
            delete.AutoSize = false;
            delete.MinimumSize = Size.Empty;
            delete.Size = new Size(70, 28);
            card.Controls.Add(delete);

            // The label is what clicking will do: "Disable" while the mod is on, "Enable" while it's off.
            // Deferred, because applying the change rebuilds (and disposes) this card.
            var toggle = Theme.Button(enabled ? "Disable" : "Enable", (s, e) => BeginInvoke((MethodInvoker)(() => SetEnabled(mod, !enabled))));
            toggle.AutoSize = false;
            toggle.MinimumSize = Size.Empty;
            toggle.Size = new Size(80, 28);
            card.Controls.Add(toggle);

            // The banner grows with the card, so the buttons move along with the text.
            void Arrange()
            {
                int x = TextStart(card, banner);
                delete.Location = new Point(x, 100);
                toggle.Location = new Point(x + 78, 100);
                card.Invalidate();
            }
            card.Resize += (s, e) => Arrange();
            Arrange();

            if (release != null)
            {
                var source = Theme.Button("SRC", (s, e) => Process.Start($"https://github.com/{release.GitPath}"));
                source.AutoSize = false;
                source.MinimumSize = Size.Empty;
                source.Padding = Padding.Empty;
                source.Font = new Font("Segoe UI", 7f);
                source.Size = new Size(36, 26);
                source.Location = new Point(card.Width - 42, 6);
                source.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                card.Controls.Add(source);
                LoadAvatar(owner);
            }
            return card;
        }

        private static int BannerWidth(Control card) => Math.Min(240, card.Width * 45 / 100);

        private static int TextStart(Control card, Image banner) => banner != null ? BannerWidth(card) + 16 : 8;

        private readonly Dictionary<string, Image> banners = [];

        // "Computer Interface" matches ComputerInterface_banner.png: spaces, symbols, case and "_banner" are ignored.
        private static string BannerKey(string name) =>
            Regex.Replace(Regex.Replace(name, "_banner$", "", RegexOptions.IgnoreCase), "[^A-Za-z0-9+]", "").ToLowerInvariant();

        // The mod's picture from the Banners folder beside the program, or null if it has none.
        private Image Banner(string name)
        {
            var key = BannerKey(name);
            if (banners.TryGetValue(key, out var cached)) return cached;
            Image banner = null;
            try
            {
                // Banners synced from GitHub win over the ones shipped beside the program.
                var path = new[] { BannerSync.CacheFolder, Path.Combine(Application.StartupPath, "Banners") }
                    .Where(Directory.Exists)
                    .SelectMany(folder => Directory.GetFiles(folder, "*.png"))
                    .FirstOrDefault(f => BannerKey(Path.GetFileNameWithoutExtension(f)) == key);
                if (path != null)
                {
                    using var full = Image.FromFile(path);
                    // Shrunk once and kept, so large pictures don't slow down drawing.
                    banner = new Bitmap(full, 320, Math.Max(1, 320 * full.Height / full.Width));
                }
            }
            catch (Exception ex) { Logger.Error($"Couldn't load the banner for {name}: {ex.Message}"); }
            banners[key] = banner;
            return banner;
        }

        private static readonly Dictionary<(Image, Size), Bitmap> resized = [];

        // Draws the whole picture inside the area without stretching it. Each size is made once and reused.
        private static void DrawFitted(Graphics g, Image image, Rectangle area)
        {
            float scale = Math.Min((float)area.Width / image.Width, (float)area.Height / image.Height);
            var size = new Size(Math.Max(1, (int)(image.Width * scale)), Math.Max(1, (int)(image.Height * scale)));
            if (!resized.TryGetValue((image, size), out var small))
            {
                if (resized.Count > 100) // many window sizes later: start over
                {
                    foreach (var old in resized.Values) old.Dispose();
                    resized.Clear();
                }
                small = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var target = Graphics.FromImage(small);
                target.InterpolationMode = InterpolationMode.HighQualityBicubic;
                target.DrawImage(image, 0, 0, size.Width, size.Height);
                resized[(image, size)] = small;
            }
            g.DrawImage(small, area.X + (area.Width - size.Width) / 2, area.Y + (area.Height - size.Height) / 2, size.Width, size.Height);
        }

        // The author's GitHub picture, fetched once per account.
        private readonly Dictionary<string, Task> avatarTasks = [];

        private Task LoadAvatar(string owner)
        {
            if (string.IsNullOrEmpty(owner)) return Task.CompletedTask;
            if (!avatarTasks.TryGetValue(owner, out var task)) avatarTasks[owner] = task = FetchAvatar(owner);
            return task;
        }

        private async Task FetchAvatar(string owner)
        {
            avatars[owner] = null;
            try
            {
                using var client = new WebClient();
                client.Headers[HttpRequestHeader.UserAgent] = "Monke-Mod-Manager";
                var data = await client.DownloadDataTaskAsync(new Uri($"https://github.com/{owner}.png?size=48"));
                using var stream = new MemoryStream(data);
                using var image = Image.FromStream(stream);
                avatars[owner] = new Bitmap(image);
                addonList.Invalidate(true);
                dependencyList.Invalidate(true);
            }
            catch (Exception) { } // no picture; the name alone is fine
        }

        private void SetEnabled(InstalledMod mod, bool on)
        {
            try
            {
                foreach (var file in mod.Files)
                {
                    var target = Path.ChangeExtension(file, on ? ".dll" : ".disable");
                    if (target == file || !File.Exists(file)) continue;
                    if (File.Exists(target)) File.Delete(file); // a newer copy is already there
                    else File.Move(file, target);
                }
                UpdateStatus($"{(on ? "Enabled" : "Disabled")} {mod.Name}");
            }
            catch (Exception ex) { ShowFileError(mod, ex); }
            installedSignature = null;
            GetInstalledMods();
        }

        private void DeleteMod(InstalledMod mod) => OpenModDialog(mod.Release, false, mod);

        private List<string> NeededBy(InstalledMod mod) =>
            mod.Release == null ? [] : InstalledReleaseNames().Where(mod.Release.Dependents.Contains).ToList();

        private void RemoveMod(InstalledMod mod)
        {
            try
            {
                foreach (var file in mod.Files) File.Delete(file);
                RemoveOwnFolders(mod);
                UpdateStatus($"Uninstalled {mod.Name}");
            }
            catch (Exception ex) { ShowFileError(mod, ex); }
            installedSignature = null;
            GetInstalledMods();
        }

        // Also erases the folder made for this mod, with whatever it saved in there. Shared folders are left alone.
        private static void RemoveOwnFolders(InstalledMod mod)
        {
            static string Plain(string s) => Regex.Replace(s, @"\s+", "");
            var plugins = Path.GetFullPath(Path.Combine(InstallDirectory, "BepInEx", "plugins")) + Path.DirectorySeparatorChar;
            foreach (var folder in mod.Files.Select(f => Path.GetFullPath(Path.GetDirectoryName(f))).Distinct())
            {
                if (!Directory.Exists(folder) || !folder.StartsWith(plugins, StringComparison.OrdinalIgnoreCase)) continue;
                if (!Plain(Path.GetFileName(folder)).Equals(Plain(mod.Name), StringComparison.OrdinalIgnoreCase)) continue;
                bool othersInside = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
                    .Any(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".disable", StringComparison.OrdinalIgnoreCase));
                if (!othersInside) Directory.Delete(folder, true);
            }
        }

        private void ShowFileError(InstalledMod mod, Exception ex)
        {
            Logger.Error($"Couldn't change {mod.Name}: {ex.Message}");
            MessageBox.Show($"Couldn't change {mod.Name}. Close Gorilla Tag and try again.\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    /// <summary>Windows 10 style ring of orbiting dots.</summary>
    internal sealed class Spinner : Control
    {
        private readonly Timer timer = new() { Interval = 15 };
        private readonly Stopwatch clock = Stopwatch.StartNew();

        public Spinner()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            BackColor = Color.Transparent;
            Size = new Size(500, 260);
            timer.Tick += (s, e) => Invalidate();
            timer.Start();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            double tick = clock.Elapsed.TotalMilliseconds / 25; // same speed at any frame rate
            for (int i = 0; i < 5; i++)
            {
                // Each dot trails the last and speeds up at the bottom of the circle.
                double t = ((tick - i * 5) % 80 + 80) % 80 / 80.0;
                double angle = Math.PI / 2 + 2 * Math.PI * t - Math.Sin(2 * Math.PI * t) * 0.8;
                e.Graphics.FillEllipse(Brushes.DodgerBlue, (float)(250 + 26 * Math.Cos(angle)) - 3, (float)(100 + 26 * Math.Sin(angle)) - 3, 7, 7);
            }
            TextRenderer.DrawText(e.Graphics, "Loading add-ons…", Theme.Body, new Rectangle(0, 145, 500, 24), Theme.Muted, TextFormatFlags.HorizontalCenter);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) timer.Dispose();
            base.Dispose(disposing);
        }
    }
}
