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
| `LedgerPro.Windows/LedgerPro.csproj` | .NET 8 WinForms project configuration received and committed |
| `LedgerPro.Windows/Program.cs` | Awaiting source |
| `LedgerPro.Android/Cargo.toml` | Awaiting source |
| `LedgerPro.Android/src/lib.rs` | Awaiting source |
| `.github/workflows/build-windows.yml` | Awaiting source |
| `.github/workflows/build-android.yml` | Awaiting source |

## Windows project configuration notes

- Targets `.NET 8` on Windows using WinForms.
- Assembly name is `LedgerPro`, intended to produce `LedgerPro.exe`.
- Configured for a self-contained, single-file `win-x64` publish.
- Uses `Microsoft.Data.Sqlite` version `8.0.10`.

## Build status

Scaffold and project configuration are being committed incrementally. No successful Windows or Android build has been verified yet. The project should not be described as production-ready until implementation, testing, data integrity, and release workflows have been validated.

## Development handoff

- Repository: [Thunder2700c/ledgerpro-accounting](https://github.com/Thunder2700c/ledgerpro-accounting)
- Default branch: `main`
- Current phase: Receiving implementation files in parts.
- Completion signal: Do not treat the source submission as complete until the user says **ALL PARTS SENT**.
- Keep this README updated alongside code changes, including architecture decisions, dependencies, build instructions, test results, known issues, and next steps.

## Important

The presence of scaffold files does not mean the applications are implemented or production-ready. Build workflows must be configured and tested before claiming that Windows or Android artifacts can be generated.
