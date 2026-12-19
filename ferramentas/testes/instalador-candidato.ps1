$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Exige runner descartável' }
. "$PSScriptRoot\..\pipe-dev.ps1"
$pasta = Join-Path $env:ProgramFiles FocoBloqueador
$dados = Join-Path $env:ProgramData Foco
$comum = Join-Path $env:ProgramData FocoCompartilhado
$atalho = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'Foco Bloqueador.lnk'
$chave = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueador_is1'
$pontes = @('Mozilla','Microsoft\Edge','Google\Chrome') | ForEach-Object { "HKCU:\Software\$_\NativeMessagingHosts\foco.piloto" }
$hostsWindows = "$env:SystemRoot\System32\drivers\etc\hosts"
$original = (Get-FileHash $hostsWindows).Hash
$provas = New-Item -ItemType Directory 'provas-w10'
function Registrar($etapa) { $etapa | Tee-Object "$provas\etapas.log" -Append }
function Conferir-Ausencia {
    foreach ($alvo in $pontes) { if (Test-Path $alvo) { throw 'Registro de ponte encontrado' } }
    foreach ($alvo in $pasta,$dados,$comum,$atalho,$chave,'HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocoServico') {
        if (Test-Path -LiteralPath $alvo) { throw "Item inesperado: $alvo" }
    }
    if (Get-Service FocoServico -ErrorAction SilentlyContinue) { throw 'Serviço presente' }
    if (Get-ScheduledTask | Where-Object TaskName -eq FocoVigia) { throw 'Tarefa presente' }
    if (Get-NetFirewallRule | Where-Object Group -eq FocoBloqueador) { throw 'Firewall pendente' }
}
function Testar-Edge($fase) {
    python "$PSScriptRoot\drive-publico.py" $fase --candidato | Tee-Object "$provas\edge.log" -Append
    if ($LASTEXITCODE) { $script:falhaEdge = $true }
}
function Executar-Pacote($exe,$fase) {
    $log = Join-Path $env:RUNNER_TEMP "$fase.log"
    $p = Start-Process $exe -ArgumentList "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES /LOG=`"$log`"" -Wait -PassThru
    if ($fase -eq 'ativa') {
        if (!(Select-String -Path $log -Pattern 'Servico candidato retorno 5\b' -Quiet)) { throw 'Recusa não comprovada' }
    } elseif ($p.ExitCode -ne 0) {
        Get-Content $log -Tail 25 | Select-String 'Error|Exception|Servico candidato'
        throw "$fase falhou: $($p.ExitCode)"
    }
}
function Ler-Ponte {
    $estado = node "$PSScriptRoot\consultar-ponte.cjs" "$pasta\ponte\Foco.PonteFirefox.exe"
    if ($LASTEXITCODE) { throw 'Ponte sem resposta válida' }
    return $estado | ConvertFrom-Json
}
Conferir-Ausencia
Executar-Pacote '.\pacote\FocoInstalar.exe' 'instalar'
if ((Get-Service FocoServico).Status -ne 'Running' -or !(Test-Path $atalho) -or
    (Get-ItemProperty $chave).DisplayName -notlike 'Foco Bloqueador*') { throw 'Instalação incompleta' }
foreach ($item in 'app\Foco.App.exe','extensoes\chromium\manifest.json','extensoes\firefox\manifest.json','RECUPERACAO.md') {
    if (!(Test-Path "$pasta\$item")) { throw "Ausente: $item" }
}
if ((Invoke-FocoDev @{cmd='status'} -Candidato).status.ativa -ne $false) { throw 'Serviço não iniciou inativo' }
if ((Ler-Ponte).restanteMs -ne 0) { throw 'Ponte não iniciou inativa' }
foreach ($alvo in $pontes) {
    $tipo = if ($alvo -like '*Mozilla*') { 'firefox' } else { 'chromium' }
    if ((Get-Item $alvo).GetValue('') -ne "$pasta\ponte\$tipo.json") { throw 'Registro da ponte incorreto' }
}
$falhaEdge = $false
Testar-Edge antes
Registrar 'Instalação, cadastro, atalho, app, serviço, extensões empacotadas e ponte inativa'
& "$PSScriptRoot\..\print-teste.ps1" -Comando "Get-ItemProperty '$chave' | Format-List DisplayName,DisplayVersion; Get-Service FocoServico" -Saida "$provas\instalado.png"
Invoke-FocoDev @{cmd='iniciar-sessao';segundos=300} -Candidato | Out-Null
$estado = Ler-Ponte
if ($estado.restanteMs -lt 240000 -or $estado.dominios -notcontains 'instagram.com' -or
    [IO.File]::ReadAllText($hostsWindows) -notmatch '# FOCO-INICIO') { throw 'Sessão de produção não confirmada' }
Executar-Pacote "$pasta\unins000.exe" 'ativa'
if (!(Invoke-FocoDev @{cmd='status'} -Candidato).status.ativa) { throw 'Interrupção inesperada' }
Registrar 'Sessão de 5 minutos confirmada; ponte recebeu a lista; remoção recusada com código 5'
$fim = [datetime]::UtcNow.AddSeconds(320)
Testar-Edge durante
if (!(Invoke-FocoDev @{cmd='status'} -Candidato).status.ativa) { throw 'Medição fora da sessão' }
do {
    if ([datetime]::UtcNow -gt $fim) { throw 'Recuperação fora do prazo' }
    Start-Sleep -Seconds 1
    $s = (Invoke-FocoDev @{cmd='status'} -Candidato).status
} while ($s.ativa -or $s.dnsIncompleto -or (Get-FileHash $hostsWindows).Hash -ne $original -or
    (Get-ChildItem $dados -Filter '*manifesto*.json'))
if ((Ler-Ponte).restanteMs -ne 0) { throw 'Ponte não liberou' }
Registrar 'Sessão encerrada, hosts original e ponte inativa'
Testar-Edge depois
Executar-Pacote "$pasta\unins000.exe" 'remover'
Start-Sleep -Seconds 3
Conferir-Ausencia
Registrar 'Remoção confirmada sem cadastro, serviço, tarefa, firewall, atalho ou pastas do candidato'
if ($falhaEdge) { throw 'Prova do Edge ou PDF incompleta; consultar edge.log' }
& "$PSScriptRoot\..\print-teste.ps1" -Comando "Get-Content '$provas\etapas.log'" -Saida "$provas\depois.png"
