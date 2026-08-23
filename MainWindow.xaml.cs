using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;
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

        // Smooth-scroll state for the resolution list.
        private double _scrollTarget;
        private bool _scrollAnimating;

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
        }

        // Global hotkeys need the window handle, which exists only once the HWND is up.
        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            // Gentle fade-in on launch.
            BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));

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

        // Show/hide the FAQ side panel, smoothly widening the window to make room.
        private void SetFaqOpen(bool open)
        {
            if (open == _faqOpen) return;
            _faqOpen = open;

            double target = WindowState == WindowState.Normal
                ? ActualWidth + (open ? FaqPanelExtraWidth : -FaqPanelExtraWidth)
                : ActualWidth;

            if (open)
            {
                FaqPanel.Visibility = Visibility.Visible;
                FaqPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(220)));
            }
            else
            {
                var fade = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(160));
                fade.Completed += (_, __) => FaqPanel.Visibility = Visibility.Collapsed;
                FaqPanel.BeginAnimation(OpacityProperty, fade);
            }

            AnimateWidth(target);
        }

        // Animate the window width, then release the property so the user can still resize.
        private void AnimateWidth(double to)
        {
            var anim = new DoubleAnimation(ActualWidth, to, TimeSpan.FromMilliseconds(200))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            anim.Completed += (_, __) =>
            {
                BeginAnimation(WidthProperty, null);
                Width = to;
            };
            BeginAnimation(WidthProperty, anim);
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

            foreach (var mode in AllResolutions())
            {
                var m = mode; // capture
                var btn = new Button
                {
                    Content = $"{m.Width} × {m.Height}",
                    Style = (Style)FindResource("PillButton"),
                    Margin = new Thickness(0, 0, 8, 8),
                    ToolTip = $"{m.Width} × {m.Height} @ {m.RefreshHz}Hz",
                };
                btn.Click += (_, __) => SelectMode(btn, m);
                ResPanel.Children.Add(btn);

                // Re-highlight the resolution remembered from last time.
                if (m.Width == _settings.SelectedWidth && m.Height == _settings.SelectedHeight)
                    MarkSelected(btn, m);
            }
        }

        // Driver-reported resolutions plus any the user created, largest first.
        private IEnumerable<DisplayMode> AllResolutions()
        {
            var modes = _display.ListResolutions().ToList();
            foreach (var c in _settings.CustomResolutions)
                if (!modes.Any(d => d.Width == c.Width && d.Height == c.Height))
                    modes.Add(new DisplayMode(c.Width, c.Height, _display.Native.RefreshHz));
            return modes.OrderByDescending(m => m.Width).ThenByDescending(m => m.Height);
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
            SetStatus(r.Success ? $"Applied {m.Width} × {m.Height}." : r.Message);
            RefreshCurrent();
        }

        // Add a custom width×height to the resolution list so it can be selected and
        // applied. If the driver accepts it now, apply it once (with the auto-revert
        // safety net) so the user confirms it displays before it's kept in the list.
        private void CreateResolution_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(WidthBox.Text, out int w) ||
                !int.TryParse(HeightBox.Text, out int h) || w <= 0 || h <= 0)
            {
                SetStatus("Enter a valid width and height, e.g. 1440 × 1080.");
                return;
            }

            if (ModeExists(w, h))
            {
                SelectSaved(w, h);
                SetStatus($"{w} × {h} is already in the list - selected it. Click 'Apply resolution' to switch to it.");
                return;
            }

            int refresh = _display.Native.RefreshHz;
            var verdict = _validator.Validate(w, h, refresh);

            switch (verdict.Result)
            {
                case Compatibility.DirectlySupported:
                    // Test-apply so the user confirms it looks right; only keep it if kept.
                    if (ApplyWithAutoRevert(w, h, refresh))
                        AddCustom(w, h, $"Created {w} × {h} and added it to the list.");
                    break;

                case Compatibility.NotCurrentlySupported:
                    // Can't be created now, so don't add it to the list.
                    SetStatus($"Can't create {w} × {h} yet - your driver won't accept it. " +
                              "Try 'Disable all monitors' first, then Create resolution again.");
                    break;

                case Compatibility.ExceedsPanelLimits:
                    SetStatus($"Won't create - {verdict.Message}");
                    break;

                default:
                    SetStatus(verdict.Message);
                    break;
            }
        }

        private bool ModeExists(int w, int h) =>
            AllResolutions().Any(m => m.Width == w && m.Height == h);

        // Persist the custom size, remember it as the selection, and rebuild the list
        // (which highlights the newly selected tile).
        private void AddCustom(int w, int h, string message)
        {
            _settings.CustomResolutions.Add(new CustomResolution { Width = w, Height = h });
            SelectSaved(w, h);
            SetStatus(message);
        }

        private void SelectSaved(int w, int h)
        {
            _settings.SelectedWidth = w;
            _settings.SelectedHeight = h;
            SettingsService.Save(_settings);
            BuildResolutionButtons();
        }

        // Applies a mode and shows the 15-second keep/revert dialog. Returns true only
        // if it applied and the user chose to keep it.
        private bool ApplyWithAutoRevert(int w, int h, int refresh)
        {
            var r = _display.Apply(w, h, refresh);
            if (!r.Success)
            {
                SetStatus(r.Message);
                return false;
            }

            RefreshCurrent();
            var dlg = new KeepChangesDialog(_display.Native) { Owner = this };
            if (dlg.ShowDialog() == true)
            {
                SetStatus($"Kept {w} × {h}.");
                return true;
            }

            _display.RestoreNative();
            RefreshCurrent();
            SetStatus("Reverted to your native resolution (kept your display safe).");
            return false;
        }

        private void RestoreNative_Click(object sender, RoutedEventArgs e) => RestoreNativeAction();

        private void RestoreNativeAction()
        {
            var r = _display.RestoreNative();
            SetStatus(r.Message);
            RefreshCurrent();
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

        // Smoothly animate the resolution list on wheel scroll (also works on hover,
        // without clicking in first). Rapid ticks accumulate onto the last target.
        private void ResScroll_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            double from = ResScroll.VerticalOffset;
            double baseOffset = _scrollAnimating ? _scrollTarget : from;
            double target = Math.Max(0, Math.Min(ResScroll.ScrollableHeight, baseOffset - e.Delta));
            _scrollTarget = target;
            _scrollAnimating = true;

            var anim = new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(220))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            anim.Completed += (_, __) => _scrollAnimating = false;
            ResScroll.BeginAnimation(ScrollAnimationBehavior.VerticalOffsetProperty, anim);
            e.Handled = true;
        }

        private void SetStatus(string? s) => StatusText.Text = s ?? string.Empty;
    }
}
