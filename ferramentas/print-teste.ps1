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
Add-Type -AssemblyName System.Drawing

$saidaCompleta = [IO.Path]::GetFullPath((Join-Path (Get-Location) $Saida))
New-Item -ItemType Directory -Force -Path (Split-Path $saidaCompleta) | Out-Null
$log = [IO.Path]::ChangeExtension($saidaCompleta, '.log')

Push-Location $PastaDeTrabalho
try {
    $linhas = & powershell -NoProfile -Command $Comando 2>&1 | ForEach-Object { "$_" }
    $codigo = $LASTEXITCODE
} finally { Pop-Location }
if ($null -eq $codigo) { $codigo = 0 }

$cabecalho = "> $Comando", ("  (" + (Get-Date -Format 'dd/MM/yyyy HH:mm:ss') + ")"), ''
$rodape = '', "[código de saída: $codigo]"
$todas = @($cabecalho) + @($linhas) + @($rodape)
$todas | Set-Content -Path $log -Encoding UTF8

# Renderização: remove sequências ANSI, quebra linhas longas, limita altura.
$texto = $todas | ForEach-Object { ($_ -replace "\x1B\[[0-9;]*[A-Za-z]", '') -replace "`t", '    ' }
$cols = 120
$quebradas = foreach ($l in $texto) {
    if ($l.Length -le $cols) { $l } else { for ($i = 0; $i -lt $l.Length; $i += $cols) { $l.Substring($i, [Math]::Min($cols, $l.Length - $i)) } }
}
$max = 70
if ($quebradas.Count -gt $max) {
    $quebradas = @($quebradas[0..9]) + @("... ($($quebradas.Count - $max) linhas omitidas; veja o .log) ...") + @($quebradas[($quebradas.Count - ($max - 11))..($quebradas.Count - 1)])
}
$fonte = New-Object System.Drawing.Font('Consolas', 13)
$bmpTmp = New-Object System.Drawing.Bitmap 1, 1
$g0 = [System.Drawing.Graphics]::FromImage($bmpTmp)
$tam = $g0.MeasureString('M' * 10, $fonte)
$larg = [int]($tam.Width / 10 * 0.86)   # largura aproximada de caractere monoespaçado
$alt = [int]$tam.Height
$g0.Dispose(); $bmpTmp.Dispose()

$w = [int]([Math]::Max(900, $larg * $cols + 40))
$h = [int]($alt * ($quebradas.Count + 1) + 30)
$bmp = New-Object System.Drawing.Bitmap $w, $h
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.Clear([System.Drawing.Color]::FromArgb(24, 24, 28))
$g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit
$y = 15
foreach ($l in $quebradas) {
    $cor = [System.Drawing.Color]::FromArgb(220, 220, 220)
    if ($l -match 'Aprovado!|Passed!|Build succeeded|Test Run Successful|Passed |0 Erro') { $cor = [System.Drawing.Color]::FromArgb(120, 230, 140) }
    elseif ($l -match 'Falhou!|Failed!|FAIL|Failed |error |erro |Error') { $cor = [System.Drawing.Color]::FromArgb(255, 110, 110) }
    elseif ($l -like '> *' -or $l -like '`[código*') { $cor = [System.Drawing.Color]::FromArgb(130, 190, 255) }
    $g.DrawString($l, $fonte, (New-Object System.Drawing.SolidBrush $cor), 20, $y)
    $y += $alt
}
$g.Dispose()
$bmp.Save($saidaCompleta, [System.Drawing.Imaging.ImageFormat]::Png)
$bmp.Dispose()
Write-Host "PNG: $saidaCompleta"
Write-Host "LOG: $log"
exit $codigo
