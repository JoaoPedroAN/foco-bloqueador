# Diagnóstico experimental. Nunca modifica a configuração do computador.
[CmdletBinding(DefaultParameterSetName='Comparar')]
param(
    [Parameter(ParameterSetName='Comparar')][switch]$SoConferir,
    [Parameter(ParameterSetName='Registrar')][switch]$RegistrarReferencia,
    [string]$Referencia,
    [switch]$Dev
)
$ErrorActionPreference = 'Stop'
if ($env:GITHUB_ACTIONS -ne 'true' -or !$Dev -or (!$SoConferir -and !$RegistrarReferencia) -or !$Referencia) {
    Write-Output 'Inconclusivo. Esta versão aceita apenas diagnóstico DEV no runner com referência explícita.'
    exit 2
}
. (Join-Path $PSScriptRoot 'recuperacao.lib.ps1')

function Get-FocoPoliticas {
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

try {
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
