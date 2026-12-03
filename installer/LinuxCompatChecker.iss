; -----------------------------------------------------------------------------
; Linux Compat Checker - Inno Setup 6 script (packaging only; the app itself stays
; read-only and has no self-installer, updater or update checks).
;
; Installs the unpacked, self-contained, ReadyToRun build (fast startup) per user:
;   - no admin / UAC prompt by default (PrivilegesRequired=lowest)
;   - {autopf} resolves to %LOCALAPPDATA%\Programs for per-user installs
;   - Add/Remove Programs uninstaller, Start Menu shortcut, optional Desktop shortcut,
;     optional "Launch" checkbox on the final page
;
; Optional Authenticode signing: build-exe.yml passes /DEnableSigning and defines the
; "lccsign" sign tool (installer\sign.ps1) ONLY when both WINDOWS_PFX_BASE64 and
; WINDOWS_PFX_PASSWORD are configured. Inno Setup then signs the setup engine, the
; uninstaller (SignedUninstaller) and the final Setup .exe. Without them nothing is signed.
;
; Built by .github/workflows/build-exe.yml:
;   iscc /DMyAppVersion=0.7.0 /DMyAppNumericVersion=0.7.0 /DPayloadDir=<publish\installer> /DDistDir=<dist> installer\LinuxCompatChecker.iss
; Local build (after publishing with -p:PublishProfile=installer-win-x64):
;   iscc installer\LinuxCompatChecker.iss
; -----------------------------------------------------------------------------

#ifndef MyAppVersion
  #define MyAppVersion "0.7.0"
#endif
; Windows version resources are numeric only (1.2.3-beta.1 -> 1.2.3).
#ifndef MyAppNumericVersion
  #define MyAppNumericVersion MyAppVersion
#endif
; Relative defaults resolve against this script's folder.
#ifndef PayloadDir
  #define PayloadDir "..\publish\installer"
#endif
#ifndef DistDir
  #define DistDir "..\dist"
#endif

#define MyAppName "Linux Compat Checker"
#define MyAppPublisher "Linux Compat Checker contributors"
#define MyAppCopyright "Copyright (c) 2026 Prokop Stindl and contributors"
#define MyAppURL "https://github.com/Codeee-man/linux-compatibility-scanner"
#define MyAppExeName "LinuxCompatChecker.exe"

[Setup]
; AppId identifies the product for upgrades/uninstall. NEVER change it.
AppId={{12ADDCF9-2F7F-438F-AD3B-1F0D6AF840C4}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppCopyright={#MyAppCopyright}
VersionInfoVersion={#MyAppNumericVersion}
VersionInfoProductVersion={#MyAppNumericVersion}
VersionInfoTextVersion={#MyAppVersion}
VersionInfoProductTextVersion={#MyAppVersion}
VersionInfoCompany={#MyAppPublisher}
VersionInfoProductName={#MyAppName}
VersionInfoDescription={#MyAppName} Setup
VersionInfoCopyright={#MyAppCopyright}
DefaultDirName={autopf}\LinuxCompatChecker
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
; Per-user by default without an extra dialog; admins can still pass /ALLUSERS.
PrivilegesRequiredOverridesAllowed=commandline
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
LicenseFile=..\LICENSE
OutputDir={#DistDir}
OutputBaseFilename=LinuxCompatChecker-Setup-{#MyAppVersion}-win-x64
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
UninstallDisplayName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
CloseApplications=yes
RestartApplications=no
#ifdef EnableSigning
SignTool=lccsign
SignedUninstaller=yes
#endif

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#PayloadDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

; User settings in %APPDATA%\LinuxCompatChecker\settings.json are intentionally kept on uninstall.
