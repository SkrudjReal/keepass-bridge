<div align="center">

# ✦ KeePass Bridge

A local Windows password window between an AI agent and KeePassXC CLI.

[![Issues](https://img.shields.io/github/issues/SkrudjReal/keepass-bridge?style=for-the-badge&color=f0abfc&labelColor=19152e)](https://github.com/SkrudjReal/keepass-bridge/issues)
[![Pull requests](https://img.shields.io/github/issues-pr/SkrudjReal/keepass-bridge?style=for-the-badge&color=a5b4fc&labelColor=19152e)](https://github.com/SkrudjReal/keepass-bridge/pulls)
[![Stars](https://img.shields.io/github/stars/SkrudjReal/keepass-bridge?style=for-the-badge&color=c4b5fd&labelColor=19152e)](https://github.com/SkrudjReal/keepass-bridge/stargazers)
[![Forks](https://img.shields.io/github/forks/SkrudjReal/keepass-bridge?style=for-the-badge&color=a5b4fc&labelColor=19152e)](https://github.com/SkrudjReal/keepass-bridge/forks)

[Install](#install) · [Capabilities](#capabilities) · [Documentation](docs/installation.md) · [Security](skills/keepass-bridge/references/security.md) · [Report an issue](https://github.com/SkrudjReal/keepass-bridge/issues/new)

</div>

---

> [!IMPORTANT]
> The default is a local WPF password window, **not Windows Secure Desktop**. This mode was explicitly approved after the system provider failed with error 775. Capture exclusion and clipboard restrictions reduce accidental disclosure; they do not protect against keyloggers or memory-reading malware. Test with dummy credentials first.

The agent prepares a small JSON batch. You review its database, operations and CLI fingerprint, then enter the **database master password** in a local WPF window. The bridge passes it to KeePassXC CLI through an anonymous stdin pipe and returns a restricted JSON report. No password storage, network service or elevation request.

## Install

Requires Windows 10 version 2004 or later / Windows 11 **x64**, Windows PowerShell 5.1+ or PowerShell 7, and [KeePassXC](https://keepassxc.org/download/) installed in the standard `Program Files\KeePassXC` directory. The release includes the .NET runtime. No administrator rights are needed for KeePass Bridge.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -Command "irm https://raw.githubusercontent.com/SkrudjReal/keepass-bridge/main/install.ps1 | iex"
```

This downloads the pinned release, verifies its SHA-256 checksum, installs it under `%LOCALAPPDATA%\Programs\KeePassBridge`, and installs the skill for **Codex, Claude Code and Antigravity**. It does not open a database, change PATH or store a password. See [installation options](docs/installation.md) to select agents, inspect the script before running it, upgrade or uninstall.

| Agent | Global skill directory |
|---|---|
| Codex | `%USERPROFILE%\.agents\skills\keepass-bridge` |
| Claude Code | `%USERPROFILE%\.claude\skills\keepass-bridge` |
| Antigravity | `%USERPROFILE%\.gemini\config\skills\keepass-bridge` |

Reload your agent's skills or start a new session. First ask it to run the **KeePass Bridge prompt test**, then enter the public dummy password `Bridge-test-7!` in the local window. Never enter your master password into the chat. Installed skills use a bundled helper to locate the app; no personal executable paths need editing. For WSL agents, the skill must be discoverable in that WSL user's skill directory and invoke the Windows helper using `powershell.exe`; the Windows installer does not edit WSL distributions.

## Capabilities

| JSON operation | Effect |
|---|---|
| `ls`, `path` | Recursively list group and entry names; metadata is returned to the agent |
| `mkdir`, `path` | Create one group; parents must already exist |
| `mv`, `path`, `target` | Move an entry to an existing group |
| `rename`, `path`, `title` | Change an entry title |

`mv` and `rename` operate on entries, not groups. Up to 50 operations share one prompt with a five-minute execution limit (60 seconds per CLI command). Unknown fields, arbitrary CLI flags, delete, export, show, clipboard access, password changes, icons and custom scripts are not exposed. Key files and hardware factors are not supported in this version.

```json
{
  "database": "C:\\Users\\YOUR_USER\\Passwords.kdbx",
  "actions": [
    { "op": "mkdir", "path": "/Social/Discord" },
    { "op": "mv", "path": "/Other/Example", "target": "/Social/Discord" },
    { "op": "rename", "path": "/Social/Discord/Example", "title": "My account" },
    { "op": "ls", "path": "/Social" }
  ]
}
```

Writes run on an encrypted temporary copy, are checked with `db-info`, then replace the original with `File.Replace`, retaining a dated encrypted backup. On pre-commit failure the original stays unchanged. Close the database in KeePassXC before writes; if it was open, reopen without saving stale contents. Never run concurrent writers.

## Security

This reduces accidental disclosure to an AI transcript. **It does not make a compromised computer trustworthy or keep all secrets out of RAM.** The local window is labeled KeePass with no username field. Clipboard operations and drag-and-drop are disabled; there is no reveal button. Capture exclusion must be set before input is enabled. The window expires after three minutes. These are limited controls, not protection against keyloggers or arbitrary memory reads.

The password is read via WPF `SecurePassword`, copied into an unmanaged buffer, and cleared from the control. Own native buffers and the UTF-8 transport array are explicitly wiped; page locking is best effort. UI internals, pipes and KeePassXC manage other copies. See [the threat model and limitations](skills/keepass-bridge/references/security.md).

The separate `--secure-prompt-test` diagnostic retains an experimental Windows Secure Desktop provider route which failed with error 775 on the tested machine. Production requests use the documented local window, with no automatic fallback or privilege elevation.

## Validation

`scripts/build.ps1` runs policy and real-CLI integration tests against disposable synthetic databases, then builds the application. `scripts/package.ps1` creates the self-contained ZIP and `SHA256SUMS.txt`; `tests/installer.tests.ps1` checks installation, upgrade, rollback and removal in isolated directories. Real databases are never used in tests. See [validation status](docs/validation.md).

Source builds need the .NET 10 SDK. See [development and release commands](docs/installation.md#build-from-source). The binary is unsigned; release checksums detect download corruption, not compromise of the publisher or GitHub account.
