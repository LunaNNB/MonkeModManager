using MonkeModManager.Internals;
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace MonkeModManager
{
    // Your own picture behind the menus. A copy is kept, so moving the original doesn't matter.
    public partial class Form1
    {
        private static readonly string BackgroundPath = Path.Combine(Logger.DataDirectory, "background.png");
        private Bitmap customBackground, scaledBackground;

        private static Bitmap ReadImage(string path)
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            using var image = Image.FromStream(stream);
            return new Bitmap(image);
        }

        private void LoadBackground()
        {
            try { if (File.Exists(BackgroundPath)) customBackground = ReadImage(BackgroundPath); }
            catch (Exception ex) { Logger.Error($"Couldn't load your background: {ex.Message}"); }
        }

        private void SetBackground(Bitmap image)
        {
            customBackground?.Dispose();
            scaledBackground?.Dispose();
            customBackground = image;
            scaledBackground = null;
            ApplyBackground();
        }

        private void ChooseBackground_Click(object sender, EventArgs e)
        {
            using var dialog = new OpenFileDialog { Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.gif" };
            if (dialog.ShowDialog() != DialogResult.OK) return;
            try
            {
                var image = ReadImage(dialog.FileName);
                Directory.CreateDirectory(Logger.DataDirectory);
                image.Save(BackgroundPath, System.Drawing.Imaging.ImageFormat.Png);
                SetBackground(image);
                Logger.Success("Background changed.");
            }
            catch (Exception ex)
            {
                Logger.Error($"Couldn't use that picture: {ex.Message}");
                MessageBox.Show($"Couldn't use that picture.\n\n{ex.Message}", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void RemoveBackground_Click(object sender, EventArgs e)
        {
            try
            {
                File.Delete(BackgroundPath);
                SetBackground(null);
                Logger.Info("Background removed.");
            }
            catch (Exception ex) { Logger.Error($"Couldn't remove the background: {ex.Message}"); }
        }

        // Fills the window without stretching; resized once per window size to keep drawing fast.
        private void DrawCustomBackground(Graphics g)
        {
            if (scaledBackground == null || scaledBackground.Size != ClientSize)
            {
                scaledBackground?.Dispose();
                scaledBackground = new Bitmap(ClientSize.Width, ClientSize.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using var target = Graphics.FromImage(scaledBackground);
                target.Clear(Color.Black);
                target.InterpolationMode = InterpolationMode.HighQualityBicubic;
                float scale = Math.Max((float)ClientSize.Width / customBackground.Width, (float)ClientSize.Height / customBackground.Height);
                float w = customBackground.Width * scale, h = customBackground.Height * scale;
                target.DrawImage(customBackground, (ClientSize.Width - w) / 2, (ClientSize.Height - h) / 2, w, h);
            }
            g.DrawImage(scaledBackground, new Rectangle(Point.Empty, ClientSize));
        }
    }
}
