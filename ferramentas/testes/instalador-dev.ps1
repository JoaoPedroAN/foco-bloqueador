$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or $env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Runner descartável obrigatório' }
. "$PSScriptRoot\..\pipe-dev.ps1"
$dados = Join-Path $env:ProgramData FocoDev
$destino = Join-Path $env:ProgramFiles FocoBloqueadorDev
$chave = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueadorDev_is1'
$hostsDev = "$env:SystemRoot\System32\drivers\etc\hosts"
$hash = (Get-FileHash -LiteralPath $hostsDev).Hash
$provas = Join-Path $PWD provas-w10
New-Item -ItemType Directory -Force -Path $provas | Out-Null
function Confirmar-Estado([scriptblock]$Condicao,[int]$Limite=45) {
    $fim = [datetime]::UtcNow.AddSeconds($Limite)
    do {
        if (& $Condicao) { return }
        Start-Sleep -Seconds 1
    } while ([datetime]::UtcNow -lt $fim)
    throw "Tempo esgotado na linha $($MyInvocation.ScriptLineNumber)"
}
function Registrar-Etapa([string]$Texto) {
    $Texto | Tee-Object -FilePath "$provas\etapas.log" -Append
}
function Testar-Recusa([string]$Etapa) {
    $r = Invoke-FocoDev @{cmd='status'}
    if (!$r.status.ativa -or ($r.status.soAgenda -ne ($Etapa -eq 'agenda'))) { throw "Estado incorreto em $Etapa" }
    $p = Start-Process -WindowStyle Hidden -FilePath "$destino\unins000.exe" -ArgumentList "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /LOG=$env:RUNNER_TEMP\$Etapa.log" -PassThru -Wait
    if (!(Test-Path $chave) -or !(Test-Path "$destino\app\Foco.App.exe") -or !(Invoke-FocoDev @{cmd='status'}).status.ativa) { throw "Remoção indevida em $Etapa" }
    if (!(Select-String -Path "$env:RUNNER_TEMP\$Etapa.log" -Pattern 'Servico DEV retorno 5\b' -Quiet)) { throw "Recusa sem prova em $Etapa" }
    Registrar-Etapa "Desinstalador_RecusaDuranteSessao $Etapa confirmado pelo status, código 5 e serviço ativo"
}
function Definir-Hora([string]$horaDev) {
    [IO.File]::WriteAllText("$dados\hora-agenda-dev.txt","2026-12-$horaDev+00:00")
}
$compartilhado = Join-Path $env:ProgramData FocoCompartilhado
if ((Test-Path $compartilhado) -or (Test-Path $dados) -or (Test-Path $chave) -or (Test-Path $destino)) { throw 'Ambiente ocupado' }
$p = Start-Process -WindowStyle Hidden -FilePath '.\pacote-dev\FocoInstalar.exe' -ArgumentList '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES' -Wait -PassThru
if ($p.ExitCode -ne 0 -or (Get-ItemProperty $chave).DisplayName -notlike 'Foco Bloqueador DEV*') { throw "Instalação falhou $($p.ExitCode)" }
Confirmar-Estado { (Get-Service FocoServicoDev).Status -eq 'Running' }
Registrar-Etapa 'Instalação confirmada no cadastro de aplicativos e no SCM'
# Simula uma mudança entre a última leitura e a parada, somente na cópia do ensaio.
$copia = Join-Path $env:RUNNER_TEMP 'ensaio-parada'
New-Item -ItemType Directory $copia | Out-Null
Copy-Item "$destino\*.ps1" $copia
$script = Join-Path $copia 'instalar-servico.ps1'
$original = [IO.File]::ReadAllText($script)
$marca = 'Registrar-EtapaRemocao aguardar'
if (!$original.Contains($marca)) { throw 'Fase de parada ausente' }
[IO.File]::WriteAllText($script, $original.Replace($marca, $marca + "`n" + '  [IO.File]::WriteAllText("$PastaDados\hora-agenda-dev.txt","2026-12-20T21:59:00+00:00")'))
& powershell.exe -NoProfile -ExecutionPolicy Bypass -File $script -Nome FocoServicoDev -Exe "$destino\servico\Foco.Servico.exe" -Desinstalar
if ($LASTEXITCODE -ne 10) { throw 'Mudança durante a parada não foi tratada' }
Confirmar-Estado { (Get-Service FocoServicoDev).Status -eq 'Running' }
Registrar-Etapa 'Mudança durante a parada: código 10 e serviço novamente disponível'
& "$PSScriptRoot\..\print-teste.ps1" -Comando "Get-ItemProperty '$chave' | Format-List DisplayName,DisplayVersion; Get-Service FocoServicoDev" -Saida "$provas\instalado.png"
$atalho = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'Foco Bloqueador DEV.lnk'
if (!(Test-Path $atalho)) { throw 'Atalho ausente' }
Start-Process -WindowStyle Hidden -FilePath control.exe -ArgumentList 'appwiz.cpl'
Start-Sleep -Seconds 4
& "$PSScriptRoot\..\capturar-tela.ps1" -Saida "$provas\aplicativos.png"
Definir-Hora '20T21:59:00'
Invoke-FocoDev @{cmd='salvar-agenda'; horarios=@(@{Dias=@(7);Inicio='22:00';Fim='06:00';Ligado=$true})} | Out-Null
Invoke-FocoDev @{cmd='iniciar-sessao';segundos=60} | Out-Null
Testar-Recusa 'manual'
Definir-Hora '20T22:01:00'
Confirmar-Estado { (Invoke-FocoDev @{cmd='status'}).status.restanteSegundos -gt 60 }
Testar-Recusa 'sobreposicao'
Confirmar-Estado { (Invoke-FocoDev @{cmd='status'}).status.soAgenda } 95
Testar-Recusa 'agenda'
$sujo = [IO.File]::ReadAllBytes($hostsDev)
if ([Text.Encoding]::ASCII.GetString($sujo) -notmatch '# FOCO-DEV-INICIO') { throw 'Sem bloco de prova' }
Definir-Hora '21T06:01:00'
Confirmar-Estado { !(Invoke-FocoDev @{cmd='status'}).status.ativa -and (Get-FileHash $hostsDev).Hash -eq $hash -and !(Get-ChildItem $dados -Filter '*manifesto*.json') }
Stop-Service FocoServicoDev
[IO.File]::WriteAllBytes($hostsDev,$sujo)
if ((Get-FileHash $hostsDev).Hash -eq $hash) { throw 'Falha ao injetar resíduo' }
& "$PSScriptRoot\..\recuperar.ps1" -Dev -RecuperarInstalacaoDev -Referencia "$env:RUNNER_TEMP\antes.json"
if ($LASTEXITCODE -ne 0 -or (Get-FileHash $hostsDev).Hash -ne $hash) { throw 'Falha na recuperação automática' }
Registrar-Etapa 'Recuperação automática de hosts sujo após reinício, hash idêntico'
Confirmar-Estado { !(Test-Path $atalho) -and !(Test-Path $chave) -and !(Test-Path $destino) -and !(Get-Service FocoServicoDev -ErrorAction SilentlyContinue) }
Registrar-Etapa 'Instalador_InstalaEDesinstalaSemResiduos cadastro, binários e serviço ausentes'
foreach ($dir in $dados,$compartilhado) {
    if (Test-Path $dir) {
        Get-ChildItem $dir -Force -Recurse | ForEach-Object { Registrar-Etapa ("Dados DEV restantes " + $_.Name) }
        throw 'Restaram dados da instalação DEV'
    }
}
# Só reinstalar se a primeira remoção já passou na comparação externa.
& "$PSScriptRoot\..\recuperar.ps1" -Dev -SoConferir -Referencia "$env:RUNNER_TEMP\antes.json"
if ($LASTEXITCODE -ne 0) { throw 'Divergência antes da segunda instalação' }
Registrar-Etapa 'Primeira comparação externa limpa antes da reinstalação'
$p = Start-Process -WindowStyle Hidden -FilePath '.\pacote-dev\FocoInstalar.exe' -ArgumentList '/VERYSILENT /NORESTART /SUPPRESSMSGBOXES' -Wait -PassThru
if ($p.ExitCode -ne 0 -or !(Test-Path $atalho) -or !(Test-Path $chave)) { throw 'Falha de reinstalação' }
Confirmar-Estado { (Get-Service FocoServicoDev).Status -eq 'Running' }
$estado = (Invoke-FocoDev @{cmd='status'}).status
if ($estado.ativa -ne $false -or $estado.dnsIncompleto -ne $false) { throw 'Estado inesperado após reinstalar' }
$p = Start-Process -WindowStyle Hidden -FilePath "$destino\unins000.exe" -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
if ($p.ExitCode -ne 0) { throw 'Erro na remoção direta após reinstalar' }
Confirmar-Estado {
    !(Test-Path $atalho) -and !(Test-Path $chave) -and !(Test-Path $destino) -and
    !(Test-Path $dados) -and !(Test-Path $compartilhado) -and !(Get-Service FocoServicoDev -ErrorAction SilentlyContinue)
}
Registrar-Etapa 'Segunda instalação inativa e remoção direta confirmadas sem serviço, cadastro, pastas ou atalho'
& "$PSScriptRoot\..\print-teste.ps1" -Comando "Get-Content '$provas\etapas.log'" -Saida "$provas\depois.png"
