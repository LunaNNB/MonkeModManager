using MonkeModManager.Internals;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace MonkeModManager
{
    public partial class Form1
    {
        private static bool WantDark()
        {
            var mode = Properties.Settings.Default.ThemeMode;
            if (mode != "System") return mode != "Light";
            try
            {
                return !(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 0) is int light && light == 1);
            }
            catch (Exception) { return true; }
        }

        private static Color PaneTint => Theme.Dark ? Color.FromArgb(150, 70, 70, 70) : Color.FromArgb(215, 232, 232, 232);

        // Switches every control that is already on screen over to the other colours.
        private void ApplyMode()
        {
            bool dark = WantDark();
            if (dark == Theme.Dark) return;
            var before = Theme.Swappable;
            Theme.Use(dark);
            var map = new Dictionary<int, Color>();
            var after = Theme.Swappable;
            for (int i = 0; i < before.Length; i++) map[before[i].ToArgb()] = after[i];

            FinishSlide();
            Recolor(this, map);
            rail.Tint = PaneTint;
            ColorSearch();
            installedBuilt = null;
            downloadsBuilt = -1;
            BuildTabs();
            ApplyBackground();
            rail.Render();
        }

        private static void Recolor(Control control, Dictionary<int, Color> map)
        {
            if (map.TryGetValue(control.BackColor.ToArgb(), out var back)) control.BackColor = back;
            if (map.TryGetValue(control.ForeColor.ToArgb(), out var fore)) control.ForeColor = fore;
            if (control is Button b && map.TryGetValue(b.FlatAppearance.MouseOverBackColor.ToArgb(), out var hover))
                b.FlatAppearance.MouseOverBackColor = b.FlatAppearance.MouseDownBackColor = hover;
            foreach (Control child in control.Controls) Recolor(child, map);
            control.Invalidate();
        }

        private static Label Heading(string text) => new()
        {
            Text = text, Font = new Font("Segoe UI Light", 16f), AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 12, 0, 6)
        };

        private static Label Note(string text) => new() { Text = text, AutoSize = true, UseMnemonic = false, Margin = new Padding(3, 4, 0, 2), Font = new Font("Segoe UI", 9.75f) };

        private static Label Link(string text, EventHandler click)
        {
            var link = new Label
            {
                Text = text, AutoSize = true, UseMnemonic = false, Cursor = Cursors.Hand, ForeColor = Theme.Accent,
                Font = new Font("Segoe UI", 9.75f), Margin = new Padding(3, 4, 16, 6)
            };
            link.MouseEnter += (s, e) => link.ForeColor = Theme.Muted;
            link.MouseLeave += (s, e) => link.ForeColor = Theme.Accent;
            if (click != null) link.Click += click;
            return link;
        }

        private static ToggleSwitch Toggle(bool on, Action<bool> changed)
        {
            var toggle = new ToggleSwitch { Checked = on, Font = new Font("Segoe UI", 9.75f), Margin = new Padding(2, 0, 0, 6) };
            toggle.CheckedChanged += (s, e) =>
            {
                changed(toggle.Checked);
                Properties.Settings.Default.Save();
            };
            return toggle;
        }

        private static FlowLayoutPanel SettingsColumn() =>
            new ScrollingFlow { Dock = DockStyle.Fill, AutoScroll = true, FlowDirection = FlowDirection.TopDown, WrapContents = false };

        private Control BuildSettingsPage()
        {
            var settings = Properties.Settings.Default;
            var left = SettingsColumn();
            var right = SettingsColumn();
            void Add(FlowLayoutPanel column, params Control[] controls) => column.Controls.AddRange(controls);

            textBoxDirectory = new TextBox { ReadOnly = true, Width = 400, BackColor = Theme.Window, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Margin = new Padding(3, 4, 0, 2) };
            Add(left, Heading("Gorilla Tag folder"), textBoxDirectory, Link("Choose where the game is installed", buttonFolderBrowser_Click));

            Add(left, Heading("Appearance"),
                Note("Menu animations"), Toggle(settings.AnimationsEnabled, on => settings.AnimationsEnabled = on),
                Link("Choose a background picture", ChooseBackground_Click), Link("Remove background picture", RemoveBackground_Click));

            developerOptions = [Note("Background gradient"), Toggle(settings.GradientEnabled, on => { settings.GradientEnabled = on; ApplyBackground(); })];
            foreach (var option in developerOptions) option.Visible = DeveloperMode;
            // Sits under "Menu animations", above the two background picture links.
            int below = left.Controls.Count - 2;
            foreach (var option in developerOptions)
            {
                left.Controls.Add(option);
                left.Controls.SetChildIndex(option, below++);
            }

            Add(left, Heading("Mode"));
            foreach (var (mode, text) in new[] { ("Light", "Light"), ("Dark", "Dark"), ("System", "Use system setting") })
            {
                var radio = new FluentRadio { Text = text, Checked = settings.ThemeMode == mode, Font = new Font("Segoe UI", 9.75f), Margin = new Padding(2, 0, 0, 2) };
                radio.CheckedChanged += (s, e) =>
                {
                    if (!radio.Checked) return;
                    settings.ThemeMode = mode;
                    settings.Save();
                    BeginInvoke((MethodInvoker)ApplyMode);
                };
                left.Controls.Add(radio);
            }

            Add(left, Heading("Notifications & Discord"),
                Note("Discord Rich Presence"), Toggle(settings.DiscordEnabled, on => settings.DiscordEnabled = on),
                Link("Send a test notification", (s, e) => Notify("Monke Mod Manager", "Notifications are working.")));

            iconPreview = new PictureBox { Size = new Size(64, 64), SizeMode = PictureBoxSizeMode.Zoom, Margin = new Padding(3, 2, 0, 4) };
            labelVersion = new Label { AutoSize = true, ForeColor = Theme.Muted, Margin = new Padding(3, 2, 0, 0) };
            Add(right, Heading("App icon"), iconPreview, Link("Change icon", ChangeIcon_Click), Link("Use default icon", ResetIcon_Click), labelVersion);
            Add(right, Heading("Developer features"), DeveloperLink());

            logBox = new QuietRichTextBox
            {
                Size = new Size(320, 200), ReadOnly = true, BorderStyle = BorderStyle.None, Margin = new Padding(3, 2, 0, 8),
                BackColor = Theme.Chrome, ForeColor = Theme.Text, DetectUrls = false, Name = "logBox"
            };
            Add(right, Heading("Activity log"), logBox,
                Link("Open log file", (s, e) =>
                {
                    if (System.IO.File.Exists(Logger.FilePath)) System.Diagnostics.Process.Start(Logger.FilePath);
                }),
                Link("Clear log", (s, e) => logBox.Clear()));
            right.Resize += (s, e) => logBox.Width = Math.Max(200, right.ClientSize.Width - 12);

            var page = new TableLayoutPanel { ColumnCount = 2, RowCount = 1 };
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
            page.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
            page.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            page.Controls.Add(left, 0, 0);
            page.Controls.Add(right, 1, 0);
            return page;
        }
    }
}
