using MonkeModManager.Internals;
using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonkeModManager
{
    // The Groove Music style navigation pane: a menu button, search, and the pages.
    public partial class Form1
    {
        private const int Narrow = 48, Wide = 250;
        private const int MenuItem = -2, SearchItem = -3; // rows that aren't pages

        private static bool Expanded => Properties.Settings.Default.SidebarExpanded;
        private static int RailWidth => Expanded ? Wide : Narrow;

        private Form searchWindow;
        private TextBox searchInput;
        private string searchText = "";
        private bool movingSidebar;

        [DllImport("user32.dll")]
        private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);

        // Settings sits at the bottom with Developer just above it; the others stack under the search box, then Folders.
        private Rectangle RailItem(int i) =>
            i == MenuItem ? new(0, 32, Narrow, 48) :
            i == SearchItem ? new(0, 82, rail.Width, 44) :
            i == FoldersItem ? new(0, FoldersTop, rail.Width, 50) :
            new(0, i == 2 ? rail.Height - 56 : i == DeveloperPage ? rail.Height - 106 : 134 + (i == 4 ? 2 : i == CosmeticsPage ? 3 : i) * 50, rail.Width, 50);

        private void BuildRail()
        {
            rail = new GlassWindow { Width = RailWidth };
            var tip = new ToolTip(components);
            var icons = new Font("Segoe MDL2 Assets", 12f);
            var words = new Font("Segoe UI", 10f);
            int hover = -1;
            rail.Draw = g =>
            {
                var ink = Theme.Text;
                void Icon(string glyph, string plain, Rectangle r, Color color) =>
                    Pressable(g, r, () => Draw(g, Theme.HasIconFont ? glyph : plain, icons, color, new RectangleF(0, r.Y, Narrow, r.Height), StringAlignment.Center));

                // The chosen row's blue goes down first, so the press ring stays visible on top of it.
                if (current != CosmeticsPage || cosmeticsAvailable)
                {
                    var row = RailItem(current);
                    var blue = pressed == current ? Color.FromArgb(27, 116, 182) : hover == current ? Color.FromArgb(30, 110, 176) : Color.FromArgb(14, 86, 140);
                    using (var band = new SolidBrush(blue)) g.FillRectangle(band, row);
                    if (hover == current) MonkeModManager.Internals.Reveal.Edges(g, row, pointer.X);
                }
                if (hover != -1 && hover != current && !IsFolderRow(hover) && hover != DeveloperPage && !(hover == SearchItem && Expanded)) DrawHover(g, RailItem(hover), hover == pressed);
                DrawRipple(g);
                if (Expanded) Draw(g, "Monke Mod Manager", Theme.Body, ink, new RectangleF(14, 2, Wide - 20, 28));
                Icon("\uE700", "≡", RailItem(MenuItem), ink);
                if (!Expanded) Icon("\uE721", "?", RailItem(SearchItem), ink);
                for (int i = 0; i < titles.Count; i++)
                {
                    if (i == CosmeticsPage && !cosmeticsAvailable) continue;
                    var r = RailItem(i);
                    var color = i == DeveloperPage ? Theme.Muted : ink; // locked
                    Icon(glyphs[i], titles[i].Substring(0, 1), r, color);
                    if (Expanded) Pressable(g, r, () => Draw(g, titles[i], words, color, new RectangleF(Narrow, r.Y, Wide - Narrow - 8, r.Height)));
                }
                DrawFolders(g, icons, words, hover);
                using var line = new Pen(Color.FromArgb(45, Theme.Hot));
                int bottom = RailItem(DeveloperPage).Y - 6;
                g.DrawLine(line, 12, bottom, rail.Width - 12, bottom);
            };

            int At(Point p)
            {
                if (RailItem(MenuItem).Contains(p)) return MenuItem;
                if (RailItem(SearchItem).Contains(p)) return SearchItem;
                int folder = FolderAt(p);
                if (folder != -1) return folder;
                return Enumerable.Range(0, titles.Count).Where(i => (i != CosmeticsPage || cosmeticsAvailable) && RailItem(i).Contains(p)).DefaultIfEmpty(-1).First();
            }
            void Hover(int now)
            {
                if (now == hover) return;
                hover = now;
                tip.SetToolTip(rail, Expanded || now == -1 ? "" : now == MenuItem ? "Maximize navigation pane" : now == SearchItem ? "Search" : now == FoldersItem ? "Folders" : now == DeveloperPage ? "Developer (coming in a future update)" : now < 0 ? "" : titles[now]);
                rail.Cursor = now == -1 ? Cursors.Default : Cursors.Hand;
                rail.Render();
            }
            rail.MouseMove += (s, e) =>
            {
                bool moved = e.Location != pointer;
                pointer = e.Location;
                int now = At(e.Location);
                if (now != hover) Hover(now);
                else if (moved && now != -1) rail.Render(); // the spotlight follows the cursor
            };
            rail.MouseLeave += (s, e) => { pressed = -1; Hover(-1); };
            rail.MouseDown += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || !AnimationsOn) return;
                pressed = At(e.Location);
                // The glow starts under the finger as soon as the button goes down.
                if (pressed != -1 && pressed != DeveloperPage && !(pressed == SearchItem && Expanded)) StartRipple(pressed, e.Location);
                else rail.Render();
            };
            rail.MouseUp += (s, e) =>
            {
                pressed = -1;
                rail.Render();
            };
            rail.MouseClick += (s, e) =>
            {
                int i = At(e.Location);
                if (i == -1) return;
                if (i == MenuItem) ToggleSidebar();
                else if (i == SearchItem)
                {
                    if (!Expanded) ToggleSidebar();
                    searchWindow.Activate();
                    searchInput.Focus();
                }
                else if (IsFolderRow(i)) ClickFolderRow(i);
                else if (i == DeveloperPage) UpdateStatus("Developer features are coming in a future update.");
                else SelectPage(i);
            };
        }

        private void ToggleSidebar()
        {
            int before = RailWidth;
            Properties.Settings.Default.SidebarExpanded = !Expanded;
            Properties.Settings.Default.Save();
            if (!Expanded) CloseFolders();
            if (!Expanded && searchInput != null) searchInput.Text = ""; // no hidden filter while collapsed
            int change = RailWidth - before;

            // Move the window once, then redraw the glass strips, so nothing is seen half-way.
            // Whatever is growing goes first, so there is never a gap showing the desktop.
            movingSidebar = true;
            if (change > 0)
            {
                rail.Bounds = new Rectangle(Left - before, Top, RailWidth, Height);
                rail.Render();
                DwmFlush(); // on screen before the window moves out of its way
            }
            if (WindowState == FormWindowState.Maximized)
            {
                // Resized where it is: restoring and maximising again would flash the small window.
                var screen = Screen.FromHandle(Handle);
                var area = screen.WorkingArea;
                MaximizedBounds = new Rectangle(area.X - screen.Bounds.X + RailWidth, area.Y - screen.Bounds.Y, area.Width - RailWidth, area.Height - 90);
                SetWindowPos(Handle, IntPtr.Zero, area.X + RailWidth, area.Y, area.Width - RailWidth, area.Height - 90, 0x14); // keep order and focus
            }
            else Bounds = new Rectangle(Left + change, Top, Math.Max(MinimumSize.Width, Width - change), Height);
            Refresh(); // the window is fully drawn before the pane shrinks off it
            DwmFlush();
            movingSidebar = false;
            PlaceGlass();
        }

        // The search box is its own little window, because the glass pane can't take typing.
        private void BuildSearch()
        {
            searchInput = new TextBox { BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10.5f), Location = new Point(10, 8), Width = Wide - 44 };
            searchInput.HandleCreated += (s, e) => SendMessage(searchInput.Handle, 0x1501, (IntPtr)1, "Search add-ons");
            searchInput.TextChanged += (s, e) =>
            {
                searchText = searchInput.Text.Trim();
                if (current != 0 && searchText.Length > 0) SelectPage(0);
                ShowGroup(currentGroup);
                searchInput.Focus();
            };
            searchInput.KeyDown += (s, e) =>
            {
                if (e.KeyCode != Keys.Escape) return;
                searchInput.Text = "";
                e.SuppressKeyPress = true;
                Activate();
            };
            searchWindow = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, Size = new Size(Wide - 24, 36), MinimumSize = new Size(1, 1) };
            searchWindow.FormClosing += (s, e) => { if (e.CloseReason == CloseReason.UserClosing) e.Cancel = true; };
            searchWindow.Controls.Add(searchInput);
            ColorSearch();
        }

        private void ColorSearch()
        {
            if (searchWindow == null) return;
            searchWindow.BackColor = searchInput.BackColor = Theme.Dark ? Color.FromArgb(30, 30, 30) : Color.White;
            searchInput.ForeColor = Theme.Text;
        }

        private void PlaceSearch()
        {
            if (searchWindow == null || !rail.Visible) return;
            if (!Expanded || patchGate != null) { searchWindow.Hide(); return; }
            searchWindow.Bounds = new Rectangle(rail.Left + 12, rail.Top + 86, Wide - 24, 36);
            if (!searchWindow.Visible) searchWindow.Show(rail); // owned by the pane, so it stays on top of it
        }

        private bool Matches(params string[] fields) =>
            searchText.Length == 0 || fields.Any(f => f != null && f.IndexOf(searchText, StringComparison.CurrentCultureIgnoreCase) >= 0);
    }
}
