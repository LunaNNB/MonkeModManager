using MonkeModManager.Internals;
using System;
using System.Diagnostics;
using System.Drawing;
using System.Threading.Tasks;

namespace MonkeModManager
{
    // The Folders dropdown on the sidebar, with the same effects as the other sidebar buttons.
    public partial class Form1
    {
        private const int FoldersItem = -4, FirstFolder = -10; // folder rows count down from -10
        private const int FolderCount = 4;
        private int FoldersTop => cosmeticsAvailable ? 334 : 284; // moves down to make room for Cosmetics
        private const double DropTime = 167; // milliseconds

        private static readonly string[] FolderNames = { "Game folder", "Config folder", "Plugins folder", "Game log folder" };

        private bool foldersOpen;
        private double foldersShown; // 0 = closed, 1 = open
        private int foldersId;

        private static bool IsFolderRow(int i) => i == FoldersItem || i <= FirstFolder;

        // Rows get shorter in a small window, so they never reach the line above Developer.
        private int FolderHeight => Math.Max(24, Math.Min(36, (RailItem(DeveloperPage).Y - 6 - FoldersTop - 50) / FolderCount));
        private int DropHeight => (int)Math.Round(FolderHeight * FolderCount * foldersShown);

        private Rectangle RowOf(int i) => i <= FirstFolder ? FolderRow(FirstFolder - i) : RailItem(i);

        private Rectangle FolderRow(int n) => new(0, FoldersTop + 50 + n * FolderHeight, rail.Width, FolderHeight);

        private int FolderAt(Point p)
        {
            if (RailItem(FoldersItem).Contains(p)) return FoldersItem;
            if (foldersOpen && Expanded && p.Y < FoldersTop + 50 + DropHeight)
                for (int n = 0; n < FolderCount; n++)
                    if (FolderRow(n).Contains(p)) return FirstFolder - n;
            return -1;
        }

        private void DrawFolders(Graphics g, Font icons, Font words, int hover)
        {
            var header = RailItem(FoldersItem);
            if (hover == FoldersItem) DrawHover(g, header, pressed == FoldersItem);
            Pressable(g, header, () => Draw(g, Theme.HasIconFont ? "\uE8B7" : "F", icons, Theme.Text, new RectangleF(0, header.Y, Narrow, header.Height), StringAlignment.Center));
            if (!Expanded) return;
            Pressable(g, header, () => Draw(g, "Folders", words, Theme.Text, new RectangleF(Narrow, header.Y, Wide - Narrow - 40, header.Height)));
            using (var small = new Font("Segoe MDL2 Assets", 8f))
                Draw(g, Theme.HasIconFont ? foldersOpen ? "\uE70E" : "\uE70D" : foldersOpen ? "^" : "v", small, Theme.Text,
                    new RectangleF(Wide - 44, header.Y, 32, header.Height), StringAlignment.Center);

            if (DropHeight <= 0) return;
            var state = g.Save();
            g.SetClip(new Rectangle(0, header.Bottom, rail.Width, DropHeight));
            for (int n = 0; n < FolderCount; n++)
            {
                var row = FolderRow(n);
                row.Offset(0, DropHeight - FolderHeight * FolderCount); // slides down from under the header
                int item = FirstFolder - n;
                if (hover == item) DrawHover(g, row, pressed == item);
                string name = FolderNames[n];
                Pressable(g, row, () => Draw(g, name, words, Theme.Text, new RectangleF(Narrow, row.Y, Wide - Narrow - 8, row.Height)));
            }
            g.Restore(state);
        }

        private void ClickFolderRow(int item)
        {
            if (item == FoldersItem)
            {
                if (!Expanded) { ToggleSidebar(); SlideFolders(true); }
                else SlideFolders(!foldersOpen);
                return;
            }
            Action<object, EventArgs>[] open =
                { buttonOpenGameFolder_Click, buttonOpenConfigFolder_Click, buttonOpenBepInExFolder_Click, button8_Click };
            open[FirstFolder - item](this, EventArgs.Empty);
        }

        private void CloseFolders()
        {
            foldersId++;
            foldersOpen = false;
            foldersShown = 0;
        }

        private async void SlideFolders(bool open)
        {
            int id = ++foldersId;
            foldersOpen = open;
            double from = foldersShown, to = open ? 1 : 0;
            if (AnimationsOn)
            {
                var clock = Stopwatch.StartNew();
                Stopwatch meter = null;
                int frames = 0;
                double t = 0;
                while (t < 1)
                {
                    await Task.Run(() => WaitForRefresh());
                    if (id != foldersId || IsDisposed) return;
                    t = Math.Min(1, clock.Elapsed.TotalMilliseconds / DropTime);
                    foldersShown = from + (to - from) * (1 - Math.Pow(1 - t, 3));
                    rail.Render();
                    if (meter == null) meter = Stopwatch.StartNew();
                    else frames++;
                }
                CheckFrameRate(frames, meter);
            }
            foldersShown = to;
            rail.Render();
        }
    }
}
