; Binários de produção. A prova e a instalação permanecem restritas ao runner descartável.
[Setup]
AppId=FocoBloqueador
AppName=Foco Bloqueador
AppVersion=1.0-rc1
DefaultDirName={autopf}\FocoBloqueador
DisableDirPage=yes
UsePreviousAppDir=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\pacote
OutputBaseFilename=FocoInstalar
Compression=zip
UninstallDisplayIcon={app}\app\Foco.App.exe
CloseApplications=no
SetupLogging=yes

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
Source: "..\candidato\servico\*"; DestDir: "{app}\servico"; Flags: recursesubdirs
Source: "..\candidato\app\*"; DestDir: "{app}\app"; Flags: recursesubdirs
Source: "..\candidato\ponte\*"; DestDir: "{app}\ponte"; Flags: recursesubdirs
Source: "..\extensao-firefox\*"; DestDir: "{app}\extensoes\firefox"
Source: "..\extensao-chromium\*"; DestDir: "{app}\extensoes\chromium"
Source: "instalar-servico.ps1"; DestDir: "{app}"
Source: "pipe-dev.ps1"; DestDir: "{app}"
Source: "recuperacao.lib.ps1"; DestDir: "{app}"
Source: "..\RECUPERACAO.md"; DestDir: "{app}"

[Icons]
Name: "{commonprograms}\Foco Bloqueador"; Filename: "{app}\app\Foco.App.exe"

; Somente descoberta da ponte no perfil descartável. A extensão é carregada pelo ensaio.
[Registry]
Root: HKCU; Subkey: "Software\Mozilla\NativeMessagingHosts\foco.piloto"; ValueType: string; ValueData: "{app}\ponte\firefox.json"; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Microsoft\Edge\NativeMessagingHosts\foco.piloto"; ValueType: string; ValueData: "{app}\ponte\chromium.json"; Flags: uninsdeletevalue uninsdeletekeyifempty
Root: HKCU; Subkey: "Software\Google\Chrome\NativeMessagingHosts\foco.piloto"; ValueType: string; ValueData: "{app}\ponte\chromium.json"; Flags: uninsdeletevalue uninsdeletekeyifempty

[UninstallDelete]
Type: files; Name: "{commonappdata}\Foco\lista.json"
Type: files; Name: "{commonappdata}\Foco\listas-externas\stevenblack-porn.hosts"
Type: files; Name: "{commonappdata}\Foco\servico.log.antigo"
Type: files; Name: "{commonappdata}\Foco\agenda.json"
Type: files; Name: "{commonappdata}\Foco\sessao.json"
Type: files; Name: "{commonappdata}\Foco\servico.log"
Type: files; Name: "{commonappdata}\Foco\firewall-id.txt"
Type: files; Name: "{commonappdata}\Foco\hosts.foco-original"
Type: files; Name: "{commonappdata}\Foco\endurecimento-manifesto.operacao.lock"
Type: files; Name: "{commonappdata}\Foco\servico.lock"
Type: files; Name: "{commonappdata}\FocoCompartilhado\dns-coordenacao.json.lock"
Type: files; Name: "{commonappdata}\FocoCompartilhado\hosts-acl-coordenacao.json.lock"
Type: dirifempty; Name: "{commonappdata}\Foco\listas-externas"
Type: dirifempty; Name: "{commonappdata}\Foco"
Type: dirifempty; Name: "{commonappdata}\FocoCompartilhado"

[Code]
function Runner(): Boolean;
begin
  Result := (GetEnv('GITHUB_ACTIONS') = 'true') and (GetEnv('RUNNER_ENVIRONMENT') = 'github-hosted');
end;

function InitializeSetup(): Boolean;
begin
  Result := Runner() and not DirExists(ExpandConstant('{commonappdata}\FocoCompartilhado'))
    and not RegKeyExists(HKCU, 'Software\Mozilla\NativeMessagingHosts\foco.piloto')
    and not RegKeyExists(HKCU, 'Software\Microsoft\Edge\NativeMessagingHosts\foco.piloto')
    and not RegKeyExists(HKCU, 'Software\Google\Chrome\NativeMessagingHosts\foco.piloto')
    and not DirExists(ExpandConstant('{commonappdata}\Foco'))
    and not DirExists(ExpandConstant('{commonappdata}\FocoDev'))
    and not DirExists(ExpandConstant('{autopf}\FocoBloqueador'))
    and not RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\FocoServico')
    and not RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\FocoServicoDev')
    and not RegKeyExists(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueador_is1')
    and not FileExists(ExpandConstant('{commonprograms}\Foco Bloqueador.lnk'));
  if not Result then SuppressibleMsgBox('Versão em validação. A instalação requer um ambiente de teste vazio do GitHub.', mbError, MB_OK, IDOK);
end;

function Servico(Remover: Boolean): Boolean;
var
  Args: String;
  Codigo: Integer;
begin
  Args := ExpandConstant('-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "{app}\instalar-servico.ps1" -Candidato -Nome FocoServico -Exe "{app}\servico\Foco.Servico.exe"');
  if Remover then Args := Args + ' -Desinstalar';
  Result := Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Codigo)
    and (Codigo = 0);
  Log(Format('Servico candidato retorno %d', [Codigo]));
  if not Result then SuppressibleMsgBox(Format('Operação interrompida (código %d). Confira se a sessão terminou e consulte RECUPERACAO.md antes de tentar novamente.', [Codigo]), mbError, MB_OK, IDOK);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    if not Servico(False) then RaiseException('Falha na instalação do serviço.');
end;

function InitializeUninstall(): Boolean;
begin
  Result := False;
  if not UninstallSilent() then
    if MsgBox('Deseja remover o Foco Bloqueador?', mbConfirmation, MB_YESNO) <> IDYES then Exit;
  Result := Servico(True);
end;
