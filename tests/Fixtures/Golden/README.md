# Golden-File Parity Fixtures

Place small, anonymized, deterministic parity fixtures captured from the legacy app here:

1. `ArtifactInfo.json` — Current ZZZ disc catalog metadata copied from `LegacyCode/`.
2. `legacy_zod_sample.json` — Real ZOD export JSON produced by the legacy app for the captured discs.
3. `ocr_samples.json` — Raw OCR text inputs (including noisy/misread strings) paired with expected `FindClosestMatch` and `DiscValidator` outcomes.
4. `screenshots/` (for Slice 2) — 6–8 anonymized 1080p ZZZ inventory screenshots covering:
   - S-rank max-level disc, A-rank disc, and B-rank disc
   - Partitions/slots 1–6, locked vs. unlocked, equipped vs. unequipped
   - 1–2 discs with set names prone to OCR misreads
   - 1 negative screenshot (wrong screen / occluded card)

Do not include UIDs or personal account details in screenshots or JSON fixtures.
