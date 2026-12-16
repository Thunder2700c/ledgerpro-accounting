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

## Build status

| Target | Status |
|---|---|
| Windows (.NET 8 WinForms) | Scaffold created; implementation pending |
| Android (Rust + egui + SQLite) | Scaffold created; implementation pending |
| Windows GitHub Actions | Scaffold created; workflow configuration pending |
| Android GitHub Actions | Scaffold created; workflow configuration pending |

No successful build or installable release has been verified yet.

## Development handoff

- Repository: [Thunder2700c/ledgerpro-accounting](https://github.com/Thunder2700c/ledgerpro-accounting)
- Default branch: `main`
- Current phase: Initial cross-platform project scaffolding.
- Expected source files: see the repository structure above.
- Workflow: receive and review the source files in parts; do not mark implementation complete until the user confirms **ALL PARTS SENT**.
- Keep this README updated alongside code changes, including architecture decisions, dependencies, build instructions, test results, known issues, and next steps.

## Important

The presence of scaffold files does not mean the applications are implemented or production-ready. Build workflows must be configured and tested before claiming that Windows or Android artifacts can be generated.
