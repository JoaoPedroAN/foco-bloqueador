# Funções de renderização do print-teste.ps1 (separadas para poderem ser testadas).
Add-Type -AssemblyName System.Drawing

function New-ImagemTexto {
    <# Devolve um Bitmap com as linhas desenhadas. Linhas > $Cols caracteres são quebradas. #>
    param([string[]]$Linhas, [int]$Cols = 120, [int]$MaxLinhas = 70)
    $texto = $Linhas | ForEach-Object { ($_ -replace "\x1B\[[0-9;]*[A-Za-z]", '') -replace "`t", '    ' }
    $quebradas = foreach ($l in $texto) {
        if ($l.Length -le $Cols) { $l } else { for ($i = 0; $i -lt $l.Length; $i += $Cols) { $l.Substring($i, [Math]::Min($Cols, $l.Length - $i)) } }
    }
    $quebradas = @($quebradas)
    if ($quebradas.Count -gt $MaxLinhas) {
        $quebradas = @($quebradas[0..9]) + @("... ($($quebradas.Count - $MaxLinhas) linhas omitidas; veja o .log) ...") + @($quebradas[($quebradas.Count - ($MaxLinhas - 11))..($quebradas.Count - 1)])
    }
    $fonte = New-Object System.Drawing.Font('Consolas', 13)
    # Largura = a linha mais larga (já quebrada) MEDIDA com a mesma fonte/formato usados para desenhar, mais margens.
    $formato = [System.Drawing.StringFormat]::GenericTypographic
    $formato.FormatFlags = $formato.FormatFlags -bor [System.Drawing.StringFormatFlags]::MeasureTrailingSpaces
    $bmpTmp = New-Object System.Drawing.Bitmap 1, 1
    $g0 = [System.Drawing.Graphics]::FromImage($bmpTmp)
    $g0.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit
    $alt = [int][Math]::Ceiling($fonte.GetHeight($g0))
    $maisLarga = 0.0
    foreach ($l in $quebradas) {
        $m = $g0.MeasureString($l, $fonte, [int]::MaxValue, $formato).Width
        if ($m -gt $maisLarga) { $maisLarga = $m }
    }
    $g0.Dispose(); $bmpTmp.Dispose()
    $margem = 20
    $w = [int]([Math]::Max(900, [Math]::Ceiling($maisLarga) + 2 * $margem + 4))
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
        $g.DrawString($l, $fonte, (New-Object System.Drawing.SolidBrush $cor), $margem, $y, $formato)
        $y += $alt
    }
    $g.Dispose()
    return $bmp
}
