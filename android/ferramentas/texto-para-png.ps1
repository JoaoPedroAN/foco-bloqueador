<#
.SYNOPSIS
  Renderiza um arquivo de texto (ex.: log do Gradle baixado do Actions) num PNG, usando a mesma
  biblioteca de desenho do print-teste.ps1 (sem alterá-la). O .log continua sendo a prova.
.EXAMPLE
  ./android/ferramentas/texto-para-png.ps1 -Texto saida.txt -Saida evidencias/A00/02-teste-passando.png
#>
param(
    [Parameter(Mandatory)][string]$Texto,
    [Parameter(Mandatory)][string]$Saida
)
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot '..\..\ferramentas\print-teste.lib.ps1')
$linhas = Get-Content -LiteralPath $Texto -Encoding UTF8
$bmp = New-ImagemTexto -Linhas $linhas
$destino = if ([IO.Path]::IsPathRooted($Saida)) { $Saida } else { Join-Path (Get-Location) $Saida }
$bmp.Save($destino, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "PNG: $destino"
