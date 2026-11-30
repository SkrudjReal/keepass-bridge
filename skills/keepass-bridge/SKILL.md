---
name: keepass-bridge
description: Manage KeePassXC group structure and entry placement on Windows through KeePass Bridge, with human password entry outside the agent transcript. Supports listing names, creating groups, moving entries and renaming entry titles; does not retrieve credentials or edit icons.
---

# KeePass Bridge

The user-approved mode is a local WPF password window with capture exclusion and clipboard restrictions, not Windows Secure Desktop. First verify it using `--prompt-test` with a public dummy password. The original system provider remains as `--secure-prompt-test` and is known to fail with error 775. Never elevate, impersonate SYSTEM or silently switch prompt modes.

Use this skill's bundled `scripts/invoke.ps1`. It resolves the installer manifest through `bridge-install.json` and finds the versioned application without depending on the current directory or PATH. In a source checkout it can fall back to the repository's `dist` build. Read [the security model](references/security.md) before changing security behavior. Requires Windows 10 version 2004 or newer and KeePassXC in the standard Program Files directory. Release builds include .NET; source builds require the .NET 10 SDK.

Resolve `<skill-folder>` to the actual directory containing this SKILL.md. Invoke from Windows PowerShell; an agent running in WSL must launch `powershell.exe` with the Windows path to this helper, not try to run the application as Linux software. For example:

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "<skill-folder>\scripts\invoke.ps1" -Mode Validate -RequestPath "C:\path\request.json"
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "<skill-folder>\scripts\invoke.ps1" -Mode Request -RequestPath "C:\path\request.json"
```

The helper accepts only modes `Validate`, `Request`, `PromptTest`, and `SecurePromptTest`. It never accepts a master password. First install from https://github.com/SkrudjReal/keepass-bridge if neither a manifest nor a source build exists.

1. Confirm the authorized database path and intended operations from the conversation. Request an absolute path if genuinely missing; never search for or open unrelated credential files.
2. Prepare a metadata-only JSON request with exactly `database` and `actions`. Supported actions:
   - `{"op":"ls","path":"/"}` recursively returns group and entry names.
   - `{"op":"mkdir","path":"/Social/Discord"}` creates a group with an existing parent.
   - `{"op":"mv","path":"/Other/Entry","target":"/Social/Discord"}` moves an entry to an existing group.
   - `{"op":"rename","path":"/Social/Entry","title":"New title"}` changes an entry title.
3. Keep batches small enough for human review (hard limits: 50 actions, five minutes, 60 seconds per command). Do not put credentials or arbitrary CLI flags into requests. Listings reveal metadata to the model; use them only within the user's authorized scope.
4. Validate through `scripts/invoke.ps1 -Mode Validate -RequestPath <request.json>`. Before writes, ask the user to close the database in KeePassXC to prevent stale GUI saves. Never kill the user's GUI or discard unsaved edits automatically.
5. Tell the user a local password window is about to appear after review of the operations. It is labeled `KeePass` with no username input. They enter the database master password locally, not their Windows password. On first use, run the helper with `-Mode PromptTest` and have them enter the public dummy password `Bridge-test-7!` before using real secrets. If capture exclusion cannot be set, the window aborts; do not remove this check as an automatic workaround.
6. Run the helper with `-Mode Request -RequestPath <request.json>`. Wait for the user's local input; do not screenshot, inspect, automate, record or type into the credential dialog. Do not reuse a secret from chat, even if one was shared previously. Never pass a password via tools, arguments, shell text, files, environment variables or clipboard.
7. Report the JSON result and backup path when relevant. Cancellation ends this attempt. A failure must be investigated locally without exposing raw secret-bearing logs; do not retry indefinitely or assume a failed report proves no commit. Reopen a GUI database without saving stale contents only after the user has resolved any unsaved changes.

The bridge deliberately cannot delete, export, show credentials, change passwords, import CSV, edit group icons, run scripts or accept arbitrary CLI commands. Explain this limit for unsupported requests; do not bypass it by directly opening the database or retrieving the master password. Extend and test the bridge first if the user authorizes a new capability.

No secret persists across batches. The local window is not a malware boundary or a zero-RAM guarantee. The bridge does not require admin rights. Never suggest running as administrator to make password handling safe.
