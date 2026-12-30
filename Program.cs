using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace MonkeModManager
{
    static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        private static GlassWindow splash;

        /// <summary>The app icon alone, mid-screen and above everything, for at least 0.45s.</summary>
        private static GlassWindow ShowSplash()
        {
            var custom = Internals.AppIcon.LoadCustom();
            var image = custom != null ? custom.ToBitmap()
                : (System.Drawing.Image)new System.ComponentModel.ComponentResourceManager(typeof(Form1)).GetObject("pictureBox1.Image");
            var area = Screen.FromPoint(Cursor.Position).Bounds;
            splash = new GlassWindow
            {
                Tint = System.Drawing.Color.Transparent, Blur = false, TopMost = true,
                Bounds = new System.Drawing.Rectangle(area.X + area.Width / 2 - 160, area.Y + area.Height / 2 - 90, 320, 180),
                Draw = g =>
                {
                    g.DrawImage(image, 96, 0, 128, 128);
                    using var font = new System.Drawing.Font("Segoe UI", 11.5f, System.Drawing.FontStyle.Regular);
                    using var brush = new System.Drawing.SolidBrush(System.Drawing.Color.White);
                    using var format = new System.Drawing.StringFormat
                    {
                        Alignment = System.Drawing.StringAlignment.Center,
                        LineAlignment = System.Drawing.StringAlignment.Center
                    };
                    // A black box sized to the text, so nothing else gets a background.
                    const string text = "Made with love by Zoe~";
                    var size = g.MeasureString(text, font);
                    var box = new System.Drawing.RectangleF(160 - size.Width / 2 - 6, 132, size.Width + 12, size.Height + 4);
                    g.FillRectangle(System.Drawing.Brushes.Black, box);
                    g.DrawString(text, font, brush, box, format);
                }
            };
            splash.Show();
            splash.Render();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (clock.ElapsedMilliseconds < 450)
            {
                Application.DoEvents();
                System.Threading.Thread.Sleep(10);
            }
            return splash;
        }

        public static void CloseSplash()
        {
            splash?.Dispose();
            splash = null;
        }

        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var splash = ShowSplash();
            var form = new Form1();
            form.Shown += (s, e) => CloseSplash();
            Application.Run(form);
        }
    }
}
