# DEV no Actions. Apenas o modo explícito de recuperação altera o pacote.
[CmdletBinding(DefaultParameterSetName='Comparar')]
param(
    [Parameter(ParameterSetName='Comparar')][switch]$SoConferir,
    [Parameter(ParameterSetName='Registrar')][switch]$RegistrarReferencia,
    [Parameter(ParameterSetName='Recuperar')][switch]$RecuperarInstalacaoDev,
    [string]$Referencia,
    [switch]$Dev
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$Dev -or (!$SoConferir -and !$RegistrarReferencia -and !$RecuperarInstalacaoDev) -or !$Referencia) {
    Write-Output 'Inconclusivo. Esta versão aceita apenas operações DEV no runner com referência explícita.'
    exit 2
}
. (Join-Path $PSScriptRoot 'recuperacao.lib.ps1')

function Get-FocoPoliticas {
    foreach ($base in @($env:ProgramFiles, ${env:ProgramFiles(x86)})) {
        if (!$base) { continue }
        $arquivo = Join-Path $base 'Mozilla Firefox\distribution\policies.json'
        if (Test-Path -LiteralPath $arquivo) {
            [ordered]@{ Caminho=$arquivo; Resumo=(Get-FileHash -LiteralPath $arquivo).Hash }
        }
    }
    foreach ($raiz in 'Google\Chrome','Microsoft\Edge','BraveSoftware\Brave','Mozilla\Firefox') {
        $caminho = "HKLM:\SOFTWARE\Policies\$raiz"
        if (!(Test-Path -LiteralPath $caminho)) { continue }
        $chaves = @(Get-Item -LiteralPath $caminho) + @(Get-ChildItem -LiteralPath $caminho -Recurse)
        foreach ($chave in ($chaves | Sort-Object Name)) {
            foreach ($nome in ($chave.GetValueNames() | Sort-Object)) {
                [ordered]@{ Chave=$chave.Name; Nome=$nome; Tipo=[int]$chave.GetValueKind($nome)
                    Valor=$chave.GetValue($nome, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames) }
            }
        }
    }
}

function Get-FocoEstadoDev {
    $arquivo = Join-Path $env:SystemRoot 'System32\drivers\etc\hosts'
    $dados = Join-Path $env:ProgramData 'FocoDev'
    $compartilhado = Join-Path $env:ProgramData 'FocoCompartilhado'
    $pendentes = @()
    if (Test-Path 'HKLM:\SYSTEM\CurrentControlSet\Services\FocoServicoDev') { $pendentes += 'Servico' }
    if (Test-Path 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueadorDev_is1') {
        $pendentes += 'Instalador'
    }
    if (Test-Path (Join-Path $dados 'hosts.foco-original.operacao')) { $pendentes += 'DiarioHosts' }
    if ([IO.File]::ReadAllText($arquivo) -match '(?m)^\s*# FOCO-DEV-(INICIO|FIM)') { $pendentes += 'Hosts' }
    if (Get-ScheduledTask | Where-Object TaskName -eq 'FocoVigiaDev') { $pendentes += 'Tarefa' }
    if (Test-Path -LiteralPath 'HKLM:\SYSTEM\CurrentControlSet\Control\SafeBoot\Network\FocoServicoDev') {
        $pendentes += 'SafeBoot'
    }
    if (Get-NetFirewallRule | Where-Object Group -eq 'FocoBloqueadorDev') { $pendentes += 'Firewall' }
    if (Test-Path -LiteralPath $dados) {
        if (Get-ChildItem -LiteralPath $dados -File -Force | Where-Object Name -Match 'manifesto.*\.json|\.corrompido') {
            $pendentes += 'Manifestos'
        }
    }
    foreach ($nome in 'dns-coordenacao.json','hosts-acl-coordenacao.json') {
        if (Test-Path -LiteralPath (Join-Path $compartilhado $nome)) { $pendentes += 'Coordenacao' }
    }
    $servidores = @(Get-DnsClientServerAddress | Sort-Object InterfaceIndex,AddressFamily |
        Select-Object InterfaceIndex,AddressFamily,ServerAddresses)
    if (!$servidores.Count) { throw 'DNS indisponível' }
    $registro = @(Get-DnsClient | Sort-Object InterfaceIndex |
        Select-Object InterfaceIndex,RegisterThisConnectionsAddress,UseSuffixWhenRegistering)
    $acl = Get-Acl -LiteralPath $arquivo
    [pscustomobject]@{
        Versao=1
        Ambiente='Dev'
        Hosts=(Get-FileHash -LiteralPath $arquivo -Algorithm SHA256).Hash
        Permissoes=Get-FocoResumo $acl.Sddl
        Proprietario=Get-FocoResumo ($acl.GetSecurityDescriptorSddlForm([Security.AccessControl.AccessControlSections]::Owner))
        Grupo=Get-FocoResumo ($acl.GetSecurityDescriptorSddlForm([Security.AccessControl.AccessControlSections]::Group))
        Dacl=Get-FocoResumo ($acl.GetSecurityDescriptorSddlForm([Security.AccessControl.AccessControlSections]::Access))
        Dns=Get-FocoResumo ([ordered]@{ Servidores=$servidores; Registro=$registro })
        Politicas=Get-FocoResumo @(Get-FocoPoliticas)
        Residuos=$pendentes
    }
}

function Invoke-RecuperacaoDev {
    if ($env:RUNNER_ENVIRONMENT -ne 'github-hosted') { throw 'Runner descartável obrigatório' }
    $baseLimpa = [IO.File]::ReadAllText($Referencia) | ConvertFrom-Json
    if ($baseLimpa.Ambiente -ne 'Dev' -or (Compare-FocoEstado $baseLimpa $baseLimpa) -ne 0) { throw 'Referência inválida' }
    $pacote = Join-Path $env:ProgramFiles 'FocoBloqueadorDev'
    $remover = Join-Path $pacote 'unins000.exe'
    $registro = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FocoBloqueadorDev_is1'
    if (!(Test-Path $remover) -or (Get-ItemProperty $registro).DisplayName -notlike 'Foco Bloqueador DEV*') {
        throw 'Instalação não identificada'
    }
    . (Join-Path $PSScriptRoot 'pipe-dev.ps1')
    if ((Get-Service FocoServicoDev).Status -eq 'Stopped') { Start-Service FocoServicoDev }
    $limite = [DateTime]::UtcNow.AddSeconds(55)
    do {
        $r = Invoke-FocoDev @{cmd='status'}
        if ($r.status.ativa -isnot [bool] -or $r.status.ativa -or $r.status.corrompida -or $r.status.soAgenda) {
            throw 'Recuperação recusada por sessão ativa ou incerta'
        }
        $estado = Get-FocoEstadoDev
        # Durante o preparo, o cadastro e o serviço são os únicos resíduos esperados.
        if ($estado.Residuos -notcontains 'Servico' -or $estado.Residuos -notcontains 'Instalador') {
            throw 'Instalação incompleta'
        }
        $estado.Residuos = @($estado.Residuos | Where-Object { $_ -notin 'Servico','Instalador' })
        if ((Compare-FocoEstado $baseLimpa $estado) -eq 0 -and
            (Test-FocoInventarioEstavel $r.status { (Invoke-FocoDev @{cmd='status'}).status })) { break }
        if ([DateTime]::UtcNow -gt $limite) { throw 'Limpeza pendente' }
        Start-Sleep -Seconds 2
    } while ($true)
    $p = Start-Process -WindowStyle Hidden -FilePath $remover -ArgumentList '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART' -PassThru -Wait
    if ($p.ExitCode -ne 0 -or (Test-Path $registro) -or (Test-Path $pacote)) { throw 'Desinstalação incompleta' }
}

try {
    if ($RecuperarInstalacaoDev) { Invoke-RecuperacaoDev }
    $atual = Get-FocoEstadoDev
    if ($RegistrarReferencia) {
        if ((Compare-FocoEstado $atual $atual) -ne 0) { throw 'Referência não limpa' }
        $fluxo = [IO.File]::Open($Referencia, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        try {
            $bytes = [Text.Encoding]::UTF8.GetBytes(($atual | ConvertTo-Json -Compress))
            $fluxo.Write($bytes, 0, $bytes.Length)
        } finally { $fluxo.Dispose() }
        'Referência DEV registrada.'
        exit 0
    }
    $antes = [IO.File]::ReadAllText($Referencia) | ConvertFrom-Json
    $resultado = Compare-FocoEstado $antes $atual
    if ($resultado -eq 0) { 'Nenhum resíduo nos itens medidos.'; exit 0 }
    if ($resultado -eq 1) {
        $alterados = @('Hosts','Permissoes','Dns','Politicas','Proprietario','Grupo','Dacl' | Where-Object { $antes.$_ -ne $atual.$_ })
        'Conferir ' + (($alterados + $atual.Residuos) -join ', ')
        exit 1
    }
} catch {
    Write-Output ('Falha de leitura ou referência na linha ' + $_.InvocationInfo.ScriptLineNumber)
}
'Conferência inconclusiva.'
exit 2
