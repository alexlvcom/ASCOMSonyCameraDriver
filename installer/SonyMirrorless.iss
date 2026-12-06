#ifndef PackageDir
  #error PackageDir is required
#endif
#ifndef OutputDir
  #error OutputDir is required
#endif
[Setup]
AppId=SonyMirrorlessDiagnosticUpdate
AppName=Sony Mirrorless Driver and Sony ISO
AppVersion=7.0.0.1
AppPublisher=alexlvcom
AppPublisherURL=https://github.com/alexlvcom/ASCOMSonyCameraDriver
DefaultDirName={commoncf64}\ASCOM\Camera
DisableDirPage=yes
DisableProgramGroupPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutputDir}
OutputBaseFilename=SonyMirrorless-7.0.0.1-Setup
Compression=lzma2
SolidCompression=yes
Uninstallable=no
CloseApplications=no
RestartApplications=no
WizardStyle=modern
SetupLogging=yes
InfoBeforeFile={#PackageDir}\INSTALL.txt
DisableWelcomePage=no
[Tasks]
Name: plugin; Description: "Install Sony ISO 1.3.1 for N.I.N.A. 3.2 (current Windows user)"
[Files]
Source: "{#PackageDir}\Install-Driver.ps1"; DestDir: "{tmp}"; Flags: dontcopy
Source: "{#PackageDir}\payload\*"; DestDir: "{tmp}\payload"; Flags: dontcopy recursesubdirs
[Code]
function RunInstallation(Check: Boolean): Boolean;
var
  Parameters: String;
  Code: Integer;
begin
  Parameters := '-NoProfile -ExecutionPolicy Bypass -File "' + ExpandConstant('{tmp}\Install-Driver.ps1') + '" -PackageRoot "' + ExpandConstant('{tmp}\payload') + '"';
  if WizardIsTaskSelected('plugin') then Parameters := Parameters + ' -InstallPlugin';
  if Check then Parameters := Parameters + ' -CheckOnly';
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Parameters, '', SW_HIDE, ewWaitUntilTerminated, Code) and (Code = 0);
end;
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Detail: AnsiString;
begin
  ExtractTemporaryFiles('*');
  if not RunInstallation(True) then
  begin
    if LoadStringFromFile(ExpandConstant('{commonappdata}\ASCOM\SonyMirrorless\InstallHistory\latest-error.txt'), Detail) then
      Result := String(Detail);
    if Trim(Result) = '' then
      Result := 'Preflight failed. See C:\ProgramData\ASCOM\SonyMirrorless\InstallHistory\latest-install.log for the exact error.';
  end;
end;
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    if not RunInstallation(False) then
      RaiseException('Installation failed. Previous driver files were restored if replacement had started. See C:\ProgramData\ASCOM\SonyMirrorless\InstallHistory\latest-install.log.');
end;
[Messages]
FinishedLabel=Setup installed the driver and selected plugin. Backups and rollback are in C:\ProgramData\ASCOM\SonyMirrorless\InstallHistory. In N.I.N.A. choose Sony Mirrorless (ISO), JPEG / HEIF for snapshots and RAW for sequences. Existing sequence gain indexes must be replaced with ISO numbers (18 becomes 2500).
