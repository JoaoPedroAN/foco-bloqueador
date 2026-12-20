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
function Testar-Queda {
    $anterior = (Invoke-FocoDev @{cmd='status'} -Candidato).status
    if (!$anterior.ativa -or $anterior.dnsIncompleto) { throw 'Sem filtro ativo antes da queda' }
    $servico = Get-CimInstance Win32_Service -Filter "Name='FocoServico'"
    $processo = Get-Process -Id $servico.ProcessId
    if ($processo.Path -ne "$pasta\servico\Foco.Servico.exe") { throw 'Identidade divergente' }
    $tempo = [Diagnostics.Stopwatch]::StartNew()
    $processo.Kill()
    do {
        Start-Sleep -Milliseconds 100
        $novo = Get-CimInstance Win32_Service -Filter "Name='FocoServico'"
    } until (($novo.State -eq 'Running' -and $novo.ProcessId -ne $processo.Id) -or $tempo.ElapsedMilliseconds -gt 5000)
    Registrar "Reinicio SCM em $($tempo.ElapsedMilliseconds) ms"
    if ($tempo.ElapsedMilliseconds -gt 5000) { throw 'Servico nao voltou em 5s' }
    $apos = (Invoke-FocoDev @{cmd='status'} -Candidato).status
    if (!$apos.ativa -or $apos.fimUtc -ne $anterior.fimUtc -or $apos.dnsIncompleto) { throw 'Prazo ou filtro divergente' }
    if (!(Resolve-DnsName drive.google.com -Type A -DnsOnly | Where-Object IPAddress)) { throw 'DNS sem resposta util' }
    Registrar "DNS e sessao confirmados em $($tempo.ElapsedMilliseconds) ms"
}
Conferir-Ausencia
Registrar "Commit $env:GITHUB_SHA SHA256 $((Get-FileHash '.\pacote\FocoInstalar.exe').Hash)"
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
Invoke-FocoDev @{cmd='adicionar-a-lista';tipo='Dominio';valor='teste.example.org'} -Candidato | Out-Null
if (!(Test-Path "$dados\lista.json")) { throw 'Lista nao persistida' }
$listaExterna = Invoke-FocoDev @{cmd='atualizar-listas'} -Candidato
if ($listaExterna.dominios -le 0 -or !(Test-Path "$dados\listas-externas\stevenblack-porn.hosts")) { throw 'Lista externa ausente' }
Registrar "Lista externa conferida com $($listaExterna.dominios) dominios"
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
Testar-Queda
Testar-Edge durante
if (!(Invoke-FocoDev @{cmd='status'} -Candidato).status.ativa) { throw 'Medição fora da sessão' }
do {
    if (!$segunda -and $s -and $s.restanteSegundos -lt 95 -and $s.ativa) {
        $segunda = $true
        Testar-Queda
    }
    if ($segunda -and !$terceira -and $s.restanteSegundos -lt 60 -and $s.ativa) {
        $terceira = $true
        $svc = Get-CimInstance Win32_Service -Filter "Name='FocoServico'"
        $processo = Get-Process -Id $svc.ProcessId
        if ($processo.Path -ne "$pasta\servico\Foco.Servico.exe") { throw 'Identidade divergente' }
        if (!(Test-Path "$dados\dns-manifesto.json")) { throw 'Sem manifesto antes da terceira queda' }
        $processo.Kill()
        $tempo = [Diagnostics.Stopwatch]::StartNew()
        do {
            Start-Sleep -Milliseconds 300
            if ($tempo.Elapsed.TotalSeconds -gt 25) { throw 'Recuperacao independente expirou' }
        } while ((Get-ChildItem $dados -Filter 'dns-manifesto*.json') -or (Get-Service FocoServico).Status -ne 'Stopped')
        if (Get-NetFirewallRule | Where-Object Group -eq FocoBloqueador) { throw 'Firewall residual' }
        if (!(Resolve-DnsName drive.google.com -DnsOnly -Type A | Where-Object IPAddress)) { throw 'Sem DNS independente' }
        if ([IO.File]::ReadAllText($hostsWindows) -notmatch '# FOCO-INICIO') { throw 'Hosts liberado antes do fim' }
        Registrar "Rede devolvida com servico parado em $($tempo.ElapsedMilliseconds) ms"
        Start-Service FocoServico
        $reinicio = (Invoke-FocoDev @{cmd='status'} -Candidato).status
        if (!$reinicio.ativa -or $reinicio.fimUtc -ne $s.fimUtc) { throw 'Prazo alterado na terceira queda' }
    }
    if ([datetime]::UtcNow -gt $fim) { throw 'Recuperação fora do prazo' }
    Start-Sleep -Seconds 1
    $s = (Invoke-FocoDev @{cmd='status'} -Candidato).status
} while ($s.ativa -or $s.dnsIncompleto -or (Get-FileHash $hostsWindows).Hash -ne $original -or
    (Get-ChildItem $dados -Filter '*manifesto*.json'))
if (!$terceira) { throw 'Terceira queda nao exercitada' }
if ((Ler-Ponte).restanteMs -ne 0) { throw 'Ponte não liberou' }
Registrar 'Sessão encerrada, hosts original e ponte inativa'
Testar-Edge depois
Executar-Pacote "$pasta\unins000.exe" 'remover'
Start-Sleep -Seconds 3
Conferir-Ausencia
Registrar 'Remoção confirmada sem cadastro, serviço, tarefa, firewall, atalho ou pastas do candidato'
Executar-Pacote '.\pacote\FocoInstalar.exe' 'reinstalar'
if ((Invoke-FocoDev @{cmd='status'} -Candidato).status.ativa) { throw 'Estado residual' }
Executar-Pacote "$pasta\unins000.exe" 'remover-novamente'
Start-Sleep -Seconds 3
Conferir-Ausencia
Registrar 'Reinstalacao e segunda remocao confirmadas'
if ($falhaEdge) { throw 'Prova do Edge ou PDF incompleta; consultar edge.log' }
& "$PSScriptRoot\..\print-teste.ps1" -Comando "Get-Content '$provas\etapas.log'" -Saida "$provas\depois.png"
