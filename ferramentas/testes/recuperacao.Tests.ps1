$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\recuperacao.lib.ps1')
function New-FocoEstadoSimulado {
    [pscustomobject]@{
        Versao = 1
        Ambiente = 'Dev'
        Hosts = 'a' * 64
        Permissoes = 'b' * 64
        Dns = 'c' * 64
        Politicas = 'd' * 64
        Residuos = @()
    }
}
$base = New-FocoEstadoSimulado
$falhas = @()
foreach ($item in 'Igual','Hosts','Permissoes','Dns','Politicas','Residuos','Ambiente','Versao','Ausente','Incompleta','BaseSuja') {
    $depois = New-FocoEstadoSimulado
    $antes = New-FocoEstadoSimulado
    $esperado = 2
    switch ($item) {
        'Igual' { $esperado = 0 }
        'Ambiente' { $depois.Ambiente = 'Producao' }
        'Versao' { $antes.Versao = 2 }
        'Ausente' { $antes = $null }
        'Incompleta' { $depois.PSObject.Properties.Remove('Dns') }
        'BaseSuja' { $antes.Residuos = @('Manifestos') }
        'Residuos' { $depois.Residuos = @('Tarefa'); $esperado = 1 }
        default { $depois.$item = 'e' * 64; $esperado = 1 }
    }
    $codigo = Compare-FocoEstado $antes $depois
    if ($codigo -ne $esperado) { $falhas += "$item esperado $esperado recebido $codigo" }
}
if ($falhas.Count) { throw ($falhas -join ', ') }
'11 casos simulados passaram'
