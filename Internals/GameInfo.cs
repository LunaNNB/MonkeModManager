using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;

namespace MonkeModManager.Internals
{
    /// <summary>What can be read about a Gorilla Tag install from its files.</summary>
    internal sealed class GameInfo
    {
        private const string SteamAppId = "1533390";

        public bool Found;
        public bool Patched;          // a BepInEx folder exists in the game's root folder
        public string Loader = "Not installed";
        public string Mods = "Off";
        public string SteamBuild = "Not available (not a Steam install)";
        public string LastUpdated = "Not available";
        public string UnityVersion = "Not available";
        public int PluginCount;

        /// <summary>Steam or Meta, judged by where the game is installed and what's beside it.</summary>
        public static string DetectPlatform(string root)
        {
            if (string.IsNullOrEmpty(root) || !File.Exists(Path.Combine(root, "Gorilla Tag.exe"))) return "Unknown";
            var path = root.Replace('/', '\\').ToLowerInvariant();

            var steamApps = Directory.GetParent(root)?.Parent?.FullName;
            if (path.Contains("\\steamapps\\") || (steamApps != null && File.Exists(Path.Combine(steamApps, $"appmanifest_{SteamAppId}.acf"))))
                return "Steam";
            if (path.Contains("another-axiom-gorilla-tag") || path.Contains("\\oculus") || path.Contains("\\meta horizon"))
                return "Meta";
            // Moved or copied install: fall back to the Steam library file.
            if (File.Exists(Path.Combine(root, "Gorilla Tag_Data", "Plugins", "x86_64", "steam_api64.dll")))
                return "Steam (probably)";
            return "Unknown";
        }

        public static GameInfo Read(string root)
        {
            var info = new GameInfo();
            if (string.IsNullOrEmpty(root)) return info;

            var exe = Path.Combine(root, "Gorilla Tag.exe");
            info.Found = File.Exists(exe);
            if (!info.Found) return info;

            var bepInEx = Path.Combine(root, "BepInEx");
            info.Patched = Directory.Exists(bepInEx);

            var core = Path.Combine(bepInEx, "core", "BepInEx.dll");
            if (File.Exists(core))
                info.Loader = "BepInEx " + FileVersionInfo.GetVersionInfo(core).FileVersion;
            else if (info.Patched)
                info.Loader = "Folder found, but BepInEx core files are missing";

            if (File.Exists(Path.Combine(root, "mods.disable"))) info.Mods = "Disabled";
            else if (File.Exists(core) && File.Exists(Path.Combine(root, "winhttp.dll"))) info.Mods = "Enabled";

            var plugins = Path.Combine(bepInEx, "plugins");
            if (Directory.Exists(plugins))
                info.PluginCount = Directory.GetFiles(plugins, "*.dll", SearchOption.AllDirectories).Length;

            var unity = FileVersionInfo.GetVersionInfo(exe).ProductVersion;
            if (!string.IsNullOrEmpty(unity)) info.UnityVersion = unity;

            // Steam keeps the manifest two folders up: steamapps\common\Gorilla Tag
            var steamApps = Directory.GetParent(root)?.Parent?.FullName;
            if (steamApps == null) return info;
            var manifest = Path.Combine(steamApps, $"appmanifest_{SteamAppId}.acf");
            if (!File.Exists(manifest)) return info;

            var text = File.ReadAllText(manifest);
            var build = Regex.Match(text, "\"buildid\"\\s+\"(\\d+)\"");
            if (build.Success) info.SteamBuild = build.Groups[1].Value;
            var updated = Regex.Match(text, "\"LastUpdated\"\\s+\"(\\d+)\"");
            if (updated.Success && long.TryParse(updated.Groups[1].Value, out var seconds))
                info.LastUpdated = DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime.ToString("d MMMM yyyy");
            return info;
        }
    }
}
