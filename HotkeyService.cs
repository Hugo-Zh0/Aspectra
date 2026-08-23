using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;

namespace Aspectra.Services
{
    /// <summary>
    /// Registers system-wide hotkeys so Aspectra can act while another app (the game)
    /// has focus. Must be created after the window handle exists - call from the
    /// window's OnSourceInitialized, not its constructor.
    /// </summary>
    public sealed class HotkeyService : IDisposable
    {
        private const int WM_HOTKEY = 0x0312;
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

        /// <summary>Registers a hotkey. Returns false if the combo is already taken by another app.</summary>
        public bool Register(ModifierKeys modifiers, Key key, Action action)
        {
            int id = _nextId++;
            uint vk = (uint)KeyInterop.VirtualKeyFromKey(key);
            uint mods = (uint)modifiers | MOD_NOREPEAT;

            if (!RegisterHotKey(_source.Handle, id, mods, vk))
                return false;

            _actions[id] = action;
            return true;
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
            foreach (var id in _actions.Keys)
                UnregisterHotKey(_source.Handle, id);
            _actions.Clear();
            _source.RemoveHook(HwndHook);
        }

        [DllImport("user32.dll")]
        private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

        [DllImport("user32.dll")]
        private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    }
}
