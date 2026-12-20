$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Exige runner descartável' }
. "$PSScriptRoot\..\pipe-dev.ps1"
$instalar = (Resolve-Path '.\pacote\FocoPessoal.exe').Path
$raiz = "$env:ProgramFiles\FocoBloqueador"
$remover = "$raiz\unins000.exe"
$ponte = "$raiz\local\Foco.PonteLocal.exe"
$dados = "$env:ProgramData\Foco"
$menu = [Environment]::GetFolderPath('CommonPrograms') + '\Foco pessoal'
function Registrar($texto) { $texto | Tee-Object 'provas-pessoal\etapas.log' -Append }
function Pacote($binario,$nome,$retorno='') {
    $log = "$env:RUNNER_TEMP\pessoal-$nome.log"
    $p = Start-Process $binario -ArgumentList "/VERYSILENT /NORESTART /SUPPRESSMSGBOXES /LOG=`"$log`"" -Wait -PassThru
    Registrar "$nome Inno=$($p.ExitCode)"
    $eventos = @(Select-String -LiteralPath $log -Pattern 'Foco pessoal (Verificar|Instalar|ConferirRemocao|Remover|Reverter|Espera) retorno -?\d+' -AllMatches | ForEach-Object { $_.Matches.Value })
    foreach ($evento in $eventos) { Registrar $evento }
    if ($retorno -eq 'Instalar retorno 10' -and ($p.ExitCode -ne 10 -or $eventos -notcontains 'Foco pessoal Reverter retorno 0')) { throw "Reversão não confirmada: $nome" }
    if (!$retorno) {
        if ($p.ExitCode -ne 0 -or $eventos[-1] -notmatch '(Instalar|Remover) retorno 0$') { throw "Falha: $nome" }
    } elseif ($retorno -eq 'anterior') {
        if (!$p.ExitCode -or $eventos.Count) { throw 'Atualização não foi recusada na entrada' }
    } elseif ($eventos -notcontains "Foco pessoal $retorno") { throw "Recusa não comprovada: $nome" }
}
function Ausencia {
    Start-Sleep -Seconds 2
    foreach ($alvo in $raiz,$dados,"$env:ProgramData\FocoCompartilhado",$menu,
        'HKCU:\Software\Google\Chrome\NativeMessagingHosts\foco.local.chrome',
        'HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\foco.local.edge') {
        if (Test-Path -LiteralPath $alvo) { throw 'Arquivo, pasta ou ponte residual' }
    }
    & "$PSScriptRoot\..\conferir-producao.ps1" -SoConferir -Referencia "$env:RUNNER_TEMP\pessoal.json"
    if ($LASTEXITCODE) { throw 'Referência divergente ou inconclusiva' }
}
function Ponte($acao,$n,$codigo) {
    & $ponte $acao $n --silencioso
    if ($LASTEXITCODE -ne $codigo) { throw "Ponte $n $acao" }
}
function Estado { (Invoke-FocoDev @{cmd='status'} -Candidato).status }
$meta = Get-Content 'provas-pessoal\pacote.json' -Raw | ConvertFrom-Json
if ($meta.sha256 -ne (Get-FileHash $instalar).Hash -or $meta.commit -cne $env:GITHUB_SHA) { throw 'Pacote divergente' }
$hostsReal = "$env:SystemRoot\System32\drivers\etc\hosts"
$original = (Get-FileHash $hostsReal).Hash
$exe = "$raiz\servico\Foco.Servico.exe"
Ausencia
foreach ($etapa in 'Dados','Comum','Identidade','Servico','Recuperacao','Inicio','Resposta') {
    $env:FOCO_TESTE_FALHA = $etapa
    try { Pacote $instalar $etapa 'Instalar retorno 10' } finally { Remove-Item Env:FOCO_TESTE_FALHA }
    Ausencia
    Registrar "Reversão confirmada: $etapa"
}
Pacote $instalar instalar
$app = Start-Process "$raiz\app\Foco.App.exe" -PassThru
if (!$app.WaitForInputIdle(20000)) { throw 'Aplicativo sem resposta' }
Pacote $remover aplicativo 'ConferirRemocao retorno 7'
$app.Refresh()
if (!$app.CloseMainWindow() -or !$app.WaitForExit(15000)) { throw 'Aplicativo não encerrou normalmente' }
if ((Estado).ativa -ne $false -or !(Test-Path "$menu\Conectar Chrome.lnk") -or !(Test-Path "$menu\Desconectar Edge.lnk")) { throw 'Instalação incompleta' }
foreach ($n in 'chrome','edge') {
    Ponte --conferir $n 1
    Ponte --registrar $n 0
    Ponte --conferir $n 0
}
Pacote $remover vinculada 'ConferirRemocao retorno 6'
foreach ($n in 'chrome','edge') { Ponte --retirar $n 0; Ponte --conferir $n 1 }
Invoke-FocoDev @{cmd='adicionar-a-lista';tipo='Dominio';valor='teste.example.org'} -Candidato | Out-Null
$hash = (Get-FileHash "$dados\lista.json").Hash
$idAntes = (Get-CimInstance Win32_Service -Filter "Name='FocoServico'").ProcessId
Pacote $instalar atualizar anterior
if ($hash -ne (Get-FileHash "$dados\lista.json").Hash -or $idAntes -ne (Get-CimInstance Win32_Service -Filter "Name='FocoServico'").ProcessId) { throw 'Instalação anterior alterada' }
$lista = Invoke-FocoDev @{cmd='atualizar-listas'} -Candidato
if ($lista.dominios -le 0 -or !(Test-Path "$dados\listas-externas\stevenblack-porn.hosts")) { throw 'Download ausente' }
Registrar "Lista externa: $($lista.dominios) domínios"
Invoke-FocoDev @{cmd='iniciar-sessao';segundos=300} -Candidato | Out-Null
$antes = Estado
if (!$antes.ativa -or $antes.dnsIncompleto) { throw 'Sessão não confirmada' }
Pacote $remover ativa 'ConferirRemocao retorno 5'
$apos = Estado
if (!$apos.ativa -or $apos.fimUtc -ne $antes.fimUtc -or !(Test-Path $remover)) { throw 'Sessão ou instalação interrompida' }
if (!(Test-Path "$menu\Recuperar conexão e bloqueios.lnk")) { throw 'Assistente ausente' }
$tempoW08 = [Diagnostics.Stopwatch]::StartNew()
do {
    & schtasks.exe /Query /TN FocoVigia 2>$null | Out-Null
    $vigiaOk = $LASTEXITCODE -eq 0
    $safeBootOk = Test-Path -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocoServico'
    if ($vigiaOk -and $safeBootOk) { break }
    if ($tempoW08.Elapsed.TotalSeconds -gt 20) { throw "W08 não ativado em produção (vigia=$vigiaOk safeBoot=$safeBootOk)" }
    Start-Sleep -Milliseconds 500
} while ($true)
foreach ($cmdSc in @('stop FocoServico', 'delete FocoServico', 'sdset FocoServico D:(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)')) {
    & sc.exe $cmdSc.Split(' ') | Out-Null
    if ($LASTEXITCODE -ne 5) { throw "W08: sc $cmdSc deveria retornar 5 (retornou $LASTEXITCODE)" }
}
$hostsNegado = $false
try { Add-Content -LiteralPath $hostsReal -Value '# burla' -ErrorAction Stop } catch { $hostsNegado = $true }
if (!$hostsNegado) { throw 'W08: Add-Content no hosts deveria falhar durante sessão ativa' }
Registrar 'W08 confirmado em produção: FocoVigia, SafeBoot, SDDL (sc stop/delete/sdset=5) e ACL do hosts'
$limite = [Diagnostics.Stopwatch]::StartNew()
foreach ($n in 1..3) {
    $s = Estado
    if (!$s.ativa -or $s.dnsIncompleto -or $s.restanteSegundos -lt 45) { throw 'Sem controle ativo' }
    $svc = Get-CimInstance Win32_Service -Filter "Name='FocoServico'"
    $processo = Get-Process -Id $svc.ProcessId
    if ($processo.Path -ne $exe -or $svc.StartName -ne 'LocalSystem' -or !(Test-Path "$dados\dns-manifesto.json")) { throw 'Identidade ou manifesto divergente' }
    $tempo = [Diagnostics.Stopwatch]::StartNew()
    $processo.Kill()
    if ($n -lt 3) {
        do {
            Start-Sleep -Milliseconds 250
            if ($tempo.Elapsed.TotalSeconds -gt 30) { throw 'Sem reinício automático' }
        } until ((Get-Service FocoServico).Status -eq 'Running' -and (Get-CimInstance Win32_Service -Filter "Name='FocoServico'").ProcessId -ne $svc.ProcessId)
        $novo = Estado
        if (!$novo.ativa -or $novo.fimUtc -ne $antes.fimUtc -or $novo.dnsIncompleto) { throw 'Retomada incompleta' }
        Registrar "Reinício $n em $($tempo.ElapsedMilliseconds) ms"
        Start-Sleep -Seconds 10
    }
}
$recolocadoPeloVigia = $false
do {
    $estadoSvc = (Get-Service FocoServico).Status
    $pidAtual = (Get-CimInstance Win32_Service -Filter "Name='FocoServico'").ProcessId
    if ($estadoSvc -eq 'Running' -and $pidAtual -ne $svc.ProcessId) {
        $recolocadoPeloVigia = $true
        break
    }
    if (!(Get-ChildItem $dados -Filter 'dns-manifesto*.json') -and $estadoSvc -eq 'Stopped') { break }
    Start-Sleep -Milliseconds 200
    if ($tempo.Elapsed.TotalSeconds -gt 25) { throw 'DNS pendente após terceira queda' }
} while ($true)
if (!$recolocadoPeloVigia) {
    Registrar "Manifesto devolvido em $($tempo.ElapsedMilliseconds) ms"
    if ((Get-Service FocoServico).Status -eq 'Stopped' -and (Get-NetFirewallRule | Where-Object Group -eq FocoBloqueador)) { throw 'Firewall residual' }
}
if (!(Resolve-DnsName drive.google.com -DnsOnly -Type A | Where-Object IPAddress)) { throw 'Falha de resolução' }
Registrar "DNS útil em $($tempo.ElapsedMilliseconds) ms"
& $exe --recuperar
if ($LASTEXITCODE -ne 2) { throw 'Reparo deveria recusar sessão ativa' }
$tempoVigia = [Diagnostics.Stopwatch]::StartNew()
do {
    $svcAtual = Get-Service FocoServico
    $pidAtual = (Get-CimInstance Win32_Service -Filter "Name='FocoServico'").ProcessId
    if ($svcAtual.Status -eq 'Running' -and $pidAtual -ne $svc.ProcessId) {
        try {
            $sVigia = Estado
            if ($sVigia.ativa -and !$sVigia.dnsIncompleto) { break }
        } catch { }
    }
    if ($tempoVigia.Elapsed.TotalSeconds -gt 90) { throw 'FocoVigia não recolocou FocoServico durante sessão ativa' }
    Start-Sleep -Seconds 1
} while ($true)
Registrar "FocoVigia recolocou FocoServico em $($tempoVigia.ElapsedMilliseconds) ms"
& $exe --recuperar
if ($LASTEXITCODE -ne 2) { throw 'Reparo deveria recusar sessão ativa com serviço em execução' }
do {
    if ($limite.Elapsed.TotalSeconds -gt 345) { throw 'Expiração não confirmada' }
    Start-Sleep -Seconds 2
    try { $s = Estado } catch { $s = $null }
} while (!$s -or $s.ativa -or $s.pendencias -or $s.dnsIncompleto)
$tempoLimpeza = [Diagnostics.Stopwatch]::StartNew()
do {
    & schtasks.exe /Query /TN FocoVigia 2>$null | Out-Null
    $vigiaAusente = $LASTEXITCODE -ne 0
    $safeBootAusente = !(Test-Path -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocoServico')
    $manAusente = !(Get-ChildItem $dados -Filter 'endurecimento-manifesto*.json')
    $hostsLimpo = (Get-FileHash $hostsReal).Hash -eq $original
    if ($vigiaAusente -and $safeBootAusente -and $manAusente -and $hostsLimpo) { break }
    if ($tempoLimpeza.Elapsed.TotalSeconds -gt 20) { throw "Resíduo W08 após sessão (vigiaAusente=$vigiaAusente safeBootAusente=$safeBootAusente manAusente=$manAusente hostsLimpo=$hostsLimpo)" }
    Start-Sleep -Milliseconds 500
} while ($true)
Registrar 'R4 confirmada após expiração: FocoVigia, SafeBoot, manifesto de endurecimento e hosts limpos'
Pacote $remover remover
Ausencia
Pacote $instalar reinstalar
if ((Estado).ativa -ne $false -or (Test-Path "$dados\lista.json") -or (Test-Path "$dados\listas-externas\stevenblack-porn.hosts")) { throw 'Dados residuais' }
Pacote $remover remover2
Ausencia
Registrar 'Ciclo de produção, reinstalação e segunda remoção confirmados.'
