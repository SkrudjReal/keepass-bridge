# Validation record

Environment: Windows x64, .NET SDK 10.0.115, .NET Runtime 10.0.15, KeePassXC CLI 2.8.0. Application verification on 2026-11-29; release and installer verification on 2026-11-30. Tests use public synthetic credentials and disposable encrypted databases.

- [x] Policy tests first failed with the permissive implementation, then passed with the allowlist.
- [x] 24 policy, SecureString conversion, memory-transport, native credential-prefill and real-CLI checks passed through `scripts/build.ps1`.
- [x] Native packed prefill round-trips to username `KeePass` and an empty password; regression failed before implementation.
- [x] Export, arbitrary fields, CLI option injection, multiline/display-spoofing metadata, empty/oversized batches and UNC paths are rejected.
- [x] Unicode stdin transport works with the actual CLI.
- [x] Read-only requests leave the fixture byte-for-byte unchanged.
- [x] Successful writes produce a byte-for-byte backup of the original.
- [x] A failure after a prior successful mutation rolls back the whole batch.
- [x] Incorrect password does not modify the fixture or appear in returned errors.
- [x] Entry rename/move preserve the synthetic entry password.
- [x] Release win-x64 framework-dependent publication succeeded.
- [x] Self-contained Windows x64 package built and version smoke test passed, including the bundled .NET runtime.
- [x] 12 installer tests passed under Windows PowerShell 5.1: checksum success/tampering, ZIP extraction/traversal, bundled runtime notices, all three agent paths, installed helper discovery, upgrade backups, failed upgrade rollback and scoped uninstall.
- [x] Published `--validate` and usage commands ran successfully.
- [x] Skill validator passed; repository text was checked for the real secrets and account identifiers used earlier in this chat (none found).
- [x] Manual `dist\KeePassBridge.exe --prompt-test` attempted with public dummy credentials. **FAILED** after submission: `stage=unpack-size`, `windowsCode=775` (`ERROR_NOT_CAPABLE`). No actual database was opened. The target provider's protected credential context cannot be decrypted by this user process.
- [x] User explicitly chose the separate local window with stronger handling and without a Windows Secure Desktop guarantee.
- [x] Local WPF implementation builds; SecureString Unicode transfer, empty and multiline rejection pass automated checks.
- [x] Manual local WPF `--prompt-test` passed on the target machine: user entered the public dummy password, process returned `prompt-test-passed` with exit code 0. Runtime capture-exclusion setup/query and password transfer succeeded. No database was opened. Visual layout and actual capture resistance were not independently inspected.
- [ ] Working end-to-end local-window-to-CLI access to a real authorized database. No privilege escalation is implemented.
- [ ] Independent security audit, code signing and resistance tests against malware. No claims of those are made.

Automated tests do not establish UI behavior. The original system-provider test demonstrated an incompatibility and remains a separate `--secure-prompt-test`, failing closed. The explicitly approved local mode is now the production default; it must pass its own manual dummy test before real secrets are entered.
