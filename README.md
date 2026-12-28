<div align="center">
  <img src="assets/ellen.png" alt="Ch3rryScanner" width="140" />
  <h1>Ch3rryScanner</h1>
  <p>A .NET 8 Drive Disc OCR scanner for <strong>Zenless Zone Zero</strong> that exports <strong>ZOD</strong> JSON.</p>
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

- **Fast Local OCR** — Reads Drive Disc sets, slots, levels, rarities, main stats, and substats (including `+N` roll counts) locally using Tesseract OCR, fuzzy catalog matching, and strict validation.
- **Guided Auto-Scan & Live Controls** — **Prepare Auto Scan** previews and verifies a test disc before unlocking **Start Auto Scan**; pause at any time with **Esc**, resume or stop immediately, and get an audio chime and summary dialog when scanning finishes.
- **Manual Single-Disc Capture** — Use **Add Disc** to scan and store individual Drive Discs one at a time.
- **Direct ZOD JSON Export** — Writes all stored discs directly to `Scan_Results/export*.ZOD.json`.

## Prerequisites

- **OS:** Windows 10 / 11 (x64)
- **Runtime:** [.NET 8 Desktop Runtime (x64)](https://dotnet.microsoft.com/download/dotnet/8.0) and [Visual C++ 2015–2022 Redistributable (x64)](https://learn.microsoft.com/cpp/windows/latest-supported-vc-redist) (required by Tesseract native binaries).

## How to Use

1. **Download, Extract & Launch as Administrator** — Download the latest `Ch3rryScanner-v*-win-x64.zip` from **[GitHub Releases](https://github.com/Ch3rryTea/Ch3rryScannerZZZ/releases/latest)** and extract it to a folder of your choice. Right-click **`Ch3rryScanner.exe`** and select **Run as administrator** (required for game window capture, the global `Esc` pause hotkey, and simulated mouse input).
   > **Note (Windows SmartScreen):** Because `Ch3rryScanner.exe` is unsigned, Windows may display *"Windows protected your PC"* on first launch. Click **More info → Run anyway** (or build from source below).
2. **Open Disc Storage in ZZZ** — Launch **Zenless Zone Zero** *(1080p Windowed recommended)*, open **Storage → Drive Discs**, and scroll to the top of your disc list.
3. **Prepare Auto Scan** — Click **Prepare Auto Scan** and verify the cropped card preview, parsed log output, and green **`Auto-Scan: Ready`** status. *(This calibration read is not added to your stored disc list.)*
4. **Start Auto Scan** — Click **Start Auto Scan** to scan and scroll through your discs automatically.
   > **Warning:** **Do not move the mouse or touch the keyboard while Auto-Scan is running.** Press **Esc** at any time to pause, then click **Resume** to continue or **Stop Now** to cancel immediately.
5. **Or Add Discs Manually** — Click **Add Disc** to capture and store individual Drive Discs one at a time.
6. **Export ZOD JSON** — Click **Export ZOD JSON** to save your scanned discs to `Scan_Results/export*.ZOD.json`.

> **Tip (`Auto-focus ZZZ window`):** Keep **Auto-focus ZZZ window** checked so Ch3rryScanner automatically tracks and focuses the `ZenlessZoneZero` window (works in windowed mode and multi-monitor setups). Uncheck it to fall back to capturing your primary screen manually.

## Troubleshooting

- **Elevation (`Admin: Required`) & Windows Smart App Control:** If clicks or `Esc` pause do not register while Zenless Zone Zero is focused, restart Ch3rryScanner as Administrator. **Windows Smart App Control** may also block `ZzzScanner.Vision.dll` because it is not digitally signed—restarting Ch3rryScanner as Administrator resolves this as well.
- **Auto-Scan preparation fails (`[ERROR] Prepare Auto Scan failed: No valid Drive Disc card column streak was detected.`):** This can happen even when debug images and logs successfully capture the Drive Discs. Change the *Zenless Zone Zero* display settings to **1080p Windowed** mode, then run **Prepare Auto Scan** again.
- **Starting at the very bottom of the inventory:** Starting Auto-Scan while scrolled all the way to the bottom of the Drive Disc list can cause unexpected upward scrolling (ZZZ snaps a slightly clipped top row into view on the first click). Start from the top or middle of the list, or scroll up slightly before clicking **Start Auto Scan**.
- **Window moved or resized during scan:** Auto-Scan stops safely if the ZZZ window is moved, resized, or closed mid-scan. Re-run **Prepare Auto Scan** before starting again.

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

Ch3rryScanner operates strictly through screen capture, local OCR, and simulated mouse input—it does **not** read, inject into, or modify Zenless Zone Zero memory or game files, and makes no network requests unless you enable update checks or click **Check for Updates**.

While this approach is designed to be safe, **use it at your own risk — I am not responsible for any actions taken on your Zenless Zone Zero / HoYoverse account.**

## Acknowledgements & License

- **[AdeptiScanner-ZZZ](https://github.com/D1firehail/AdeptiScanner-ZZZ)** — The original scanner this refactor is based on (Apache-2.0).
- **[WFInfo](https://github.com/WFCD/WFInfo)** — Code patterns adapted in the original application (Apache-2.0).
- **[Inventory_Kamera](https://github.com/Andrewthe13th/Inventory_Kamera)** — Trained Tesseract OCR model (`genshin.traineddata`, MIT).

Licensed under the **Apache License 2.0** — see [LICENSE](LICENSE) and [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt) for full details.