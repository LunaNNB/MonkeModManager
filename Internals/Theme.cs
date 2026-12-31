using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonkeModManager.Internals
{
    /// <summary>Windows 10 Fluent (light) colours, fonts and control styling.</summary>
    internal static class Theme
    {
        // These change with Light / Dark mode; Use() swaps them.
        public static Color Window, Chrome, Hover, Pressed, Text, Muted, Card, ButtonBack, ButtonHover, Hot, Solid;
        public static bool Dark { get; private set; }

        public static readonly Color Accent = Color.FromArgb(0, 120, 212);
        public static readonly Color AccentHover = Color.FromArgb(16, 110, 190);
        public static readonly Color Success = Color.FromArgb(40, 160, 70);
        public static readonly Color Error = Color.FromArgb(225, 70, 60);

        static Theme() => Use(true);

        private static Color Grey(int v) => Color.FromArgb(v, v, v);

        public static void Use(bool dark)
        {
            Dark = dark;
            Window = Grey(dark ? 45 : 254); // 254, not 255, so it is never confused with plain white
            Chrome = dark ? Grey(24) : Grey(240);
            Hover = Grey(dark ? 62 : 225);
            Pressed = Grey(dark ? 80 : 210);
            Text = Grey(dark ? 242 : 20);
            Muted = Grey(dark ? 160 : 95);
            Card = Grey(dark ? 52 : 228);
            ButtonBack = Grey(dark ? 76 : 204);
            ButtonHover = Grey(dark ? 94 : 185);
            Hot = dark ? Color.White : Color.Black;
            Solid = dark ? Color.Black : Color.White;
        }

        public static Color[] Swappable => [Window, Chrome, Text, Muted, Card, ButtonBack, ButtonHover];

        public static readonly Font Body = new("Segoe UI", 9f);
        public static readonly Font Strong = new("Segoe UI Semibold", 9.75f);
        public static readonly Font Title = new("Segoe UI Light", 18f);

        public static readonly bool HasIconFont = FontFamily.Families.Any(f => f.Name == "Segoe MDL2 Assets");

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr handle, string app, string id);

        public static Button Button(string text, EventHandler click, bool primary = false)
        {
            Button b = new RevealButton
            {
                Text = text,
                AutoSize = true,
                MinimumSize = new Size(120, 32),
                Margin = new Padding(0, 0, 8, 8)
            };
            Style(b, primary);
            if (click != null) b.Click += click;
            return b;
        }

        /// <summary>UWP style: a flat grey fill, an outline under the mouse and a darker fill when pressed.</summary>
        public static void Style(Button b, bool primary = false)
        {
            if (!(b.Tag is string tag && tag == "mmm-uwp"))
            {
                b.Tag = "mmm-uwp";
                b.MouseEnter += (s, e) => b.FlatAppearance.BorderSize = 2;
                b.MouseLeave += (s, e) => b.FlatAppearance.BorderSize = 0;
            }
            // A see-through grey works on both the light and the dark theme.
            var rest = primary ? Accent : Color.FromArgb(70, 128, 128, 128);
            b.FlatStyle = FlatStyle.Flat;
            b.UseVisualStyleBackColor = false;
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.BorderColor = Color.FromArgb(150, 150, 150);
            b.BackColor = b.FlatAppearance.MouseOverBackColor = rest;
            b.FlatAppearance.MouseDownBackColor = primary ? AccentHover : Color.FromArgb(130, 128, 128, 128);
            b.TextAlign = ContentAlignment.MiddleCenter;
            b.Padding = new Padding(8, 0, 8, 0);
            b.Cursor = Cursors.Default;
            b.ForeColor = primary ? Color.White : Text;
        }

        public static void Style(ListView list)
        {
            list.BorderStyle = BorderStyle.None;
            list.BackColor = Window;
            list.ForeColor = Text;
            list.HandleCreated += (s, e) =>
            {
                try { SetWindowTheme(list.Handle, "DarkMode_Explorer", null); }
                catch (DllNotFoundException) { } // not on Windows
                catch (EntryPointNotFoundException) { }
            };
        }

        /// <summary>Restyles an existing designer-built dialog (used by the Backup Manager).</summary>
        public static void Apply(Control root)
        {
            if (root is Form) { root.BackColor = Window; root.ForeColor = Text; root.Font = Body; }
            foreach (Control c in root.Controls)
            {
                if (c is Button b) Style(b);
                else if (c is ListView l) Style(l);
                Apply(c);
            }
        }
    }

}