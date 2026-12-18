<#
.SYNOPSIS
  Roda um comando, salva o log bruto e renderiza a saída real num PNG.
.EXAMPLE
  ./ferramentas/print-teste.ps1 -Comando "dotnet test windows/Foco.sln" -Saida evidencias/F00/01-teste-falhando.png
.NOTES
  O .log fica ao lado do PNG (mesmo nome). O log é a prova; o PNG é a visualização.
  Código de saída do script = código de saída do comando.
#>
param(
    [Parameter(Mandatory)][string]$Comando,
    [Parameter(Mandatory)][string]$Saida,
    [string]$PastaDeTrabalho = (Get-Location).Path
)
$ErrorActionPreference = 'Continue'
[Console]::OutputEncoding = [Text.Encoding]::UTF8
Add-Type -AssemblyName System.Drawing

$saidaCompleta = if ([IO.Path]::IsPathRooted($Saida)) { [IO.Path]::GetFullPath($Saida) } else { [IO.Path]::GetFullPath((Join-Path (Get-Location) $Saida)) }
New-Item -ItemType Directory -Force -Path (Split-Path $saidaCompleta) | Out-Null
$log = [IO.Path]::ChangeExtension($saidaCompleta, '.log')

Push-Location $PastaDeTrabalho
try {
    $linhas = & powershell -NoProfile -Command "[Console]::OutputEncoding=[Text.Encoding]::UTF8; $Comando" 2>&1 | ForEach-Object {
        $s = "$_"
        Write-Host $s
        $s
    }
    $codigo = $LASTEXITCODE
} finally { Pop-Location }
if ($null -eq $codigo) { $codigo = 0 }

$cabecalho = "> $Comando", ("  (" + (Get-Date -Format 'dd/MM/yyyy HH:mm:ss') + ")"), ''
$rodape = '', "[código de saída: $codigo]"
$todas = @($cabecalho) + @($linhas) + @($rodape)
$todas | Set-Content -Path $log -Encoding UTF8

. (Join-Path $PSScriptRoot 'print-teste.lib.ps1')
$bmp = New-ImagemTexto -Linhas $todas
$bmp.Save($saidaCompleta, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "PNG: $saidaCompleta"
Write-Host "LOG: $log"
exit $codigo
