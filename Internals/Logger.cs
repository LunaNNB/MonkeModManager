using System;
using System.IO;

namespace MonkeModManager.Internals
{
    internal enum LogLevel { Info, Success, Error }

    /// <summary>Thread-safe log: written to disk and raised to the on-screen panel.</summary>
    internal static class Logger
    {
        public static readonly string DataDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MonkeModManager");
        public static readonly string FilePath = Path.Combine(DataDirectory, "mmm.log");

        private static readonly object Sync = new();
        public static event Action<DateTime, LogLevel, string> Logged;

        public static void Info(string message) => Write(LogLevel.Info, message);
        public static void Success(string message) => Write(LogLevel.Success, message);
        public static void Error(string message) => Write(LogLevel.Error, message);

        private static void Write(LogLevel level, string message)
        {
            var time = DateTime.Now;
            lock (Sync)
            {
                try
                {
                    Directory.CreateDirectory(DataDirectory);
                    File.AppendAllText(FilePath, $"{time:yyyy-MM-dd HH:mm:ss} [{level}] {message}{Environment.NewLine}");
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            Logged?.Invoke(time, level, message);
        }
    }
}
