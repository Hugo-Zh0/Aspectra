using System.Diagnostics;
using System.Windows;

namespace Aspectra
{
    public partial class App : Application
    {
        /// <summary>Project home, used by the menu and FAQ "Open on GitHub" actions.</summary>
        public const string GitHubUrl = "https://github.com/Hugo-Zh0/Aspectra";

        /// <summary>Opens a URL in the user's default browser.</summary>
        public static void OpenUrl(string url) =>
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
    }
}
