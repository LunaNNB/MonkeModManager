using MonkeModManager.Internals;
using MonkeModManager.Internals.SimpleJSON;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MonkeModManager
{
    public partial class Form1 : Form
    {
        public static Form1 instance;
        private string DefaultOculusInstallDirectory = @"C:\Program Files\Oculus\Software\Software\another-axiom-gorilla-tag"; // Default Oculus Install Directory
        private string DefaultSteamInstallDirectory = @"C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag"; // Default Steam Install Directory
        public static string InstallDirectory = @""; // Install Directory Of Gorilla Tag
        Dictionary<string, int> groups = []; // All mod groups?
        private List<ReleaseInfo> releases; // all ReleaseInfo's
        private bool modsDisabled;
        private int CurrentVersion = 18; // actual version is just below // (big changes update).(Feature update).(minor update).(hotfix) // i forget to forget fun fact
        public const string VersionNumber = "2.7.2.2";
        private string currentMod;

        public Form1() => InitializeComponent();

        private void buttonFolderBrowser_Click(object sender, EventArgs e)
        {
            using var fileDialog = new OpenFileDialog();
            fileDialog.FileName = "Gorilla Tag.exe";
            fileDialog.Filter = "Exe Files (.exe)|*.exe|All Files (*.*)|*.*";
            fileDialog.FilterIndex = 1;
            if (fileDialog.ShowDialog() == DialogResult.OK)
            {
                string path = fileDialog.FileName;
                if (Path.GetFileName(path).Equals("Gorilla Tag.exe"))
                {
                    InstallDirectory = Path.GetDirectoryName(path);
                    textBoxDirectory.Text = InstallDirectory;
                    EditConfig(InstallDirectory);
                    GetInstalledMods();
                    RefreshGameInfo();
                    Logger.Info($"Gorilla Tag version type: {GameInfo.DetectPlatform(InstallDirectory)}");
                }
                else
                    MessageBox.Show(@"That's not Gorilla Tag, please try again.", "Error!", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private async void buttonInstall_Click(object sender, EventArgs e) => await Install();

        private async Task Install()
        {
            buttonInstall.Enabled = false;
            List<string> done = [];
            List<string> failed = [];
            try
            {
                var selected = releases.Where(x => x.Install).ToList();
                Logger.Info($"Starting install of {selected.Count} item(s)...");
                foreach (ReleaseInfo release in selected)
                {
                    currentMod = release.Name;
                    try
                    {
                        await InstallRelease(release);
                        done.Add(release.Name);
                    }
                    catch (Exception ex)
                    {
                        failed.Add(release.Name);
                        Logger.Error($"{release.Name} failed: {ex.Message}");
                        if (release.Name.Contains("BepInEx"))
                        {
                            Logger.Error("Stopped: the other mods need BepInEx.");
                            break;
                        }
                    }
                }

                GetInstalledMods();
                if (done.Count > 0) ConfigFix();

                if (failed.Count == 0)
                {
                    UpdateStatus("Install complete!");
                    Notify("Downloads finished", $"Installed: {string.Join(", ", done)}");
                }
                else
                {
                    UpdateStatus($"Finished with {failed.Count} failure(s). See the activity log.");
                    Notify("Some downloads failed", $"Failed: {string.Join(", ", failed)}", true);
                    MessageBox.Show($"These didn't install: {string.Join(", ", failed)}\n\nCheck the activity log for the reason. If it keeps happening, go to discord.gg/monkemod and tell 'Ngbatz'.", "Error!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            catch (Exception ex)
            {
                Logger.Error($"Install stopped at {currentMod}: {ex.Message}");
                Notify("Install stopped", ex.Message, true);
            }
            finally
            {
                downloading = false;
                player.Render();
                buttonInstall.Enabled = true;
                RefreshGameInfo();
            }
        }

        private async Task InstallRelease(ReleaseInfo release)
        {
            var before = PluginFiles().ToDictionary(f => f, File.GetLastWriteTimeUtc);
            UpdateStatus($"Downloading {release.Name}");
            byte[] file = await DownloadFile(release.Link, release.Name);
            string fileName = Path.GetFileName(release.Link);
            Logger.Success($"Downloaded {release.Name} ({fileName}, {file.Length / 1024.0:N0} KB)");

            UpdateStatus($"Installing {release.Name}");
            if (Path.GetExtension(fileName).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            {
                if (file.Length < 2 || file[0] != 'M' || file[1] != 'Z')
                    throw new InvalidDataException("The download isn't a DLL file.");

                string dir = release.InstallLocation == null
                    ? Path.Combine(InstallDirectory, @"BepInEx\plugins", Regex.Replace(release.Name, @"\s+", string.Empty))
                    : Path.Combine(InstallDirectory, release.InstallLocation);
                Directory.CreateDirectory(dir);
                string target = Path.Combine(dir, fileName);
                File.WriteAllBytes(target, file);

                if (!File.ReadAllBytes(target).SequenceEqual(file))
                    throw new IOException("The saved file doesn't match the download.");

                // Remove an old loose copy, unless that's the file just written.
                string loose = Path.Combine(InstallDirectory, @"BepInEx\plugins", fileName);
                if (!Path.GetFullPath(loose).Equals(Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase) && File.Exists(loose))
                    File.Delete(loose);
            }
            else
            {
                if (file.Length < 2 || file[0] != 'P' || file[1] != 'K')
                    throw new InvalidDataException("The download isn't a zip file.");
                string destination = release.InstallLocation != null ? Path.Combine(InstallDirectory, release.InstallLocation) : InstallDirectory;
                await Task.Run(() => UnzipFile(file, destination)); // checks each extracted file's size
            }
            Remember(release, before);
            Logger.Success($"Installed and checked {release.Name}");
        }

        private void UnzipFile(byte[] data, string directory)
        {
            using MemoryStream ms = new(data);
            using var unzip = new Unzip(ms);
            unzip.ExtractToDirectory(directory);
        }

        private async Task<byte[]> DownloadFile(string url, string name)
        {
            using WebClient client = new() { Proxy = null };
            client.Headers[HttpRequestHeader.UserAgent] = "Monke-Mod-Manager";

            progressBar.Value = 0;
            downloading = true;
            player.Render();
            client.DownloadProgressChanged += (s, e) =>
            {
                progressBar.Value = Math.Min(100, Math.Max(0, e.ProgressPercentage));
                labelStatus.Text = $"Downloading {name} {e.ProgressPercentage}%";
            };

            byte[] data = await client.DownloadDataTaskAsync(new Uri(url));

            if (data.Length == 0) throw new InvalidDataException("The download was empty.");
            if (long.TryParse(client.ResponseHeaders?[HttpResponseHeader.ContentLength], out long expected) && expected != data.Length)
                throw new InvalidDataException($"Incomplete download: got {data.Length} of {expected} bytes.");
            return data;
        }

        void buttonDiscordLink_Click(object sender, EventArgs e) => Process.Start("https://discord.gg/monkemod");

        private void buttonOpenGameFolder_Click(object sender, EventArgs e)
        {
            if (Directory.Exists(InstallDirectory))
                Process.Start(InstallDirectory); // hmm very useful // agreed just like whats below us
        }

        private void buttonOpenConfigFolder_Click(object sender, EventArgs e)
        {
            var configDirectory = Path.Combine(InstallDirectory, @"BepInEx\config");
            if (Directory.Exists(configDirectory))
                Process.Start(configDirectory);
        }

        private void buttonOpenBepInExFolder_Click(object sender, EventArgs e)
        {
            var pluginsDirectory = Path.Combine(InstallDirectory, "BepInEx/plugins");
            if (Directory.Exists(pluginsDirectory))
                Process.Start(pluginsDirectory);
        }
        void buttonUninstallAll_Click(object sender, EventArgs e)
        {
            var confirmResult = MessageBox.Show(
                "You are about to delete all your mods. This cannot be undone!\n\nAre you sure you wish to continue?",
                "Confirm Delete",
                MessageBoxButtons.YesNo);
            if (confirmResult == DialogResult.Yes)
            {
                UpdateStatus("Removing all mods");

                var pluginsPath = Path.Combine(InstallDirectory, @"BepInEx\plugins");

                try
                {
                    foreach (var d in Directory.GetDirectories(pluginsPath))
                    {
                        Directory.Delete(d, true);
                    }

                    foreach (var f in Directory.GetFiles(pluginsPath))
                    {
                        File.Delete(f);
                    }
                }
                catch (Exception ex)
                {
                    MessageBox.Show($@"Something went wrong! Error: {ex}", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    UpdateStatus("Failed to remove mods.");
                    return;
                }

                UpdateStatus("All mods removed successfully!");
                GetInstalledMods();
            }
        }
        void Form1_Load(object sender, EventArgs e)
        {
            instance = this;
            InitFeatures();
            Logger.Info($"Monke Mod Manager v{VersionNumber} started.");

            CheckForUpdates();

            InstallDirectory = Properties.Settings.Default.InstallDirectory;

            releases = [];

            labelVersion.Text = $@"Monke Mod Manager v{VersionNumber}";

            if (InstallDirectory != @"" && File.Exists(Path.Combine(InstallDirectory, "Gorilla Tag.exe")))
            {
                textBoxDirectory.Text = InstallDirectory;
            }
            else if (File.Exists(Path.Combine(DefaultSteamInstallDirectory, "Gorilla Tag.exe")))
            {
                InstallDirectory = DefaultSteamInstallDirectory;
                textBoxDirectory.Text = InstallDirectory;
                EditConfig(InstallDirectory);
            }
            else if (File.Exists(Path.Combine(DefaultOculusInstallDirectory, "Gorilla Tag.exe")))
            {
                InstallDirectory = DefaultOculusInstallDirectory;
                textBoxDirectory.Text = InstallDirectory;
                EditConfig(InstallDirectory);
            }
            else
            {
                ShowErrorFindingDirectoryMessage();
            }

            ConfigFix();
            Logger.Info($"Gorilla Tag version type: {GameInfo.DetectPlatform(InstallDirectory)}");
            var refresh = new System.Windows.Forms.Timer(components) { Interval = 10000 };
            refresh.Tick += (s, a) => GetInstalledMods();
            refresh.Start();
            GetInstalledMods();
            new Thread(LoadRequiredPlugins).Start();
            StartBannerSync();
            StartDiscord();
        }

        private void UpdateStatus(string status)
        {
            Logger.Info(status);
            this.Invoke((MethodInvoker)(() =>
            {
                //Invoke so we can call from any thread
                labelStatus.Text = status;
            }));
        }

        private CookieContainer PermCookie;
        private string DownloadSite(string URL)
        {
            try
            {
                PermCookie ??= new CookieContainer();
                HttpWebRequest RQuest = (HttpWebRequest)HttpWebRequest.Create(URL);
                RQuest.Method = "GET";
                RQuest.KeepAlive = true;
                RQuest.CookieContainer = PermCookie;
                RQuest.ContentType = "application/x-www-form-urlencoded";
                RQuest.Referer = "";
                RQuest.UserAgent = "Monke-Mod-Manager";
                RQuest.Proxy = null;
                HttpWebResponse Response = (HttpWebResponse)RQuest.GetResponse();
                StreamReader Sr = new(Response.GetResponseStream());
                string Code = Sr.ReadToEnd();
                Sr.Close();
                return Code;
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    ex.Message.Contains("403")
                        ? "Failed to fetch info, GitHub has most likely rate limited you, please check back in 15 - 30 minutes"
                        : "Failed to fetch info, please check your internet connection. If this persists contact \"ngbatz\" on discord via GTMG (https://discord.gg/monkemod)", this.Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                MessageBox.Show(@"You will still be able to use MMM but you won't be able to install mods.", this.Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                UpdateStatus("Failed to fetch info");
                return null;
            }
        }

        private void LoadReleases()
        {
            JSONNode decodedGroups = JSON.Parse(DownloadSite("https://raw.githubusercontent.com/ngbatzyt/MonkeModInfo/master/groupinfo.json?nocache={DateTime.Now:ddMMyyyyHHmmss}"));
            JSONNode decodedMods = null;

            decodedMods = JSON.Parse(DownloadSite($"https://raw.githubusercontent.com/ngbatzyt/MonkeModInfo/master/modinfo.json?nocache={DateTime.Now:ddMMyyyyHHmmss}"));


            var allMods = decodedMods.AsArray;
            var allGroups = decodedGroups.AsArray;

            for (int i = 0; i < allMods.Count; i++)
            {
                JSONNode current = allMods[i];
                ReleaseInfo release = new(current["name"], current["author"], current["version"], current["group"], current["download_url"], current["install_location"], current["git_path"],
                    current["mod"], current["dependencies"].AsArray);
                releases.Add(release);
            }


            IOrderedEnumerable<KeyValuePair<string, JSONNode>> keyValuePairs = allGroups.Linq.OrderBy(x => x.Value["rank"]);
            for (int i = 0; i < allGroups.Count; i++)
            {
                JSONNode current = allGroups[i];
                if (releases.Any(x => x.Group == current["name"]))
                {
                    groups.Add(current["name"], groups.Count());
                }
            }
            groups.Add("Uncategorized", groups.Count());

            foreach (ReleaseInfo release in releases)
            {
                foreach (string dep in release.Dependencies)
                {
                    releases.Where(x => x.Name == dep).FirstOrDefault()?.Dependents.Add(release.Name);
                }
            }
        }

        public void ConfigFix()
        {
            // Don't create a BepInEx folder on an unpatched game: its presence is how "Patched" is decided.
            if (!File.Exists(Path.Combine(InstallDirectory, "BepInEx", "core", "BepInEx.dll"))) return;

            var conf = Path.Combine(InstallDirectory, @"BepInEx\config\BepInEx.cfg");
            if (!File.Exists(conf))
            {
                Directory.CreateDirectory(Path.Combine(InstallDirectory, @"BepInEx", "config"));
                var eggs = DownloadSite("https://github.com/NgbatzYT/MonkeModInfo/raw/refs/heads/master/BepInEx.cfg");
                if (eggs != null) File.WriteAllText(conf, eggs);

            }

            string c = File.ReadAllText(conf);
            if (!c.Contains("HideManagerGameObject = false")) return;


            string e = c.Replace("HideManagerGameObject = false", "HideManagerGameObject = true");
            File.WriteAllText(conf, e);
        }

        private void LoadRequiredPlugins()
        {
            try
            {
                UpdateStatus("Getting latest version info...");
                LoadReleases();
                this.Invoke((MethodInvoker)(() =>
                {
                    BuildTiles();
                    buttonInstall.Enabled = true;
                    _ = PreloadAssets();
                }));

                UpdateStatus("Release info updated!");
                GetInstalledMods();
            }
            catch (Exception e)
            {
                Invoke((MethodInvoker)FinishLoading);
                Logger.Error($"Couldn't load the mod list: {e.Message}");
                MessageBox.Show(e.Message, "Error!");
                return;
            }
        }

        private void NotFoundHandler()
        {
            bool found = false;
            while (found == false)
            {
                using var fileDialog = new OpenFileDialog();
                fileDialog.FileName = "Gorilla Tag.exe";
                fileDialog.Filter = "Exe Files (.exe)|*.exe|All Files (*.*)|*.*";
                fileDialog.FilterIndex = 1;
                if (fileDialog.ShowDialog() == DialogResult.OK)
                {
                    string path = fileDialog.FileName;
                    if (Path.GetFileName(path).Equals("Gorilla Tag.exe"))
                    {
                        InstallDirectory = Path.GetDirectoryName(path);
                        textBoxDirectory.Text = InstallDirectory;
                        found = true;
                        EditConfig(InstallDirectory);
                    }
                    else
                        MessageBox.Show(@"That's not Gorilla Tag, please try again.", "Error!", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                else
                    Environment.Exit(0);
            }
        }

        private void ShowErrorFindingDirectoryMessage()
        {
            Program.CloseSplash(); // it would cover the message
            MessageBox.Show("""We couldn't find your Gorilla Tag installation, please press "OK" and point us to it""", "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            NotFoundHandler();
            this.TopMost = true;
        }

        private void EditConfig(string e)
        {
            Properties.Settings.Default.InstallDirectory = e;
            Properties.Settings.Default.Save();
            InstallDirectory = Properties.Settings.Default.InstallDirectory;
        }

        private void button2_Click(object sender, EventArgs e)
        {
            Process.Start("https://gorillatagmodding.ngbatzstudios.com/#/");
        }
        private void modsButton_Click(object sender, EventArgs e)
        {
            if (modsDisabled)
            {
                if (!File.Exists(Path.Combine(InstallDirectory, "mods.disable")))
                    return;
                File.Move(Path.Combine(InstallDirectory, "mods.disable"), Path.Combine(InstallDirectory, "winhttp.dll"));
                modsDisabled = false;
                UpdateModsButton();
                UpdateStatus("Enabled mods!");
            }
            else
            {
                if (!File.Exists(Path.Combine(InstallDirectory, "winhttp.dll")))
                    return;
                File.Move(Path.Combine(InstallDirectory, "winhttp.dll"), Path.Combine(InstallDirectory, "mods.disable"));
                modsDisabled = true;
                UpdateModsButton();
                UpdateStatus("Disabled mods!");
            }
        }


        private void CheckForUpdates()
        {
            const string updateFile = "https://raw.githubusercontent.com/LunaNNB/ManagerInfo/main/update";
            const string downloadPage = "https://github.com/LunaNNB/ManagerInfo/releases/latest";
            try
            {
                UpdateStatus("Checking for updates...");
                using var client = new WebClient();
                client.Headers[HttpRequestHeader.UserAgent] = "Monke-Mod-Manager";
                if (Convert.ToInt16(client.DownloadString(updateFile).Trim()) <= CurrentVersion) return;

                this.Invoke((MethodInvoker)(() =>
                {
                    Program.CloseSplash(); // it would cover the message
                    MessageBox.Show(@"You have an old version of MMM.", @"Update Available", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    Process.Start(downloadPage);
                    Environment.Exit(0);
                }));
            }
            catch (Exception ex) // offline, or no update file yet: carry on
            {
                Logger.Error($"Couldn't check for updates: {ex.Message}");
            }
        }

        private void button6_Click(object sender, EventArgs e) // Backup manager button
        {
            BackupManager b = new();
            b.ShowDialog();
        }

        private void button5_Click(object sender, EventArgs e)
        {
            GetInstalledMods();
        }

        private void button7_Click(object sender, EventArgs e) => ImportMods();

        private void button8_Click(object sender, EventArgs e)
        {
            var logDirectory = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE"), "AppData\\LocalLow\\Another Axiom\\Gorilla Tag");
            if (Directory.Exists(logDirectory))
                Process.Start(logDirectory);
        }
    }
}
