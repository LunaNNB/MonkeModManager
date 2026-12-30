using MonkeModManager.Internals;
using System;

namespace MonkeModManager
{
    // Banners uploaded to GitHub appear in the app without a new release.
    public partial class Form1
    {
        // Where the banners live. An empty folder means the top of the repository.
        private const string BannerRepository = "LunaNNB/MonkeBannerInfo";
        private const string BannerFolder = "";

        private void StartBannerSync()
        {
            // Every 10 minutes: GitHub only allows 60 of these requests an hour without signing in.
            var timer = new System.Windows.Forms.Timer(components) { Interval = 600000 };
            timer.Tick += async (s, e) => await SyncBanners();
            timer.Start(); // the first check is part of the loading screen
        }

        private bool syncingBanners;

        private async System.Threading.Tasks.Task SyncBanners(Action<string, int, int> progress = null)
        {
            if (syncingBanners) return;
            syncingBanners = true;
            try
            {
                if (!await BannerSync.Run(BannerRepository, BannerFolder, progress) || IsDisposed) return;
                banners.Clear();
                downloadsSearch = null; // forces the cards to be rebuilt
                installedSignature = null;
                GetInstalledMods();
                if (releasesLoaded) ShowGroup(currentGroup);
                Logger.Success("Banners updated from GitHub.");
            }
            catch (Exception ex) { Logger.Error($"Couldn't update banners: {ex.Message}"); }
            finally { syncingBanners = false; }
        }
    }
}
