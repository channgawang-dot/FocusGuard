; FocusGuard Inno Setup Script
; Requirements: 1.1, 1.3
; Creates installer with optional auto-start registration via HKCU registry

#define MyAppName "FocusGuard"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "FocusGuard"
#define MyAppURL "https://github.com/focusguard/focusguard"
#define MyAppExeName "FocusGuard.exe"

[Setup]
AppId={{8A7C5D2E-1B3F-4A9C-8D6E-5F7A2B3C4D5E}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
; Output directory relative to script location
OutputDir=Output
OutputBaseFilename=FocusGuardSetup
SetupIconFile=..\FocusGuard\icon.ico
Compression=lzma
SolidCompression=yes
WizardStyle=modern
; Require admin only if installing to Program Files, otherwise per-user
PrivilegesRequired=lowest
; Architecture support
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
; License file (optional - uncomment if available)
; LicenseFile=..\LICENSE.txt

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
; Task 9.2: Auto-start registration checkbox (default checked)
Name: "autostart"; Description: "Start FocusGuard when Windows starts"; GroupDescription: "Additional options:"; Flags: checkedonce

[Files]
; Copy the published application files
Source: "..\FocusGuard\bin\Release\net8.0-windows\win-x64\publish\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\FocusGuard\bin\Release\net8.0-windows\win-x64\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; NOTE: Don't use "Flags: ignoreversion" on any shared system files

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:ProgramOnTheWeb,{#MyAppName}}"; Filename: "{#MyAppURL}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
; Task 9.2: Registry entry for auto-start, conditioned on the checkbox
; HKCU only - no HKLM writes
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "FocusGuard"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
; Option to launch the application after installation
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[UninstallDelete]
; Clean up any remaining files on uninstall
Type: filesandordirs; Name: "{app}"

[Code]
// Ensure clean uninstall - remove auto-start registry entry
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  RegValue: string;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    // Remove auto-start registry entry if it exists (belt and suspenders)
    // The uninsdeletevalue flag handles this, but this is a safety net
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'FocusGuard');
  end;
end;
