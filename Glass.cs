using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonkeModManager
{
    /// <summary>A really see-through strip: a layered window with per-pixel alpha, attached to the main window.</summary>
    internal class GlassWindow : Form
    {
        public Action<Graphics> Draw;
        public Color Tint = Color.FromArgb(150, 70, 70, 70); // gray; lower the first number for more see-through
        public bool Blur = true;
        public byte Alpha = 255; // fades the whole window

        public GlassWindow()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var p = base.CreateParams;
                p.ExStyle |= 0x80000 | 0x08000000; // layered, never takes focus
                return p;
            }
        }

        [DllImport("user32.dll")] private static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screenDc, IntPtr position,
            ref Size size, IntPtr sourceDc, ref Point source, int key, ref int blend, int flags);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

        [StructLayout(LayoutKind.Sequential)] private struct Accent { public int State, Flags, Color, Animation; }
        [StructLayout(LayoutKind.Sequential)] private struct Composition { public int Attribute; public IntPtr Data; public int Size; }
        [DllImport("user32.dll")] private static extern int SetWindowCompositionAttribute(IntPtr window, ref Composition data);

        // Asks Windows to blur whatever is behind this window (Windows 10 and later).
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            if (!Blur) return;
            var accent = new Accent { State = 3 };
            int size = Marshal.SizeOf(accent);
            var memory = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(accent, memory, false);
                var data = new Composition { Attribute = 19, Data = memory, Size = size };
                SetWindowCompositionAttribute(Handle, ref data);
            }
            catch (EntryPointNotFoundException) { } // older Windows: tint only
            finally { Marshal.FreeHGlobal(memory); }
        }

        public void Render()
        {
            if (!IsHandleCreated || Width <= 0 || Height <= 0) return;
            using var bitmap = new Bitmap(Width, Height, PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bitmap))
            {
                g.Clear(Tint);
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                Draw?.Invoke(g); // GDI+ only: TextRenderer would lose the transparency
            }
            IntPtr dc = CreateCompatibleDC(IntPtr.Zero), handle = bitmap.GetHbitmap(Color.FromArgb(0));
            IntPtr previous = SelectObject(dc, handle);
            var size = bitmap.Size;
            var origin = Point.Empty;
            int blend = 0x01000000 | (Alpha << 16); // use the bitmap's alpha
            UpdateLayeredWindow(Handle, IntPtr.Zero, IntPtr.Zero, ref size, dc, ref origin, 0, ref blend, 2);
            SelectObject(dc, previous);
            DeleteObject(handle);
            DeleteDC(dc);
        }
    }
}
