# GEMINI.md — OCR Desktop App Rebuild

## Project Context

This repository is a ground-up rebuild of a working legacy OCR Desktop application. The goal is to preserve core domain behavior while eliminating technical debt, enforcing clean architectural boundaries, and maintaining strict verification via automated tests and Git discipline.

- **Tech Stack / UI Framework:** C# / .NET 8 (LTS) WinForms (1:1 parity with Win32 P/Invoke and minimal migration friction)
- **OCR Engine / Pipeline:** Tesseract (`Tesseract` .NET wrapper + existing ZZZ/game-font `.traineddata` model) + `LockBits` pixel preprocessing (`System.Drawing.Common`, Windows-only)
- **Legacy Reference Location:** `LegacyCode/` (read-only reference folder inside `Ch3rryScanner`, excluded from Git via `.gitignore`)
- **Test Command:** `dotnet test -c Release --verbosity normal`
- **Type-Check Command:** `dotnet build -c Release -warnaserror`
- **Lint / Format Command:** `dotnet format --verify-no-changes`

---

## Core Workflow (Every Turn)

1. **Extract Specs Before Designing:** Never rebuild a feature from memory or assumptions. Read the legacy implementation first and produce a concise **Feature & Edge-Case Inventory** (inputs, outputs, state transitions, file/API schemas, and error handling) for approval before designing the new module.
2. **Clarify & Plan Before Coding:** Before writing or editing code, state your understanding of inputs, outputs, edge cases, and non-goals. Propose a concise implementation plan (affected files, module boundaries, data flow) and wait for explicit confirmation on any non-trivial change.
3. **Build in Small Vertical Slices:** Deliver one small, testable end-to-end user flow or domain capability at a time (with passing tests) rather than building empty UI or storage skeletons upfront. Avoid monolithic files, sweeping unrelated refactors, and unrequested features.
4. **Verify Every Change:** Add or update unit and integration tests for every behavior change. Always report the exact commands to run tests, type-checks, and linters to verify the diff.
5. **Flag Risks & Trade-offs Early:** Explicitly call out security considerations, performance bottlenecks (e.g., large images, memory spikes, blocking the UI thread), assumptions, or destructive actions before executing them.

---

## Ground-Up Rebuild & Legacy Parity

### 1. Separate Domain Logic from Technical Debt
Before porting any legacy behavior, explicitly classify every quirk and rule:

| Classification | Action in New Codebase | Examples |
| :--- | :--- | :--- |
| **Must-Keep Domain Logic** | Preserve behavior faithfully and cover with parity tests. | Preprocessing rules, OCR post-processing/cleanup, coordinate/region parsing, export formatting. |
| **Technical Debt** | Replace with clean architecture; never copy-paste messy patterns. | Coupled UI/I/O/OCR logic, global mutable state, magic numbers, hardcoded paths, swallowed errors. |

### 2. Use Legacy Code as a Parity Oracle
- Capture real input/output fixtures (**golden files**) from the working original app (e.g., sample input images/documents paired with expected extracted text, bounding boxes, or structured output).
- Run those exact fixtures against the new implementation's test suite to prove behavioral parity.
- Keep golden fixtures small, anonymized (no sensitive or private documents), and deterministic.

### 3. Log Intentional Deviations
- Never change legacy behavior silently.
- Whenever a feature is intentionally improved or altered compared to the original app, record the old behavior, new behavior, and rationale in `MIGRATION_NOTES.md`.

---

## Architecture & Code Quality

### Modularity & Architecture
- **Preserve Existing Conventions:** Match the new project's established directory structure, naming conventions, types, and abstractions.
- **Decouple Core from Edges:** Keep OCR preprocessing, recognition orchestration, and text post-processing independent of desktop UI widgets and filesystem/OS I/O so core logic can be tested headlessly.
- **Typed Configuration:** Replace magic numbers, hardcoded strings, and implicit globals with explicit, validated configuration types.
- **Dependency Discipline:** Do not add third-party packages unless strictly necessary. Justify the trade-offs (maintenance, bundle size, licensing, security) and wait for approval before adding any dependency.

### Boundary Hardening & Error Handling
- **Validate All External Inputs:** Strictly validate user input, selected files (existence, format, size, permissions), image/PDF parsers, OCR engine outputs, and any network or IPC responses at system boundaries.
- **Explicit Failure Modes:** Handle errors explicitly with clear, actionable error messages for both logs and UI feedback.
- **Zero Silent Failures or Hardcoding:** Never swallow exceptions silently, and never hardcode secrets, credentials, or machine-specific filesystem paths.

---

## Git & Repository Practices

- **Branch Per Vertical Slice:** Work on focused branches (e.g., `feat/core-disc-domain-zod`, `feat/offline-disc-ocr-slice`, `fix/deskew-parity`, `refactor/config-schema`) rather than committing directly to `main`.
- **Small, Atomic Commits:** Each commit should represent one cohesive, passing change. Use Conventional Commits (`feat:`, `fix:`, `refactor:`, `test:`, `docs:`, `chore:`) with concise, descriptive messages explaining *why*.
- **Clean Working Tree & `.gitignore`:** Never commit secrets, `.env` files, OS metadata, build artifacts, caches, or temporary OCR output dumps.
- **Isolate Legacy Code:** Keep the original app read-only (`LegacyCode/`, gitignored) so legacy debt cannot accidentally leak into builds or imports.
- **No Destructive Git Actions Without Confirmation:** Never run `git reset --hard`, `git push --force`, `git clean -fd`, or history rewrites without explicit user approval.

---

## Definition of Done (Per Vertical Slice)

- [ ] Legacy Feature & Edge-Case Inventory reviewed and approved (when porting legacy behavior).
- [ ] Implementation plan confirmed before non-trivial edits.
- [ ] Core logic decoupled from UI/I/O with validated boundaries and explicit error handling.
- [ ] Unit, integration, and golden-file parity tests added and passing.
- [ ] Type-checks and linters pass with exact verification commands reported.
- [ ] Any intentional behavioral changes logged in `MIGRATION_NOTES.md`.
- [ ] Changes staged/committed cleanly on a scoped Git branch with no stray files.
