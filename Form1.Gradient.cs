using System;
using System.IO;
using System.Runtime.InteropServices;

namespace MonkeModManager
{
    // The background gradient: on by default, except on PCs with less than 8 GB of RAM.
    public partial class Form1
    {
        private static bool GradientOn => Properties.Settings.Default.GradientEnabled;

        [DllImport("kernel32.dll")]
        private static extern bool GetPhysicallyInstalledSystemMemory(out long kilobytes);

        // Runs once, so turning the gradient on or off in Settings sticks.
        private static void SetGradientDefault()
        {
            try
            {
                var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonkeModManager");
                var done = Path.Combine(folder, "gradient-default-set");
                if (File.Exists(done)) return;
                var settings = Properties.Settings.Default;
                // If Windows can't say how much RAM there is, leave the gradient on.
                settings.GradientEnabled = !GetPhysicallyInstalledSystemMemory(out long kilobytes) || kilobytes >= 8L * 1024 * 1024;
                settings.Save();
                Directory.CreateDirectory(folder);
                File.WriteAllText(done, "");
            }
            catch (Exception ex) { Internals.Logger.Error($"Couldn't set the gradient default: {ex.Message}"); }
        }
    }
}
