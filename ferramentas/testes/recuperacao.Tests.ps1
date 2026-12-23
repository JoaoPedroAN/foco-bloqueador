$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '..\recuperacao.lib.ps1')
function New-FocoEstadoSimulado {
    [pscustomobject]@{
        Versao = 1
        Ambiente = 'Dev'
        Hosts = 'a' * 64
        Permissoes = 'b' * 64
        Proprietario = '1' * 64
        Grupo = '2' * 64
        Dacl = '3' * 64
        Dns = 'c' * 64
        Politicas = 'd' * 64
        Residuos = @()
    }
}
$falhas = @()
foreach ($item in 'Igual','Hosts','Permissoes','Proprietario','Grupo','Dacl','Dns','Politicas','Residuos','Ambiente','Versao','Ausente','Incompleta','BaseSuja') {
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
$estado = New-FocoEstadoSimulado
$copia = $estado | ConvertTo-Json -Compress | ConvertFrom-Json
if ((Compare-FocoEstado $estado $copia) -ne 0) { throw 'Referência perdeu dados no JSON' }
if ((Get-FocoResumo @()) -eq (Get-FocoResumo @('novo'))) { throw 'Resumo não diferencia dados' }
'16 casos simulados passaram'

function New-FocoStatusSimulado {
    [pscustomobject]@{ ativa=$false; corrompida=$false; soAgenda=$false; dnsIncompleto=$false }
}
$falhas = @()
foreach ($campo in 'ativa','corrompida','soAgenda','dnsIncompleto') {
    foreach ($momento in 'antes','depois') {
        foreach ($mudanca in 'faltando','tipo','pendente') {
            $inicio = New-FocoStatusSimulado
            $fim = New-FocoStatusSimulado
            $alvo = if ($momento -eq 'antes') { $inicio } else { $fim }
            switch ($mudanca) {
                'faltando' { $alvo.PSObject.Properties.Remove($campo) }
                'tipo' { $alvo.$campo = 0 }
                'pendente' { $alvo.$campo = $true }
            }
            if (Test-FocoInventarioEstavel $inicio { $fim }) { $falhas += "$campo $momento $mudanca" }
        }
    }
}
if (!(Test-FocoInventarioEstavel (New-FocoStatusSimulado) { New-FocoStatusSimulado })) { throw 'Estado normal recusado' }
if ($falhas.Count) { throw "Inventarios indevidamente aceitos ($($falhas.Count)): $($falhas -join ', ')" }
'25 casos de consistencia do inventario passaram'

$pasta = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString())
New-Item -ItemType Directory $pasta | Out-Null
try {
    $hostsTeste = Join-Path $pasta hosts
    [IO.File]::WriteAllText($hostsTeste, 'original')
    $antes = Get-FocoEstadoParada $pasta $hostsTeste
    if (!$antes -or $antes -ne (Get-FocoEstadoParada $pasta $hostsTeste)) { throw 'Estado limpo instável' }
    foreach ($nome in 'sessao.json','agenda.json','hora-agenda-dev.txt','lista.json','cotas.json') {
        $arq = Join-Path $pasta $nome
        [IO.File]::WriteAllText($arq,'novo')
        $depois = Get-FocoEstadoParada $pasta $hostsTeste
        if ($antes -eq $depois) { throw "Criação ignorada: $nome" }
        [IO.File]::WriteAllText($arq,'outra')
        if ($depois -eq (Get-FocoEstadoParada $pasta $hostsTeste)) { throw "Edição ignorada: $nome" }
        Remove-Item $arq
    }
    foreach ($nome in 'dns-manifesto.json','hosts.foco-original.operacao','politicas-manifesto.json.corrompido') {
        $arq = Join-Path $pasta $nome
        [IO.File]::WriteAllText($arq,'pendente')
        if (Get-FocoEstadoParada $pasta $hostsTeste) { throw "Pendência ignorada: $nome" }
        Remove-Item $arq
    }
    [IO.File]::WriteAllText($hostsTeste, '# FOCO-DEV-INICIO')
    if (Get-FocoEstadoParada $pasta $hostsTeste) { throw 'Bloco ainda ativo' }
    '13 verificacoes de parada passaram'
    [IO.File]::WriteAllText($hostsTeste,'original')
    [IO.File]::WriteAllText((Join-Path $pasta 'sessao.json'),'fim')
    function Get-FileHash { throw 'Cmdlet indisponível no ambiente filho' }
    if (!(Get-FocoEstadoParada $pasta $hostsTeste)) { throw 'Falha sem cmdlet opcional' }
    'Parada sem dependencia de Get-FileHash passou'
} finally { Remove-Item -LiteralPath $pasta -Recurse -Force }
