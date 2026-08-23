using System;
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

        private void BuildResolutionButtons()
        {
            ResPanel.Children.Clear();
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
                btn.Click += (_, __) => ApplyMode(mode);
                ResPanel.Children.Add(btn);
            }
        }

        private void ApplyMode(DisplayMode m)
        {
            var r = _display.Apply(m.Width, m.Height, m.RefreshHz);
            SetStatus(r.Message);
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

                case Compatibility.NeedsCreation:
                    // The persistent-creation engine is the next module. Until it
                    // lands, the monitor-disable path usually gets there safely.
                    SetStatus($"{verdict.Message}  Next: the in-app creator will register this for you. " +
                              "For now, try 'Disable all monitors' then apply - that often works with no creation at all.");
                    break;

                case Compatibility.ExceedsPanelLimits:
                    SetStatus($"Won't create - {verdict.Message}");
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
        private void ApplyStretch_Click(object sender, RoutedEventArgs e)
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
