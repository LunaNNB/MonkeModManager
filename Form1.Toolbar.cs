using MonkeModManager.Internals;
using System.Drawing;
using System.Windows.Forms;

namespace MonkeModManager
{
    // The "Uninstall all mods" button on the bottom bar, shown on Manage Add-ons.
    public partial class Form1
    {
        private bool uninstallHover;

        private bool UninstallShown => current == 0 && !downloading;
        private Rectangle UninstallArea => new(player.Width - 200, 29, 170, 32);

        private void DrawUninstall(Graphics g)
        {
            using var fill = new SolidBrush(Color.FromArgb(uninstallHover ? 90 : 50, Color.White));
            g.FillRectangle(fill, UninstallArea);
            if (uninstallHover)
            {
                using var edge = new Pen(Color.FromArgb(150, Color.White), 2);
                g.DrawRectangle(edge, UninstallArea);
            }
            Draw(g, "Uninstall all mods", Theme.Body, Color.White, UninstallArea, StringAlignment.Center);
        }

        private void BuildUninstallButton()
        {
            void Hover(bool now)
            {
                if (now == uninstallHover) return;
                uninstallHover = now;
                player.Cursor = now ? Cursors.Hand : playHover && CanPlay ? Cursors.Hand : Cursors.Default;
                player.Render();
            }
            player.MouseMove += (s, e) => Hover(UninstallShown && UninstallArea.Contains(e.Location));
            player.MouseLeave += (s, e) => Hover(false);
            player.MouseClick += (s, e) =>
            {
                if (e.Button != MouseButtons.Left || !UninstallShown || !UninstallArea.Contains(e.Location)) return;
                Hover(false); // the confirmation box takes the mouse away
                buttonUninstallAll_Click(this, System.EventArgs.Empty);
            };
        }
    }
}
