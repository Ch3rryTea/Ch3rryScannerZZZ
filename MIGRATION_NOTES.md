# Migration Notes — Intentional Deviations from Legacy AdeptiScanner-ZZZ

Every intentional behavioral change compared to the legacy codebase in `LegacyCode/` is logged here so parity tests and users never encounter silent regressions.

| ID | Area | Legacy Behavior | New Behavior | Rationale | Status |
| :--- | :--- | :--- | :--- | :--- | :--- |
| DEV-001 | Image Saving (`saveImages`) | `button_auto_Click` read `checkbox_saveImages.Checked` but passed hardcoded `false` to `discAuto`. | Respects the user's `SaveImages` option end-to-end. | Fixes broken user setting discovered in audit. | Planned (Slice 4) |
| DEV-002 | Export Summary Count | Displayed unfiltered `scannedDiscs.Count` after export. | Displays the exact filtered count written to the ZOD `discs` array. | Eliminates misleading export counts. | Planned (Slice 1 / Slice 3) |
| DEV-003 | Load Artifact File | `button_loadArtifacts_Click` assigned `Disc importedDisc = null` and always imported 0 discs. | Implements full `ZodSerializer.Deserialize` round-trip (or hides the control until wired). | Fixes broken stub behavior. | Planned (Slice 1 / Slice 3) |
| DEV-004 | Error Surfacing | Bare `catch` blocks silently swallowed corrupt `settings.json`, unreadable screenshots, and update failures. | Logs structured errors and surfaces actionable messages in UI/logs with safe fallbacks. | Improves field debuggability and prevents silent failures. | Planned (Slices 1–5) |
| DEV-005 | Genshin Impact Carryover | Included unused Genshin weapon scanning, `WeaponDataParser`, `fromGOODArtifact`, Traveler/Wanderer inputs, `TopScrollConfirmationStage`, and Genshin `EnkaApi`. | Removed completely from the ZZZ scanner codebase. | Eliminates ~600+ lines of dead/broken carryover; a dedicated ZZZ Enka client can be added later as an isolated slice. | Confirmed (Bootstrap) |
