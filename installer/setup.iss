; Inno Setup 6. Aufruf ueber build.ps1 im Hauptordner.
#define Version "1.0.0"

[Setup]
AppId={{7E0B5C1D-63C4-4C7B-9D0A-2B1F4E9A71C8}
AppName=Icon Studio_LAGZERO
AppVersion={#Version}
AppVerName=Icon Studio_LAGZERO {#Version}
AppPublisher=LAGZERO
AppPublisherURL=https://github.com/ademtasdemir-dev/Icon-Studio_LAGZERO
AppSupportURL=https://github.com/ademtasdemir-dev/Icon-Studio_LAGZERO/issues
DefaultDirName={autopf}\Icon Studio_LAGZERO
DisableProgramGroupPage=yes
DisableDirPage=auto
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.14393
CloseApplications=yes
SetupIconFile=..\src\IconStudio\Assets\app.ico
UninstallDisplayIcon={app}\Icon Studio.exe
UninstallDisplayName=Icon Studio_LAGZERO
OutputDir=..\dist
OutputBaseFilename=Icon-Studio_LAGZERO-Setup-{#Version}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
VersionInfoVersion={#Version}
VersionInfoProductName=Icon Studio_LAGZERO

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Tasks]
Name: "desktopicon"; Description: "Verknüpfung auf dem Desktop anlegen"

[Files]
Source: "..\dist\app\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "Lizenz.txt"

[Icons]
Name: "{autoprograms}\Icon Studio_LAGZERO"; Filename: "{app}\Icon Studio.exe"
Name: "{autodesktop}\Icon Studio_LAGZERO"; Filename: "{app}\Icon Studio.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\Icon Studio.exe"; Description: "Icon Studio_LAGZERO starten"; Flags: nowait postinstall skipifsilent

[Code]
{ Ein im Infobereich laufendes Icon Studio wird vorher ordentlich beendet. }
function StopRunning(Exe: String): Boolean;
var
  R, I: Integer;
begin
  if CheckForMutexes('IconStudio_LAGZERO') and FileExists(Exe) then
    Exec(Exe, '--beenden', '', SW_HIDE, ewWaitUntilTerminated, R);
  I := 0;
  while CheckForMutexes('IconStudio_LAGZERO') and (I < 40) do begin
    Sleep(250);
    I := I + 1;
  end;
  Result := not CheckForMutexes('IconStudio_LAGZERO');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := '';
  if not StopRunning(ExpandConstant('{app}\Icon Studio.exe')) then
    Result := 'Icon Studio läuft noch. Beende es per Rechtsklick auf das Symbol unten rechts in der Taskleiste und versuche es dann noch einmal.';
end;

function InitializeUninstall(): Boolean;
begin
  Result := StopRunning(ExpandConstant('{app}\Icon Studio.exe'));
  if not Result then
    SuppressibleMsgBox('Icon Studio läuft noch. Beende es per Rechtsklick auf das Symbol unten rechts in der Taskleiste und versuche es dann noch einmal.', mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  D: String;
begin
  if Step <> usPostUninstall then Exit;
  D := ExpandConstant('{localappdata}\Icon Studio_LAGZERO');
  if not DirExists(D) then Exit;
  if SuppressibleMsgBox('Sollen auch die Sicherungen deiner alten Ordner-Icons gelöscht werden?' + #13#10#13#10 +
    'Mit Nein bleiben sie erhalten. Installierst du Icon Studio später wieder, kannst du die alten Icons weiter zurückholen.' + #13#10#13#10 +
    'Die neuen Icons in deinen Ordnern bleiben in beiden Fällen.', mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
    DelTree(D, True, True, True);
end;
