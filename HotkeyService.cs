using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Aspectra.Services
{
    /// <summary>
    /// A user-designated hotkey: an optional set of modifiers plus one key. A bare
    /// key with no modifiers (e.g. F2) is allowed - the trigger key itself is what
    /// distinguishes it.
    /// </summary>
    public readonly record struct Hotkey(ModifierKeys Modifiers, Key Key)
    {
        /// <summary>Human-readable form, e.g. "Ctrl + Alt + F2" or "F2".</summary>
        public string Display
        {
            get
            {
                var parts = new List<string>();
                if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
                if (Modifiers.HasFlag(ModifierKeys.Alt))     parts.Add("Alt");
                if (Modifiers.HasFlag(ModifierKeys.Shift))   parts.Add("Shift");
                if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
                parts.Add(KeyName(Key));
                return string.Join(" + ", parts);
            }
        }

        private static string KeyName(Key key) => key switch
        {
            >= Key.D0 and <= Key.D9 => ((char)('0' + (key - Key.D0))).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => "Num" + (key - Key.NumPad0),
            _ => key.ToString()
        };
    }

    /// <summary>
    /// Serializable form of a <see cref="Hotkey"/> for settings.json. Stores the raw
    /// WPF enum values so it round-trips exactly without any string parsing.
    /// </summary>
    public sealed class HotkeyConfig
    {
        public int Modifiers { get; set; }
        public int Key { get; set; }

        public HotkeyConfig() { }
        public HotkeyConfig(Hotkey hk)
        {
            Modifiers = (int)hk.Modifiers;
            Key = (int)hk.Key;
        }

        public Hotkey ToHotkey() => new((ModifierKeys)Modifiers, (Key)Key);
    }

    /// <summary>
    /// Registers system-wide hotkeys so Aspectra can act while the game has focus.
    /// The bindings are chosen by the user, not hard-coded. Must be created after the
    /// window handle exists - call from the window's OnSourceInitialized, not its
    /// constructor. Call <see cref="Clear"/> and re-register to change the bindings.
    /// </summary>
    public sealed class HotkeyService : IDisposable
    {
        private const int WM_HOTKEY = 0x0312;

        private const uint MOD_ALT      = 0x0001;
        private const uint MOD_CONTROL  = 0x0002;
        private const uint MOD_SHIFT    = 0x0004;
        private const uint MOD_WIN      = 0x0008;
        private const uint MOD_NOREPEAT = 0x4000;

        private readonly HwndSource _source;
        private readonly Dictionary<int, Action> _actions = new();
        private int _nextId = 1;

        public HotkeyService(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            _source = HwndSource.FromHwnd(handle)
                      ?? throw new InvalidOperationException("Window handle not ready - register hotkeys after SourceInitialized.");
            _source.AddHook(HwndHook);
        }

        /// <summary>
        /// Registers a hotkey. Returns false if the combo is invalid or already taken
        /// by another app (e.g. two apps can't both own Ctrl+Alt+F2).
        /// </summary>
        public bool Register(Hotkey hk, Action action)
        {
            if (hk.Key == Key.None) return false;

            uint mods = MOD_NOREPEAT;
            if (hk.Modifiers.HasFlag(ModifierKeys.Alt))     mods |= MOD_ALT;
            if (hk.Modifiers.HasFlag(ModifierKeys.Control)) mods |= MOD_CONTROL;
            if (hk.Modifiers.HasFlag(ModifierKeys.Shift))   mods |= MOD_SHIFT;
            if (hk.Modifiers.HasFlag(ModifierKeys.Windows)) mods |= MOD_WIN;

            uint vk = (uint)KeyInterop.VirtualKeyFromKey(hk.Key);
            if (vk == 0) return false;

            int id = _nextId++;
            if (!RegisterHotKey(_source.Handle, id, mods, vk))
                return false;

            _actions[id] = action;
            return true;
        }

        /// <summary>Unregisters every hotkey. Call before re-registering a changed set.</summary>
        public void Clear()
        {
            foreach (var id in _actions.Keys)
                UnregisterHotKey(_source.Handle, id);
            _actions.Clear();
        }

        private IntPtr HwndHook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out var action))
            {
                action();
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            Clear();
            _source.RemoveHook(HwndHook);
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
