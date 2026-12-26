; FocusGuard Setup Script for Inno Setup
; ========================================
; This installer creates a user-level installation of FocusGuard.
; No administrative privileges are required.
;
; To compile: Run ISCC.exe on this file (requires Inno Setup to be installed)
; Download Inno Setup from: https://jrsoftware.org/isdl.php

[Setup]
; Application Information
AppId={{FocusGuard-2025-1.0.0}
AppName=FocusGuard
AppVersion=1.0.0
AppVerName=FocusGuard 1.0.0
AppPublisher=FocusGuard
AppPublisherURL=https://github.com/focusguard/focusguard
AppSupportURL=https://github.com/focusguard/focusguard
AppUpdatesURL=https://github.com/focusguard/focusguard
DefaultAppName=FocusGuard

; Installation Directory (user-specific, no admin required)
DefaultDirName={localappdata}\FocusGuard
DefaultGroupName=FocusGuard

; Output Settings
OutputDir=..\..\installer
OutputBaseFilename=FocusGuard-Setup-1.0.0
SetupIconFile=..\FocusGuard\icon.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

; User-level installation (no admin required)
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog

; Installation Options
DisableDirPage=no
DisableProgramGroupPage=no
DisableReadyPage=no
DisableFinishedPage=no

; Uninstaller
UninstallDisplayIcon={app}\FocusGuard.exe
UninstallDisplayName=FocusGuard

; License and Info (optional - add files if available)
; LicenseFile=..\..\LICENSE
; InfoBeforeFile=..\..\README.md

; Architecture
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible

; Windows Version
MinVersion=10.0.10240

[Files]
; Main Application Executable
Source: "..\FocusGuard\bin\Release\net8.0-windows\FocusGuard.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\FocusGuard\bin\Release\net8.0-windows\FocusGuard.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\FocusGuard\bin\Release\net8.0-windows\FocusGuard.pdb"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist

; Runtime Configuration
Source: "..\FocusGuard\bin\Release\net8.0-windows\FocusGuard.runtimeconfig.json"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\FocusGuard\bin\Release\net8.0-windows\FocusGuard.deps.json"; DestDir: "{app}"; Flags: ignoreversion

; .NET Runtime Files (if self-contained, otherwise user needs .NET 8 runtime)
; Uncomment the following line if publishing as self-contained:
; Source: "..\FocusGuard\bin\Release\net8.0-windows\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs

[Tasks]
; Startup Options
Name: "autostart"; Description: "Start FocusGuard when Windows starts"; GroupDescription: "Startup options:"; Flags: checkedonce

[Icons]
; Desktop Shortcut
Name: "{autodesktop}\FocusGuard"; Filename: "{app}\FocusGuard.exe"; Comment: "Gaming Interruption & Task Reminder Application"

; Start Menu Entry
Name: "{group}\FocusGuard"; Filename: "{app}\FocusGuard.exe"; Comment: "Gaming Interruption & Task Reminder Application"
Name: "{group}\Uninstall FocusGuard"; Filename: "{uninstallexe}"; Comment: "Uninstall FocusGuard"

[Run]
; Option to run the application after installation
Filename: "{app}\FocusGuard.exe"; Description: "Launch FocusGuard now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
; Remove startup registry entry on uninstall
Filename: "{win}\reg.exe"; Parameters: "DELETE ""HKCU\Software\Microsoft\Windows\CurrentVersion\Run"" /v FocusGuard /f"; RunOnceId: "RemoveStartup"; Flags: runhidden

[UninstallDelete]
; Clean up data directory on uninstall (optional - user can choose to keep data)
Type: filesandordirs; Name: "{localappdata}\FocusGuard\data"
Type: filesandordirs; Name: "{localappdata}\FocusGuard\logs"

[Registry]
; Register application for Windows startup (user-level, optional via checkbox)
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "FocusGuard"; ValueData: """{app}\FocusGuard.exe"""; Flags: uninsdeletevalue; Check: IsTaskSelected('autostart')

; Store installation path for the application
Root: HKCU; Subkey: "Software\FocusGuard"; ValueType: string; ValueName: "InstallPath"; ValueData: "{app}"; Flags: uninsdeletekey

[Code]
// Check if .NET 8 Desktop Runtime is installed
function IsDotNetDetected(version: string; service: cardinal): boolean;
var
    key, versionKey: string;
    install, release, serviceCount, versMajor, versMinor: cardinal;
    success: boolean;
begin
    versionKey := version;
    versMajor := 0;
    versMinor := 0;
    
    // Extract major and minor version
    if Pos('v', version) = 1 then begin
        versionKey := Copy(version, 2, Length(version) - 1);
    end;
    
    // Parse version
    if Pos('.', versionKey) > 0 then begin
        versMajor := StrToIntDef(Copy(versionKey, 1, Pos('.', versionKey) - 1), 0);
        versMinor := StrToIntDef(Copy(versionKey, Pos('.', versionKey) + 1, Length(versionKey) - Pos('.', versionKey)), 0);
    end;

    key := 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full';
    result := RegQueryDWordValue(HKLM, key, 'Release', release);
    
    if result then begin
        // .NET 4.8 = 528040, .NET 5.0+ uses different detection
        // For .NET 8, we need to check for runtime specifically
    end;
end;

function InitializeSetup: boolean;
var
    dotNetInstalled: boolean;
begin
    result := true;
    
    // Note: This is a simplified check. For production, consider:
    // 1. Publishing as self-contained (no runtime check needed)
    // 2. Using a more robust .NET detection method
    // 3. Including the .NET runtime installer as a prerequisite
    
    // For now, we'll just inform the user in the Ready page
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo, MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: string): string;
var
    S: string;
begin
    S := '';
    
    S := S + MemoDirInfo + NewLine;
    S := S + NewLine;
    S := S + MemoGroupInfo + NewLine;
    S := S + NewLine;
    
    if MemoTasksInfo <> '' then begin
        S := S + MemoTasksInfo + NewLine;
        S := S + NewLine;
    end;
    
    S := S + 'Requirements:' + NewLine;
    S := S + '  - Windows 10 or Windows 11 (64-bit)' + NewLine;
    S := S + '  - .NET 8.0 Desktop Runtime (download from Microsoft if needed)' + NewLine;
    
    Result := S;
end;

// Clean up on uninstall
function InitializeUninstall: boolean;
begin
    result := MsgBox('Are you sure you want to uninstall FocusGuard?', mbConfirmation, MB_YESNO) = IDYES;
end;
