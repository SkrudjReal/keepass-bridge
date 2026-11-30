# Security model

## Scope and trust

This is a local bridge to the user's installed KeePassXC CLI. The attacker addressed is accidental secret disclosure through agent commands, transcripts, environment variables, request files and diagnostic output. The user, Windows UI framework, installed CLI, bridge binary and build toolchain must be trusted. The agreed default is a WPF local-desktop window, not Windows Secure Desktop.

The agent may submit metadata-only requests. Each batch requires human review followed by local password entry. The agent must not control or observe password input. A review dialog is not proof that the application is authentic: verify the executable you launch. A same-user attacker able to modify or replace the bridge, request, CLI or its dependencies is outside the security boundary. The CLI hash shown at review is only a change detector within that invocation, not signature verification or a known-good identity.

## Credential handling

- **Default local window:** user explicitly approved this mode after the original provider failed. `PasswordBox.SecurePassword` is copied via `SecureStringToGlobalAllocUnicode` to a native buffer without creating a managed plaintext password string in bridge code. The control is cleared and the `SecureString` copy disposed. This does not promise protection against reads of process memory or framework-internal copies.
- `SetWindowDisplayAffinity(WDA_EXCLUDEFROMCAPTURE)` is set on the WPF window and checked with `GetWindowDisplayAffinity` before input is enabled. Failure closes the window. This restricts a set of capture APIs, not malware, camera capture or all recording methods. Clipboard command bindings and shortcuts, pasting, context menus and drop input are blocked. There is no reveal button. The window expires after three minutes and clears input on close.
- **Separate secure-desktop diagnostic:** `--secure-prompt-test` retains the original mode. Manual testing returned `ERROR_NOT_CAPABLE` (775) at protected-buffer unpacking. Microsoft's API contract requires matching security contexts. This is not an operational secure-desktop-to-CLI bridge on that provider. No privileged broker, token impersonation or automatic fallback is present.
- The native input buffer contains only the fixed username `KeePass` and an empty password, packed with `CredPackAuthenticationBufferW`. It is wiped after the prompt. No Windows account password is requested or preloaded by the bridge; installed providers control their own presentation.
- `CredUIPromptForWindowsCredentialsW` is called with `CREDUIWIN_SECURE_PROMPT` (`0x1000`). It is never combined with `CREDUIWIN_GENERIC`, which Microsoft explicitly forbids. There is no fallback to a normal desktop prompt and no save checkbox. This is a credential prompt, not UAC elevation and not Windows account authentication. The provider supplies the entered database password; Hello/PIN-only credentials are rejected if they cannot be unpacked as password credentials.
- The returned credential blob and unpacked buffers are explicitly zeroed before freeing. Password extraction uses unmanaged buffers rather than a managed password string. `VirtualLock` is attempted for those buffers, but failure does not abort: this is best-effort reduction of paging, not a claim of no swap/dumps.
- A pinned UTF-8 array is created for each stdin write, then zeroed. The anonymous OS pipe, native credential provider, UTF-8 conversion and KeePassXC have independent memory lifetimes. No promise of zero RAM exposure, dump resistance or complete erasure is made. No password manager can decrypt a database without key material and plaintext being available somewhere during use.
- No secret persistence, DPAPI, Credential Manager entry, password arguments, clipboard, network transport, shell execution or raw CLI diagnostic forwarding. The CLI environment is reduced to Windows runtime essentials. The CLI's own internal memory is outside this wrapper's control.
- Requests are loaded into an immutable record graph before review. No file reread occurs after consent. The production executable has no password-from-environment, file or stdin bypass. `--prompt-test` invokes the real local WPF window and only compares a public dummy value; it cannot open a database. `--secure-prompt-test` does the same using the original system provider.

## Output and supported actions

Only `ls` stdout is returned. All other stdout and all stderr are discarded, bounded and never logged. Listings expose names and group hierarchy; these can be sensitive, and a user could have stored a secret in a title. Do not request listings unless the user authorizes sharing this metadata with the agent. Failed commands yield a generic report. The master password cannot be sanitized out of arbitrary metadata without maintaining further copies; metadata must not contain secrets.

CLI arguments use `ProcessStartInfo.ArgumentList` with no shell. Operation names and fields are allowlisted. Arbitrary reads, exports, TOTP, passwords, notes, scripts and destructive actions have no route through the production request schema. Internal integration tests use richer CLI operations only on synthetic fixtures; test code is not included in the published application.

## Database writes and recovery

Only local absolute `.kdbx` paths are accepted; UNC paths and database-file reparse points are rejected. Parent-directory redirections, other local applications, malicious filesystem changes and malicious administrators are not isolated. The adjacent working copy and backups contain encrypted databases, never plaintext exports. They inherit filesystem protections and the database's existing cryptography.

All actions run on a copy when any action writes. The candidate is reopened by CLI before an atomic replacement creates a backup. A hash detects ordinary concurrent edits before commit; this is not an adversarial filesystem lock and there remains a check/replace race. Do not use concurrent writers or cloud synchronization during writes. A crash can leave an encrypted working copy; an I/O error after a commit can make a report ambiguous, so inspect the database and backups before retrying. Secure deletion of files and disk remnants is not promised. Backups preserve the protection settings active when made.

## Limits against device access

The default local window is on the normal desktop: capture exclusion does not isolate it from same-user malware, input hooks, UI automation, memory inspection, executable replacement or hardware keyloggers. The secure-desktop diagnostic is separate and currently cannot supply a usable password on the tested provider. Neither mode promises resistance to administrator/SYSTEM/kernel malware. Do not elevate the bridge: elevation expands trust rather than curing malware. On a suspect device, restore a trusted system before entering secrets.

## Sources

- [Microsoft: SetWindowDisplayAffinity and its limitations](https://learn.microsoft.com/en-us/windows/win32/api/winuser/nf-winuser-setwindowdisplayaffinity)
- [Microsoft: CredUIPromptForWindowsCredentialsW flags and buffer cleanup](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-creduipromptforwindowscredentialsw)
- [Microsoft: CredUnPackAuthenticationBufferW](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credunpackauthenticationbufferw)
- [Microsoft: CredUnprotectW security-context requirement](https://learn.microsoft.com/en-us/windows/win32/api/wincred/nf-wincred-credunprotectw)
- [Microsoft: VirtualLock limits](https://learn.microsoft.com/en-us/windows/win32/api/memoryapi/nf-memoryapi-virtuallock)
- [KeePassXC CLI manual](https://keepassxc.org/docs/KeePassXC_UserGuide#_command_line_tool)
