using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Aspectra.Services
{
    public sealed class Settings
    {
        public string? RiotClientPath { get; set; }

        /// <summary>The resolution selected in the list, remembered so a hotkey can re-apply it.</summary>
        public int SelectedWidth { get; set; }
        public int SelectedHeight { get; set; }

        /// <summary>Custom sizes the user created; shown in the list alongside driver resolutions.</summary>
        public List<CustomResolution> CustomResolutions { get; set; } = new();

        /// <summary>Optional hotkey that applies the selected resolution.</summary>
        public HotkeyConfig? SelectedResolutionHotkey { get; set; }

        /// <summary>Optional hotkey that restores the native resolution.</summary>
        public HotkeyConfig? RestoreNativeHotkey { get; set; }
    }

    /// <summary>A width×height the user created; refresh follows the native display.</summary>
    public sealed class CustomResolution
    {
        public int Width { get; set; }
        public int Height { get; set; }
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