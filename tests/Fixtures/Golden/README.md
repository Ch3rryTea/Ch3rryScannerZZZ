# Golden-File Parity Fixtures

Deterministic, anonymized parity fixtures used by `ZzzScanner.Tests`:

1. `ArtifactInfo.json` — ZZZ Drive Disc catalog metadata used by unit and parity tests.
2. `legacy_zod_sample.json` — Real 73-disc ZOD export JSON used for round-trip serialization parity tests.
3. `screenshots/` — 4 cropped Drive Disc card PNGs used by `DiscOcrParityTests`:
   - `bloodwing_nocturne_s15_slot1.png` (S-rank Lv. 15/15, Slot 1 — matches `legacy_zod_sample.json` entry 0)
   - `wuthering_salon_s00_slot1.png` (S-rank Lv. 00/15, Slot 1 — matches `legacy_zod_sample.json` last entry)
   - `chaotic_metal_s06_slot3.png` (S-rank Lv. 06/15, Slot 3)
   - `negative_discard_bar.png` (negative crop — verifies clean failure without producing a valid disc)

Do not include UIDs or personal account details in screenshots or JSON fixtures.
