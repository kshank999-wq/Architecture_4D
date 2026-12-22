; The Windows installer for Architecture 4D, built with Inno Setup 6.
;
; Built by .github/workflows/release.yml on a Windows runner, which passes the version and the
; folder the program was published to:
;
;   iscc /DAppVersion=1.2.3 /DPublishDir=..\out\publish /DOutputDir=..\out\installer installer\Architecture4D.iss
;
; The program is published self-contained (it carries its own .NET 8), so the installer has no
; prerequisites to fetch and works on a PC with nothing else installed.
;
; The output name, Architecture4D-Setup-<version>.exe, is the name the website's /api/releases
; stores and serves (web/src/app/api/releases/route.ts): change one, change both.

#ifndef AppVersion
  #define AppVersion "0.1.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\out\publish"
#endif
#ifndef OutputDir
  #define OutputDir "..\out\installer"
#endif

#define AppName "Architecture 4D"
#define AppExe "Architecture4D.exe"

[Setup]
; NEVER CHANGE THIS. It is how Windows knows a new version is the same program, so installing
; 1.1 over 1.0 upgrades it in place instead of putting a second copy beside it.
AppId={{5583DDC7-4C67-486E-AE35-50EE6C100104}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
AppPublisherURL=https://architecture-4d.com
AppSupportURL=https://architecture-4d.com/contact
AppUpdatesURL=https://architecture-4d.com/account
VersionInfoVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup

; 64-bit Windows 10 or 11 only.
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0

; Program Files for everyone by default; someone without admin rights can choose "just for me".
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog

; Close a running copy before replacing its files.
CloseApplications=yes
RestartApplications=no

WizardStyle=modern

SetupIconFile=..\src\Architecture4D.App\Assets\Architecture4D.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}

Compression=lzma2/ultra64
SolidCompression=yes
LZMAUseSeparateProcess=yes

OutputDir={#OutputDir}
OutputBaseFilename=Architecture4D-Setup-{#AppVersion}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Everything dotnet publish produced, which includes the runtime.
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; An update from Help ▸ Check for Updates runs this installer with /SILENT after the program has
; closed itself; start the new version again so the update feels like a restart, not a reinstall.
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: WizardSilent

; Uninstalling removes the program and nothing of the customer's: drawings, settings and the
; activation pass in %LOCALAPPDATA%\Architecture4D\Licence all stay. Reinstalling on the same
; computer therefore finds its activation still there and does not use up another computer.
