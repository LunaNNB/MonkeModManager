using MonkeModManager.Internals;
using MonkeModManager.Internals.SimpleJSON;
using System;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Windows.Forms;

namespace MonkeModManager
{
    // Log panel, notifications, custom icon and the Patch info page.
    public partial class Form1
    {
        private const string ReleasesUrl = "https://api.github.com/repos/LunaNNB/ManagerInfo/releases?per_page=8";
        private Icon defaultIcon;
        private bool releaseNotesLoaded;
        private bool releaseNotesLoading;

        private void InitFeatures()
        {
            defaultIcon = Icon;
            Logger.Logged += AppendLog;
            FormClosed += (s, e) =>
            {
                Logger.Logged -= AppendLog;
                notifyIcon.Visible = false; // otherwise a ghost tray icon is left behind
            };
            ApplyIcon(AppIcon.LoadCustom() ?? defaultIcon);
            notifyIcon.Visible = true;

            RestoreDisabledMods();
        }

        // The Disable mods button is gone, so turn mods back on for anyone who left them off.
        private void RestoreDisabledMods()
        {
            try
            {
                var folder = Properties.Settings.Default.InstallDirectory;
                string off = Path.Combine(folder, "mods.disable"), on = Path.Combine(folder, "winhttp.dll");
                if (!File.Exists(off) || File.Exists(on)) return;
                File.Move(off, on);
                Logger.Info("Mods were disabled, so they've been turned back on.");
            }
            catch (Exception ex) { Logger.Error($"Couldn't turn mods back on: {ex.Message}"); }
        }

        private void AppendLog(DateTime time, LogLevel level, string message)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                BeginInvoke((MethodInvoker)(() => AppendLog(time, level, message)));
                return;
            }
            var mark = level == LogLevel.Success ? "✔ " : level == LogLevel.Error ? "✖ " : "";
            logBox.SelectionStart = logBox.TextLength;
            logBox.SelectionColor = level == LogLevel.Success ? Theme.Success : level == LogLevel.Error ? Theme.Error : Theme.Text;
            logBox.AppendText($"{time:HH:mm}  {mark}{message}\n");
            logBox.ScrollToCaret();
        }

        private void Notify(string title, string message, bool failed = false)
        {
            // Windows 10 and 11 show tray balloon tips as toast notifications.
            notifyIcon.ShowBalloonTip(5000, title, message, failed ? ToolTipIcon.Warning : ToolTipIcon.Info);
        }

        private void ApplyIcon(Icon icon)
        {
            Icon = icon;
            notifyIcon.Icon = icon;
            using (var sized = new Icon(icon, 64, 64)) iconPreview.Image = sized.ToBitmap();
            player.Render();
        }

        private void ChangeIcon_Click(object sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog { Filter = "Icons and images|*.ico;*.png;*.jpg;*.jpeg;*.bmp" };
            if (dialog.ShowDialog() != DialogResult.OK) return;
            try
            {
                ApplyIcon(AppIcon.Set(dialog.FileName));
                Logger.Success("App icon changed.");
            }
            catch (Exception ex)
            {
                Logger.Error($"Couldn't use that icon: {ex.Message}");
                MessageBox.Show($"Couldn't use that file as an icon.\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void ResetIcon_Click(object sender, EventArgs e)
        {
            try
            {
                AppIcon.Reset();
                ApplyIcon(defaultIcon);
                Logger.Info("App icon reset to the default.");
            }
            catch (Exception ex) { Logger.Error($"Couldn't reset the icon: {ex.Message}"); }
        }

        private void RefreshGameInfo()
        {
            try
            {
                var info = GameInfo.Read(InstallDirectory);
                platformValue.Text = GameInfo.DetectPlatform(InstallDirectory);
                patchedValue.Text = !info.Found ? "Game folder not set" : info.Patched ? "Yes" : "No";
                patchedValue.ForeColor = info.Found && info.Patched ? Theme.Success : Theme.Error;
                loaderValue.Text = info.Loader;
                modsValue.Text = info.Mods;
                pluginCountValue.Text = info.PluginCount.ToString();
                buildValue.Text = info.SteamBuild;
                updatedValue.Text = info.LastUpdated;
                unityValue.Text = info.UnityVersion;
            }
            catch (Exception ex) { Logger.Error($"Couldn't read game info: {ex.Message}"); }
        }

        private async void LoadReleaseNotes()
        {
            if (releaseNotesLoaded || releaseNotesLoading) return;
            releaseNotesLoading = true;
            releaseNotes.Text = "Loading release notes…";
            try
            {
                using var client = new WebClient { Encoding = Encoding.UTF8 };
                client.Headers[HttpRequestHeader.UserAgent] = "Monke-Mod-Manager";
                var json = JSON.Parse(await client.DownloadStringTaskAsync(new Uri(ReleasesUrl))).AsArray;

                releaseNotes.Clear();
                for (int i = 0; i < json.Count; i++)
                {
                    var release = json[i];
                    string published = release["published_at"];
                    var date = DateTime.TryParse(published, out var d) ? d.ToString("d MMMM yyyy") : "";
                    string body = release["body"];

                    releaseNotes.SelectionFont = Theme.Strong;
                    releaseNotes.AppendText($"Version {(string)release["tag_name"]}   {date}\n");
                    releaseNotes.SelectionFont = Theme.Body;
                    releaseNotes.AppendText((string.IsNullOrWhiteSpace(body) || body == "null"
                        ? "No notes for this release." : body.Replace("\r", "").Trim()) + "\n\n");
                }
                if (json.Count == 0) releaseNotes.Text = "No releases yet.";
                releaseNotes.SelectionStart = 0;
                releaseNotes.ScrollToCaret();
                releaseNotesLoaded = true;
            }
            catch (Exception ex)
            {
                releaseNotes.Text = "Release notes couldn't be loaded. Check your connection (GitHub also limits how often " +
                                    "you can ask), then press Refresh.";
                Logger.Error($"Couldn't load release notes: {ex.Message}");
            }
            finally { releaseNotesLoading = false; }
        }
    }
}
