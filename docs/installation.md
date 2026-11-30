# Installation

## One-line Windows install

Install KeePassXC in its standard Windows location first. If needed:

```powershell
winget install --id KeePassXCTeam.KeePassXC --exact --source winget
```

Then run from normal **64-bit Windows PowerShell** (no elevation):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -Command "irm https://raw.githubusercontent.com/SkrudjReal/keepass-bridge/main/install.ps1 | iex"
```

The bootstrap defaults to release `v0.1.0`. It downloads the ZIP and checksums over HTTPS, validates SHA-256, rejects ZIP traversal/links, installs the self-contained app, checks its version, and installs the skill for all three agents. It neither opens a database nor requests a password. `ExecutionPolicy Bypass` applies to this PowerShell process; it does not permanently change system policy.

The script runs code from this GitHub repository, so inspect it if you do not already trust the publisher. SHA-256 from the same release is an integrity check, not independent authentication or code signing.

## Select agents or inspect first

```powershell
Invoke-WebRequest -UseBasicParsing https://raw.githubusercontent.com/SkrudjReal/keepass-bridge/main/install.ps1 -OutFile .\install-keepass-bridge.ps1
notepad .\install-keepass-bridge.ps1
powershell -NoProfile -ExecutionPolicy Bypass -File .\install-keepass-bridge.ps1 -Agents Codex
```

From PowerShell, select multiple agents or only the app:

```powershell
.\install-keepass-bridge.ps1 -Agents Codex,Claude,Antigravity
.\install-keepass-bridge.ps1 -Agents None
.\install-keepass-bridge.ps1 -Agents Claude -InstallRoot 'D:\Tools\KeePassBridge'
```

Default app location: `%LOCALAPPDATA%\Programs\KeePassBridge\versions\v0.1.0`. The `current.json` manifest records the active executable. Each installed skill gets a small locator containing the installation root, with no database paths or secrets. PATH and agent configuration files are not changed.

The native Windows skill locations are:

| Agent | Location | Invocation |
|---|---|---|
| [Codex](https://developers.openai.com/codex/skills) | `%USERPROFILE%\.agents\skills\keepass-bridge` | Ask to use KeePass Bridge, or `$keepass-bridge` |
| [Claude Code](https://code.claude.com/docs/en/skills) | `%USERPROFILE%\.claude\skills\keepass-bridge` | `/keepass-bridge` |
| [Antigravity](https://antigravity.google/docs/skills.md) | `%USERPROFILE%\.gemini\config\skills\keepass-bridge` | Ask to use KeePass Bridge |

Reload skills or open a new agent session after installation. Restarting the computer is not necessary. Claude here means **Claude Code with local execution**, not the browser chat or a connector-less desktop chat.

## First test

Ask the agent to invoke its installed helper:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:USERPROFILE\.agents\skills\keepass-bridge\scripts\invoke.ps1" -Mode PromptTest
```

Use `Bridge-test-7!` in the local password field. The expected response is `prompt-test-passed`. No database is opened. Capture-exclusion setup must succeed, but this does not prove resistance to all recording or malware.

For real work, prepare a request like `example.request.json` from the repository; give it a local database path and authorized operations. `-Mode Validate -RequestPath <file>` checks it without prompting, while `-Mode Request -RequestPath <file>` opens human review and local password entry. Never put passwords into request JSON or agent messages.

## WSL agents

The Windows installer does not change WSL homes or distributions. If Codex/Claude/Antigravity runs **inside WSL**, install the skill in that Linux user's supported skills directory (copy the installed Windows skill folder including `bridge-install.json`), then have it execute the Windows helper with `powershell.exe -File <Windows-path>`. Pass Windows database/request paths. A Linux-only host, a remote agent without desktop access, and Windows ARM64 are not supported by this release.

## Upgrade and recovery

Close KeePass Bridge before updating. Re-run the installer with a released `-Version`; same-version reinstallation is supported. Existing app/skill folders replaced by the installer are backed up under `<InstallRoot>\backups\<id>`. Failed installation attempts restore the previous manifest and replaced folders. Previous version folders are retained until uninstall. Selecting fewer agents on a subsequent run does not silently remove previously installed skills.

The installer cannot update files held by another process; it aborts rather than killing applications. It refuses to replace an unmanaged version directory or an existing skill-directory link. Existing customized skill contents are preserved in the backup; uninstall does not automatically restore those customizations.

## Uninstall

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File "$env:LOCALAPPDATA\Programs\KeePassBridge\uninstall.ps1"
```

For a custom installation root, run that root's `uninstall.ps1`. It removes only installer-owned skills listed in the manifest and the app's version directories. Backups, the small uninstaller and the root directory remain for recovery. It does not delete KeePassXC, password databases, CSV files or agent applications.

## Build from source

Requires the .NET 10 SDK and KeePassXC CLI in the standard location:

```powershell
git clone https://github.com/SkrudjReal/keepass-bridge.git
cd keepass-bridge
.\scripts\build.ps1
.\scripts\package.ps1 -Version v0.1.0
powershell -NoProfile -ExecutionPolicy Bypass -File .\tests\installer.tests.ps1
```

`build.ps1` creates a framework-dependent development build in `dist`. `package.ps1` also creates a self-contained Windows x64 build and packages only the app, skill, documentation, example and uninstaller under `artifacts`. Build/test caches, Git metadata and local credential files are excluded.

## Publishing a release

Build and test the package before creating the GitHub release. Upload `artifacts\keepass-bridge-windows-x64.zip` and `artifacts\SHA256SUMS.txt` to a version tag matching the binary and installer default. The moving main-branch bootstrap downloads its pinned version, not an arbitrary asset from an API response. To update the default release, update the project version and installer/package default together and publish the matching assets.
