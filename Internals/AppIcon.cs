using System;
using System.Drawing;
using System.IO;
using System.Linq;

namespace MonkeModManager.Internals
{
    /// <summary>User-chosen window, taskbar and notification icon, kept in AppData.</summary>
    internal static class AppIcon
    {
        private static readonly string[] Extensions = [".ico", ".png", ".jpg", ".jpeg", ".bmp"];

        private static string Saved(string ext) => Path.Combine(Logger.DataDirectory, "custom-icon" + ext);

        /// <summary>Returns the custom icon, or null if none is set or it can't be read.</summary>
        public static Icon LoadCustom()
        {
            var path = Extensions.Select(Saved).FirstOrDefault(File.Exists);
            if (path == null) return null;
            try { return Read(path); }
            catch (Exception e)
            {
                Logger.Error($"Couldn't load the custom icon: {e.Message}");
                return null;
            }
        }

        public static Icon Set(string source)
        {
            var ext = Path.GetExtension(source).ToLowerInvariant();
            if (!Extensions.Contains(ext)) throw new InvalidDataException("Pick an .ico, .png, .jpg or .bmp file.");

            var icon = Read(source); // throws before anything is replaced if the file is bad
            var bytes = File.ReadAllBytes(source);
            Reset();
            Directory.CreateDirectory(Logger.DataDirectory);
            File.WriteAllBytes(Saved(ext), bytes);
            return icon;
        }

        public static void Reset()
        {
            foreach (var path in Extensions.Select(Saved).Where(File.Exists)) File.Delete(path);
        }

        private static Icon Read(string path)
        {
            using var stream = new MemoryStream(File.ReadAllBytes(path));
            if (Path.GetExtension(path).Equals(".ico", StringComparison.OrdinalIgnoreCase))
                return new Icon(stream);

            using var image = Image.FromStream(stream);
            using var small = new Bitmap(image, new Size(64, 64));
            return Icon.FromHandle(small.GetHicon());
        }
    }
}
