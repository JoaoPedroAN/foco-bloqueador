# A inclusão desta biblioteca não altera o sistema.
function Test-FocoHosts([string]$Arquivo) {
    $atributos = [IO.File]::GetAttributes($Arquivo)
    if ($atributos -band ([IO.FileAttributes]::ReadOnly -bor [IO.FileAttributes]::ReparsePoint)) { return $false }
    # O montador anexa ASCII. Só admitir ASCII/UTF-8 estrito, com ou sem BOM.
    $bytes = [IO.File]::ReadAllBytes($Arquivo)
    try { $texto = [Text.UTF8Encoding]::new($false,$true).GetString($bytes).TrimStart([char]0xFEFF) }
    catch { return $false }
    return $texto -notmatch '[\x00-\x08\x0B\x0C\x0E-\x1F]|\r(?!\n)|^\+/v[89+/]|(?m)^\s*#\s*FOCO(-DEV)?-(INICIO|FIM)'
}

function Test-FocoLivre($Estado) {
    foreach ($campo in 'ativa','soAgenda','agendaPendente','corrompida','dnsIncompleto') {
        if ($Estado.$campo -isnot [bool] -or $Estado.$campo) { return $false }
    }
    return $Estado.pendencias -is [string] -and !$Estado.pendencias -and
        $null -ne $Estado.PSObject.Properties['proxima'] -and $null -eq $Estado.proxima -and
        $Estado.restanteSegundos -is [ValueType] -and $Estado.restanteSegundos -isnot [bool] -and
        $Estado.restanteSegundos -eq 0
}

function Get-FocoArquivos([switch]$Reversao) {
    $permitidos = @('dono.txt','referencia.json','servico.lock','servico.log','servico.log.antigo',
        'endurecimento-manifesto.operacao.lock')
    if (!$Reversao) { $permitidos += 'lista.json','agenda.json','sessao.json','cotas.json','hosts.foco-original','firewall-id.txt' }
    return $permitidos
}

# Sem pesquisa recursiva: nunca atravessar uma junção para inventariar ou apagar.
function Test-FocoDados([string]$Dados,[string]$Comum,[switch]$Reversao) {
    $permitidos = Get-FocoArquivos -Reversao:$Reversao
    foreach ($pasta in $Dados,$Comum,"$Dados\listas-externas") {
        if (!(Test-Path -LiteralPath $pasta -ErrorAction Stop)) { continue }
        $dir = Get-Item -LiteralPath $pasta -Force -ErrorAction Stop
        if (!$dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) { return $false }
        foreach ($item in Get-ChildItem -LiteralPath $pasta -Force -ErrorAction Stop) {
            if ($item.Attributes -band ([IO.FileAttributes]::ReparsePoint -bor [IO.FileAttributes]::ReadOnly)) { return $false }
            if ($item.PSIsContainer) {
                if ($item.FullName -ne "$Dados\listas-externas") { return $false }
            } elseif ($pasta -eq $Dados) {
                if ($item.Name -notin $permitidos) { return $false }
            } elseif ($pasta -eq $Comum) {
                if ($item.Name -notin 'dns-coordenacao.json.lock','hosts-acl-coordenacao.json.lock') { return $false }
            } elseif ($Reversao -or $item.Name -ne 'stevenblack-porn.hosts') { return $false }
        }
    }
    return $true
}

function Test-FocoConflitoDns([Net.IPEndPoint]$Ponto) {
    if ($Ponto.Port -ne 53) { return $false }
    $ip = $Ponto.Address
    if ($ip.IsIPv4MappedToIPv6) { $ip = $ip.MapToIPv4() }
    return [Net.IPAddress]::IsLoopback($ip) -or $ip.Equals([Net.IPAddress]::Any) -or $ip.Equals([Net.IPAddress]::IPv6Any)
}

function Test-FocoRede([string[]]$Servidores,[int[]]$Portas,[string[]]$Locais,[bool]$Conectada) {
    if (!$Conectada -or !$Servidores.Count -or $Portas -contains 53) { return $false }
    foreach ($servidor in $Servidores) {
        $ip = $null
        if (![Net.IPAddress]::TryParse($servidor,[ref]$ip)) { return $false }
        if ($ip.IsIPv4MappedToIPv6) { $ip = $ip.MapToIPv4() }
        if ([Net.IPAddress]::IsLoopback($ip) -or $ip.ToString() -in '0.0.0.0','::' -or
            $ip.ToString() -in $Locais -or $ip.IsIPv6Multicast) { return $false }
    }
    return $true
}

# As etapas de aquisição são exclusivas. Só desfazer aquisições concluídas.
function Invoke-FocoTransacao([scriptblock]$Executar,[scriptblock]$Reverter) {
    $feito = [Collections.Generic.List[string]]::new()
    try {
        foreach ($passo in 'Dados','Comum','Identidade','Servico','Recuperacao','Inicio','Resposta') {
            & $Executar $passo | Out-Null
            $feito.Add($passo)
        }
        return 0
    } catch {
        Write-Verbose "Etapa interrompida: $passo, linha $($_.InvocationInfo.ScriptLineNumber)"
        try { & $Reverter $feito | Out-Null } catch { return 11 }
        return 10
    }
}

function Import-FocoNativo {
    if ('FocoPessoal' -as [type]) { return }
    Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
public static class FocoPessoal {
    [StructLayout(LayoutKind.Sequential)]
    struct Atributos { public int tamanho; public IntPtr descritor; public int herdar; }
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool CreateDirectory(string path, ref Atributos atributos);
    // Criação exclusiva já com a DACL final. Uma pasta preexistente nunca é adotada.
    public static void CriarPasta(string caminho) {
        var acl = new DirectorySecurity();
        acl.SetSecurityDescriptorSddlForm("O:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)");
        var bytes = GCHandle.Alloc(acl.GetSecurityDescriptorBinaryForm(), GCHandleType.Pinned);
        try {
            var a = new Atributos { tamanho=Marshal.SizeOf(typeof(Atributos)), descritor=bytes.AddrOfPinnedObject() };
            if (!CreateDirectory(caminho, ref a)) throw new Win32Exception();
        } finally { bytes.Free(); }
    }
    [DllImport("kernel32.dll", SetLastError=true)]
    static extern bool GetNamedPipeServerProcessId(IntPtr pipe, out uint pid);
    public static uint Servidor(IntPtr pipe) {
        uint pid;
        if (!GetNamedPipeServerProcessId(pipe, out pid)) throw new Win32Exception();
        return pid;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Falhas { public int reset; public IntPtr reinicio, comando; public int total; public IntPtr acoes; }
    [DllImport("advapi32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern bool QueryServiceConfig2(IntPtr servico, int nivel, IntPtr dados, int tamanho, out int necessario);
    // SERVICE_CONFIG_FAILURE_ACTIONS e FAILURE_ACTIONS_FLAG, sem interpretar texto localizado do sc.
    public static bool ConferirSCM(IntPtr servico, string comando) {
        int n;
        IntPtr p = Marshal.AllocHGlobal(8192);
        try {
            if (!QueryServiceConfig2(servico, 4, p, 8192, out n) || Marshal.ReadInt32(p) != 1) return false;
            if (!QueryServiceConfig2(servico, 2, p, 8192, out n)) throw new Win32Exception();
            var f = (Falhas)Marshal.PtrToStructure(p, typeof(Falhas));
            if (f.reset != 3600 || f.total != 3 || f.acoes == IntPtr.Zero ||
                Marshal.PtrToStringUni(f.comando) != comando) return false;
            // SC_ACTION = (tipo, atraso em ms); RESTART=1, RUN_COMMAND=3.
            int[] esperado = {1,1000,1,1000,3,0};
            for (int i=0; i<esperado.Length; i++)
                if (Marshal.ReadInt32(f.acoes, i*4) != esperado[i]) return false;
            return true;
        } finally { Marshal.FreeHGlobal(p); }
    }
}
'@
}

function Assert-FocoSCM([string]$Exe) {
    $svc = Get-Service -Name FocoServico -ErrorAction Stop
    try {
        if (![FocoPessoal]::ConferirSCM($svc.ServiceHandle.DangerousGetHandle(), ('"' + $Exe + '" --recuperar-rede'))) {
            throw 'Ações de recuperação não confirmadas.'
        }
    } finally { $svc.Dispose() }
}

function Assert-FocoAcl([string]$Caminho) {
    $item = Get-Item -LiteralPath $Caminho -Force -ErrorAction Stop
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Redirecionamento inesperado.' }
    $acl = Get-Acl -LiteralPath $Caminho -ErrorAction Stop
    $tipo = [Security.Principal.SecurityIdentifier]
    $sids = 'S-1-5-18','S-1-5-32-544'
    if ($item.PSIsContainer -and (!$acl.AreAccessRulesProtected -or $acl.GetOwner($tipo).Value -notin $sids)) {
        throw 'Pasta sem proteção.'
    }
    $regras = $acl.GetAccessRules($true,$true,$tipo)
    foreach ($sid in $sids) {
        $regra = @($regras | Where-Object { $_.IdentityReference.Value -eq $sid })
        if ($regras.Count -ne 2 -or $regra.Count -ne 1 -or $regra[0].AccessControlType -ne 'Allow' -or
            $regra[0].FileSystemRights -ne 'FullControl' -or ($item.PSIsContainer -and
            ([int]$regra[0].InheritanceFlags -ne 3 -or [int]$regra[0].PropagationFlags -ne 0))) {
            throw 'Permissões divergentes.'
        }
    }
}
