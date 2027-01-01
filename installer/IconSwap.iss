#define AppVersion "1.5.1"

[Setup]
AppId={{ABD7235C-7F93-4082-9489-F58502544AB0}
AppName=IconSwap
AppVersion={#AppVersion}
AppPublisher=devbaosses
AppPublisherURL=https://github.com/devbaosses/IconSwap
DefaultDirName={localappdata}\Programs\IconSwap
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
OutputDir=..\dist
OutputBaseFilename=IconSwap-Setup
SetupIconFile=..\src\app.ico
UninstallDisplayIcon={app}\IconSwap.exe
UninstallDisplayName=IconSwap
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes

[Tasks]
Name: desktopicon; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\IconSwap.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\iconswap-cli.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\IconSwapWatcher.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\IconSwapHost.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\IconSwapShell.dll"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\README.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\IconSwap"; Filename: "{app}\IconSwap.exe"
Name: "{userdesktop}\IconSwap"; Filename: "{app}\IconSwap.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\IconSwap.exe"; Description: "Open IconSwap"; Flags: nowait postinstall skipifsilent

[Code]
// Put every icon back before the files go, or changed shortcuts would point to deleted .ico files
function InitializeUninstall(): Boolean;
var
  Cli: String;
  Code: Integer;
begin
  Result := True;
  Cli := ExpandConstant('{app}\iconswap-cli.exe');
  if not FileExists(Cli) then Exit;
  if Exec(Cli, 'uninstall', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then Exit;
  // Restoring Store apps needs admin rights
  if ShellExec('runas', Cli, 'uninstall', '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0) then Exit;
  if not UninstallSilent then
    MsgBox('Some icons could not be restored, so IconSwap was not removed.' #13#10 +
      'Open IconSwap as administrator, use Restore all icons, and try again.', mbError, MB_OK);
  Result := False;
end;
