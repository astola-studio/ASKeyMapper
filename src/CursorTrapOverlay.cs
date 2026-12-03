using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ASKeyMapper
{
    /// <summary>
    /// Transparent topmost no-activate overlay that displays a 1x1 blank cursor
    /// and clips the mouse inside a center region so the cursor stays hidden
    /// system-wide (even over WSA) while Mouse Lock is active.
    /// </summary>
    public class CursorTrapOverlay : Form
    {
        private const int WS_EX_NOACTIVATE = 0x08000000;
        private const int WS_EX_TOOLWINDOW = 0x00000080;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT
        {
            public int Left;
            public int Top;
            public int Right;
            public int Bottom;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern IntPtr CreateCursor(
            IntPtr hInst,
            int xHotSpot,
            int yHotSpot,
            int nWidth,
            int nHeight,
            byte[] pvANDPlane,
            byte[] pvXORPlane);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DestroyCursor(IntPtr hCursor);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ClipCursor(ref RECT lpRect);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ClipCursor(IntPtr lpRect);

        private IntPtr _hBlankCursor = IntPtr.Zero;
        private Cursor _blankCursor;

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW;
                return cp;
            }
        }

        protected override bool ShowWithoutActivation
        {
            get { return true; }
        }

        public CursorTrapOverlay()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Color.Black;
            Opacity = 0.01; // Visually invisible, still hit-testable for WM_SETCURSOR

            // 1x1 monochrome transparent cursor (AND=1, XOR=0 -> transparent)
            byte[] andMask = new byte[] { 0xFF };
            byte[] xorMask = new byte[] { 0x00 };
            _hBlankCursor = CreateCursor(IntPtr.Zero, 0, 0, 1, 1, andMask, xorMask);
            if (_hBlankCursor != IntPtr.Zero)
            {
                _blankCursor = new Cursor(_hBlankCursor);
                this.Cursor = _blankCursor;
            }
        }

        public void LockCursor(Point centerScreen)
        {
            Rectangle vs = SystemInformation.VirtualScreen;
            this.Bounds = vs;
            this.TopMost = true;
            if (!this.Visible)
            {
                this.Show();
            }

            if (_blankCursor != null)
            {
                this.Cursor = _blankCursor;
            }

            Cursor.Position = centerScreen;

            // Clip cursor inside a 200x200 box around centerScreen so fast flicks stay on overlay
            RECT clip = new RECT
            {
                Left = centerScreen.X - 100,
                Top = centerScreen.Y - 100,
                Right = centerScreen.X + 100,
                Bottom = centerScreen.Y + 100
            };
            ClipCursor(ref clip);
        }

        public void UnlockCursor()
        {
            ClipCursor(IntPtr.Zero);
            if (this.Visible)
            {
                this.Hide();
            }
        }

        protected override void Dispose(bool disposing)
        {
            ClipCursor(IntPtr.Zero);
            if (disposing && _blankCursor != null)
            {
                _blankCursor.Dispose();
                _blankCursor = null;
            }
            if (_hBlankCursor != IntPtr.Zero)
            {
                DestroyCursor(_hBlankCursor);
                _hBlankCursor = IntPtr.Zero;
            }
            base.Dispose(disposing);
        }
    }
}
