# Historical validation source

Source-only tools recovered from `artifacts/` during the v1.0.4 cleanup. Generated executables, browser profiles, test installations and duplicate packages are disposable. Project references and repository-root discovery have been adjusted for this location.

- `ReleaseAudit`: v1.0.2 native resource/cache upgrade audit.
- `LogicAudit`: isolated logic, plugin and settings audit.
- `verify-v102-upgrade.ps1`: historical upgrade scenario.
- `settings-fix-20261128` and `installer-repair-20261129`: historical evidence writers and download verifier.

These historical scripts require their original version-specific inputs or regenerated reports. They are not part of normal builds. Run scripts from the repository root. Current smoke fixtures live in `src-csharp/Jinnangdai.WebViewSmoke/Fixtures/LegacyMedia`; current delivery output lives in ignored `release-output/`.
