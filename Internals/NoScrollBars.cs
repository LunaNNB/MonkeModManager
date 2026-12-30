using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MonkeModManager.Internals
{
    // Hides a control's scrollbars; the mouse wheel still scrolls.
    internal static class NoScrollBars
    {
        private const int WmNcCalcSize = 0x83, GwlStyle = -16, VScroll = 0x200000, HScroll = 0x100000;

        [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);

        // Call before the control handles a message: drops the bars just as Windows measures the frame.
        public static void Filter(ref Message m)
        {
            if (m.Msg != WmNcCalcSize) return;
            int style = GetWindowLong(m.HWnd, GwlStyle);
            if ((style & (VScroll | HScroll)) != 0) SetWindowLong(m.HWnd, GwlStyle, style & ~(VScroll | HScroll));
        }
    }

    internal sealed class QuietRichTextBox : RichTextBox
    {
        protected override void WndProc(ref Message m)
        {
            NoScrollBars.Filter(ref m);
            base.WndProc(ref m);
        }
    }
}
