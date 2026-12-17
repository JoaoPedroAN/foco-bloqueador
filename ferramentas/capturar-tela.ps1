<#
.SYNOPSIS
  Captura a tela inteira (área de trabalho da sessão atual) num PNG.
  Usado no runner do GitHub Actions para provar que a captura funciona.
  NUNCA usado para bloquear nada: só lê pixels.
#>
param([Parameter(Mandatory)][string]$Saida)
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
$destino = if ([IO.Path]::IsPathRooted($Saida)) { [IO.Path]::GetFullPath($Saida) } else { [IO.Path]::GetFullPath((Join-Path (Get-Location) $Saida)) }
New-Item -ItemType Directory -Force -Path (Split-Path $destino) | Out-Null
$tela = [System.Windows.Forms.SystemInformation]::VirtualScreen
$bmp = New-Object System.Drawing.Bitmap $tela.Width, $tela.Height
$g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CopyFromScreen($tela.Left, $tela.Top, 0, 0, $bmp.Size)
$g.Dispose()
$bmp.Save($destino, [System.Drawing.Imaging.ImageFormat]::Png)
# Diagnóstico simples: imagem totalmente preta não prova nada.
$amostras = 0; $naoPretas = 0
for ($x = 0; $x -lt $bmp.Width; $x += 40) { for ($y = 0; $y -lt $bmp.Height; $y += 40) {
    $amostras++; $c = $bmp.GetPixel($x, $y); if (($c.R + $c.G + $c.B) -gt 0) { $naoPretas++ } } }
$bmp.Dispose()
Write-Host "Tela $($tela.Width)x$($tela.Height) salva em $destino ($naoPretas de $amostras amostras não pretas)"
