using System;
using System.Collections.Generic;

namespace Nut65Desk
{
    // The keyboard sends USB/Windows scan positions regardless of the active IME.
    internal static class ScanCodes
    {
        // E1-prefixed Pause shares its low byte with NumLock.
        internal const int PausePosition = 0x245;
        private static readonly string[] Ordinary = BuildTable();
        private static readonly Dictionary<int, string> Extended = new Dictionary<int, string>
        {
            { 0x1C, "NumpadEnter" }, { 0x1D, "ControlRight" }, { 0x35, "NumpadDivide" },
            { 0x37, "PrintScreen" }, { 0x38, "AltRight" }, { 0x45, "NumLock" }, { 0x47, "Home" },
            { 0x48, "ArrowUp" }, { 0x49, "PageUp" }, { 0x4B, "ArrowLeft" },
            { 0x4D, "ArrowRight" }, { 0x4F, "End" }, { 0x50, "ArrowDown" },
            { 0x51, "PageDown" }, { 0x52, "Insert" }, { 0x53, "Delete" },
            { 0x5B, "MetaLeft" }, { 0x5C, "MetaRight" }, { 0x5D, "ContextMenu" }
        };

        private static string[] BuildTable()
        {
            string[] names = new string[128];
            Add(names, 0x01, "Escape Digit1 Digit2 Digit3 Digit4 Digit5 Digit6 Digit7 Digit8 Digit9 Digit0 Minus Equal Backspace Tab");
            Add(names, 0x10, "KeyQ KeyW KeyE KeyR KeyT KeyY KeyU KeyI KeyO KeyP BracketLeft BracketRight Enter ControlLeft");
            Add(names, 0x1E, "KeyA KeyS KeyD KeyF KeyG KeyH KeyJ KeyK KeyL Semicolon Quote Backquote ShiftLeft Backslash");
            Add(names, 0x2C, "KeyZ KeyX KeyC KeyV KeyB KeyN KeyM Comma Period Slash ShiftRight NumpadMultiply AltLeft Space CapsLock");
            Add(names, 0x3B, "F1 F2 F3 F4 F5 F6 F7 F8 F9 F10 NumLock ScrollLock Numpad7 Numpad8 Numpad9 NumpadSubtract Numpad4 Numpad5 Numpad6 NumpadAdd Numpad1 Numpad2 Numpad3 Numpad0 NumpadDecimal");
            Add(names, 0x56, "IntlBackslash F11 F12");
            Add(names, 0x64, "F13 F14 F15 F16");
            return names;
        }

        private static void Add(string[] names, int start, string list)
        {
            string[] codes = list.Split(' ');
            Array.Copy(codes, 0, names, start, codes.Length);
        }

        public static string Resolve(int makeCode, bool extended)
        {
            if (extended)
            {
                string code;
                return Extended.TryGetValue(makeCode, out code) ? code : null;
            }
            return makeCode < 0 || makeCode >= Ordinary.Length ? null : Ordinary[makeCode];
        }

        internal static string ResolvePosition(int position)
        {
            return position == PausePosition ? "Pause" : Resolve(position & 255, (position & 0x100) != 0);
        }
    }

    internal sealed class KeyTravel
    {
        internal const int PawPressMs = 36, PawHoldMs = 22;

        internal static float PawDepth(double elapsed)
        {
            double t = Math.Max(0,Math.Min(1,elapsed/PawPressMs));
            return (float)(t*t*(3-2*t));
        }

        // Physical up/down remains immediate. A short tap can be released before
        // its visual contact, and the previous tap can rebound during the lift.
        private sealed class Stroke
        {
            internal double Start, Initial;
            internal double Release = double.PositiveInfinity;
            internal bool Paw;
        }
        private Stroke active, latest;
        private readonly Queue<Stroke> scheduled = new Queue<Stroke>();
        public bool Held { get; private set; }

        public void Set(bool down, double now, string effect = "tone", double approachMs = 0)
        {
            if (Held == down) return;
            Advance(now);
            if (down)
            {
                latest = new Stroke { Start = now+approachMs, Paw = approachMs>0 };
                if (latest.Paw) scheduled.Enqueue(latest);
                else
                {
                    scheduled.Clear();
                    latest.Initial = Depth(now,effect);
                    active = latest;
                }
            }
            else
            {
                int minimum = latest.Paw ? PawPressMs+PawHoldMs : (effect == "tone" ? 49 : 72);
                latest.Release = Math.Max(now,latest.Start+minimum);
            }
            Held = down;
        }

        private void Advance(double now)
        {
            while (scheduled.Count>0 && scheduled.Peek().Start<=now)
                active = scheduled.Dequeue();
        }

        private double Depth(double now, string effect)
        {
            if (active == null) return 0;
            if (now >= active.Release)
            {
                double fraction = Math.Min(1,(now-active.Release)/(effect == "tone" ? 68 : 110));
                double inv = 1-fraction;
                return inv*inv*inv;
            }
            if (active.Paw) return PawDepth(now-active.Start);
            double t = Math.Max(0, Math.Min(1, (now-active.Start)/(effect == "tone" ? 34 : 63)));
            return active.Initial+(1-active.Initial)*t*(2-t);
        }

        public int Frame(int count, double now, string effect = "tone")
        {
            Advance(now);
            return (int)Math.Round((count-1)*Depth(now,effect));
        }

        public bool Moving(double now, string effect = "tone")
        {
            Advance(now);
            if (scheduled.Count>0) return true;
            if (active == null) return false;
            if (double.IsPositiveInfinity(active.Release))
                return now < active.Start+(active.Paw ? PawPressMs : (effect == "tone" ? 34 : 63));
            return now < active.Release+(effect == "tone" ? 68 : 110);
        }

        public void Clear()
        {
            scheduled.Clear();
            active = latest = null;
            Held = false;
        }
    }
}
