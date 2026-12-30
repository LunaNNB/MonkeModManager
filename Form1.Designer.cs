using MonkeModManager.Internals;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MonkeModManager
{
    // The layout is built in code (docked panels), so edit it here rather than in the visual designer.
    partial class Form1
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing) components?.Dispose();
            base.Dispose(disposing);
        }

        private TextBox textBoxDirectory;
        private Button buttonInstall, modsButton;
        private Label labelStatus, labelVersion;
        private ProgressBar progressBar;
        private FlowLayoutPanel tiles;
        private Panel tabs;
        private RichTextBox logBox, releaseNotes;
        private PictureBox iconPreview;
        private NotifyIcon notifyIcon;
        private Label platformValue, patchedValue, loaderValue, modsValue, pluginCountValue, buildValue, updatedValue, unityValue;
        private Panel pageHost;

        // Draws everything inside it off screen first, so pages appear all at once instead of box by box.
        private sealed class WholePanel : Panel
        {
            protected override CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.ExStyle |= 0x02000000; // WS_EX_COMPOSITED
                    return p;
                }
            }
        }
        private readonly List<Panel> pages = [];
        private readonly List<string> glyphs = [], titles = [];
        private readonly List<Action> onShown = [];
        private GlassWindow rail, player;
        private bool downloading;
        private int current;

        private void InitializeComponent()
        {
            Theme.Use(WantDark());
            components = new System.ComponentModel.Container();
            var resources = new System.ComponentModel.ComponentResourceManager(typeof(Form1));
            SuspendLayout();

            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            Font = Theme.Body;
            BackColor = Theme.Window;
            ForeColor = Theme.Text;
            ClientSize = new Size(965, 660);
            MinimumSize = new Size(820, 560);
            StartPosition = FormStartPosition.CenterScreen;
            Name = "Form1";
            Text = "Monke Mod Manager";
            FormBorderStyle = FormBorderStyle.None;
            Padding = new Padding(3); // resize grip
            Icon = (Icon)resources.GetObject("$this.Icon");
            notifyIcon = new NotifyIcon(components) { Text = "Monke Mod Manager" };

            pageHost = new WholePanel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            DoubleBuffered = ResizeRedraw = true;
            labelStatus = new Label();
            progressBar = new ProgressBar();
            BuildRail();
            rail.Tint = PaneTint;
            BuildSearch();
            BuildPlayer();

            // Controls dock from the last added to the first.
            Controls.Add(pageHost);
            Controls.Add(BuildTitleBar());
            labelStatus.TextChanged += (s, e) => player.Render();
            AddCaptionButtons();
            Move += (s, e) => PlaceGlass();
            Resize += (s, e) => PlaceGlass();
            Shown += (s, e) => { rail.Show(this); player.Show(this); PlaceGlass(); };

            AddPage("Manage Add-ons", "\uE8FD", BuildManagePage(), null);
            AddPage("Utilities", "\uE90F", BuildUtilitiesPage((Image)resources.GetObject("pictureBox1.Image")), null);
            AddPage("Patch info", "\uE946", BuildPatchPage(), () => { RefreshGameInfo(); LoadReleaseNotes(); });
            AddPage("Settings", "\uE713", BuildSettingsPage(), null);
            AddPage("Developer", "\uE943", null, null); // blank page
            AddPage("Credits", "\uE716", BuildCreditsPage(), null); // added last so the other positions don't move
            SelectPage(0);
            LoadBackground();
            ApplyBackground();

            Load += Form1_Load;
            ResumeLayout(false);
            PerformLayout();
        }

        private static Control BuildCreditsPage()
        {
            var list = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, BackColor = Color.Transparent };
            foreach (var line in new[] { "Ngbatz - Original Src-Base.", "Zoe - The reason why this exists" })
                list.Controls.Add(new Label { Text = line, Font = new Font("Segoe UI Light", 16f), AutoSize = true, Margin = new Padding(0, 0, 0, 14) });
            return list;
        }

        private void AddPage(string title, string glyph, Control content, Action shown)
        {
            var page = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 16, 16, 8), Visible = false, BackColor = Color.Transparent };
            if (content != null) // no content = a completely blank page, without a heading
            {
                content.Dock = DockStyle.Fill;
                page.Controls.Add(content);
                page.Controls.Add(new Label { Text = title, Font = new Font("Segoe UI Light", 24f), Dock = DockStyle.Top, Height = 64 });
            }
            pageHost.Controls.Add(page);
            pages.Add(page);
            titles.Add(title);
            glyphs.Add(glyph);
            onShown.Add(shown);
        }

        // The strips sit just outside the main window, left of it and below it.
        // Repaints on scroll so the faded background doesn't smear.
        private sealed class ScrollingFlow : FlowLayoutPanel
        {
            public ScrollingFlow() => DoubleBuffered = true;
            protected override void OnScroll(ScrollEventArgs e) { base.OnScroll(e); Invalidate(true); }
            protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Invalidate(true); }
            protected override void WndProc(ref Message m) { NoScrollBars.Filter(ref m); base.WndProc(ref m); }
        }

        private void PlaceGlass()
        {
            // The search box belongs to the pane, not this window, so Windows doesn't hide it for us.
            if (WindowState == FormWindowState.Minimized) { searchWindow?.Hide(); return; }
            if (movingSidebar || !rail.Visible) return;
            rail.Bounds = new Rectangle(Left - RailWidth, Top, RailWidth, Height);
            player.Bounds = new Rectangle(Left - RailWidth, Bottom, Width + RailWidth, 90);
            rail.Render();
            player.Render();
            PlaceSearch();
            PlacePinPad();
            PlaceModDialog();
        }

        private static void Draw(Graphics g, string text, Font font, Color color, RectangleF area, StringAlignment align = StringAlignment.Near)
        {
            using var brush = new SolidBrush(color);
            using var format = new StringFormat { Alignment = align, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(text, font, brush, area, format);
        }

        private void BuildPlayer()
        {
            player = new GlassWindow { Height = 90 };
            player.Draw = g =>
            {
                DrawPlayButton(g);
                Draw(g, labelStatus.Text, Theme.Strong, Color.White, new RectangleF(94, 24, 380, 22));
                Draw(g, "Monke Mod Manager", Theme.Body, Color.Silver, new RectangleF(94, 46, 380, 20));
                if (downloading) DrawDownload(g);
            };
            BuildPlayButton();
        }

        private static readonly Rectangle PlayArea = new(23, 21, 48, 48);
        private bool playHover;
        private string platform = "Unknown";

        // Launching goes through Steam, so the button only works for the Steam version.
        private bool CanPlay => platform.StartsWith("Steam");

        private void BuildPlayButton()
        {
            var tip = new ToolTip(components);
            void Update(bool hover)
            {
                var now = Internals.GameInfo.DetectPlatform(InstallDirectory);
                if (now == platform && hover == playHover) return;
                platform = now;
                playHover = hover;
                tip.SetToolTip(player, !hover ? "" : CanPlay ? "Play Gorilla Tag"
                    : platform == "Meta" ? "Not available for the Meta version" : "Steam version of Gorilla Tag not found");
                player.Cursor = hover && CanPlay ? Cursors.Hand : Cursors.Default;
                player.Render();
            }

            // Notices a changed game folder.
            var watch = new System.Windows.Forms.Timer(components) { Interval = 1000 };
            watch.Tick += (s, e) => Update(playHover);
            watch.Start();

            player.MouseMove += (s, e) => Update(PlayArea.Contains(e.Location));
            player.MouseLeave += (s, e) => Update(false);
            player.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || !PlayArea.Contains(e.Location)) return;
                Update(true);
                if (!CanPlay) return;
                try
                {
                    System.Diagnostics.Process.Start("steam://rungameid/1533390");
                    UpdateStatus("Launching Gorilla Tag...");
                }
                catch (Exception ex) { Logger.Error($"Couldn't launch Gorilla Tag through Steam: {ex.Message}"); }
            };
        }

        private void DrawPlayButton(Graphics g)
        {
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var color = !CanPlay ? Color.FromArgb(110, 110, 110) : playHover ? Color.FromArgb(30, 150, 240) : Theme.Accent;
            using var circle = new SolidBrush(color);
            using var arrow = new SolidBrush(CanPlay ? Color.White : Color.FromArgb(170, 170, 170));
            g.FillEllipse(circle, PlayArea);
            int x = PlayArea.X, y = PlayArea.Y;
            g.FillPolygon(arrow, new[] { new Point(x + 18, y + 13), new Point(x + 36, y + 24), new Point(x + 18, y + 35) });
        }

        // Download progress, on the right side of the bottom bar.
        private void DrawDownload(Graphics g)
        {
            const int width = 360;
            int x = player.Width - width - 30;
            using var track = new SolidBrush(Color.FromArgb(120, 120, 120));
            using var fill = new SolidBrush(Theme.Accent);
            Draw(g, "DOWNLOADING. . .", Theme.Strong, Color.White, new RectangleF(x, 24, width - 60, 22));
            Draw(g, progressBar.Value + "%", Theme.Strong, Color.White, new RectangleF(x + width - 60, 24, 60, 22), StringAlignment.Far);
            g.FillRectangle(track, x, 54, width, 8);
            g.FillRectangle(fill, x, 54, width * progressBar.Value / 100, 8);
        }

        // Square buttons added straight to the form, so they sit flush in the corner.
        private void AddCaptionButtons()
        {
            var actions = new (string glyph, string plain, Action click)[]
            {
                ("\uE921", "—", () => WindowState = FormWindowState.Minimized),
                ("\uE922", "□", ToggleMaximize),
                ("\uE8BB", "✕", Close)
            };
            var font = Theme.HasIconFont ? new Font("Segoe MDL2 Assets", 8f) : Theme.Body;
            for (int i = 0; i < actions.Length; i++)
            {
                var action = actions[i];
                var b = new Button
                {
                    Text = Theme.HasIconFont ? action.glyph : action.plain, Font = font, TabStop = false,
                    Size = new Size(40, 40), Anchor = AnchorStyles.Top | AnchorStyles.Right,
                    Location = new Point(ClientSize.Width - 40 * (3 - i), 0)
                };
                Theme.Style(b);
                b.ForeColor = Theme.Text;
                b.TextAlign = ContentAlignment.MiddleCenter;
                if (i == 2) b.MouseEnter += (s, e) => b.ForeColor = Color.FromArgb(232, 17, 35); // close turns red
                else b.MouseEnter += (s, e) => b.ForeColor = Theme.Accent;
                b.Click += (s, e) => action.click();
                Controls.Add(b);
                b.BringToFront();
            }
        }

        private static FlowLayoutPanel Bar(params Control[] controls)
        {
            var bar = new FlowLayoutPanel
            {
                Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
                Padding = new Padding(0, 8, 0, 0)
            };
            bar.Controls.AddRange(controls);
            return bar;
        }

        private Control BuildHeader()
        {
            var header = new TableLayoutPanel
            {
                Dock = DockStyle.Top, Height = 52, ColumnCount = 3, RowCount = 1,
                BackColor = Theme.Chrome, Padding = new Padding(16, 10, 8, 0)
            };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            header.Controls.Add(new Label { Text = "Gorilla Tag folder", AutoSize = true, Margin = new Padding(0, 8, 12, 0) }, 0, 0);
            textBoxDirectory = new TextBox
            {
                ReadOnly = true, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Window,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top, Margin = new Padding(0, 4, 8, 0)
            };
            header.Controls.Add(textBoxDirectory, 1, 0);
            var browse = Theme.Button("Browse…", buttonFolderBrowser_Click);
            browse.Margin = Padding.Empty;
            header.Controls.Add(browse, 2, 0);
            return header;
        }

        private Control BuildStatusBar()
        {
            var bar = new Panel { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(20, 0, 16, 0) };
            labelStatus = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.Muted, AutoEllipsis = true, UseMnemonic = false };
            progressBar = new ProgressBar { Dock = DockStyle.Right, Width = 200, Visible = false };
            bar.Controls.Add(labelStatus);
            bar.Controls.Add(progressBar);
            return bar;
        }

        private static FlowLayoutPanel Column(string title, params Control[] controls)
        {
            var column = new FlowLayoutPanel
            {
                FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false,
                Margin = new Padding(0, 0, 32, 0)
            };
            column.Controls.Add(new Label { Text = title, Font = Theme.Strong, AutoSize = true, Margin = new Padding(0, 4, 0, 8), UseMnemonic = false });
            foreach (var c in controls)
            {
                if (c is Button b) { b.AutoSize = false; b.Size = new Size(180, 32); }
                column.Controls.Add(c);
            }
            return column;
        }

        private Control BuildUtilitiesPage(Image banana)
        {
            modsButton = Theme.Button("Disable mods", modsButton_Click);
            var page = new ScrollingFlow { AutoScroll = true };
            page.Controls.Add(Column("Mods",
                modsButton,
                Theme.Button("Backup manager", button6_Click),
                Theme.Button("Install external mod", button7_Click),
                Theme.Button("Uninstall all mods", buttonUninstallAll_Click)));
            page.Controls.Add(Column("Folders",
                Theme.Button("Game folder", buttonOpenGameFolder_Click),
                Theme.Button("Config folder", buttonOpenConfigFolder_Click),
                Theme.Button("Plugins folder", buttonOpenBepInExFolder_Click),
                Theme.Button("Game log folder", button8_Click)));
            page.Controls.Add(Column("Community",
                Theme.Button("Modding guides", button2_Click),
                Theme.Button("Join the Discord", buttonDiscordLink_Click),
                new PictureBox { Image = banana, Size = new Size(96, 84), SizeMode = PictureBoxSizeMode.Zoom }));
            return page;
        }

        private Control BuildPatchPage()
        {
            var page = new Panel();
            var table = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            Label Row(string name)
            {
                table.Controls.Add(new Label { Text = name, AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(0, 2, 0, 2) });
                var value = new Label { AutoSize = true, Margin = new Padding(0, 2, 0, 2), UseMnemonic = false };
                table.Controls.Add(value);
                return value;
            }
            platformValue = Row("Version type");
            patchedValue = Row("Patched");
            patchedValue.Font = Theme.Strong;
            loaderValue = Row("Mod loader");
            modsValue = Row("Mods");
            pluginCountValue = Row("Plugin files");
            buildValue = Row("Game build (Steam)");
            updatedValue = Row("Game last updated");
            unityValue = Row("Unity version");

            var notesBar = new Panel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 8, 0, 4) };
            var refresh = Theme.Button("Refresh", (s, e) => { releaseNotesLoaded = false; RefreshGameInfo(); LoadReleaseNotes(); });
            refresh.AutoSize = false;
            refresh.MinimumSize = Size.Empty;
            refresh.Width = 100;
            refresh.Dock = DockStyle.Right;
            notesBar.Controls.Add(refresh);
            notesBar.Controls.Add(new Label { Text = "Mod Manager release notes", Font = Theme.Strong, AutoSize = true, Dock = DockStyle.Left });

            releaseNotes = new QuietRichTextBox { Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Window, ForeColor = Theme.Text };
            releaseNotes.LinkClicked += (s, e) => System.Diagnostics.Process.Start(e.LinkText);

            page.Controls.Add(releaseNotes);
            page.Controls.Add(notesBar);
            page.Controls.Add(table);
            return page;
        }
    }
}
