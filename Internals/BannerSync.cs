using MonkeModManager.Internals.SimpleJSON;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace MonkeModManager.Internals
{
    /// <summary>Mirrors the .png files in a GitHub repository folder into AppData.</summary>
    internal static class BannerSync
    {
        public static readonly string CacheFolder = Path.Combine(Logger.DataDirectory, "Banners");

        /// <summary>Returns true if any banner was added, replaced or removed.</summary>
        public static async Task<bool> Run(string repository, string folder, Action<string, int, int> progress = null)
        {
            using var client = new WebClient();
            client.Headers[HttpRequestHeader.UserAgent] = "Monke-Mod-Manager";
            var list = JSON.Parse(await client.DownloadStringTaskAsync($"https://api.github.com/repos/{repository}/contents/{folder}")).AsArray;

            Directory.CreateDirectory(CacheFolder);
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool changed = false;
            for (int i = 0; i < list.Count; i++)
            {
                string name = list[i]["name"], sha = list[i]["sha"], url = list[i]["download_url"];
                if ((string)list[i]["type"] != "file" || !name.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) continue;
                name = Path.GetFileName(name);
                progress?.Invoke(name, i, list.Count);
                wanted.Add(name);

                var target = Path.Combine(CacheFolder, name);
                if (File.Exists(target) && GitHash(File.ReadAllBytes(target)) == sha) continue;

                client.Headers[HttpRequestHeader.UserAgent] = "Monke-Mod-Manager";
                var data = await client.DownloadDataTaskAsync(url);
                if (GitHash(data) != sha) continue; // incomplete or just replaced: try again next time
                File.WriteAllBytes(target, data);
                changed = true;
            }

            foreach (var old in Directory.GetFiles(CacheFolder, "*.png").Where(f => !wanted.Contains(Path.GetFileName(f))))
            {
                File.Delete(old);
                changed = true;
            }
            return changed;
        }

        // The same fingerprint GitHub lists for each file.
        private static string GitHash(byte[] data)
        {
            using var sha = SHA1.Create();
            var bytes = Encoding.ASCII.GetBytes($"blob {data.Length}\0").Concat(data).ToArray();
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "").ToLowerInvariant();
        }
    }
}
