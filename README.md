<div align="center">
  <img src="assets/ellen.png" alt="Ch3rryScanner" width="140" />
  <h1>Ch3rryScanner</h1>
  <p>A .NET 8 Drive Disc OCR scanner for <strong>Zenless Zone Zero</strong> that exports <strong>Zenless Optimizer Data (ZOD)</strong> JSON.</p>
  <p>
    <a href="https://github.com/Ch3rryTea/Ch3rryScannerZZZ/releases/latest"><img src="https://img.shields.io/github/v/release/Ch3rryTea/Ch3rryScannerZZZ?style=flat-square&label=Release" alt="Latest Release" /></a>
    <a href="https://github.com/Ch3rryTea/Ch3rryScannerZZZ/actions/workflows/build.yaml"><img src="https://github.com/Ch3rryTea/Ch3rryScannerZZZ/actions/workflows/build.yaml/badge.svg" alt="Build and Test" /></a>
    <img src="https://img.shields.io/badge/.NET-8.0-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt=".NET 8" />
    <img src="https://img.shields.io/badge/Platform-Windows-0078D6?style=flat-square&logo=windows&logoColor=white" alt="Windows" />
    <img src="https://img.shields.io/badge/UI-WinForms-0A66C2?style=flat-square&logo=windows&logoColor=white" alt="WinForms" />
    <img src="https://img.shields.io/badge/License-Apache--2.0-green?style=flat-square" alt="Apache-2.0 License" />
  </p>
  <p>
    <img src="assets/screenshot.png" alt="Ch3rryScanner showing Auto-Scan: Ready and a parsed Bloodwing Nocturne Drive Disc preview" width="760" />
  </p>
</div>

## Features

- **4-Pass Tesseract OCR Pipeline** — Local `LockBits` preprocessing, fuzzy catalog matching, and strict disc validation for Drive Disc sets, slots, levels, rarities, main stats, and substats (including `+N` roll counts).
- **Guided Auto-Scan Workflow** — **Prepare Auto Scan** captures the game window, previews the cropped disc card, and verifies OCR without adding the test disc; once verified, status turns green (**`Auto-Scan: Ready`**) and unlocks **Start Auto Scan**.
- **Live Controls & Completion Alert** — Pause anytime with **Esc** (or **Pause (Esc)**; also auto-pauses when the scanner regains focus), resume with **Resume**, abort immediately with **Stop Now**, and get an audio chime + foreground summary dialog when scanning finishes.
- **Manual Single-Disc Capture** — Use **Add Disc** whenever you only want to scan and store the currently selected Drive Disc.
- **Direct ZOD JSON Export** — Exports all stored discs directly to `Scan_Results/export*.ZOD.json` for import into Zenless Optimizer.
- **Auto-Focus ZZZ Window** — Tracks and focuses the `ZenlessZoneZero` window automatically (supports windowed mode and multi-monitor setups), with a toggle to fall back to manual primary-screen capture.
- **Opt-In Update Checks** — Both app release checks and `ArtifactInfo.json` game-data checks default to **off** (no startup network traffic unless enabled under **Options** or triggered manually via **Check for Updates**).

## Prerequisites

- **OS:** Windows 10 / 11 (x64)
- **Runtime (Portable Release):** [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) and [Visual C++ 2015–2022 Redistributable (x64)](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist) (required by Tesseract native binaries).
- **Building from Source:** [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)

## How to Use

1. **Download, Extract & Launch as Administrator** — Download the latest `Ch3rryScanner-v*-win-x64.zip` from **[GitHub Releases](https://github.com/Ch3rryTea/Ch3rryScannerZZZ/releases/latest)** and extract it to a folder of your choice. Right-click **`Ch3rryScanner.exe`** and choose **Run as administrator** (required for game window capture, the global `Esc` pause hotkey, and simulated mouse input).
   > **Note (Windows SmartScreen):** Because `Ch3rryScanner.exe` is unsigned, Windows may display *"Windows protected your PC"* on first launch. Click **More info → Run anyway** (or build from source below if you prefer).
2. **Open Disc Storage in ZZZ** — Launch **Zenless Zone Zero**, open **Storage → Drive Discs**, and scroll to the top of your disc list.
3. **Prepare Auto Scan** — Click **Prepare Auto Scan** and verify the cropped card preview, parsed log output, and green **`Auto-Scan: Ready`** status. *(This calibration read is not added to your stored disc list.)*
4. **Start Auto Scan** — Click **Start Auto Scan** to scan and scroll through your discs automatically.
   > **Warning:** **Do not move the mouse or touch the keyboard while Auto-Scan is running.** Press **Esc** at any time to pause, then click **Resume** to continue or **Stop Now** to cancel immediately.
5. **Or Add Discs Manually** — Instead of auto-scanning, you can click **Add Disc** to capture and store individual Drive Discs one at a time.
6. **Export ZOD JSON** — Click **Export ZOD JSON** to write your scanned discs to `Scan_Results/export*.ZOD.json` and import that file into **Zenless Optimizer**.

> **Tip (`Auto-focus ZZZ window`):** Keep **Auto-focus ZZZ window** checked so Ch3rryScanner tracks and focuses the `ZenlessZoneZero` window automatically (works in windowed mode and multi-monitor setups). Uncheck it if you prefer to fall back to capturing your primary screen manually.

## Known Limitations & Troubleshooting

- **Starting at the very bottom of the inventory:** Starting Auto-Scan while already scrolled all the way to the very bottom of the Drive Disc list can cause unexpected upward scrolling (ZZZ snaps a slightly clipped top row into view on the first click). Start from the top or middle of the list—or scroll up slightly before clicking **Start Auto Scan**.
- **Elevation (`Admin: Required`):** If clicks or `Esc` pause do not register while Zenless Zone Zero is focused, restart Ch3rryScanner as Administrator.
- **Window moved or resized during scan:** Auto-Scan stops safely if the ZZZ window is moved, resized, or closed mid-scan; re-run **Prepare Auto Scan** before starting again.

## Building from Source

Run from the repository root with the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) installed:

```powershell
dotnet format Ch3rryScanner.sln --verify-no-changes
dotnet build Ch3rryScanner.sln -c Release -warnaserror
dotnet test Ch3rryScanner.sln -c Release --verbosity normal --blame-hang-timeout 10s
```

To build and package a portable release archive under `release/`:

```powershell
powershell -ExecutionPolicy Bypass -File .\package-release.ps1
```

## Safety & Disclaimer

Ch3rryScanner operates strictly through screen capture, local OCR, and simulated mouse input—it does **not** read, inject into, or modify Zenless Zone Zero memory or game files.

It should be safe, but **use it at your own risk — I am not responsible for any actions taken on your Zenless Zone Zero / HoYoverse account.**

## Acknowledgements & License

- **[AdeptiScanner-ZZZ](https://github.com/D1firehail/AdeptiScanner-ZZZ)** — The original scanner this refactor is based on (Apache-2.0).
- **[WFInfo](https://github.com/WFCD/WFInfo)** — Code patterns adapted in the original application (Apache-2.0).
- **[Inventory_Kamera](https://github.com/Andrewthe13th/Inventory_Kamera)** — Trained Tesseract OCR model (`genshin.traineddata`, MIT).

Licensed under the **Apache License 2.0** — see [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt) for full details.