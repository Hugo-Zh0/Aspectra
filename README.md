# Aspectra

A small Windows GUI for switching resolution and setting up Valorant stretched
resolution in one place. Built with C# / WPF (.NET 10).

## Build & run

Requirements: the [.NET SDK 10](https://dotnet.microsoft.com/download) (the project
targets `net10.0-windows`). VS Code users also want the **C# Dev Kit** extension.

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
2. Under **Enter a custom size**, type your stretched size (e.g. `1440` × `1080`) and
   click **Switch to this size**. Confirm it looks right within the 15-second
   keep/revert prompt.
3. Click **Save this size as my stretched res**.
4. With **Valorant closed**, click **Set Windowed Fullscreen + Fill**. This writes
   the correct keys and marks the file read-only so Valorant can't revert it.
   Click **Check current settings** to confirm it reads "Windowed Fullscreen, Fill".

**Every match**
- Loading a match resets you to native, so once you're fully loaded in, click
  **Switch to my stretched res**. **Reset to native** puts it back.
- Alternatively, click a tile in the **RESOLUTIONS** list to select it (it highlights
  but doesn't switch yet), then apply it with the **Switch to selected** button. The
  selection is remembered between launches.
- Prefer keyboard shortcuts? Open the menu (top-left ☰) → **Set hotkeys** and assign
  a single key or a combination (e.g. `F2`, or `Ctrl + Alt + S`) to **Switch to
  selected resolution** and **Reset to native**. Hotkeys are global, so they work
  even while Valorant has focus - no alt-tab needed.

**When you want to change Valorant video settings normally again**
- Click **Unlock config** first, or the game won't be able to save changes.

## Menu

The **☰** menu (top-left) has:
- **FAQ** - opens a side panel with expandable common questions and the safety model.
- **Set hotkeys** - assign keys to *Switch to selected resolution* and *Reset to native*.
- **Open on GitHub** - the project home page.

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
| `HotkeyService.cs` | User-designated global hotkeys |
| `SettingsService.cs` | Persisted settings (%APPDATA%\Aspectra) |
| `KeepChangesDialog.*` | 15-second keep/revert dialog |
| `HotkeysWindow.*` | Record/assign hotkeys |
| `MainWindow.*`, `App.*` | UI (incl. the FAQ side panel) |
