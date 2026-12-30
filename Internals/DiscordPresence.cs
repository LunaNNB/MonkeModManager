using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;

namespace MonkeModManager.Internals
{
    /// <summary>Shows the app on your Discord profile, using Discord's local connection (no extra libraries).</summary>
    internal static class DiscordPresence
    {
        // PUT YOUR APPLICATION ID HERE: discord.com/developers/applications > New Application > Application ID.
        // The application's name is what Discord shows. An art asset named "logo" is used as the picture.
        private const string ApplicationId = "1587746801052680255";

        public static volatile string Details = "Managing add-ons";
        public static volatile string State = "Monke Mod Manager";

        private static readonly long Started = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        public static void Start()
        {
            if (ApplicationId.Length == 0)
            {
                Logger.Info("Discord Rich Presence is off: no application ID is set in DiscordPresence.cs.");
                return;
            }
            new Thread(Run) { IsBackground = true }.Start(); // closing the app ends it, which clears the status
        }

        private static void Run()
        {
            NamedPipeClientStream pipe = null;
            bool reported = false;
            while (true)
            {
                try
                {
                    if (!Properties.Settings.Default.DiscordEnabled)
                    {
                        pipe?.Dispose(); // disconnecting removes the status
                        pipe = null;
                    }
                    else
                    {
                        if (pipe == null)
                        {
                            pipe = Connect();
                            if (pipe != null)
                            {
                                Send(pipe, 0, "{\"v\":1,\"client_id\":\"" + ApplicationId + "\"}");
                                Receive(pipe);
                                if (!reported) Logger.Success("Connected to Discord.");
                                reported = true;
                            }
                        }
                        if (pipe != null)
                        {
                            Send(pipe, 1, "{\"cmd\":\"SET_ACTIVITY\",\"args\":{\"pid\":" + Process.GetCurrentProcess().Id +
                                ",\"activity\":{\"details\":\"" + Details + "\",\"state\":\"" + State +
                                "\",\"timestamps\":{\"start\":" + Started + "},\"assets\":{\"large_image\":\"logo\"}}},\"nonce\":\"" +
                                Guid.NewGuid() + "\"}");
                            Receive(pipe);
                        }
                    }
                }
                catch (Exception ex) // Discord closed or refused; try again shortly
                {
                    if (!reported) Logger.Error($"Discord Rich Presence: {ex.Message}");
                    reported = true;
                    pipe?.Dispose();
                    pipe = null;
                }
                Thread.Sleep(15000); // Discord limits how often the status can change
            }
        }

        private static NamedPipeClientStream Connect()
        {
            for (int i = 0; i < 10; i++)
            {
                var pipe = new NamedPipeClientStream(".", "discord-ipc-" + i, PipeDirection.InOut);
                try { pipe.Connect(200); return pipe; }
                catch (Exception) { pipe.Dispose(); }
            }
            return null; // Discord isn't running
        }

        // Each message is: type (4 bytes), length (4 bytes), then JSON.
        private static void Send(Stream pipe, int type, string json)
        {
            var body = Encoding.UTF8.GetBytes(json);
            var message = new byte[8 + body.Length];
            BitConverter.GetBytes(type).CopyTo(message, 0);
            BitConverter.GetBytes(body.Length).CopyTo(message, 4);
            body.CopyTo(message, 8);
            pipe.Write(message, 0, message.Length);
            pipe.Flush();
        }

        private static void Receive(Stream pipe)
        {
            var header = Read(pipe, 8);
            var body = Encoding.UTF8.GetString(Read(pipe, BitConverter.ToInt32(header, 4)));
            if (BitConverter.ToInt32(header, 0) == 2 || body.Contains("\"evt\":\"ERROR\""))
                throw new IOException("Discord said: " + body);
        }

        private static byte[] Read(Stream pipe, int count)
        {
            var data = new byte[count];
            for (int done = 0; done < count;)
            {
                int read = pipe.Read(data, done, count - done);
                if (read == 0) throw new IOException("Discord closed the connection.");
                done += read;
            }
            return data;
        }
    }
}
