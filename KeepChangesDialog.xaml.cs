using System;
using System.Windows;
using System.Windows.Threading;
using Aspectra.Services;

namespace Aspectra
{
    /// <summary>
    /// "Keep or revert" dialog with a 15-second countdown. If the user doesn't
    /// confirm (e.g. the new mode black-screened and they can't see this box),
    /// DialogResult comes back false so the caller reverts to native.
    /// </summary>
    public partial class KeepChangesDialog : Window
    {
        private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };
        private readonly string _native;
        private int _remaining = 15;

        public KeepChangesDialog(DisplayMode native)
        {
            InitializeComponent();
            _native = native.ToString();
            UpdateText();

            _timer.Tick += (_, __) =>
            {
                _remaining--;
                if (_remaining <= 0)
                {
                    _timer.Stop();
                    DialogResult = false; // timed out -> revert
                }
                else
                {
                    UpdateText();
                }
            };
            _timer.Start();
        }

        private void UpdateText() =>
            CountdownText.Text = $"Reverting to {_native} in {_remaining}s unless you keep it.";

        private void Keep_Click(object sender, RoutedEventArgs e)
        {
            _timer.Stop();
            DialogResult = true;
        }

        private void Revert_Click(object sender, RoutedEventArgs e)
        {
            _timer.Stop();
            DialogResult = false;
        }
    }
}
