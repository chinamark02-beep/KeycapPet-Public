using System;
using System.Runtime.InteropServices;

namespace Nut65Desk
{
    // A bounded local window message: only an installed ID and a known view.
    // No URLs, paths, key events, auth data or executable commands cross the boundary.
    internal static class GalleryLink
    {
        private const string PetWindow = "KeycapPet.Surface.1";
        private const string ShelfWindow = "KeycapPet.Library.1";
        internal const int Message = 0x004A; // WM_COPYDATA
        private static readonly IntPtr Signature = new IntPtr(0x4B435031);

        [StructLayout(LayoutKind.Sequential)]
        private struct Payload { internal IntPtr stamp; internal int bytes; internal IntPtr text; }
        private delegate bool Walk(IntPtr hwnd, IntPtr parameter);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern bool SetProp(IntPtr hwnd, string key, IntPtr tag);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr hwnd, string key);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern IntPtr RemoveProp(IntPtr hwnd, string key);
        [DllImport("user32.dll")] private static extern bool EnumWindows(Walk callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr hwnd, int mode);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern IntPtr SendMessageTimeout(
            IntPtr hwnd, int msg, IntPtr w, ref Payload data, int flags, int timeout, out IntPtr result);

        internal static void Mark(IntPtr hwnd, bool gallery, bool enabled)
        {
            string key = gallery ? ShelfWindow : PetWindow;
            if (enabled) SetProp(hwnd, key, Signature);
            else RemoveProp(hwnd, key);
        }
        private static IntPtr Find(string key)
        {
            IntPtr result = IntPtr.Zero;
            EnumWindows(delegate(IntPtr hwnd, IntPtr unused) {
                if (GetProp(hwnd,key) != Signature) return true;
                result = hwnd;
                return false;
            }, IntPtr.Zero);
            return result;
        }
        internal static bool Activate()
        {
            IntPtr window = Find(ShelfWindow);
            if (window == IntPtr.Zero) return false;
            if (IsIconic(window)) ShowWindowAsync(window, 9);
            SetForegroundWindow(window);
            return true;
        }
        internal static bool Read(IntPtr ptr, out string id, out string view)
        {
            id = view = null;
            if (ptr == IntPtr.Zero) return false;
            var data = (Payload)Marshal.PtrToStructure(ptr, typeof(Payload));
            if (data.stamp != Signature || data.bytes < 6 || data.bytes > 552 ||
                data.bytes % 2 != 0 || data.text == IntPtr.Zero) return false;
            var parts = Marshal.PtrToStringUni(data.text, data.bytes / 2).Split('|');
            if (parts.Length != 2 || parts[0].Length == 0 || parts[0].IndexOf('\0') >= 0) return false;
            id = parts[0]; view = parts[1];
            return view == "2d" || view == "active" || Array.IndexOf(PetViews.Ids, view) >= 0;
        }
        // 0 missing/rejected, 1 applied/active, 2 not active, -1 unresponsive.
        internal static int Send(string id, string view)
        {
            return SendTo(Find(PetWindow), id, view);
        }
        internal static int SendTo(IntPtr window, string id, string view)
        {
            if (window == IntPtr.Zero) return 0;
            string text = id + "|" + view;
            var data = new Payload { stamp = Signature, bytes = text.Length * 2, text = Marshal.StringToHGlobalUni(text) };
            try
            {
                IntPtr result;
                if (SendMessageTimeout(window, Message, IntPtr.Zero, ref data, 2, 12000, out result) == IntPtr.Zero) return -1;
                return result.ToInt32();
            }
            finally { Marshal.FreeHGlobal(data.text); }
        }
    }
}
