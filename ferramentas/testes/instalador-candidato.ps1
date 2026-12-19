$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Exige runner descartável' }
. "$PSScriptRoot\..\pipe-dev.ps1"
$pasta = Join-Path $env:ProgramFiles FocoBloqueador
$dados = Join-Path $env:ProgramData Foco
$comum = Join-Path $env:ProgramData FocoCompartilhado
$atalho = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'Foco Bloqueador.lnk'
$chave = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueador_is1'
$hostsWindows = "$env:SystemRoot\System32\drivers\etc\hosts"
$original = (Get-FileHash $hostsWindows).Hash
$provas = New-Item -ItemType Directory 'provas-w10'
function Registrar($etapa) { $etapa | Tee-Object "$provas\etapas.log" -Append }
function Conferir-Ausencia {
    foreach ($alvo in $pasta,$dados,$comum,$atalho,$chave,'HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocoServico') {
        if (Test-Path -LiteralPath $alvo) { throw "Item inesperado: $alvo" }
    }
    if (Get-Service FocoServico -ErrorAction SilentlyContinue) { throw 'Serviço presente' }
    if (Get-ScheduledTask | Where-Object TaskName -eq FocoVigia) { throw 'Tarefa presente' }
    if (Get-NetFirewallRule | Where-Object Group -eq FocoBloqueador) { throw 'Firewall pendente' }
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
    $p = New-Object Diagnostics.Process
    $p.StartInfo.FileName = "$pasta\ponte\Foco.PonteFirefox.exe"
    $p.StartInfo.Arguments = 'piloto@foco.invalid'
    $p.StartInfo.UseShellExecute = $false
    $p.StartInfo.RedirectStandardInput = $true
    $p.StartInfo.RedirectStandardOutput = $true
    try {
        [void]$p.Start()
        $pedido = [Text.Encoding]::UTF8.GetBytes('"estado"')
        $entrada = [IO.BinaryWriter]::new($p.StandardInput.BaseStream)
        $entrada.Write([int]$pedido.Length)
        $entrada.Write($pedido)
        $entrada.Flush()
        $p.StandardInput.Close()
        $saida = [IO.BinaryReader]::new($p.StandardOutput.BaseStream)
        $tamanho = $saida.ReadInt32()
        if ($tamanho -lt 1 -or $tamanho -gt 1MB) { throw 'Resposta inválida' }
        $estado = [Text.Encoding]::UTF8.GetString($saida.ReadBytes($tamanho)) | ConvertFrom-Json
        if (!$p.WaitForExit(5000) -or $p.ExitCode -ne 0) { throw 'Ponte não terminou normalmente' }
        return $estado
    } finally { $p.Dispose() }
}
Conferir-Ausencia
Executar-Pacote '.\pacote\FocoInstalar.exe' 'instalar'
if ((Get-Service FocoServico).Status -ne 'Running' -or !(Test-Path $atalho) -or
    (Get-ItemProperty $chave).DisplayName -notlike 'Foco Bloqueador*') { throw 'Instalação incompleta' }
foreach ($item in 'app\Foco.App.exe','extensoes\chromium\manifest.json','extensoes\firefox\manifest.json','RECUPERACAO.md') {
    if (!(Test-Path "$pasta\$item")) { throw "Ausente: $item" }
}
if ((Ler-Ponte).restanteMs -ne 0) { throw 'Ponte não iniciou inativa' }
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
do {
    if ([datetime]::UtcNow -gt $fim) { throw 'Recuperação fora do prazo' }
    Start-Sleep -Seconds 1
    $s = (Invoke-FocoDev @{cmd='status'} -Candidato).status
} while ($s.ativa -or $s.dnsIncompleto -or (Get-FileHash $hostsWindows).Hash -ne $original -or
    (Get-ChildItem $dados -Filter '*manifesto*.json'))
if ((Ler-Ponte).restanteMs -ne 0) { throw 'Ponte não liberou' }
Registrar 'Sessão encerrada, hosts original e ponte inativa'
Executar-Pacote "$pasta\unins000.exe" 'remover'
Start-Sleep -Seconds 3
Conferir-Ausencia
Registrar 'Remoção confirmada sem cadastro, serviço, tarefa, firewall, atalho ou pastas do candidato'
& "$PSScriptRoot\..\print-teste.ps1" -Comando "Get-Content '$provas\etapas.log'" -Saida "$provas\depois.png"
