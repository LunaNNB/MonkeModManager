using MonkeModManager.Internals;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Windows.Forms;

namespace MonkeModManager
{
    // Adding your own mods from .dll or .zip files.
    public partial class Form1
    {
        private void ImportMods()
        {
            var plugins = Path.Combine(InstallDirectory, "BepInEx", "plugins");
            if (!File.Exists(Path.Combine(InstallDirectory, "BepInEx", "core", "BepInEx.dll")))
            {
                MessageBox.Show("Install BepInEx first, then import your mod.", Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using var dialog = new OpenFileDialog { Filter = "Mods (*.dll, *.zip)|*.dll;*.zip", Multiselect = true };
            if (dialog.ShowDialog() != DialogResult.OK) return;
            if (MessageBox.Show("Mods can run any code on your PC. Only import mods from people you trust.\n\nImport these?",
                    "Warning", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            foreach (var file in dialog.FileNames)
            {
                try
                {
                    Directory.CreateDirectory(plugins);
                    bool done = Path.GetExtension(file).Equals(".zip", StringComparison.OrdinalIgnoreCase)
                        ? ImportZip(file, plugins)
                        : Confirm([Path.Combine(plugins, Path.GetFileName(file))]) && CopyMod(file, plugins);
                    if (done) UpdateStatus($"Imported {Path.GetFileName(file)}");
                }
                catch (Exception ex)
                {
                    Logger.Error($"Couldn't import {Path.GetFileName(file)}: {ex.Message}");
                    MessageBox.Show($"Couldn't import {Path.GetFileName(file)}.\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            installedSignature = null;
            GetInstalledMods();
        }

        private static bool CopyMod(string file, string plugins)
        {
            File.Copy(file, Path.Combine(plugins, Path.GetFileName(file)), true);
            return true;
        }

        private bool Confirm(IEnumerable<string> targets)
        {
            var existing = targets.Where(File.Exists).Select(Path.GetFileName).ToList();
            return existing.Count == 0 || MessageBox.Show($"Replace these files?\n\n{string.Join("\n", existing.Take(10))}",
                Text, MessageBoxButtons.YesNo) == DialogResult.Yes;
        }

        // Zips laid out with a BepInEx folder go into the game folder; others get their own folder in plugins.
        private bool ImportZip(string file, string plugins)
        {
            using var zip = ZipFile.OpenRead(file);
            var entries = zip.Entries.Where(e => e.Name.Length > 0).ToList();
            bool fullLayout = entries.Any(e => e.FullName.Replace('\\', '/').StartsWith("BepInEx/", StringComparison.OrdinalIgnoreCase));
            var root = Path.GetFullPath(fullLayout ? InstallDirectory : Path.Combine(plugins, Path.GetFileNameWithoutExtension(file)))
                .TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;

            var targets = entries.Select(e => new { entry = e, path = Path.GetFullPath(Path.Combine(root, e.FullName)) }).ToList();
            // A crafted zip must not be able to write outside the folder it was meant for.
            if (targets.Any(t => !t.path.StartsWith(root, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("The zip tries to write outside the mod folder.");
            if (!Confirm(targets.Select(t => t.path))) return false;

            foreach (var target in targets)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target.path));
                target.entry.ExtractToFile(target.path, true);
            }
            return true;
        }
    }
}
