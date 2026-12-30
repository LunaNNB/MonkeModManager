using MonkeModManager.Internals;
using System;
using System.Drawing;
using System.Windows.Forms;

namespace MonkeModManager
{
    // Developer features stay hidden until the PIN is entered in Settings.
    public partial class Form1
    {
        private const string DeveloperPin = "0501";
        private const int DeveloperPage = 4; // position in the side strip

        private static bool DeveloperMode => Properties.Settings.Default.DeveloperEnabled;

        private static bool GradientOn => DeveloperMode && Properties.Settings.Default.GradientEnabled;
        private Control[] developerOptions = [];

        private bool PageAvailable(int i) => i != DeveloperPage || DeveloperMode;

        private Label developerButton;
        private GlassWindow pinPad;
        private string pinEntered = "";
        private bool pinWrong;

        // Sizes of the black square and everything in it, taken from the mockup.
        private static readonly Size PadSize = new(457, 579);
        private static readonly (string Text, Rectangle Area)[] PadKeys =
        {
            ("1", new(88, 149, 70, 76)), ("2", new(197, 149, 70, 76)), ("3", new(309, 149, 70, 76)),
            ("4", new(88, 229, 70, 76)), ("5", new(197, 229, 70, 76)), ("6", new(309, 229, 70, 76)),
            ("7", new(88, 309, 70, 76)), ("8", new(197, 309, 70, 76)), ("9", new(309, 309, 70, 76)),
            ("0", new(197, 386, 70, 42)), ("Ok", new(197, 430, 70, 33))
        };

        private Label DeveloperLink()
        {
            developerButton = Link(DeveloperMode ? "Deactivate" : "Activate", (s, e) =>
            {
                if (DeveloperMode) SetDeveloperMode(false);
                else OpenPinPad();
            });
            return developerButton;
        }

        private void SetDeveloperMode(bool on)
        {
            Properties.Settings.Default.DeveloperEnabled = on;
            Properties.Settings.Default.Save();
            developerButton.Text = on ? "Deactivate" : "Activate";
            Logger.Info(on ? "Developer features activated." : "Developer features turned off.");
            foreach (var option in developerOptions) option.Visible = on;
            ApplyBackground();
            rail.Render();
        }

        // A see-through layer over the main window: the app dims and the black PIN square sits in the middle.
        private void OpenPinPad()
        {
            if (pinPad != null) return;
            pinEntered = "";
            pinWrong = false;
            pinPad = new GlassWindow { Blur = false, Tint = Color.FromArgb(190, 0, 0, 0) };
            pinPad.Draw = DrawPinPad;
            pinPad.MouseClick += (s, e) => ClickPinPad(e.Location);
            pinPad.MouseMove += (s, e) => pinPad.Cursor = KeyAt(e.Location) != null ? Cursors.Hand : Cursors.Default;
            pinPad.Show(this);
            PlacePinPad();
        }

        private void ClosePinPad()
        {
            pinPad?.Dispose();
            pinPad = null;
        }

        // Covers everything below the minimize, maximize and close buttons.
        private void PlacePinPad()
        {
            if (pinPad == null) return;
            pinPad.Bounds = RectangleToScreen(new Rectangle(0, 40, ClientSize.Width, ClientSize.Height - 40));
            pinPad.Render();
        }

        // Where the square goes, shrunk if the window is too small for it.
        private (float Scale, PointF Origin) PadLayout()
        {
            float scale = Math.Min(1f, Math.Min((pinPad.Width - 20f) / PadSize.Width, (pinPad.Height - 20f) / PadSize.Height));
            return (scale, new PointF((pinPad.Width - PadSize.Width * scale) / 2, (pinPad.Height - PadSize.Height * scale) / 2));
        }

        private PointF ToPad(Point p)
        {
            var (scale, origin) = PadLayout();
            return new PointF((p.X - origin.X) / scale, (p.Y - origin.Y) / scale);
        }

        private string KeyAt(Point p)
        {
            var at = ToPad(p);
            foreach (var key in PadKeys)
                if (((RectangleF)key.Area).Contains(at)) return key.Text;
            return null;
        }

        private void ClickPinPad(Point p)
        {
            var key = KeyAt(p);
            if (key != null) { PressPinKey(key); return; }
            var at = ToPad(p);
            // Clicking outside the square closes it.
            if (!new RectangleF(PointF.Empty, PadSize).Contains(at)) ClosePinPad();
        }

        private void PressPinKey(string key)
        {
            if (key == "Ok")
            {
                if (pinEntered == DeveloperPin) { ClosePinPad(); SetDeveloperMode(true); return; }
                pinEntered = "";
                pinWrong = true;
            }
            else if (pinEntered.Length < DeveloperPin.Length)
            {
                pinEntered += key;
                pinWrong = false;
            }
            pinPad.Render();
        }

        private void DrawPinPad(Graphics g)
        {
            using var title = new Font("Segoe UI Light", 28f);
            Draw(g, "Pin", title, Color.White, new RectangleF(60, 0, 200, 56));

            var (scale, origin) = PadLayout();
            g.TranslateTransform(origin.X, origin.Y);
            g.ScaleTransform(scale, scale);
            g.FillRectangle(Brushes.Black, new Rectangle(Point.Empty, PadSize));

            // Font sizes are in pixels so they match the layout at any Windows scaling.
            using var digit = new Font("Segoe UI Light", 80f, GraphicsUnit.Pixel);
            using var label = new Font("Segoe UI Light", 34f, GraphicsUnit.Pixel);
            using var small = new Font("Segoe UI Light", 24f, GraphicsUnit.Pixel);
            for (int i = 0; i < DeveloperPin.Length; i++)
            {
                int x = 98 + i * 67;
                if (i < pinEntered.Length)
                    Draw(g, pinEntered[i].ToString(), digit, Color.White, new RectangleF(x - 5, 10, 60, 100), StringAlignment.Center);
                g.FillRectangle(Brushes.White, x + 5, 110, 40, 4);
            }
            g.FillRectangle(Brushes.White, 93, 120, 269, 1);
            if (pinWrong) Draw(g, "Wrong PIN", small, Theme.Error, new RectangleF(0, 122, PadSize.Width, 26), StringAlignment.Center);

            foreach (var key in PadKeys)
            {
                Draw(g, key.Text, key.Area.Height < 40 ? small : label, Color.White, key.Area, StringAlignment.Center);
            }
        }

        // The keyboard works too: digits, Backspace, Enter and Esc.
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (modDialog != null && (keyData == Keys.Escape || keyData == Keys.Enter))
            {
                PressDialogButton(keyData == Keys.Enter ? 0 : 2);
                return true;
            }
            if (pinPad == null) return base.ProcessCmdKey(ref msg, keyData);
            if (keyData >= Keys.D0 && keyData <= Keys.D9) PressPinKey(((int)(keyData - Keys.D0)).ToString());
            else if (keyData >= Keys.NumPad0 && keyData <= Keys.NumPad9) PressPinKey(((int)(keyData - Keys.NumPad0)).ToString());
            else if (keyData == Keys.Enter) PressPinKey("Ok");
            else if (keyData == Keys.Escape) ClosePinPad();
            else if (keyData == Keys.Back && pinEntered.Length > 0)
            {
                pinEntered = pinEntered.Substring(0, pinEntered.Length - 1);
                pinPad.Render();
            }
            else if (keyData != Keys.Space) return base.ProcessCmdKey(ref msg, keyData);
            return true;
        }
    }
}
