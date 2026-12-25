<div align="center">
  <img src="assets/ellen.png" alt="Ch3rryScanner" width="140" />
  <h1>Ch3rryScanner</h1>
  <p>A .NET 8 Drive Disc OCR scanner for <strong>Zenless Zone Zero</strong> that exports <strong>Zenless Optimizer Data (ZOD)</strong> JSON.</p>
  <p>
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 8" />
    <img src="https://img.shields.io/badge/Platform-Windows-0078D6?style=flat-square&logo=windows&logoColor=white" alt="Windows" />
    <img src="https://img.shields.io/badge/UI-WinForms-0A66C2?style=flat-square" alt="WinForms" />
  </p>
</div>

## Features

- **4-Pass Tesseract OCR Pipeline** — Local `LockBits` preprocessing, fuzzy catalog matching, and strict disc validation for Drive Disc sets, slots, levels, rarities, main stats, and substats (including `+N` roll counts).
- **Guided Auto-Scan Workflow** — **Prepare Auto Scan** captures the game window, previews the cropped disc card, and verifies OCR without adding the test disc; once verified, status turns green (**`Auto-Scan: Ready`**) and unlocks **Start Auto Scan**.
- **Live Controls & Completion Alert** — Pause anytime with **Pause (Esc)** (also auto-pauses when the scanner regains focus; releases **Esc** while paused until you click **Resume**), abort immediately with **Stop Now**, and get an audio chime + foreground summary dialog when scanning finishes.
- **Manual Single-Disc Capture** — Use **Add Disc** whenever you only want to scan and store the currently selected Drive Disc.
- **Direct ZOD JSON Export** — Exports all stored discs directly to `Scan_Results/export*.ZOD.json` for import into Zenless Optimizer.
- **Auto-Focus ZZZ Window** — Tracks and focuses the `ZenlessZoneZero` window automatically (supports windowed mode and multi-monitor setups), with a toggle to fall back to manual primary-screen capture.
- **Opt-In Update Checks** — Both app release checks and `ArtifactInfo.json` game-data checks default to **off** (no startup network traffic unless enabled under **Options** or triggered manually via **Check for Updates**).
- **Administrator Verification** — Displays a color-coded **`Admin: OK`** / **`Admin: Required`** header and warns on startup if launched without elevation.

## How to Use

1. **Run as Administrator** — Launch `Ch3rryScanner.exe` with elevated privileges (required for game window capture, the global `Esc` pause hotkey, and simulated mouse input).
2. **Open Disc Storage in ZZZ** — Launch **Zenless Zone Zero**, open **Storage → Drive Discs**, and scroll to the very top of your disc list.
3. **Prepare Auto Scan** — Click **Prepare Auto Scan** and verify the cropped card preview, parsed log output, and green **`Auto-Scan: Ready`** status. *(This calibration read is not added to your stored disc list.)*
4. **Start Auto Scan** — Click **Start Auto Scan** to scan and scroll through your discs automatically. Press **Esc** (or click **Pause (Esc)**) to pause, click **Resume** to continue, or click **Stop Now** to stop immediately.
5. **Or Add Discs Manually** — Instead of auto-scanning, you can click **Add Disc** to capture and store individual Drive Discs one at a time.
6. **Export ZOD JSON** — Click **Export ZOD JSON** to write your scanned discs to `Scan_Results/` and import the resulting `.ZOD.json` file into **Zenless Optimizer**.

> **Tip (`Auto-focus ZZZ window`):** Keep **Auto-focus ZZZ window** checked so Ch3rryScanner tracks and focuses the `ZenlessZoneZero` window automatically (works in windowed mode and multi-monitor setups). Uncheck it if you prefer to fall back to capturing your primary screen manually.

## Requirements & Build from Source

- **OS:** Windows 10 / 11 (x64)
- **SDK:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

Run from the repository root:

```powershell
dotnet build Ch3rryScanner.sln -c Release -warnaserror
dotnet test Ch3rryScanner.sln -c Release --verbosity normal
dotnet run --project src/ZzzScanner.App -c Release
```

## Safety & Disclaimer

Ch3rryScanner operates strictly through screen capture, local OCR, and simulated mouse input—it does **not** read, inject into, or modify Zenless Zone Zero memory or game files.

It should be safe, but **use it at your own risk — I am not responsible for any actions taken on your Zenless Zone Zero / HoYoverse account.**

## Acknowledgements

- **[WFInfo](https://github.com/WFCD/WFinfo)** — Code patterns heavily adapted from WFInfo in the original application.
- **[Inventory_Kamera](https://github.com/Andrewthe13th/Inventory_Kamera)** — Trained Tesseract OCR model (`genshin.traineddata`).
- **[AdeptiScanner-ZZZ](https://github.com/D1firehail/AdeptiScanner-ZZZ)** — The original scanner this refactor is based on.
