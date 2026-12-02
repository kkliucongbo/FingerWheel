#define AppName "指尖轮盘"
#define AppExe AppName + ".exe"
#define InstallId "kkliucongbo.FingerWheel"
#ifndef AppSource
#define AppSource "..\dist"
#endif

[Setup]
AppId={#InstallId}
AppName={#AppName}
AppVersion={#AppVersion}
AppPublisher=FingerWheel
AppPublisherURL=https://github.com/kkliucongbo/FingerWheel
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
DefaultDirName={autopf}\FingerWheel
DisableDirPage=yes
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
UsePreviousGroup=no
DirExistsWarning=no
CloseApplications=yes
RestartApplications=no
UninstallDisplayIcon={app}\{#AppExe}
SetupIconFile=..\WheelMenu.ico
VersionInfoVersion={#AppNumericVersion}
VersionInfoProductTextVersion={#AppVersion}
OutputDir=..\dist
OutputBaseFilename=FingerWheel-Setup-win-x64-v{#AppVersion}
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "zhcn"; MessagesFile: "..\obj\installer-tools\ChineseSimplified.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[Files]
Source: "{#AppSource}\{#AppExe}"; DestDir: "{app}"; Flags: replacesameversion

[InstallDelete]
Type: files; Name: "{commonprograms}\{#AppName}.lnk"; Check: HasLegacyStartMenuShortcut

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{group}\卸载{#AppName}"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: postinstall nowait skipifsilent unchecked runasoriginaluser

[Code]
function HasLegacyStartMenuShortcut: Boolean;
var
  PreviousVersion: String;
begin
  Result := RegQueryStringValue(HKA,
    'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#InstallId}_is1',
    'DisplayVersion', PreviousVersion) and (PreviousVersion = '1.9.12');
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  RunKey, ExePath, Command: String;
begin
  if Step <> usPostUninstall then
    Exit;

  RunKey := 'Software\Microsoft\Windows\CurrentVersion\Run';
  ExePath := ExpandConstant('{app}\{#AppExe}');
  if not FileExists(ExePath) and RegQueryStringValue(HKCU, RunKey, 'FingerWheel', Command) then
    if (CompareText(Command, '"' + ExePath + '"') = 0) or (CompareText(Command, ExePath) = 0) then
      RegDeleteValue(HKCU, RunKey, 'FingerWheel');
end;
