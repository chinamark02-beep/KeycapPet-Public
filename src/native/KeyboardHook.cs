// The Windows hook message filter and event forwarding are adapted from
// OverKeys v0.3.5, lib/utils/hooks.dart, by Angelo Convento and contributors.
// https://github.com/conventoangelo/OverKeys/blob/v0.3.5/lib/utils/hooks.dart
// GPL-3.0. This port forwards physical scan positions instead of interpreted text.
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace Nut65Desk
{
    internal sealed class KeyboardHook : IDisposable
    {
        internal const int PhysicalKeyMessage = 0x8000 + 35;
        private readonly IntPtr target;
        private readonly Thread thread;
        private readonly ManualResetEvent ready = new ManualResetEvent(false);
        private readonly Callback callback;
        private IntPtr handle;
        private uint threadId;
        private int error;

        public KeyboardHook(IntPtr window)
        {
            target = window;
            callback = OnKey;
            thread = new Thread(Run) { IsBackground = true, Name = "Keyboard input" };
            thread.Start();
            ready.WaitOne();
            if (handle == IntPtr.Zero)
            {
                ready.Dispose();
                throw new Win32Exception(error, "无法接收 Windows 键盘事件。");
            }
        }

        private void Run()
        {
            threadId = GetCurrentThreadId();
            Message m;
            PeekMessage(out m, IntPtr.Zero, 0, 0, 0); // Create this thread's message queue.
            handle = SetWindowsHookEx(13 /* WH_KEYBOARD_LL */, callback, GetModuleHandle(null), 0);
            error = Marshal.GetLastWin32Error();
            ready.Set();
            if (handle == IntPtr.Zero) return;
            try
            {
                while (GetMessage(out m, IntPtr.Zero, 0, 0) > 0)
                {
                    TranslateMessage(ref m);
                    DispatchMessage(ref m);
                }
            }
            finally { UnhookWindowsHookEx(handle); }
        }

        private IntPtr OnKey(int nCode, IntPtr wParam, IntPtr data)
        {
            int message = wParam.ToInt32();
            if (nCode >= 0 && (message == 0x100 || message == 0x101 || message == 0x104 || message == 0x105))
            {
                int vk = Marshal.ReadInt32(data, 0);
                int scan = Marshal.ReadInt32(data, 4);
                int flags = Marshal.ReadInt32(data, 8);
                ForwardKey(target, vk, scan, flags);
            }
            return CallNextHookEx(handle, nCode, wParam, data);
        }

        internal static void ForwardKey(IntPtr target, int vk, int scan, int flags)
        {
            // Some remappers send only VK_F13 through VK_F16. Keep physical scan codes authoritative.
            if (scan == 0 && vk >= 0x7C && vk <= 0x7F) scan = 0x64 + (vk - 0x7C);
            // Legacy Pause can arrive without a break event. Display it as a tap.
            if (vk == 0x13 && (flags & 0x80) == 0)
            {
                PostMessage(target, PhysicalKeyMessage, new IntPtr(ScanCodes.PausePosition), new IntPtr(1));
                PostMessage(target, PhysicalKeyMessage, new IntPtr(ScanCodes.PausePosition), IntPtr.Zero);
            }
            else if (vk != 0x13 && vk != 0xE7 && scan > 0 && scan < 128)
            {
                int position = scan | ((flags & 1) != 0 ? 0x100 : 0); // LLKHF_EXTENDED
                PostMessage(target, PhysicalKeyMessage, new IntPtr(position), new IntPtr((flags & 0x80) == 0 ? 1 : 0));
            }
        }

        public void Dispose()
        {
            PostThreadMessage(threadId, 0x12 /* WM_QUIT */, UIntPtr.Zero, IntPtr.Zero);
            thread.Join(1000);
            ready.Dispose();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Message
        {
            public IntPtr hwnd;
            public uint message;
            public UIntPtr wParam;
            public IntPtr lParam;
            public uint time;
            public int x, y;
            public uint reserved;
        }

        private delegate IntPtr Callback(int nCode, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int kind, Callback proc, IntPtr module, uint threadId);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wp, IntPtr lp);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint tid, int msg, UIntPtr wp, IntPtr lp);
        [DllImport("user32.dll")] private static extern bool PeekMessage(out Message m, IntPtr hwnd, uint lo, uint hi, uint remove);
        [DllImport("user32.dll")] private static extern int GetMessage(out Message m, IntPtr hwnd, uint lo, uint hi);
        [DllImport("user32.dll")] private static extern bool TranslateMessage(ref Message m);
        [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref Message m);
    }
}
