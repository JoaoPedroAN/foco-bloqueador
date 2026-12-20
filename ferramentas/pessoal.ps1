# Auxiliar interno do Inno, Windows PowerShell x64. Não recebe caminhos nem comandos externos.
param([Parameter(Mandatory)][ValidateSet('Verificar','Instalar','ConferirRemocao','Remover')][string]$Acao)
$ErrorActionPreference = 'Stop'
trap {
    $linha = $_.InvocationInfo.ScriptLineNumber
    [Console]::Error.WriteLine("Etapa=$Acao linha=$linha tipo=$($_.Exception.GetType().Name)")
    exit (1000 + $linha)
}
$runner = $env:GITHUB_ACTIONS -eq 'true' -and $env:RUNNER_ENVIRONMENT -eq 'github-hosted'
$usuario = [Security.Principal.WindowsIdentity]::GetCurrent()
if (![Environment]::Is64BitProcess -or
    !([Security.Principal.WindowsPrincipal]::new($usuario)).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { exit 2 }
$raiz = [Environment]::GetFolderPath('ProgramFiles') + '\FocoBloqueador'
$base = [Environment]::GetFolderPath('CommonApplicationData')
$dados = "$base\Foco"
$comum = "$base\FocoCompartilhado"
$menu = [Environment]::GetFolderPath('CommonPrograms') + '\Foco pessoal'
$exe = "$raiz\servico\Foco.Servico.exe"
$ponte = "$raiz\local\Foco.PonteLocal.exe"
$arquivoHosts = [Environment]::SystemDirectory + '\drivers\etc\hosts'
$sc = [Environment]::SystemDirectory + '\sc.exe'
$cadastro = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueador_is1'
if ($Acao -ne 'Verificar' -and $PSScriptRoot -ne $raiz) { exit 2 }
. "$PSScriptRoot\pessoal.lib.ps1"

function Assert-Ambiente {
    $os = Get-CimInstance Win32_OperatingSystem
    if ((!$runner -and ($os.ProductType -ne 1 -or [int]$os.BuildNumber -lt 22000)) -or
        (Get-CimInstance Win32_Processor | Where-Object Architecture -ne 9)) { throw 'Windows 11 x64 necessário' }
    foreach ($alvo in $base,([Environment]::GetFolderPath('ProgramFiles')),$arquivoHosts) {
        if ((Get-Item -LiteralPath $alvo -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Caminho redirecionado' }
    }
    foreach ($alvo in $dados,$comum,"$base\FocoDev",'HKLM:\SYSTEM\CurrentControlSet\Services\FocoServico',
        'HKLM:\SYSTEM\CurrentControlSet\Services\FocoServicoDev','HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocoServico') {
        if (Test-Path -LiteralPath $alvo) { throw 'Instalação ou resíduo' }
    }
    foreach ($n in 'Google\Chrome','Microsoft\Edge','Mozilla') {
        foreach ($prefixo in 'HKCU:\Software','HKLM:\Software','HKLM:\Software\WOW6432Node') {
            foreach ($hostNome in 'foco.piloto','foco.local.chrome','foco.local.edge') {
                if (Test-Path -LiteralPath "$prefixo\$n\NativeMessagingHosts\$hostNome") { throw 'Ponte existente' }
            }
        }
    }
    if ((Get-ScheduledTask | Where-Object TaskName -in 'FocoVigia','FocoVigiaDev') -or
        (Get-NetFirewallRule | Where-Object Group -in 'FocoBloqueador','FocoBloqueadorDev')) { throw 'Regras ou tarefas existentes' }
    if (!(Test-FocoHosts $arquivoHosts)) { throw 'hosts incompatível' }
    $rede = [Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties()
    $pontos = @($rede.GetActiveTcpListeners()) + @($rede.GetActiveUdpListeners())
    $portas = @($pontos | Where-Object { Test-FocoConflitoDns $_ } | ForEach-Object Port)
    if ($runner) {
        $total = @($pontos | Where-Object Port -eq 53).Count
        Write-Output "Porta DNS: ouvintes=$total conflitos=$($portas.Count)"
    }
    $rotas = @(Get-NetRoute | Where-Object DestinationPrefix -in '0.0.0.0/0','::/0')
    $dns = @(Get-DnsClientServerAddress | ForEach-Object { $_.ServerAddresses } | Where-Object { $_ })
    $ips = @(Get-NetIPAddress | ForEach-Object IPAddress)
    if (!$ips.Count) { throw 'Sem endereço local' }
    if (!$rotas.Count) { throw 'Sem rota padrão' }
    if (!$dns.Count) { throw 'Sem servidores' }
    if ($portas -contains 53) { throw 'Porta DNS já em uso' }
    # A lista não mostra reservas. Provar os quatro binds exclusivos sem responder consultas.
    $testes = [Collections.Generic.List[Net.Sockets.Socket]]::new()
    try {
        foreach ($ip in [Net.IPAddress]::Loopback,[Net.IPAddress]::IPv6Loopback) {
            foreach ($tipo in 'Tcp','Udp') {
                $modo = if ($tipo -eq 'Tcp') { 'Stream' } else { 'Dgram' }
                $socket = [Net.Sockets.Socket]::new($ip.AddressFamily,$modo,$tipo)
                $testes.Add($socket)
                $socket.ExclusiveAddressUse = $true
                $socket.Bind([Net.IPEndPoint]::new($ip,53))
            }
        }
    } finally { foreach ($socket in $testes) { $socket.Dispose() } }
    if (!(Test-FocoRede $dns $portas $ips ($rotas.Count -gt 0))) { throw 'DNS incompatível' }
}

function Get-ServicoProprio {
    $s = Get-CimInstance Win32_Service -Filter "Name='FocoServico'"
    if (!$s -or $s.PathName -ne ('"' + $exe + '"') -or $s.StartName -ne 'LocalSystem') { throw 'Identidade divergente' }
    return $s
}
function Assert-Livre {
    $canal = [IO.Pipes.NamedPipeClientStream]::new('.', 'foco-servico','InOut','Asynchronous','Identification')
    try {
        $canal.Connect(10000)
        $servidor = [FocoPessoal]::Servidor($canal.SafePipeHandle.DangerousGetHandle())
        if (!$servidor -or $servidor -ne (Get-ServicoProprio).ProcessId -or (Get-Process -Id $servidor).Path -ne $exe) { throw 'Canal divergente' }
        $pedido = [Text.Encoding]::ASCII.GetBytes('{"cmd":"status"}' + [char]10)
        $canal.Write($pedido,0,$pedido.Length)
        $leitura = [IO.StreamReader]::new($canal).ReadLineAsync()
        if (!$leitura.Wait(15000)) { throw 'Sem resposta' }
        $r = $leitura.Result | ConvertFrom-Json
        if ($r.ok -isnot [bool] -or !$r.ok -or !(Test-FocoLivre $r.status)) { throw 'Não liberado' }
    } finally { $canal.Dispose() }
}
function Confirmar-Dados([bool]$Reversao) {
    Assert-FocoAcl $dados
    Assert-FocoAcl $comum
    if (!(Test-FocoDados $dados $comum -Reversao:$Reversao) -or !(Test-FocoHosts $arquivoHosts)) { throw 'Resíduos ou alteração' }
    Assert-FocoAcl "$dados\dono.txt"
    if ([IO.File]::ReadAllText("$dados\dono.txt") -ne ($usuario.User.Value + ':' + (Get-FileHash $exe).Hash)) { throw 'Conta ou binário divergente' }
    if ((Get-NetFirewallRule | Where-Object Group -eq FocoBloqueador) -or
        (Get-ScheduledTask | Where-Object TaskName -eq FocoVigia)) { throw 'Recuperação pendente' }
    $resumo = Get-FocoEstadoParada $dados $arquivoHosts
    if (!$resumo) { throw 'Estado inconclusivo' }
    return $resumo
}
function Remover-Servico([bool]$Reversao) {
    $s = Get-ServicoProprio
    $antes = Confirmar-Dados $Reversao
    if ($s.State -eq 'Running') {
        Assert-Livre
        Stop-Service -Name FocoServico
    } elseif (!$Reversao -or $s.State -ne 'Stopped') { throw 'Serviço indisponível' }
    try {
        if ((Get-ServicoProprio).State -ne 'Stopped' -or (Confirmar-Dados $Reversao) -ne $antes) { throw 'Estado alterado' }
        & $sc delete FocoServico | Out-Null
        if ($LASTEXITCODE) { throw 'Exclusão recusada' }
    } catch {
        if ($s.State -eq 'Running' -and (Get-ServicoProprio).State -eq 'Stopped') { Start-Service FocoServico }
        throw
    }
    for ($i=0; $i -lt 60; $i++) {
        & $sc query FocoServico | Out-Null
        if ($LASTEXITCODE -eq 1060) { return }
        Start-Sleep -Milliseconds 250
    }
    throw 'Exclusão não confirmada'
}
function Remover-Dados($Pastas,[bool]$Reversao) {
    foreach ($pasta in $Pastas) {
        Assert-FocoAcl $pasta
        $nomes = if ($pasta -eq $comum) { 'dns-coordenacao.json.lock','hosts-acl-coordenacao.json.lock' }
        else { Get-FocoArquivos -Reversao:$Reversao }
        foreach ($nome in $nomes) { [IO.File]::Delete("$pasta\$nome") }
        [IO.Directory]::Delete($pasta)
    }
}

if ($Acao -eq 'Verificar') {
    foreach ($alvo in $raiz,$cadastro,$menu,([Environment]::GetFolderPath('CommonPrograms')+'\Foco Bloqueador.lnk')) {
        if (Test-Path -LiteralPath $alvo) { exit 3 }
    }
    Assert-Ambiente
    exit 0
}
. "$raiz\recuperacao.lib.ps1"
Import-FocoNativo
if ($Acao -in 'ConferirRemocao','Remover') {
    try { Assert-Livre } catch { exit 5 }
    foreach ($n in 'chrome','edge') {
        & $ponte --conferir $n --silencioso | Out-Null
        if ($LASTEXITCODE -ne 1) { exit 6 }
    }
    if (Get-Process -Name 'Foco.App','Foco.PonteLocal' -ErrorAction SilentlyContinue) { exit 7 }
    if ($Acao -eq 'ConferirRemocao') {
        Confirmar-Dados $false | Out-Null
        exit 0
    }
    Remover-Servico $false
    if (!(Test-FocoDados $dados $comum)) { exit 8 }
    if (Test-Path -LiteralPath "$dados\listas-externas") {
        [IO.File]::Delete("$dados\listas-externas\stevenblack-porn.hosts")
        [IO.Directory]::Delete("$dados\listas-externas")
    }
    Remover-Dados @($comum,$dados) $false
    exit 0
}
try { Assert-Ambiente } catch { exit 4 }
foreach ($n in 'chrome','edge') {
    & $ponte --validar $n --silencioso | Out-Null
    if ($LASTEXITCODE) { exit 4 }
}
$codigo = Invoke-FocoTransacao {
    param($etapa)
    if ($runner -and $env:FOCO_TESTE_FALHA -eq $etapa) { throw 'Falha injetada no runner' }
    switch ($etapa) {
        Dados { [FocoPessoal]::CriarPasta($dados) }
        Comum { [FocoPessoal]::CriarPasta($comum) }
        Identidade {
            Assert-FocoAcl $dados
            Assert-FocoAcl $comum
            [IO.File]::WriteAllText("$dados\dono.txt",($usuario.User.Value + ':' + (Get-FileHash $exe).Hash))
        }
        Servico {
            $svc = New-Service -Name FocoServico -DisplayName 'Foco Bloqueador' -BinaryPathName ('"'+$exe+'"') -StartupType Automatic
            $svc.Dispose()
        }
        Recuperacao {
            $reparo = '\"' + $exe + '\" --recuperar-rede'
            & $sc failure FocoServico reset= 3600 actions= restart/1000/restart/1000/run/0 command= $reparo
            if ($LASTEXITCODE) { throw 'Configuração recusada' }
            & $sc failureflag FocoServico 1
            if ($LASTEXITCODE) { throw 'Configuração incompleta' }
            Assert-FocoSCM $exe
        }
        Inicio { Start-Service FocoServico }
        Resposta { Assert-Livre }
    }
} {
    param($feito)
    if ($feito.Contains('Servico')) { Remover-Servico $true }
    if ($feito.Contains('Comum')) {
        if (!(Test-FocoDados $dados $comum -Reversao)) { throw 'Preservar dados' }
        Remover-Dados @($comum,$dados) $true
    } elseif ($feito.Contains('Dados')) { [IO.Directory]::Delete($dados) }
}
exit $codigo
