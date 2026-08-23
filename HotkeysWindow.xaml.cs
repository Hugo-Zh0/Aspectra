using System.Windows;
using System.Windows.Input;
using Aspectra.Services;

namespace Aspectra
{
    /// <summary>
    /// Lets the user assign a hotkey (single key or combination) to "Apply stretched
    /// res" and "Restore native". Click a recorder box, press the keys, Save. The keys
    /// are captured raw so any single key or modifier combo can be bound.
    /// </summary>
    public partial class HotkeysWindow : Window
    {
        private enum Recording { None, Apply, Restore }

        private Recording _recording = Recording.None;
        private Hotkey? _apply;
        private Hotkey? _restore;

        /// <summary>The chosen "apply stretched res" binding, or null to unbind. Valid after Save.</summary>
        public Hotkey? ApplyHotkey => _apply;

        /// <summary>The chosen "restore native" binding, or null to unbind. Valid after Save.</summary>
        public Hotkey? RestoreHotkey => _restore;

        public HotkeysWindow(Hotkey? apply, Hotkey? restore)
        {
            InitializeComponent();
            _apply = apply;
            _restore = restore;
            RefreshDisplays();
        }

        private void RecordApply_Click(object sender, RoutedEventArgs e) => StartRecording(Recording.Apply);
        private void RecordRestore_Click(object sender, RoutedEventArgs e) => StartRecording(Recording.Restore);

        private void StartRecording(Recording which)
        {
            _recording = which;
            RefreshDisplays();
            (which == Recording.Apply ? ApplyRecorder : RestoreRecorder).Content = "Press keys…";
            HintText.Text = "Listening… press a single key or a combination. Esc cancels.";
        }

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (_recording == Recording.None) return;

            // Alt combos arrive as Key.System with the real key in SystemKey.
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (IsModifierKey(key))
            {
                e.Handled = true; // wait for the non-modifier key
                return;
            }

            if (key == Key.Escape)
            {
                _recording = Recording.None;
                HintText.Text = "";
                RefreshDisplays();
                e.Handled = true;
                return;
            }

            var hk = new Hotkey(Keyboard.Modifiers, key);
            if (_recording == Recording.Apply) _apply = hk;
            else                               _restore = hk;

            _recording = Recording.None;
            HintText.Text = "";
            RefreshDisplays();
            e.Handled = true;
        }

        private static bool IsModifierKey(Key key) => key is
            Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or
            Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System;

        private void ClearApply_Click(object sender, RoutedEventArgs e)
        {
            _apply = null;
            _recording = Recording.None;
            RefreshDisplays();
        }

        private void ClearRestore_Click(object sender, RoutedEventArgs e)
        {
            _restore = null;
            _recording = Recording.None;
            RefreshDisplays();
        }

        private void RefreshDisplays()
        {
            ApplyRecorder.Content = _apply.HasValue ? _apply.Value.Display : "Not set";
            RestoreRecorder.Content = _restore.HasValue ? _restore.Value.Display : "Not set";
        }

        private void Save_Click(object sender, RoutedEventArgs e) => DialogResult = true;
        private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
