using System;
using System.IO;
using System.Text.Json;

namespace Aspectra.Services
{
    public sealed class Settings
    {
        public string? RiotClientPath { get; set; }
        public int StretchWidth { get; set; }
        public int StretchHeight { get; set; }

        /// <summary>The resolution selected in the list, remembered so a hotkey can re-apply it.</summary>
        public int SelectedWidth { get; set; }
        public int SelectedHeight { get; set; }

        /// <summary>Optional hotkey that applies the selected resolution.</summary>
        public HotkeyConfig? SelectedResolutionHotkey { get; set; }

        /// <summary>Optional hotkey that restores the native resolution.</summary>
        public HotkeyConfig? RestoreNativeHotkey { get; set; }
    }

    /// <summary>Persists Aspectra settings to %APPDATA%\Aspectra\settings.json.</summary>
    public static class SettingsService
    {
        private static string Dir => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Aspectra");
        private static string FilePath => Path.Combine(Dir, "settings.json");

        public static Settings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
            }
            catch { /* fall through to defaults */ }
            return new Settings();
        }

        public static void Save(Settings s)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(FilePath,
                    JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch { /* non-fatal */ }
        }
    }
}