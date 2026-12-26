# Changelog

## [1.0.0] - 2026-12-26

Initial public release of **Ch3rryScanner**, a ground-up `.NET 8` WinForms refactor of AdeptiScanner-ZZZ.

### Highlights
- **4-Pass Tesseract OCR Pipeline** with `LockBits` preprocessing, fuzzy Drive Disc catalog matching, and strict disc validation.
- **Guided Auto-Scan** with **Prepare Auto Scan** calibration preview, strict left-to-right row stepping, single-pass bottom-of-list detection, global `Esc` pause/resume, **Stop Now** hard cancel, and completion chime/dialog.
- **Manual Single-Disc Capture** (**Add Disc**) and direct **Zenless Optimizer Data (ZOD)** JSON export to `Scan_Results/`.
- **Auto-Focus ZZZ Window** support for windowed mode and multi-monitor setups, plus Per-Monitor V2 DPI awareness and opt-in update checks.
- **Portable Release Packaging** with root-level `Run Ch3rryScanner.bat` launcher and `package-release.ps1`.
