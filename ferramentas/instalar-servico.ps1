<#
.SYNOPSIS
  Instala (ou remove) o serviço do Foco Bloqueador no Windows: SYSTEM, início automático, reinício sozinho se for morto.
.DESCRIPTION
  SEGURANÇA: este script mexe no sistema (cria serviço). Por isso RECUSA rodar fora do GitHub Actions
  (GITHUB_ACTIONS=true). Só o instalador definitivo (W10/W11), rodado de propósito pelo usuário, usa -InstalarDeVerdade.
  Nunca rode no notebook durante o desenvolvimento.
#>
param(
  [Parameter(Mandatory)][string]$Exe,
  [string]$Nome = 'FocoServico',
  [string]$PastaDados = (Join-Path $env:ProgramData 'FocoDev'),
  [switch]$Desinstalar,
  [switch]$InstalarDeVerdade
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -and -not $InstalarDeVerdade) {
  [Console]::Error.WriteLine('Recusado: instalar serviço só é permitido no GitHub Actions (GITHUB_ACTIONS=true). Nada foi feito.')
  exit 2
}

if ($Desinstalar) {
  sc.exe stop $Nome | Out-Null
  Start-Sleep -Seconds 2
  sc.exe delete $Nome
  exit 0
}

if (-not (Test-Path -LiteralPath $Exe)) { [Console]::Error.WriteLine("Executável não encontrado: $Exe"); exit 3 }
$Exe = (Resolve-Path -LiteralPath $Exe).Path

# Pasta de dados: o SYSTEM e os administradores escrevem; usuários comuns só leem (ninguém edita sessao.json).
New-Item -ItemType Directory -Force -Path $PastaDados | Out-Null
icacls.exe $PastaDados /inheritance:r /grant:r '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F' '*S-1-5-32-545:(OI)(CI)RX' | Out-Null

sc.exe create $Nome binPath= "`"$Exe`"" start= auto obj= LocalSystem DisplayName= "Foco Bloqueador" | Out-Host
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
sc.exe description $Nome "Aplica e mantém as sessões de bloqueio do Foco." | Out-Null
# três reinícios automáticos, 1 s depois de cada queda; contador de falhas nunca zera (reset= 0)
sc.exe failure $Nome reset= 0 actions= restart/1000/restart/1000/restart/1000 | Out-Host
sc.exe failureflag $Nome 1 | Out-Null
sc.exe start $Nome | Out-Host
exit 0
