using System.Windows.Forms;

namespace MonkeModManager
{
    // Developer features are locked until the update made for them.
    public partial class Form1
    {
        private const int DeveloperPage = 3; // position in the side strip

        private static bool DeveloperMode => false;

        // Enter and Esc answer the mod dialog.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (modDialog != null && (keyData == Keys.Escape || keyData == Keys.Enter))
            {
                // Esc only ever closes. Enter picks the blue button, which never removes anything.
                if (keyData == Keys.Enter) PressDialogButton(0);
                else CloseModDialog();
                return true;
            }
            // Nothing behind the patching screen can be used from the keyboard. Alt+F4 still closes.
            if (patchGate != null && keyData != (Keys.Alt | Keys.F4)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }
    }
}
