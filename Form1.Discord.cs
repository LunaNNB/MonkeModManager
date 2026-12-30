using MonkeModManager.Internals;

namespace MonkeModManager
{
    public partial class Form1
    {
        private int installedCount;

        // Keeps the Discord status matching the open menu.
        private void StartDiscord()
        {
            var update = new System.Windows.Forms.Timer(components) { Interval = 2000 };
            update.Tick += (s, e) =>
            {
                DiscordPresence.Details = titles[current];
                DiscordPresence.State = installedCount == 1 ? "1 add-on installed" : $"{installedCount} add-ons installed";
            };
            update.Start();
            DiscordPresence.Start();
        }
    }
}
