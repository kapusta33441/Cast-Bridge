#ifndef AppVersion
  #define AppVersion "1.0.0-rc.3"
#endif

[Setup]
AppId={{3A6C23A4-E3EB-45CC-901B-DC82D195E72C}
AppName=CastBridge
AppVersion={#AppVersion}
AppVerName=CastBridge {#AppVersion}
DefaultDirName={localappdata}\Programs\CastBridge
DefaultGroupName=CastBridge
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=no
SetupIconFile=..\assets\CastBridge.ico
UninstallDisplayIcon={app}\CastBridge.exe
OutputDir=..\dist
OutputBaseFilename=CastBridge-{#AppVersion}-win-x64-setup
Compression=lzma2
SolidCompression=yes
AppMutex=Local\CastBridge.Receiver
CloseApplications=yes
RestartApplications=no
LicenseFile=..\LICENSE
InfoBeforeFile=InstallInfo.ru.txt
UninstallDisplayName=CastBridge
VersionInfoVersion=1.0.0.0

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "LICENSE-Inno-Setup.txt"; DestDir: "{app}\engine"; Flags: ignoreversion
Source: "..\dist\CastBridge-{#AppVersion}-win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\CastBridge"; Filename: "{app}\CastBridge.exe"; WorkingDir: "{app}"
Name: "{group}\{cm:UninstallProgram,CastBridge}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\CastBridge"; Filename: "{app}\CastBridge.exe"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\CastBridge.exe"; Description: "{cm:LaunchProgram,CastBridge}"; Flags: nowait postinstall skipifsilent

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "CastBridge"; Flags: uninsdeletevalue

[Code]
function InitializeSetup(): Boolean;
var Release: Cardinal;
begin
  Result := RegQueryDWordValue(HKLM, 'SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full', 'Release', Release);
  if Result then Result := Release >= 528040;
  if not Result then
    MsgBox('CastBridge requires .NET Framework 4.8 or later.' + #13#10 + 'Для CastBridge требуется .NET Framework 4.8 или новее.', mbError, MB_OK);
end;

function NextButtonClick(CurPageID: Integer): Boolean;
var Target: String;
begin
  Result := True;
  if CurPageID = wpSelectDir then begin
    Target := WizardDirValue;
    if DirExists(Target) and not FileExists(AddBackslash(Target) + 'CastBridge.exe') then begin
      MsgBox('Выберите новую папку или папку установленного CastBridge.' + #13#10 + 'Choose a new folder or an existing CastBridge installation.', mbError, MB_OK);
      Result := False;
    end;
  end;
end;
