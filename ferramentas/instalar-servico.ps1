<#
.SYNOPSIS
  Instala (ou remove) o serviço do Foco Bloqueador no Windows: SYSTEM, início automático, reinício sozinho se for morto.
.DESCRIPTION
  SEGURANÇA: este script mexe no sistema (cria serviço). Por isso RECUSA rodar fora do GitHub Actions
   (GITHUB_ACTIONS=true). O candidato exige ainda um runner hospedado e pasta fixa.
  Nunca rode no notebook durante o desenvolvimento.
#>
param(
  [Parameter(Mandatory)][string]$Exe,
  [string]$Nome = 'FocoServico',
  [string]$PastaDados = (Join-Path $env:ProgramData 'FocoDev'),
  [switch]$Desinstalar,
  [switch]$Candidato,
  [switch]$InstalarDeVerdade
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -and -not $InstalarDeVerdade) {
  [Console]::Error.WriteLine('Recusado: instalar serviço só é permitido no GitHub Actions (GITHUB_ACTIONS=true). Nada foi feito.')
  exit 2
}

if ($env:GITHUB_ACTIONS -ne 'true' -or $InstalarDeVerdade) { exit 2 }
if ($Candidato) {
  $esperado = Join-Path $env:ProgramFiles 'FocoBloqueador\servico\Foco.Servico.exe'
  if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted' -or $Nome -ne 'FocoServico' -or $Exe -ne $esperado) { exit 2 }
  $PastaDados = Join-Path $env:ProgramData 'Foco'
  if ($Desinstalar) {
    $imagem = (Get-ItemProperty "HKLM:\SYSTEM\CurrentControlSet\Services\$Nome").ImagePath
    if ($imagem.Trim('"') -ne $esperado) { exit 2 }
  } elseif ((Test-Path $PastaDados) -or (Get-Service $Nome -ErrorAction SilentlyContinue)) { exit 2 }
} elseif ($Nome -ne 'FocoServicoDev') { exit 2 }
if ($Desinstalar) {
  trap {
    [Console]::WriteLine("FOCO_ERRO=$($_.Exception.GetType().Name) linha=$($_.InvocationInfo.ScriptLineNumber) categoria=$($_.CategoryInfo.Category)")
    exit 1
  }
  $tempo = [Diagnostics.Stopwatch]::StartNew()
  function Registrar-EtapaRemocao([string]$Etapa) {
    [Console]::WriteLine("FOCO_ETAPA=$Etapa $($tempo.ElapsedMilliseconds)ms")
  }
  Registrar-EtapaRemocao status
  . (Join-Path $PSScriptRoot 'pipe-dev.ps1')
  . (Join-Path $PSScriptRoot 'recuperacao.lib.ps1')
  $arquivoHosts = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
  $antes = Get-FocoEstadoParada $PastaDados $arquivoHosts
  $r = Invoke-FocoDev @{ cmd='status' } -Candidato:$Candidato
  Registrar-EtapaRemocao originais
  foreach ($campo in 'ativa','corrompida','dnsIncompleto','soAgenda') {
    if ($r.status.$campo -isnot [bool]) { exit 4 }
  }
  if ($r.status.ativa -or $r.status.soAgenda -or $r.status.corrompida -or $r.status.dnsIncompleto -or $r.status.pendencias) { exit 5 }
  if (!$antes) { exit 6 }
  Registrar-EtapaRemocao parada
  sc.exe stop $Nome | Out-Null
  if ($LASTEXITCODE -ne 0) { exit 7 }
  Registrar-EtapaRemocao aguardar
  $svc = Get-Service -Name $Nome
  try { $svc.WaitForStatus('Stopped',[TimeSpan]::FromSeconds(20)) } finally { $svc.Dispose() }
  try {
    $depois = Get-FocoEstadoParada $PastaDados $arquivoHosts
    $estavel = $depois -and $antes -eq $depois -and (Get-Service $Nome).Status -eq 'Stopped'
  } catch { $estavel = $false }
  if (!$estavel) {
    if ((Get-Service $Nome).Status -eq 'Stopped') { Start-Service $Nome }
    exit 10
  }
  Registrar-EtapaRemocao excluir
  sc.exe delete $Nome
  if ($LASTEXITCODE -ne 0) {
    if ((Get-Service $Nome).Status -eq 'Stopped') { Start-Service $Nome }
    exit 8
  }
  Registrar-EtapaRemocao conferir
  for ($i=0; $i -lt 40; $i++) {
    sc.exe query $Nome | Out-Null
    if ($LASTEXITCODE -eq 1060) { Registrar-EtapaRemocao ausente; exit 0 }
    Start-Sleep -Milliseconds 250
  }
  exit 9
}

if (-not (Test-Path -LiteralPath $Exe)) { [Console]::Error.WriteLine("Executável não encontrado: $Exe"); exit 3 }
$Exe = (Resolve-Path -LiteralPath $Exe).Path

# Pasta de dados: o SYSTEM e os administradores escrevem; usuários comuns só leem (ninguém edita sessao.json).
New-Item -ItemType Directory -Force -Path $PastaDados | Out-Null
icacls.exe $PastaDados /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' | Out-Null
if ($LASTEXITCODE -ne 0) { exit 3 }

sc.exe create $Nome binPath= "`"$Exe`"" start= auto obj= LocalSystem DisplayName= "Foco Bloqueador" | Out-Host
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
sc.exe description $Nome "Aplica e mantém as sessões de bloqueio do Foco." | Out-Null
if ($Candidato) {
  # Antes do primeiro arranque. Após duas falhas, só devolver a rede.
  try {
    $reparo = '\"' + $Exe + '\" --recuperar-rede'
    sc.exe failure $Nome reset= 3600 actions= restart/1000/restart/1000/run/1000 command= $reparo | Out-Host
    if ($LASTEXITCODE) { throw 'Falha ao registrar recuperacao' }
    sc.exe failureflag $Nome 1 | Out-Host
    if ($LASTEXITCODE) { throw 'Falha ao registrar falhas de inicializacao' }
    $acoes = sc.exe qfailure $Nome
    if ($LASTEXITCODE -or @($acoes | Where-Object { $_ -match 'RESTART.*1000' }).Count -ne 2 -or
        !($acoes -match 'RUN PROCESS.*1000') -or !($acoes -like "*$Exe*--recuperar-rede*")) {
      $acoes | Out-Host
      throw 'Recuperacao nao confirmada'
    }
    Start-Service $Nome
    if ((Get-Service $Nome).Status -ne 'Running') { throw 'Falha de inicialização' }
  } catch {
    if ((Get-Service $Nome).Status -eq 'Stopped') { sc.exe delete $Nome | Out-Null }
    exit 11
  }
  exit 0
}
# três reinícios automáticos, 1 s depois de cada queda; contador de falhas nunca zera (reset= 0)
sc.exe failure $Nome reset= 0 actions= restart/1000/restart/1000/restart/1000 | Out-Host
sc.exe failureflag $Nome 1 | Out-Null
sc.exe start $Nome | Out-Host
exit 0
