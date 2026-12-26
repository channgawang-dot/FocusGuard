# FocusGuard Installer

This directory contains the Inno Setup script for creating the FocusGuard Windows installer.

## Prerequisites

- [Inno Setup](https://jrsoftware.org/isinfo.php) 6.0 or later
- .NET 8 SDK
- FocusGuard built in Release configuration

## Building the Installer

### Step 1: Build the Application

Build and publish FocusGuard as a self-contained single-file application:

```powershell
cd c:\Coding\Focusinginterupter\src\FocusGuard
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
```

Or use the single-file publish without self-contained (requires .NET 8 runtime on target machine):

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

### Step 2: Compile the Installer

1. Open `FocusGuard.iss` in Inno Setup Compiler
2. Click Build > Compile (or press F9)
3. The installer will be created in `Output\FocusGuardSetup.exe`

Alternatively, from command line:

```powershell
cd c:\Coding\Focusinginterupter\src\FocusGuard.Setup
"C:\Program Files (x86)\Inno Setup 6\ISCC.exe" FocusGuard.iss
```

## Installer Features

### Auto-Start Registration (Task 9.2)

The installer includes an optional checkbox labeled "Start FocusGuard when Windows starts" that is **checked by default**.

**When checked:**
- Creates registry value at: `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`
- Value name: `FocusGuard`
- Value data: `"[INSTALLDIR]FocusGuard.exe"`

**When unchecked:**
- No registry entry is created
- User can manually enable auto-start later via the application

### Registry Location

The installer writes only to `HKCU` (Current User), not `HKLM` (Local Machine):
- No administrator privileges required
- Per-user installation
- Does not affect other users on the system

### Uninstallation

When the application is uninstalled:
- The auto-start registry entry is automatically removed
- All application files are deleted
- No traces remain in the registry

## Customization

### Application Icon

To add a custom icon:
1. Place `icon.ico` in `src\FocusGuard\`
2. Uncomment or ensure `SetupIconFile=..\FocusGuard\icon.ico` is set

### License Agreement

To include a license agreement:
1. Place `LICENSE.txt` in the project root
2. Uncomment `LicenseFile=..\LICENSE.txt` in the `[Setup]` section

### Version Information

Update the version in the script header:
```iss
#define MyAppVersion "1.0.0"
```

## Requirements Coverage

| Requirement | Implementation |
|-------------|----------------|
| 1.1 | Registry entry in HKCU\...\Run for auto-start |
| 1.3 | Application starts on Windows login when auto-start enabled |

## Notes

- The `StartupManager` class in the application can also manage auto-start registration at runtime
- The installer's auto-start option provides a convenient initial setup
- Users can toggle auto-start from within the application after installation
