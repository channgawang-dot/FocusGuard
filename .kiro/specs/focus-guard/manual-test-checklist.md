# Manual Testing Checklist

FocusGuard application manual verification checklist. Items are marked "Pass (Code verified)" when source code inspection confirms the behavior, or "Not run" when a live user session is required.

---

## Application starts on Windows login

- Status: Pass (Code verified)
- Evidence: 
  - `src/FocusGuard/Modules/Startup/StartupRegistry.cs:28` - `RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run"` uses HKCU registry path
  - `src/FocusGuard/Program.cs:55-58` - Application automatically registers for startup if not already registered
- Notes: Uses standard Windows Run key under HKCU (per-user), no admin privileges required for registration.

---

## Overlay appears over running games

- Status: Not run (needs human)
- Evidence:
  - `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:47` - `this.TopMost = true`
  - `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:236-240` - `SetWindowPos(this.Handle, HWND_TOPMOST, ...)` forces topmost via Win32 API
  - `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:268-278` - `ReassertFocus()` calls `SetForegroundWindow` and `Activate()` when focus is lost
- Notes: Code uses `TopMost = true` and Win32 `SetWindowPos` with `HWND_TOPMOST` (-1) to ensure overlay stays above all windows. Requires live testing with actual games to confirm behavior with fullscreen/borderless fullscreen modes.

---

## Alt+F4, Escape, and click-outside don't dismiss overlay

- Status: Pass (Code verified)
- Evidence:
  - **Alt+F4 blocked**: `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:226-230` - `OnKeyDown` sets `e.Handled = true` for Alt+F4
  - **Escape blocked**: `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:232-236` - `OnKeyDown` sets `e.Handled = true` for Escape
  - **WM_CLOSE blocked**: `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:241-251` - `WndProc` blocks `WM_CLOSE` (0x0010) and `WM_SYSCOMMAND` with `SC_CLOSE` (0xF060) when `_allowClose` is false
  - **Click-outside handled**: `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:259-278` - `OnDeactivate` calls `ReassertFocus()` to bring modal back to foreground
  - **KeyPreview enabled**: `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:52` - `this.KeyPreview = true` ensures form receives key events before child controls
- Notes: Multiple layers of protection prevent dismissal. `_allowClose` only set to true in `Dispose()`. Modal can only be dismissed by clicking "Continue" button after all tasks have a reported status.

---

## Tasks persist after application restart

- Status: Pass (Code verified)
- Evidence:
  - `src/FocusGuard/Modules/Persistence/SQLitePersistence.cs:43-51` - SQLite persistence with WAL journal mode enabled
  - `src/FocusGuard/Modules/Persistence/SQLitePersistence.cs:55-87` - Schema created with `tasks` and `progress_records` tables
  - `src/FocusGuard/Models/AppConfiguration.cs:26-28` - Database stored at `%LocalApplicationData%\FocusGuard\focusguard.db`
- Notes: WAL mode (`JournalMode = SQLiteJournalModeEnum.Wal`) provides crash recovery. Data persists in SQLite database file in user's LocalApplicationData folder.

---

## Progress records are time-stamped correctly

- Status: Pass (Code verified)
- Evidence:
  - `src/FocusGuard/Modules/Tasks/TaskManager.cs:79` - `var now = DateTime.UtcNow;` for `CreatedAt` and `UpdatedAt`
  - `src/FocusGuard/Modules/Tasks/TaskManager.cs:119` - `task.UpdatedAt = DateTime.UtcNow;`
  - `src/FocusGuard/Modules/Tasks/TaskManager.cs:138` - `var now = DateTime.UtcNow;` for `RecordedAt` in progress records
  - `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:256` - `CompletedAt = DateTime.UtcNow` when progress report is submitted
- Notes: All timestamps use `DateTime.UtcNow` for consistent UTC-based recording. Schema also uses `DEFAULT CURRENT_TIMESTAMP` for database-level timestamps.

---

## Application runs without admin privileges

- Status: Pass (Code verified)
- Evidence:
  - **Registry path uses HKCU**: `src/FocusGuard/Modules/Startup/StartupRegistry.cs:28` - `Registry.CurrentUser.OpenSubKey(RunKeyPath)` - HKCU does not require admin
  - **No admin manifest**: `src/FocusGuard/FocusGuard/FocusGuard.csproj` - No `<ApplicationManifest>` with `requireAdministrator` or `highestAvailable`
  - **Database in user folder**: `src/FocusGuard/Models/AppConfiguration.cs:26-28` - `%LocalApplicationData%\FocusGuard\` is user-writable without elevation
  - **Logs in user folder**: `src/FocusGuard/Program.cs:21-23` - Logs stored in `%LocalApplicationData%\FocusGuard\logs\`
- Notes: All file system and registry operations use per-user locations that do not require UAC elevation. Application can run as a standard user.

---

## Functions correctly with Windows Focus Assist enabled

- Status: Not run (needs human)
- Evidence:
  - `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:236-240` - Uses `SetWindowPos` with `HWND_TOPMOST` 
  - `src/FocusGuard/Modules/Overlay/VerificationModalForm.cs:268-278` - `SetForegroundWindow` to force focus
- Notes: Focus Assist (Quiet Hours) may suppress notifications and affect window focus behavior. The code uses Win32 APIs to force topmost and foreground, but interaction with Focus Assist's "Priority only" or "Alarms only" modes requires live testing. No specific Focus Assist integration code present (e.g., `ISoundNotificationService` or `FocusAssistManager`).

---

## Summary

| Item | Status | Reason |
|------|--------|--------|
| Application starts on Windows login | Pass (Code verified) | HKCU Run key, auto-registration on startup |
| Overlay appears over running games | Not run | Requires live game testing with fullscreen modes |
| Alt+F4, Escape, click-outside blocked | Pass (Code verified) | Multiple protection layers in WndProc, KeyPreview, OnDeactivate |
| Tasks persist after restart | Pass (Code verified) | SQLite with WAL mode, LocalApplicationData storage |
| Progress records time-stamped correctly | Pass (Code verified) | All timestamps use DateTime.UtcNow |
| Runs without admin privileges | Pass (Code verified) | HKCU registry, user-writable paths, no admin manifest |
| Functions with Focus Assist enabled | Not run | Requires live testing with Focus Assist modes |

**Items requiring manual testing**: Overlay behavior with games, Focus Assist compatibility
