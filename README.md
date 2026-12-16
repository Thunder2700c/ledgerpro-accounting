# LedgerPro

Cross-platform accounting application project.

## Planned applications

- **Windows:** Native C# desktop application using .NET 8 WinForms. Target executable: `LedgerPro.exe`.
- **Android:** Rust application using `eframe/egui` with SQLite. Target package: `LedgerPro.apk`.

## Repository structure

```text
LedgerPro.Windows/
  LedgerPro.csproj
  Program.cs
LedgerPro.Android/
  Cargo.toml
  src/
    lib.rs
.github/
  workflows/
    build-windows.yml
    build-android.yml
```

The repository also retains the earlier Python prototype (`main.py`) and its original workflow while the new implementations are developed.

## Implementation status

| File / component | Status |
|---|---|
| `LedgerPro.Windows/LedgerPro.csproj` | Received and committed: .NET 8 WinForms, SQLite package, self-contained single-file win-x64 publish |
| `LedgerPro.Windows/Program.cs` | Received and committed: WinForms UI, SQLite data access, ledgers, inventory, GST billing, vouchers, and reports |
| `LedgerPro.Android/Cargo.toml` | Awaiting source |
| `LedgerPro.Android/src/lib.rs` | Awaiting source |
| `.github/workflows/build-windows.yml` | Awaiting source |
| `.github/workflows/build-android.yml` | Awaiting source |

## Windows implementation currently present

The desktop prototype includes:
- Dashboard totals for sales, purchases, ledgers, and inventory.
- Ledger creation and opening balances.
- Inventory item creation with HSN, unit, GST rate, sale/purchase rates, and stock quantity.
- Sales and purchase invoice entry with intra-state/inter-state GST calculation.
- Basic receipt, payment, contra, and journal voucher entry.
- Day book, trial balance, stock summary, and ledger statement reports.
- HTML invoice generation and opening it for printing.

### Review notes — not yet production-verified

The submitted Windows code is an initial functional implementation, not yet verified as production-ready. Items requiring review before real accounting use include:
- Monetary values and quantities currently use `double` / SQLite `REAL`; financial amounts should use decimal-safe storage and calculations.
- SQLite foreign-key constraints are not declared/enabled consistently.
- Voucher numbering uses a row count and has no unique constraint, so numbering can collide in concurrent use or after deletions.
- Sales posting does not prevent stock from becoming negative.
- Date, quantity, rate, GST, and ledger inputs need stronger validation.
- Generated invoice HTML inserts user-entered values without HTML encoding.
- GST input/output ledgers and tax treatment need a more complete accounting model.
- Database storage under the application directory may fail in protected install locations; use an appropriate per-user data directory.
- Backup/restore, audit trail, edit/cancel controls, and broader accounting tests are not yet present.

These are review findings to address in a later hardening pass; the submitted source has been preserved as provided.

## Build status

Source files are being committed incrementally. No successful Windows or Android build has been verified yet. The Windows project targets .NET 8 Windows Forms and references `Microsoft.Data.Sqlite 8.0.10`.

## Development handoff

- Repository: [Thunder2700c/ledgerpro-accounting](https://github.com/Thunder2700c/ledgerpro-accounting)
- Default branch: `main`
- Current phase: Receiving implementation files in parts.
- Completion signal: Do not treat the source submission as complete until the user says **ALL PARTS SENT**.
- Keep this README updated alongside code changes, including architecture decisions, dependencies, build instructions, test results, known issues, and next steps.

## Important

The presence of source files and build workflows does not mean the applications are production-ready. Build workflows must be configured and tested, and accounting calculations and data integrity must be validated before release.

## Android source received

- `LedgerPro.Android/Cargo.toml` — received and committed.
- `LedgerPro.Android/src/lib.rs` — received and committed.
- Android implementation currently includes Dashboard, Ledgers, Stock, GST Billing, Vouchers, and Reports screens backed by SQLite.
- Android package metadata targets `com.ledgerpro.app`, Android API 24 minimum / API 34 target, and `aarch64-linux-android`.

## Source submission status

Received so far:
- [x] `LedgerPro.Windows/LedgerPro.csproj`
- [x] `LedgerPro.Windows/Program.cs`
- [x] `LedgerPro.Android/Cargo.toml`
- [x] `LedgerPro.Android/src/lib.rs`
- [ ] `.github/workflows/build-windows.yml`
- [ ] `.github/workflows/build-android.yml`

The original Python prototype and its existing workflow remain untouched. Source submission is still in progress; wait for the user's explicit **ALL PARTS SENT** message before treating the submission as complete or starting final integration/build verification.

## Android review items

- Monetary amounts and quantities currently use `f64` / SQLite `REAL`; financial calculations should be moved to a decimal-safe representation.
- Invoice and voucher posting ignores several SQLite write errors and does not wrap all related writes and stock changes in a single transaction.
- Sales posting does not prevent stock from becoming negative.
- Voucher numbering is based on row count and can collide after deletions or concurrent writes.
- User-entered numeric values need stricter validation; several parse failures silently fall back to defaults.
- The database fallback path `/data/local/tmp` should be verified on-device; prefer the app's internal data directory without a shared fallback.
- Android packaging and native activity integration have not yet been build-verified.

## Build workflows received

- `.github/workflows/build-windows.yml` — received and committed.
- `.github/workflows/build-android.yml` — received and committed.

All six planned source/configuration files have now been received and committed. The original Python prototype and its existing workflow remain untouched.

## Workflow review / verification status

- Windows workflow publishes a self-contained single-file `win-x64` executable and uploads `publish/LedgerPro.exe`.
- Android workflow installs the Rust Android target and `cargo-apk`, then attempts to build and upload an APK.
- Neither workflow has been confirmed successful yet. A GitHub Actions run is required to verify the actual artifacts.
- The Android workflow relies on Android SDK/NDK environment variables already being available on the runner. If the run fails, inspect SDK/NDK setup and cargo-apk's expected output path before changing the workflow.
- The Windows workflow's output path and .NET publish configuration also need confirmation through an actual run.

**Handoff rule:** Although all six files are now present, do not mark source submission as formally complete or start final integration/build verification until the user explicitly sends **ALL PARTS SENT**.
