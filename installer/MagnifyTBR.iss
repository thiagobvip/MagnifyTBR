#define MyAppName "MagnifyTBR"
#ifndef MyAppVersion
  #define MyAppVersion "1.0.4"
#endif
#define MyAppPublisher "TBR"
#define MyAppExeName "MagnifyTBR.exe"

#ifndef MyPublishDir
  #define MyPublishDir "..\publish-uiaccess"
#endif
#ifndef MyCertFile
  #define MyCertFile "MagnifyTBR.cer"
#endif
#ifndef MyCertThumbprint
  #define MyCertThumbprint ""
#endif
#ifndef MyIconFile
  #define MyIconFile "..\MagnifyTBR.ico"
#endif

[Setup]
AppId={{8E9A5F1C-7C42-4B7E-9B41-5D1A2B7E4F91}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=..\dist
OutputBaseFilename=MagnifyTBR-Setup-{#MyAppVersion}
SetupIconFile={#MyIconFile}
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "startup"; Description: "Iniciar o {#MyAppName} automaticamente com o Windows"; GroupDescription: "Opções de inicialização:"; Flags: unchecked

[Files]
Source: "{#MyPublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#MyCertFile}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Desinstalar {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"""; Flags: uninsdeletevalue; Tasks: startup

[Run]
Filename: "{sys}\certutil.exe"; Parameters: "-addstore -f Root ""{app}\MagnifyTBR.cer"""; StatusMsg: "Configurando certificado de confiança (UIAccess)..."; Flags: runhidden waituntilterminated
Filename: "{sys}\certutil.exe"; Parameters: "-addstore -f TrustedPublisher ""{app}\MagnifyTBR.cer"""; StatusMsg: "Configurando editor confiável (UIAccess)..."; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Description: "Iniciar o {#MyAppName} agora"; Flags: nowait postinstall skipifsilent shellexec runasoriginaluser

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/F /IM {#MyAppExeName}"; Flags: runhidden waituntilterminated; RunOnceId: "KillMagnifyTBR"
Filename: "{sys}\certutil.exe"; Parameters: "-delstore TrustedPublisher {#MyCertThumbprint}"; Flags: runhidden waituntilterminated; RunOnceId: "DelCertTrustedPublisher"
Filename: "{sys}\certutil.exe"; Parameters: "-delstore Root {#MyCertThumbprint}"; Flags: runhidden waituntilterminated; RunOnceId: "DelCertRoot"

[Code]
function InitializeSetup(): Boolean;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM MagnifyTBR.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := True;
end;

function InitializeUninstall(): Boolean;
var
  ResultCode: Integer;
begin
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM MagnifyTBR.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  Result := True;
end;
