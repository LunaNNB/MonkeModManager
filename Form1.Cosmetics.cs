using MonkeModManager.Internals;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace MonkeModManager
{
    // The Cosmetics page. It appears once a mod that can use cosmetics is installed.
    public partial class Form1
    {
        private const int CosmeticsPage = 5; // position in the list of pages
        private const string Shirts = "GorillaShirts", Monke = "MonkeCosmetics", Os = "MonkeOS";

        private static readonly Dictionary<string, string[]> CosmeticTypes = new()
        {
            [Shirts] = [".shirt", ".gshirt"],
            [Monke] = [".mcmat", ".mccosmetic", ".gmat", ".gmat+", ".gmatplus", ".material"],
            [Os] = [".holdable", ".hat", ".material", ".badge", ".cmat"]
        };

        private static readonly (string Name, string[] Types)[] OsCategories =
        {
            ("All", null), ("Holdables", [".holdable"]), ("Hats", [".hat"]),
            ("Materials", [".material", ".cmat"]), ("Badges", [".badge"])
        };

        private bool cosmeticsAvailable;
        private string cosmeticMod = Shirts, osCategory = "All";
        private Label cosmeticPicker;
        private FlowLayoutPanel cosmeticTabs, cosmeticList;
        private readonly Queue<string> imports = new();

        private static string PluginsFolder => Path.Combine(InstallDirectory, "BepInEx", "plugins");

        // The mod's .dll (even when switched off), or null if it isn't installed.
        private static string ModFile(string name) =>
            PluginFiles().FirstOrDefault(f => Path.GetFileNameWithoutExtension(f).Equals(name, StringComparison.OrdinalIgnoreCase));

        private void UpdateCosmetics()
        {
            bool available;
            try { available = new[] { "CustomCosmetics", Monke, Shirts, Os }.Any(n => ModFile(n) != null); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }

            if (available != cosmeticsAvailable)
            {
                cosmeticsAvailable = available;
                MinimumSize = new Size(MinimumSize.Width, available ? 610 : 560); // room for the extra sidebar row
                if (available)
                {
                    // Start on a mod that is actually there.
                    cosmeticMod = new[] { Shirts, Monke, Os }.FirstOrDefault(n => ModFile(n) != null) ?? Os;
                    UpdateStatus("Cosmetics unlocked.");
                }
                else if (current == CosmeticsPage) SelectPage(0);
                rail.Render();
            }
            if (cosmeticsAvailable) FillCosmetics();
        }

        private Control BuildCosmeticsPage()
        {
            var page = new Panel { BackColor = Color.Transparent };

            var menu = new ContextMenuStrip { ShowImageMargin = false, Font = new Font("Segoe UI", 11f) };
            foreach (var name in new[] { Shirts, Monke, Os })
                menu.Items.Add(name, null, (s, e) => { cosmeticMod = name; FillCosmetics(); });

            cosmeticPicker = new Label { AutoSize = true, Cursor = Cursors.Hand, Font = new Font("Segoe UI Semibold", 14f), Margin = new Padding(0, 0, 28, 0) };
            cosmeticPicker.Click += (s, e) =>
            {
                menu.BackColor = Theme.Chrome;
                menu.ForeColor = Theme.Text;
                menu.Show(cosmeticPicker, new Point(0, cosmeticPicker.Height));
            };
            var import = Link("Import cosmetic", (s, e) => ChooseCosmetics());
            import.Font = new Font("Segoe UI", 11f);

            var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, WrapContents = false };
            bar.Controls.Add(cosmeticPicker);
            bar.Controls.Add(import);
            cosmeticTabs = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, WrapContents = false };
            foreach (var category in OsCategories)
            {
                var tab = new Label { Text = category.Name, AutoSize = true, Cursor = Cursors.Hand, Margin = new Padding(0, 0, 16, 0) };
                tab.Click += (s, e) => { osCategory = category.Name; FillCosmetics(); };
                cosmeticTabs.Controls.Add(tab);
            }
            cosmeticList = new ScrollingFlow { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };

            page.Controls.Add(cosmeticList);
            page.Controls.Add(cosmeticTabs);
            page.Controls.Add(bar);
            return page;
        }

        private IEnumerable<string> CosmeticFiles()
        {
            string root = PluginsFolder, osFolder = Path.Combine(root, Os);
            if (cosmeticMod == Shirts)
            {
                var dll = ModFile(Shirts);
                root = dll == null ? null : Path.GetDirectoryName(dll);
            }
            else if (cosmeticMod == Os) root = Path.Combine(osFolder, "CustomCosmetics");
            if (root == null || !Directory.Exists(root)) return [];

            var files = Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Where(f => CosmeticTypes[cosmeticMod].Contains(Path.GetExtension(f).ToLowerInvariant()));
            // MonkeOS keeps its materials in its own folder; don't list those twice.
            if (cosmeticMod == Monke)
                files = files.Where(f => !f.StartsWith(osFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
            var wanted = OsCategories.First(c => c.Name == osCategory).Types;
            if (cosmeticMod == Os && wanted != null)
                files = files.Where(f => wanted.Contains(Path.GetExtension(f).ToLowerInvariant()));
            return files.OrderBy(Path.GetFileName).ToList();
        }

        private void FillCosmetics()
        {
            if (cosmeticList == null) return;
            cosmeticPicker.Text = cosmeticMod + "  \u25BE";
            cosmeticTabs.Visible = cosmeticMod == Os;
            foreach (Label tab in cosmeticTabs.Controls)
            {
                tab.Font = tab.Text == osCategory ? TabSelected : TabNormal;
                tab.ForeColor = tab.Text == osCategory ? Theme.Text : Theme.Muted;
            }

            List<string> files;
            try { files = CosmeticFiles().ToList(); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }

            cosmeticList.SuspendLayout();
            foreach (var old in cosmeticList.Controls.Cast<Control>().ToList()) old.Dispose();
            if (files.Count == 0)
                cosmeticList.Controls.Add(new Label
                {
                    Text = ModFile(cosmeticMod) == null ? $"{cosmeticMod} isn't installed." : "Nothing here yet.",
                    AutoSize = true, ForeColor = Theme.Muted
                });
            foreach (var file in files)
            {
                var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, 12) };
                row.Controls.Add(new Label { Text = Path.GetFileNameWithoutExtension(file), Font = new Font("Segoe UI Light", 15f), AutoSize = true, UseMnemonic = false });
                row.Controls.Add(new Label { Text = Path.GetExtension(file), ForeColor = Theme.Muted, AutoSize = true, Margin = new Padding(8, 8, 20, 0) });
                var delete = Link("Delete", (s, e) => AskDeleteCosmetic(file));
                delete.Margin = new Padding(0, 7, 0, 0);
                row.Controls.Add(delete);
                cosmeticList.Controls.Add(row);
            }
            cosmeticList.ResumeLayout();
        }

        private void AskDeleteCosmetic(string file) =>
            Ask("Remove Cosmetic?", $"{Path.GetFileName(file)} will be deleted from your PC.", ["No", "Remove"], choice =>
            {
                if (choice != "Remove") return;
                try { File.Delete(file); }
                catch (Exception ex) { ShowInstallErrorHere(ex); }
                FillCosmetics();
            });

        private void ShowInstallErrorHere(Exception ex)
        {
            Logger.Error("Cosmetic: " + ex.Message);
            OpenModDialog(null, error: ErrorCode(ex));
        }

        private void ChooseCosmetics()
        {
            var all = string.Join(";", CosmeticTypes.Values.SelectMany(t => t).Distinct().Select(t => "*" + t));
            using var dialog = new OpenFileDialog { Filter = $"Cosmetics|{all}|All files|*.*", Multiselect = true };
            if (dialog.ShowDialog() != DialogResult.OK) return;
            imports.Clear();
            foreach (var file in dialog.FileNames) imports.Enqueue(file);
            ImportNextCosmetic();
        }

        // One file at a time, so each question is answered before the next file is looked at.
        private void ImportNextCosmetic()
        {
            while (imports.Count > 0)
            {
                var file = imports.Dequeue();
                var type = Path.GetExtension(file).ToLowerInvariant();
                var fits = CosmeticTypes.Where(m => m.Value.Contains(type)).Select(m => m.Key).ToList();
                if (fits.Count == 0)
                {
                    Ask("Unsupported File", $"{Path.GetFileName(file)} isn't a cosmetic any of these mods can use.", ["Okay"], _ => ImportNextCosmetic());
                    return;
                }
                if (!fits.Contains(cosmeticMod))
                {
                    // Prefer a mod that is installed when more than one could take it.
                    var right = fits.FirstOrDefault(n => ModFile(n) != null) ?? fits[0];
                    Ask("Wrong Mod Selected!", $"You have the wrong mod selected. You can install this cosmetic for {right} but not this one.",
                        ["Continue", "Stop"], choice =>
                        {
                            if (choice != "Continue") { imports.Clear(); return; }
                            cosmeticMod = right;
                            osCategory = "All";
                            if (AddCosmetic(file)) ImportNextCosmetic();
                        });
                    return;
                }
                if (!AddCosmetic(file)) return;
            }
        }

        // Copies the file to where the selected mod looks for it. False when a message is now waiting for an answer.
        private bool AddCosmetic(string file)
        {
            var dll = ModFile(cosmeticMod);
            if (dll == null)
            {
                Ask("Mod Not Installed", $"Install {cosmeticMod} from Download Add-ons first, then import {Path.GetFileName(file)} again.",
                    ["Okay"], _ => ImportNextCosmetic());
                return false;
            }
            try
            {
                var folder = cosmeticMod == Shirts ? Path.Combine(Path.GetDirectoryName(dll), "Shirts")
                    : cosmeticMod == Monke ? Path.Combine(PluginsFolder, Monke, "Cosmetics")
                    : Path.Combine(PluginsFolder, Os, "CustomCosmetics");
                Directory.CreateDirectory(folder);
                var name = Path.GetFileName(file);
                if (name.EndsWith(".gmat+", StringComparison.OrdinalIgnoreCase))
                    name = name.Substring(0, name.Length - 1) + "plus"; // the name MonkeCosmetics looks for
                File.Copy(file, Path.Combine(folder, name), true);
                Logger.Success($"Added {name} to {cosmeticMod}. Restart Gorilla Tag to see it.");
                UpdateStatus($"Added {name} to {cosmeticMod}");
            }
            catch (Exception ex)
            {
                imports.Clear();
                ShowInstallErrorHere(ex);
                return false;
            }
            FillCosmetics();
            return true;
        }
    }
}
