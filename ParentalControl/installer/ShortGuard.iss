; ShortGuard installer (Inno Setup 6).
; Do not compile this directly: run scripts\build-installer.ps1, which publishes the app first
; and passes AppVersion and PublishDir.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef PublishDir
  #define PublishDir "..\artifacts\publish"
#endif

#define AppName "ShortGuard"
#define ServiceName "ShortGuard"

[Setup]
; Never change AppId: Windows uses it to recognise upgrades of the same app.
AppId={{6F1D8A52-3C4B-4E7A-9B21-5D0C7E9F4A13}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppName}
VersionInfoVersion={#AppVersion}
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
SetupIconFile=..\assets\shortguard.ico
UninstallDisplayIcon={app}\ShortGuard.Dashboard.exe
UninstallDisplayName={#AppName} Parental Control
OutputDir=..\artifacts\installer
OutputBaseFilename=ShortGuard-Setup-{#AppVersion}
Compression=lzma2/ultra64
SolidCompression=yes

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut for the ShortGuard Dashboard"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\ShortGuard Dashboard"; Filename: "{app}\ShortGuard.Dashboard.exe"; Comment: "Set time limits for your children"
Name: "{autodesktop}\ShortGuard Dashboard"; Filename: "{app}\ShortGuard.Dashboard.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\ShortGuard.Dashboard.exe"; Description: "Open the ShortGuard Dashboard now"; Flags: postinstall nowait skipifsilent shellexec

[Messages]
FinishedLabel=ShortGuard is installed and running in the background.%n%nOpen the ShortGuard Dashboard (Start menu) to create your password and set time limits for your children's Windows accounts.

[Code]
function RunHidden(const FileName, Params: String): Integer;
var
  Code: Integer;
begin
  if not Exec(FileName, Params, '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Code := -1;
  Result := Code;
end;

{ Stops the service and closes every ShortGuard program, so files can be replaced or removed. }
procedure StopShortGuard();
begin
  RunHidden(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
    '-NoProfile -NonInteractive -Command "Stop-Service -Name {#ServiceName} -Force -ErrorAction SilentlyContinue"');
  RunHidden(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ShortGuard.Monitor.exe');
  RunHidden(ExpandConstant('{sys}\taskkill.exe'), '/F /IM ShortGuard.Dashboard.exe');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  StopShortGuard();
  Result := '';
end;

{ Registers the background service (or updates it on an upgrade) and starts it. }
procedure RegisterService();
var
  Sc, BinPath: String;
  Code: Integer;
begin
  Sc := ExpandConstant('{sys}\sc.exe');
  { The path is quoted because it contains spaces. }
  BinPath := 'binPath= "\"' + ExpandConstant('{app}') + '\ShortGuard.Service.exe\""';

  Code := RunHidden(Sc, 'create {#ServiceName} ' + BinPath + ' start= auto DisplayName= "ShortGuard Parental Control"');
  if Code = 1073 then { already exists: upgrade }
    Code := RunHidden(Sc, 'config {#ServiceName} ' + BinPath + ' start= auto DisplayName= "ShortGuard Parental Control"');
  if Code <> 0 then
  begin
    MsgBox('The ShortGuard background service could not be registered (error ' + IntToStr(Code) + ').' + #13#10 +
      'Please run this setup again.', mbError, MB_OK);
    Exit;
  end;

  RunHidden(Sc, 'description {#ServiceName} "Limits time spent on YouTube Shorts, Instagram Reels, TikTok and Dailymotion videos."');
  { If the service ever stops unexpectedly, Windows restarts it after 5 seconds. }
  RunHidden(Sc, 'failure {#ServiceName} reset= 86400 actions= restart/5000/restart/5000/restart/5000');

  Code := RunHidden(Sc, 'start {#ServiceName}');
  if (Code <> 0) and (Code <> 1056) then { 1056 = already running }
    MsgBox('ShortGuard was installed, but its background service did not start (error ' + IntToStr(Code) + ').' + #13#10 +
      'Restarting the computer usually fixes this.', mbInformation, MB_OK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    RegisterService();
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then
  begin
    StopShortGuard();
    RunHidden(ExpandConstant('{sys}\sc.exe'), 'delete {#ServiceName}');
  end;

  if CurUninstallStep = usPostUninstall then
  begin
    if (not UninstallSilent) and
       (MsgBox('Do you also want to delete ShortGuard''s settings, time limits, history and password?' + #13#10 + #13#10 +
               'Choose No to keep them, for example if you plan to install ShortGuard again.',
               mbConfirmation, MB_YESNO or MB_DEFBUTTON2) = IDYES) then
      DelTree(ExpandConstant('{commonappdata}\ShortGuard'), True, True, True);
  end;
end;
