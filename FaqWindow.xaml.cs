using System.Windows;

namespace Aspectra
{
    /// <summary>A scrollable list of common questions about what Aspectra does and its safety model.</summary>
    public partial class FaqWindow : Window
    {
        public FaqWindow() => InitializeComponent();

        private void GitHub_Click(object sender, RoutedEventArgs e) => App.OpenUrl(App.GitHubUrl);

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
