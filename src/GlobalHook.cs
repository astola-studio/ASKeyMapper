using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace ASKeyMapper
{
    public static class GlobalHook
    {
        private const int WH_KEYBOARD_LL = 13;
        private const int WH_MOUSE_LL = 14;

        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;
        private const int WM_MOUSEMOVE = 0x0200;
        private const int WM_LBUTTONDOWN = 0x0201;
        private const int WM_LBUTTONUP = 0x0202;
        private const int WM_RBUTTONDOWN = 0x0204;
        private const int WM_RBUTTONUP = 0x0205;
        private const int WM_MBUTTONDOWN = 0x0207;
        private const int WM_MBUTTONUP = 0x0208;

        public delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [StructLayout(LayoutKind.Sequential)]
        public struct POINT
        {
            public int x;
            public int y;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        private static IntPtr _kbHookId = IntPtr.Zero;
        private static IntPtr _mouseHookId = IntPtr.Zero;

        // Keep delegate references alive to prevent GC collection
        private static HookProc _kbProc;
        private static HookProc _mouseProc;

        public static event Action<Keys> OnKeyDown;
        public static event Action<Keys> OnKeyUp;
        public static event Action<int, int> OnMouseMove;
        public static bool CaptureMouseButtons { get; set; }

        public static bool IsKeyboardHooked
        {
            get { return _kbHookId != IntPtr.Zero; }
        }

        public static bool IsMouseHooked
        {
            get { return _mouseHookId != IntPtr.Zero; }
        }

        public static void StartKeyboardHook()
        {
            if (_kbHookId != IntPtr.Zero) return;

            _kbProc = KeyboardHookCallback;
            using (var curProcess = Process.GetCurrentProcess())
            using (var curModule = curProcess.MainModule)
            {
                _kbHookId = SetWindowsHookEx(WH_KEYBOARD_LL, _kbProc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        public static void StopKeyboardHook()
        {
            if (_kbHookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_kbHookId);
                _kbHookId = IntPtr.Zero;
                _kbProc = null;
            }
        }

        public static void StartMouseHook()
        {
            if (_mouseHookId != IntPtr.Zero) return;

            _mouseProc = MouseHookCallback;
            using (var curProcess = Process.GetCurrentProcess())
            using (var curModule = curProcess.MainModule)
            {
                _mouseHookId = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, GetModuleHandle(curModule.ModuleName), 0);
            }
        }

        public static void StopMouseHook()
        {
            if (_mouseHookId != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_mouseHookId);
                _mouseHookId = IntPtr.Zero;
                _mouseProc = null;
            }
        }

        public static void StopAll()
        {
            StopKeyboardHook();
            StopMouseHook();
        }

        private static IntPtr KeyboardHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                int vkCode = Marshal.ReadInt32(lParam);
                Keys key = NormalizeKey((Keys)vkCode);

                if (msg == WM_KEYDOWN || msg == WM_SYSKEYDOWN)
                {
                    if (OnKeyDown != null) OnKeyDown(key);
                }
                else if (msg == WM_KEYUP || msg == WM_SYSKEYUP)
                {
                    if (OnKeyUp != null) OnKeyUp(key);
                }
            }

            return CallNextHookEx(_kbHookId, nCode, wParam, lParam);
        }

        private static Keys NormalizeKey(Keys key)
        {
            if (key == Keys.LShiftKey || key == Keys.RShiftKey) return Keys.ShiftKey;
            if (key == Keys.LControlKey || key == Keys.RControlKey) return Keys.ControlKey;
            if (key == Keys.LMenu || key == Keys.RMenu) return Keys.Menu;
            return key;
        }

        private static IntPtr MouseHookCallback(int nCode, IntPtr wParam, IntPtr lParam)
        {
            const uint LLMHF_INJECTED = 0x00000001;
            if (nCode >= 0)
            {
                int msg = wParam.ToInt32();
                var hookStruct = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MSLLHOOKSTRUCT));

                if (msg == WM_MOUSEMOVE)
                {
                    if ((hookStruct.flags & LLMHF_INJECTED) == 0 && OnMouseMove != null)
                    {
                        OnMouseMove(hookStruct.pt.x, hookStruct.pt.y);
                    }
                }
                else if (CaptureMouseButtons && (hookStruct.flags & LLMHF_INJECTED) == 0)
                {
                    if (msg == WM_LBUTTONDOWN)
                    {
                        if (OnKeyDown != null) OnKeyDown(Keys.LButton);
                        return (IntPtr)1;
                    }
                    if (msg == WM_LBUTTONUP)
                    {
                        if (OnKeyUp != null) OnKeyUp(Keys.LButton);
                        return (IntPtr)1;
                    }
                    if (msg == WM_RBUTTONDOWN)
                    {
                        if (OnKeyDown != null) OnKeyDown(Keys.RButton);
                        return (IntPtr)1;
                    }
                    if (msg == WM_RBUTTONUP)
                    {
                        if (OnKeyUp != null) OnKeyUp(Keys.RButton);
                        return (IntPtr)1;
                    }
                    if (msg == WM_MBUTTONDOWN)
                    {
                        if (OnKeyDown != null) OnKeyDown(Keys.MButton);
                        return (IntPtr)1;
                    }
                    if (msg == WM_MBUTTONUP)
                    {
                        if (OnKeyUp != null) OnKeyUp(Keys.MButton);
                        return (IntPtr)1;
                    }
                }
            }

            return CallNextHookEx(_mouseHookId, nCode, wParam, lParam);
        }
    }
}
