using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Aspectra.Services;

namespace Aspectra
{
    public partial class MainWindow : Window
    {
        private readonly DisplayService _display;
        private readonly ResolutionValidator _validator;
        private readonly ValorantConfigService _config = new();
        private readonly Settings _settings = SettingsService.Load();
        private (GpuVendor Vendor, string Name) _gpu;
        private HotkeyService? _hotkeys;

        // FAQ side panel: its Width (340) plus the 1px left border.
        private const double FaqPanelExtraWidth = 341;
        private bool _faqOpen;

        // The resolution selected in the list; a hotkey re-applies it.
        private DisplayMode? _selectedMode;
        private Button? _selectedButton;

        public MainWindow()
        {
            InitializeComponent();

            try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/logo.ico")); }
            catch { /* window icon is cosmetic */ }

            _display = new DisplayService();
            _validator = new ResolutionValidator(_display);
            _gpu = GpuService.Detect();

            GpuText.Text = $"GPU: {_gpu.Name}";
            NativeResText.Text = _display.Native.ToString();
            RefreshCurrent();
            BuildResolutionButtons();
            UpdateStretchInfo();
        }

        // Global hotkeys need the window handle, which exists only once the HWND is up.
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            _hotkeys = new HotkeyService(this);
            var failures = ReloadHotkeys();
            if (failures.Count > 0)
                SetStatus("Some saved hotkeys are in use by another app: " + string.Join(", ", failures));
        }

        protected override void OnClosed(EventArgs e)
        {
            _hotkeys?.Dispose();
            base.OnClosed(e);
        }

        // Clears and re-registers the saved bindings. Returns any that couldn't be
        // registered (e.g. the combo is already owned by another app).
        private List<string> ReloadHotkeys()
        {
            var failures = new List<string>();
            if (_hotkeys == null) return failures;

            _hotkeys.Clear();

            if (_settings.SelectedResolutionHotkey != null)
            {
                var hk = _settings.SelectedResolutionHotkey.ToHotkey();
                if (!_hotkeys.Register(hk, ApplySelectedResolution)) failures.Add($"Apply ({hk.Display})");
            }

            if (_settings.RestoreNativeHotkey != null)
            {
                var hk = _settings.RestoreNativeHotkey.ToHotkey();
                if (!_hotkeys.Register(hk, RestoreNativeAction)) failures.Add($"Restore ({hk.Display})");
            }

            return failures;
        }

        // ---- Hamburger menu ------------------------------------------------ //

        private void ToggleFaq_Click(object sender, RoutedEventArgs e)
        {
            MenuButton.IsChecked = false;
            SetFaqOpen(!_faqOpen);
        }

        private void CloseFaq_Click(object sender, RoutedEventArgs e) => SetFaqOpen(false);

        // Show/hide the FAQ side panel, widening the window to make room for it.
        private void SetFaqOpen(bool open)
        {
            if (open == _faqOpen) return;
            _faqOpen = open;

            FaqPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            if (WindowState == WindowState.Normal)
                Width += open ? FaqPanelExtraWidth : -FaqPanelExtraWidth;
        }

        private void OpenGitHub_Click(object sender, RoutedEventArgs e)
        {
            MenuButton.IsChecked = false;
            try { App.OpenUrl(App.GitHubUrl); }
            catch (Exception ex) { SetStatus($"Couldn't open the browser: {ex.Message}"); }
        }

        private void OpenHotkeys_Click(object sender, RoutedEventArgs e)
        {
            MenuButton.IsChecked = false;

            var dlg = new HotkeysWindow(
                _settings.SelectedResolutionHotkey?.ToHotkey(),
                _settings.RestoreNativeHotkey?.ToHotkey()) { Owner = this };

            if (dlg.ShowDialog() != true) return;

            _settings.SelectedResolutionHotkey = dlg.SelectedHotkey.HasValue ? new HotkeyConfig(dlg.SelectedHotkey.Value) : null;
            _settings.RestoreNativeHotkey      = dlg.RestoreHotkey.HasValue  ? new HotkeyConfig(dlg.RestoreHotkey.Value)  : null;
            SettingsService.Save(_settings);

            var failures = ReloadHotkeys();
            SetStatus(failures.Count > 0
                ? "Saved, but these couldn't be registered (in use by another app): " + string.Join(", ", failures)
                : "Hotkeys saved.");
        }

        private void BuildResolutionButtons()
        {
            ResPanel.Children.Clear();
            _selectedButton = null;

            foreach (var m in _display.ListResolutions())
            {
                var mode = m; // capture
                var btn = new Button
                {
                    Content = $"{mode.Width} × {mode.Height}",
                    Style = (Style)FindResource("PillButton"),
                    Margin = new Thickness(0, 0, 8, 8),
                    ToolTip = $"{mode.Width} × {mode.Height} @ {mode.RefreshHz}Hz",
                };
                btn.Click += (_, __) => SelectMode(btn, mode);
                ResPanel.Children.Add(btn);

                // Re-highlight the resolution remembered from last time.
                if (mode.Width == _settings.SelectedWidth && mode.Height == _settings.SelectedHeight)
                    MarkSelected(btn, mode);
            }
        }

        // Clicking a tile only selects it (highlight). Apply it with the "Apply
        // resolution" button or the hotkey.
        private void SelectMode(Button btn, DisplayMode mode)
        {
            MarkSelected(btn, mode);
            _settings.SelectedWidth = mode.Width;
            _settings.SelectedHeight = mode.Height;
            SettingsService.Save(_settings);
            SetStatus($"Selected {mode.Width} × {mode.Height}. Click 'Apply resolution' to switch to it.");
        }

        private void MarkSelected(Button btn, DisplayMode mode)
        {
            if (_selectedButton != null)
                _selectedButton.Style = (Style)FindResource("PillButton");
            _selectedButton = btn;
            btn.Style = (Style)FindResource("SelectedPillButton");
            _selectedMode = mode;
        }

        private void ApplySelected_Click(object sender, RoutedEventArgs e) => ApplySelectedResolution();

        // Apply whichever resolution is currently selected. Shared by the button and the hotkey.
        private void ApplySelectedResolution()
        {
            if (_selectedMode is not { } m)
            {
                SetStatus("No resolution selected - click one in the list first.");
                return;
            }
            var r = _display.Apply(m.Width, m.Height, m.RefreshHz);
            SetStatus(r.Success ? $"Applied selected: {m.Width} × {m.Height}." : r.Message);
            RefreshCurrent();
        }

        private void ApplyCustom_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(WidthBox.Text, out int w) ||
                !int.TryParse(HeightBox.Text, out int h) || w <= 0 || h <= 0)
            {
                SetStatus("Enter a valid width and height, e.g. 1440 × 1080.");
                return;
            }

            int refresh = _display.Native.RefreshHz;
            var verdict = _validator.Validate(w, h, refresh);

            switch (verdict.Result)
            {
                case Compatibility.DirectlySupported:
                    ApplyWithAutoRevert(w, h, refresh);
                    break;

                case Compatibility.NotCurrentlySupported:
                    // The monitor-disable trick lifts the panel's EDID limit and usually
                    // gets a stretched mode accepted without any driver-side creation.
                    SetStatus($"{verdict.Message}  Try 'Disable all monitors' then apply - " +
                              "that often makes stretched modes work.");
                    break;

                case Compatibility.ExceedsPanelLimits:
                    SetStatus($"Won't apply - {verdict.Message}");
                    break;

                default:
                    SetStatus(verdict.Message);
                    break;
            }
        }

        private void ApplyWithAutoRevert(int w, int h, int refresh)
        {
            var r = _display.Apply(w, h, refresh);
            if (!r.Success)
            {
                SetStatus(r.Message);
                return;
            }

            RefreshCurrent();
            var dlg = new KeepChangesDialog(_display.Native) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                SetStatus($"Kept {w} × {h}.");
            }
            else
            {
                _display.RestoreNative();
                RefreshCurrent();
                SetStatus("Reverted to your native resolution (kept your display safe).");
            }
        }

        private void RestoreNative_Click(object sender, RoutedEventArgs e) => RestoreNativeAction();

        private void RestoreNativeAction()
        {
            var r = _display.RestoreNative();
            SetStatus(r.Message);
            RefreshCurrent();
        }

        // Save the current custom W×H as your stretched res. Only allow saving a mode
        // the driver actually accepts, so "Apply stretched res" is always safe with no dialog.
        private void SaveStretch_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(WidthBox.Text, out int w) ||
                !int.TryParse(HeightBox.Text, out int h) || w <= 0 || h <= 0)
            {
                SetStatus("Enter the stretched width and height first, e.g. 1440 × 1080.");
                return;
            }

            int refresh = _display.Native.RefreshHz;
            if (!_display.CanApply(w, h, refresh))
            {
                SetStatus($"{w}×{h} isn't accepted right now. If it needs the monitor-disable trick, do that first, then save it.");
                return;
            }

            _settings.StretchWidth = w;
            _settings.StretchHeight = h;
            SettingsService.Save(_settings);
            UpdateStretchInfo();
            SetStatus($"Saved {w} × {h} as your stretched res. Use 'Apply stretched res' to switch to it.");
        }

        // Apply the saved stretched res in one click. Verified when saved, so no dialog.
        // Shared by the on-screen button and the optional hotkey.
        private void ApplyStretch_Click(object sender, RoutedEventArgs e) => ApplyStretchAction();

        private void ApplyStretchAction()
        {
            if (_settings.StretchWidth <= 0 || _settings.StretchHeight <= 0)
            {
                SetStatus("No stretched res saved yet - set one with 'Save as my stretched res'.");
                return;
            }

            var r = _display.Apply(_settings.StretchWidth, _settings.StretchHeight, _display.Native.RefreshHz);
            SetStatus(r.Success
                ? $"Stretched: {_settings.StretchWidth} × {_settings.StretchHeight}."
                : r.Message);
            RefreshCurrent();
        }

        private void UpdateStretchInfo()
        {
            StretchInfo.Text = _settings.StretchWidth > 0
                ? $"Saved: {_settings.StretchWidth} × {_settings.StretchHeight}"
                : "No stretched res saved yet.";
        }

        private void SetFill_Click(object sender, RoutedEventArgs e)
        {
            var r = _config.SetFill();
            SetStatus(r.Message);
        }

        private void VerifySettings_Click(object sender, RoutedEventArgs e)
        {
            var s = _config.ReadCurrentSettings();
            SetStatus($"Valorant is currently: {s.Describe()}");
        }

        private void UnlockConfig_Click(object sender, RoutedEventArgs e)
        {
            var r = _config.UnlockConfig();
            SetStatus(r.Message);
        }

        private void LaunchValorant_Click(object sender, RoutedEventArgs e)
        {
            if (!ValorantLauncher.Launch(out var msg, _settings.RiotClientPath))
            {
                var dlg = new OpenFileDialog
                {
                    Title = "Locate RiotClientServices.exe",
                    Filter = "RiotClientServices.exe|RiotClientServices.exe|Executables (*.exe)|*.exe",
                    InitialDirectory = @"C:\Riot Games\Riot Client",
                };
                if (dlg.ShowDialog() == true)
                {
                    _settings.RiotClientPath = dlg.FileName;
                    SettingsService.Save(_settings);
                    ValorantLauncher.Launch(out msg, _settings.RiotClientPath);
                }
            }
            SetStatus(msg);
        }

        private void DisableMonitors_Click(object sender, RoutedEventArgs e)
        {
            MonitorService.DisableAll(out var msg);
            SetStatus(msg);
        }

        private void EnableMonitors_Click(object sender, RoutedEventArgs e)
        {
            MonitorService.EnableAll(out var msg);
            SetStatus(msg);
        }

        private void RefreshCurrent()
        {
            try { CurrentResText.Text = _display.Current.ToString(); }
            catch { CurrentResText.Text = "-"; }
        }

        // Scroll the resolution list on hover, without needing to click into it first.
        private void ResScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            ResScroll.ScrollToVerticalOffset(ResScroll.VerticalOffset - e.Delta);
            e.Handled = true;
        }

        private void SetStatus(string? s) => StatusText.Text = s ?? string.Empty;
    }
}
