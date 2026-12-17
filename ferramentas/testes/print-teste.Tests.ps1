<#
Teste de regressão do print-teste.ps1: uma linha de 120 caracteres tem de aparecer INTEIRA no PNG
(bug da rodada 1: a imagem era estreita demais e cortava ~8 caracteres no fim da linha).
Sai com código 0 se passou e 1 se falhou. Chamado pelo xUnit (Ferramentas_PrintTeste_*).
#>
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\print-teste.lib.ps1')
$falhas = 0
function Conferir($nome, $ok, $detalhe) {
    if ($ok) { Write-Host "OK   $nome" } else { Write-Host "FALHA $nome - $detalhe"; $script:falhas++ }
}
$fundo = [System.Drawing.Color]::FromArgb(24, 24, 28)
function ColunaMaisADireita($bmp) {
    for ($x = $bmp.Width - 1; $x -ge 0; $x--) {
        for ($y = 0; $y -lt $bmp.Height; $y++) {
            $c = $bmp.GetPixel($x, $y)
            if ([Math]::Abs($c.R - $fundo.R) + [Math]::Abs($c.G - $fundo.G) + [Math]::Abs($c.B - $fundo.B) -gt 60) { return $x }
        }
    }
    return -1
}
$casos = @{
    'linha de 120 W (a mais larga)' = ('W' * 120)
    'linha de 120 caracteres reais' = ('Foco.Sistema.Testes -> C:\a\b\windows\Foco.Sistema.Testes\bin\Debug\net10.0\Foco.Sistema.Testes.dll ' + ('x' * 40)).Substring(0, 120)
    'linha de 120 pontos'           = ('.' * 120)
}
foreach ($nome in $casos.Keys) {
    $linha = $casos[$nome]
    Conferir "caso tem 120 caracteres: $nome" ($linha.Length -eq 120) "tem $($linha.Length)"
    $bmp = New-ImagemTexto -Linhas @($linha) -Cols 120
    $dir = ColunaMaisADireita $bmp
    # Sobra de pelo menos 10 px à direita do ultimo pixel de texto = nada cortado.
    Conferir "texto cabe na imagem: $nome" ($dir -ge 0 -and $dir -le $bmp.Width - 10) "ultimo pixel de texto em x=$dir; largura=$($bmp.Width)"
    $bmp.Dispose()
}
# W03: -Saida absoluto (o teste de sistema do hosts passa caminho absoluto) tem de gravar o PNG e o log onde foi pedido.
$tmp = Join-Path ([IO.Path]::GetTempPath()) ('foco-print-' + [guid]::NewGuid().ToString('N'))
$pngAbs = Join-Path $tmp 'sub\saida absoluta.png'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot '..\print-teste.ps1') -Comando 'Write-Output ola-absoluto' -Saida $pngAbs | Out-Null
Conferir 'PNG gravado no caminho absoluto' (Test-Path -LiteralPath $pngAbs) "nao existe: $pngAbs"
Conferir 'log gravado ao lado do PNG absoluto' ((Test-Path -LiteralPath ([IO.Path]::ChangeExtension($pngAbs, '.log'))) -and ((Get-Content -LiteralPath ([IO.Path]::ChangeExtension($pngAbs, '.log')) -Raw) -match 'ola-absoluto')) 'log ausente ou sem a saida'
Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue
exit $(if ($falhas) { 1 } else { 0 })
