function Compare-FocoEstado {
    param($Referencia, $Atual)
    $campos = 'Hosts','Permissoes','Proprietario','Grupo','Dacl','Dns','Politicas'
    foreach ($estado in @($Referencia, $Atual)) {
        if ($null -eq $estado -or $estado.Versao -ne 1 -or $estado.Ambiente -notin 'Dev','Producao' -or
            $estado.Residuos -isnot [array]) { return 2 }
        foreach ($campo in $campos) {
            if ($estado.$campo -isnot [string] -or $estado.$campo -notmatch '^[a-f0-9]{64}$') { return 2 }
        }
    }
    if ($Referencia.Ambiente -ne $Atual.Ambiente -or $Referencia.Residuos.Count) { return 2 }
    if ($Atual.Residuos.Count) { return 1 }
    foreach ($campo in $campos) {
        if ($Referencia.$campo -ne $Atual.$campo) { return 1 }
    }
    return 0
}

function Get-FocoResumo {
    param([object]$Valor)
    $algoritmo = [Security.Cryptography.SHA256]::Create()
    try {
        $json = ConvertTo-Json -InputObject $Valor -Depth 12 -Compress
        $bytes = [Text.Encoding]::UTF8.GetBytes($json)
        return [BitConverter]::ToString($algoritmo.ComputeHash($bytes)).Replace('-', '')
    } finally { $algoritmo.Dispose() }
}

# Um inventário externo pode demorar vários segundos.
function Test-FocoInventarioEstavel {
    param($StatusInicial, [scriptblock]$ConsultarNovamente)
    foreach ($momento in 'antes','depois') {
        $estadoAtual = if ($momento -eq 'antes') { $StatusInicial } else { & $ConsultarNovamente }
        foreach ($campo in 'ativa','corrompida','soAgenda','dnsIncompleto') {
            if ($estadoAtual.$campo -isnot [bool] -or $estadoAtual.$campo) { return $false }
        }
    }
    return $true
}
