# Aspectra

A small Windows GUI for switching resolution and setting up Valorant stretched
resolution in one place. Built with C# / WPF (.NET 8).

## Build & run

Requirements: the [.NET SDK 8.0+ (or 10.0)](https://dotnet.microsoft.com/download).
VS Code users also want the **C# Dev Kit** extension.

```powershell
cd Aspectra
dotnet run
```

Make a standalone, double-clickable exe:

```powershell
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
# -> bin\Release\net10.0-windows\win-x64\publish\Aspectra.exe
```

## Stretched-res workflow (AMD/NVIDIA/Intel)

**One-time setup**
1. **Monitors → Disable all monitors** (approve the UAC prompt). This lifts the
   panel's EDID limit so the GPU accepts stretched modes.
2. Enter your stretched size (e.g. `1440` × `1080`) and **Apply custom**. Confirm
   it looks right within the 15-second keep/revert prompt.
3. **Save as my stretched res** - binds it to the F2 hotkey.
4. With **Valorant closed**, click **Set Windowed Fullscreen + Fill**. This writes
   the correct keys and marks the file read-only so Valorant can't revert it.
   Click **Verify** to confirm it reads "Windowed Fullscreen, Fill".

**Every match**
- Loading a match resets you to native, so once you're fully loaded in, press
  **F2** to apply your stretched res. **F3** restores native. No alt-tab needed.

**When you want to change Valorant video settings normally again**
- Click **Unlock config** first, or the game won't be able to save changes.

## Safety notes

- The app only edits Valorant's config while the game is **closed**, and backs the
  file up (`.aspectra-*.bak`) before every write.
- Applying a custom resolution is wrapped in a **15-second auto-revert**, so a bad
  mode can never strand you on a black screen.
- The app changes resolution via a session-only Windows call - a reboot always
  returns you to your true native mode.

## Files

| File | Role |
|------|------|
| `DisplayService.cs` | Enumerate / apply / restore resolutions (Win32) |
| `ResolutionValidator.cs` | Compatibility gate before applying a custom mode |
| `ValorantConfigService.cs` | Locate + safely edit GameUserSettings.ini, read-only lock |
| `ValorantLauncher.cs` | Launch Valorant via the Riot client |
| `MonitorService.cs` | Enable/disable monitors (elevated PowerShell) |
| `GpuService.cs` | Detect GPU vendor |
| `HotkeyService.cs` | Global F2/F3 hotkeys |
| `SettingsService.cs` | Persisted settings (%APPDATA%\Aspectra) |
| `KeepChangesDialog.*` | 15-second keep/revert dialog |
| `MainWindow.*`, `App.*` | UI |
