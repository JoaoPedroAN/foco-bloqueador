[Setup]
AppId=FocoBloqueadorDev
AppName=Foco Bloqueador DEV
AppVersion=0.1
DefaultDirName={autopf}\FocoBloqueadorDev
DisableDirPage=yes
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\pacote-dev
OutputBaseFilename=FocoInstalar
Compression=zip
UninstallDisplayIcon={app}\app\Foco.App.exe
CloseApplications=no

[Files]
Source: "..\servico-dev\*"; DestDir: "{app}\servico"; Flags: recursesubdirs
Source: "..\app-dev\*"; DestDir: "{app}\app"; Flags: recursesubdirs
Source: "instalar-servico.ps1"; DestDir: "{app}"
Source: "pipe-dev.ps1"; DestDir: "{app}"

[Icons]
Name: "{commonprograms}\Foco Bloqueador DEV"; Filename: "{app}\app\Foco.App.exe"

[Code]
function Runner(): Boolean;
begin
  Result := (GetEnv('GITHUB_ACTIONS') = 'true') and (GetEnv('RUNNER_ENVIRONMENT') = 'github-hosted');
end;

function InitializeSetup(): Boolean;
begin
  Result := Runner() and not DirExists(ExpandConstant('{commonappdata}\FocoDev'))
    and not DirExists(ExpandConstant('{autopf}\FocoBloqueadorDev'))
    and not RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\FocoServicoDev');
end;

function Servico(Remover: Boolean): Boolean;
var
  Args: String;
  Codigo: Integer;
begin
  Args := ExpandConstant('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{app}\instalar-servico.ps1" -Nome FocoServicoDev -Exe "{app}\servico\Foco.Servico.exe"');
  if Remover then Args := Args + ' -Desinstalar';
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Codigo)
    and (Codigo = 0);
  Log(Format('Servico DEV retorno %d', [Codigo]));
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    if not Servico(False) then RaiseException('Falha ao instalar o serviço DEV.');
end;

function InitializeUninstall(): Boolean;
begin
  Result := False;
  if Runner() and UninstallSilent() then Result := Servico(True);
end;
