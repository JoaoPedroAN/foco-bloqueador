; Distribuição separada. Não usa scripts de criação de serviço do laboratório.
[Setup]
AppId=FocoBloqueador
AppName=Foco Bloqueador pessoal
AppVersion=1.0.0-rc11
VersionInfoVersion=1.0.0.11
SetupIconFile=..\windows\Foco.App\foco.ico
DefaultDirName={autopf}\FocoBloqueador
DisableDirPage=yes
UsePreviousAppDir=no
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir=..\pacote
OutputBaseFilename=FocoPessoal
Compression=zip
UninstallDisplayIcon={app}\app\Foco.App.exe
CloseApplications=no
InfoBeforeFile=pessoal.txt

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Files]
Source: "pessoal.ps1"; DestDir: "{app}"
Source: "pessoal.lib.ps1"; DestDir: "{app}"
Source: "recuperacao.lib.ps1"; DestDir: "{app}"
Source: "pessoal.txt"; DestDir: "{app}"
Source: "..\RECUPERACAO.md"; DestDir: "{app}"
Source: "..\pessoal\servico\*"; DestDir: "{app}\servico"; Flags: recursesubdirs
Source: "..\pessoal\app\*"; DestDir: "{app}\app"; Flags: recursesubdirs
Source: "..\pessoal\local\*"; DestDir: "{app}\local"; Flags: recursesubdirs

[Icons]
Name: "{commonprograms}\Foco pessoal\Foco Bloqueador"; Filename: "{app}\app\Foco.App.exe"
Name: "{commonprograms}\Foco pessoal\Conectar Chrome"; Filename: "{app}\local\Foco.PonteLocal.exe"; Parameters: "--registrar chrome"
Name: "{commonprograms}\Foco pessoal\Conectar Edge"; Filename: "{app}\local\Foco.PonteLocal.exe"; Parameters: "--registrar edge"
Name: "{commonprograms}\Foco pessoal\Desconectar Chrome"; Filename: "{app}\local\Foco.PonteLocal.exe"; Parameters: "--retirar chrome"
Name: "{commonprograms}\Foco pessoal\Desconectar Edge"; Filename: "{app}\local\Foco.PonteLocal.exe"; Parameters: "--retirar edge"
Name: "{commonprograms}\Foco pessoal\Recuperar conexão e bloqueios"; Filename: "{app}\servico\Foco.Servico.exe"; Parameters: "--assistente"
Name: "{commonprograms}\Foco pessoal\Ajuda e recuperação offline"; Filename: "{sys}\notepad.exe"; Parameters: """{app}\pessoal.txt"""

[Code]
var Incompleto, Revertido, Revertendo: Boolean;

function SemInstalacao(): Boolean;
begin
  Result := not RegKeyExists(HKLM, 'SYSTEM\CurrentControlSet\Services\FocoServico')
    and not DirExists(ExpandConstant('{commonappdata}\Foco'))
    and not DirExists(ExpandConstant('{commonappdata}\FocoCompartilhado'));
end;

function GetCustomSetupExitCode(): Integer;
begin
  Result := 0;
  if Incompleto then Result := 11 else if Revertido then Result := 10;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if Revertido and (CurPageID = wpFinished) then begin
    WizardForm.FinishedHeadingLabel.Caption := 'Instalação desfeita';
    WizardForm.FinishedLabel.Caption := 'O serviço não iniciou corretamente. Não foi possível concluir a instalação.';
  end else if Incompleto and (CurPageID = wpFinished) then begin
    WizardForm.FinishedHeadingLabel.Caption := 'Instalação incompleta';
    WizardForm.FinishedLabel.Caption := 'Não inicie uma sessão. Consulte Ajuda e recuperação offline no menu Iniciar.';
  end;
end;

function Ensaio(): Boolean;
begin
  Result := (GetEnv('GITHUB_ACTIONS') = 'true') and (GetEnv('RUNNER_ENVIRONMENT') = 'github-hosted');
end;

function Auxiliar(Pasta, Acao: String): Integer;
var Codigo: Integer;
begin
  Result := -1;
  if Exec(ExpandConstant('{sys}\WindowsPowerShell\v1.0\powershell.exe'),
      '-NoProfile -NonInteractive -ExecutionPolicy Bypass -File "' + Pasta + '\pessoal.ps1" -Acao ' + Acao,
      Pasta, SW_HIDE, ewWaitUntilTerminated, Codigo) then Result := Codigo;
  Log(Format('Foco pessoal %s retorno %d', [Acao, Result]));
end;

function InitializeSetup(): Boolean;
begin
  Result := (Ensaio() or not WizardSilent()) and not DirExists(ExpandConstant('{autopf}\FocoBloqueador'))
      and not RegKeyExists(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueador_is1');
  if not Result then SuppressibleMsgBox('Instalação anterior ou modo incompatível. Não é possível atualizar por cima. Consulte a ajuda do Foco.', mbError, MB_OK, IDOK);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Result := 'Verificação recusada. Confira o Windows 11 x64, a conexão, a porta DNS 53, o arquivo hosts e instalações anteriores. Não apague resíduos manualmente.';
  if CompareText(ExpandConstant('{app}'), ExpandConstant('{autopf}\FocoBloqueador')) <> 0 then Exit;
  ExtractTemporaryFile('pessoal.lib.ps1');
  ExtractTemporaryFile('pessoal.ps1');
  if Auxiliar(ExpandConstant('{tmp}'), 'Verificar') = 0 then Result := '';
end;

{ AfterInstall captura exceções. Só iniciar o serviço quando o Inno já tiver
  confirmado os arquivos e gerado o inventário de desinstalação. }
procedure CurStepChanged(CurStep: TSetupStep);
var Codigo, Saida, Tentativa: Integer;
begin
  if CurStep <> ssPostInstall then Exit;
  Incompleto := True;
  Codigo := Auxiliar(ExpandConstant('{app}'), 'Instalar');
  if Codigo = 0 then begin
    Incompleto := False;
    Exit;
  end;
  if ((Codigo = 10) or (Codigo = 4) or (Codigo = 2)) and SemInstalacao() then begin
    if SaveStringToFile(ExpandConstant('{app}\reversao.pendente'), 'R6', False) and
       Exec(ExpandConstant('{uninstallexe}'), '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /REVERSAO=R6',
         ExpandConstant('{sys}'), SW_HIDE, ewWaitUntilTerminated, Saida) then begin
      Log(Format('Foco pessoal Reverter retorno %d', [Saida]));
      { A remoção do próprio unins000.exe termina em outro processo. }
      for Tentativa := 1 to 100 do begin
        if (Saida <> 0) or not DirExists(ExpandConstant('{app}')) then Break;
        Sleep(100);
      end;
      Log(Format('Foco pessoal Espera retorno %d', [Tentativa]));
      Revertido := (Saida = 0) and SemInstalacao() and not DirExists(ExpandConstant('{app}'))
        and not RegKeyExists(HKLM, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueador_is1');
      Incompleto := not Revertido;
    end;
  end;
  if Incompleto then SuppressibleMsgBox('Instalação incompleta. Preserve a pasta e consulte a ajuda offline. Não inicie uma sessão.', mbCriticalError, MB_OK, IDOK);
end;

function Remocao(Acao: String): Boolean;
var Codigo: Integer;
begin
  Codigo := Auxiliar(ExpandConstant('{app}'), Acao);
  while (Codigo = 7) and (Acao = 'ConferirRemocao') and not UninstallSilent() do begin
    if MsgBox('Feche o Foco pelo ícone ao lado do relógio. Clique com o botão direito e escolha “Fechar este programa”. Se a ponte continuar aberta, salve seu trabalho e feche o navegador. Clique em Repetir para verificar novamente.', mbInformation, MB_RETRYCANCEL) <> IDRETRY then begin
      Result := False;
      Exit;
    end;
    Codigo := Auxiliar(ExpandConstant('{app}'), Acao);
  end;
  Result := Codigo = 0;
  if not Result then SuppressibleMsgBox(Format('Remoção não confirmada (%d). 5: aguarde o fim da sessão e da limpeza, confira horários futuros e alterações pendentes na agenda e verifique o serviço. 6: desconecte a ponte. 7: feche o aplicativo pela bandeja. Em caso de dúvida, preserve os arquivos e consulte a ajuda offline.', [Codigo]), mbError, MB_OK, IDOK);
end;

function InitializeUninstall(): Boolean;
begin
  Result := False;
  Revertendo := (ExpandConstant('{param:REVERSAO|}') = 'R6') and
    FileExists(ExpandConstant('{app}\reversao.pendente')) and SemInstalacao();
  if Revertendo then begin
    Result := True;
    Exit;
  end;
  if UninstallSilent() then begin
    if not Ensaio() then Exit;
  end else if MsgBox('Aguarde o fim da sessão, desative agendas futuras, retire as extensões e desconecte as pontes pelo menu Iniciar. Feche o aplicativo. A remoção apaga a lista personalizada, agendas, registros e listas baixadas. Deseja continuar?', mbConfirmation, MB_YESNO or MB_DEFBUTTON2) <> IDYES then Exit;
  Result := Remocao('ConferirRemocao');
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep <> usUninstall then Exit;
  if Revertendo then begin
    if not SemInstalacao() then Abort;
    if not DeleteFile(ExpandConstant('{app}\reversao.pendente')) then Abort;
  end else if not Remocao('Remover') then Abort;
end;
