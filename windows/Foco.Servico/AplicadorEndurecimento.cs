using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Text;
using System.Text.Json;
using Foco.Nucleo;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Win32;

namespace Foco.Servico;

public sealed record ResultadoEndurecimento(bool Alterou, int Erros);

public interface ISistemaEndurecimento
{
    bool ServicoExiste(string nomeServico);
    string ObterSddlServico(string nomeServico);
    void AplicarSddlServico(string nomeServico, string sddl);
    void AplicarDaclProcessoAtual(bool endurecer);
    string ObterSddlHosts();
    bool EstaHostsComAclEndurecida();
    void AplicarAclHostsEndurecida();
    void AplicarSddlHosts(string sddl);
    bool SafeBootExiste(string nomeServico);
    bool SafeBootPresenteOuParcial(string nomeServico);
    void GarantirSafeBoot(string nomeServico);
    void RemoverSafeBoot(string nomeServico);
    bool TarefaVigiaExiste(string nomeTarefa, string caminhoExe);
    bool TarefaVigiaPresenteOuParcial(string nomeTarefa);
    void GarantirTarefaVigia(string nomeTarefa, string nomeServico, string caminhoExe);
    void RemoverTarefaVigia(string nomeTarefa);
}

/// <summary>
/// Adaptador real de endurecimento no Windows (SDDL do serviço, ACL do hosts, SafeBoot\Network e Tarefa Agendada SYSTEM).
/// Impõe verificação real de contexto (serviço Windows/SYSTEM ou GITHUB_ACTIONS == "true") em sua construção e em cada entrada efetiva.
/// </summary>
public sealed class SistemaEndurecimentoWindows : ISistemaEndurecimento
{
    private const string CaminhoSafeBootNetwork = @"SYSTEM\CurrentControlSet\Control\SafeBoot\Network";
    private const uint CpOemcp = 1;
    private const uint ScManagerConnect = 0x0001;
    private const uint ReadControl = 0x00020000;
    private const uint WriteDac = 0x00040000;
    private const uint WriteOwner = 0x00080000;
    private const uint OwnerSecurityInformation = 0x00000001;
    private const uint DaclSecurityInformation = 0x00000004;
    private const uint SddlRevision1 = 1;
    private const int ErrorInsufficientBuffer = 122;
    private const int ErrorAccessDenied = 5;
    private const int ErrorServiceDoesNotExist = 1060;

    private readonly string _caminhoHosts;

    public SistemaEndurecimentoWindows(string? caminhoHosts = null)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("endurecimento real no sistema");
        _caminhoHosts = Path.GetFullPath(caminhoHosts ?? AplicadorHosts.CaminhoHostsDoWindows);
    }

    public bool ServicoExiste(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("consulta de existência do serviço");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        var scm = OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Falha ao abrir Service Control Manager.");
        try
        {
            var svc = OpenServiceW(scm, nomeServico, ReadControl);
            if (svc != IntPtr.Zero)
            {
                CloseServiceHandle(svc);
                return true;
            }
            var err = Marshal.GetLastWin32Error();
            if (err == ErrorServiceDoesNotExist) return false;
            if (err == ErrorAccessDenied) return true;
            throw new Win32Exception(err, $"Falha ao verificar existência do serviço {nomeServico}.");
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    public string ObterSddlServico(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("leitura do descritor de segurança do serviço");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        const uint secoes = OwnerSecurityInformation | DaclSecurityInformation;
        return ComServico(nomeServico, ReadControl, svc =>
        {
            QueryServiceObjectSecurity(svc, secoes, null, 0, out var necessario);
            var err = Marshal.GetLastWin32Error();
            if (err != ErrorInsufficientBuffer || necessario == 0)
                throw new Win32Exception(err, $"Falha ao consultar tamanho do descritor de segurança de {nomeServico}.");

            var buf = new byte[necessario];
            if (!QueryServiceObjectSecurity(svc, secoes, buf, (uint)buf.Length, out _))
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Falha ao ler descritor de segurança de {nomeServico}.");

            if (!ConvertSecurityDescriptorToStringSecurityDescriptorW(buf, SddlRevision1, secoes, out var ptr, out _))
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Falha ao converter SDDL de {nomeServico}.");
            try
            {
                return Marshal.PtrToStringUni(ptr) ?? throw new InvalidOperationException("SDDL retornado nulo.");
            }
            finally
            {
                LocalFree(ptr);
            }
        });
    }

    public void AplicarSddlServico(string nomeServico, string sddl)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("aplicação de SDDL no serviço");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, SddlRevision1, out var sdPtr, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"SDDL inválido para serviço {nomeServico}.");
        try
        {
            var incluiOwner = ContemSecaoOwner(sddl);
            var acesso = incluiOwner ? WriteDac | WriteOwner : WriteDac;
            var secoes = incluiOwner ? OwnerSecurityInformation | DaclSecurityInformation : DaclSecurityInformation;
            ComServico(nomeServico, acesso, svc =>
            {
                if (!SetServiceObjectSecurity(svc, secoes, sdPtr))
                {
                    var err = Marshal.GetLastWin32Error();
                    throw new Win32Exception(err, $"Falha ao aplicar SDDL no serviço {nomeServico} (Win32 {err}: {new Win32Exception(err).Message}).");
                }
                return true;
            });
        }
        finally
        {
            LocalFree(sdPtr);
        }
    }

    // O descritor pertence ao processo atual e desaparece junto com ele.
    private byte[]? _daclOriginal;

    private static byte[] LerDacl(IntPtr handle)
    {
        GetKernelObjectSecurity(handle, DaclSecurityInformation, null, 0, out var tamanho);
        if (tamanho == 0) throw new Win32Exception(Marshal.GetLastWin32Error());
        var dados = new byte[tamanho];
        if (!GetKernelObjectSecurity(handle, DaclSecurityInformation, dados, tamanho, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return dados;
    }

    public void AplicarDaclProcessoAtual(bool endurecer)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("aplicação da DACL do processo");
        if (!WindowsServiceHelpers.IsWindowsService()) return;
        var handle = GetCurrentProcess();
        if (endurecer)
        {
            _daclOriginal ??= LerDacl(handle);
            AplicarDaclNoHandleProcesso(handle, true);
            return;
        }
        var original = _daclOriginal ?? throw new InvalidOperationException("DACL original indisponível.");
        if (!RestaurarDacl(handle, DaclSecurityInformation, original))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        if (!LerDacl(handle).AsSpan().SequenceEqual(original))
            throw new IOException("DACL do processo divergiu após restauração.");
        _daclOriginal = null;
    }

    internal static void AplicarDaclNoHandleProcesso(IntPtr handleProcesso, bool endurecer)
    {
        // Durante bloqueio ativo no serviço SYSTEM, remove PROCESS_TERMINATE/WRITE_DAC de Administradores na DACL do processo;
        // privilégio SeDebugPrivilege no kernel ainda exige recuperação pelo SCM (sc failure) e é documentado como limite do Windows.
        if (!endurecer) throw new InvalidOperationException("Restauração exige o descritor capturado.");
        const string sddlProc = "D:P(A;;0x1FFFFF;;;SY)(A;;0x121410;;;BA)(A;;0x101400;;;AU)";
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddlProc, SddlRevision1, out var procSd, out _))
        {
            var err = Marshal.GetLastWin32Error();
            throw new Win32Exception(err, $"Falha ao converter SDDL da DACL do processo (Win32 {err}: {new Win32Exception(err).Message}).");
        }
        try
        {
            if (!SetKernelObjectSecurity(handleProcesso, DaclSecurityInformation, procSd))
            {
                var err = Marshal.GetLastWin32Error();
                throw new Win32Exception(err, $"Falha ao aplicar DACL do processo via SetKernelObjectSecurity (Win32 {err}: {new Win32Exception(err).Message}).");
            }
        }
        finally
        {
            LocalFree(procSd);
        }
    }

    public string ObterSddlHosts()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("leitura da ACL do hosts");
        return new FileInfo(_caminhoHosts).GetAccessControl(AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Access)
            ?? throw new InvalidOperationException("Não foi possível obter SDDL do hosts.");
    }

    public bool EstaHostsComAclEndurecida()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("verificação da ACL do hosts");
        return EndurecimentoHosts.EhSegurancaEndurecida(new FileInfo(_caminhoHosts).GetAccessControl(AccessControlSections.Access));
    }

    public void AplicarAclHostsEndurecida()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("endurecimento da ACL do hosts");
        new FileInfo(_caminhoHosts).SetAccessControl(EndurecimentoHosts.CriarSeguranca());
    }

    public void AplicarSddlHosts(string sddl)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("restauração da ACL do hosts");
        var fs = new FileSecurity();
        fs.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);
        new FileInfo(_caminhoHosts).SetAccessControl(fs);
    }

    public bool SafeBootExiste(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("verificação de SafeBoot");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey($@"{CaminhoSafeBootNetwork}\{nomeServico}", writable: false);
        return k is not null && string.Equals(k.GetValue("") as string, "Service", StringComparison.Ordinal);
    }

    public bool SafeBootPresenteOuParcial(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("detecção de SafeBoot residual ou parcial");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey($@"{CaminhoSafeBootNetwork}\{nomeServico}", writable: false);
        return k is not null;
    }

    public void GarantirSafeBoot(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("registro de SafeBoot");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.CreateSubKey($@"{CaminhoSafeBootNetwork}\{nomeServico}", writable: true)
            ?? throw new InvalidOperationException($"Não foi possível criar chave SafeBoot para {nomeServico}.");
        k.SetValue("", "Service", RegistryValueKind.String);
    }

    public void RemoverSafeBoot(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("remoção de SafeBoot");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var net = hklm.OpenSubKey(CaminhoSafeBootNetwork, writable: true);
        net?.DeleteSubKeyTree(nomeServico, throwOnMissingSubKey: false);
    }

    public bool TarefaVigiaExiste(string nomeTarefa, string caminhoExe)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("verificação da tarefa vigia");
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(nomeTarefa);
        var (cod, saida) = ExecutarSchtasks($"/Query /TN \"{nomeTarefa}\" /XML");
        if (cod != 0)
        {
            if (EhSaidaTarefaInexistente(saida)) return false;
            throw new InvalidOperationException($"Falha operacional ao consultar tarefa vigia {nomeTarefa} (código {cod}): {saida}");
        }
        return saida.Contains("--vigia", StringComparison.Ordinal)
            && saida.Contains("S-1-5-18", StringComparison.OrdinalIgnoreCase)
            && saida.Contains("PT1M", StringComparison.OrdinalIgnoreCase)
            && saida.Contains("<BootTrigger>", StringComparison.OrdinalIgnoreCase)
            && saida.Contains("<LogonTrigger>", StringComparison.OrdinalIgnoreCase)
            && saida.Contains(Path.GetFullPath(caminhoExe), StringComparison.OrdinalIgnoreCase);
    }

    public bool TarefaVigiaPresenteOuParcial(string nomeTarefa)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("detecção de tarefa vigia residual ou parcial");
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(nomeTarefa);
        var (cod, saida) = ExecutarSchtasks($"/Query /TN \"{nomeTarefa}\"");
        if (cod == 0) return true;
        if (EhSaidaTarefaInexistente(saida)) return false;
        throw new InvalidOperationException($"Falha operacional ao consultar tarefa vigia {nomeTarefa} (código {cod}): {saida}");
    }

    public void GarantirTarefaVigia(string nomeTarefa, string nomeServico, string caminhoExe)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("criação da tarefa vigia");
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(nomeTarefa);
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        var exe = SecurityElement.Escape(Path.GetFullPath(caminhoExe));
        var inicio = DateTime.Now.AddSeconds(5).ToString("yyyy-MM-ddTHH:mm:ss");
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Vigia do {SecurityElement.Escape(nomeServico)} durante sessao ou janela ativa.</Description>
              </RegistrationInfo>
              <Triggers>
                <BootTrigger>
                  <Enabled>true</Enabled>
                </BootTrigger>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                </LogonTrigger>
                <TimeTrigger>
                  <Repetition>
                    <Interval>PT1M</Interval>
                    <StopAtDurationEnd>false</StopAtDurationEnd>
                  </Repetition>
                  <StartBoundary>{inicio}</StartBoundary>
                  <Enabled>true</Enabled>
                </TimeTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>S-1-5-18</UserId>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>true</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT1M</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{exe}</Command>
                  <Arguments>--vigia</Arguments>
                </Exec>
              </Actions>
            </Task>
            """;

        var tmp = Path.Combine(Path.GetTempPath(), $"foco-vigia-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(tmp, xml, Encoding.Unicode);
            var (cod, saida) = ExecutarSchtasks($"/Create /TN \"{nomeTarefa}\" /XML \"{tmp}\" /F");
            if (cod != 0)
                throw new InvalidOperationException($"Falha ao criar tarefa vigia {nomeTarefa} (código {cod}): {saida}");
        }
        finally
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
        }
    }

    public void RemoverTarefaVigia(string nomeTarefa)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("remoção da tarefa vigia");
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(nomeTarefa);
        var del = ExecutarSchtasks($"/Delete /TN \"{nomeTarefa}\" /F");
        if (del.Codigo != 0 && !EhSaidaTarefaInexistente(del.Saida))
            throw new InvalidOperationException($"Falha operacional ao remover tarefa vigia {nomeTarefa} (código {del.Codigo}): {del.Saida}");

        var (cod, saida) = ExecutarSchtasks($"/Query /TN \"{nomeTarefa}\"");
        if (cod == 0)
            throw new InvalidOperationException($"Tarefa vigia {nomeTarefa} ainda existe após remoção: {saida}");
        if (!EhSaidaTarefaInexistente(saida))
            throw new InvalidOperationException($"Falha operacional ao confirmar ausência da tarefa vigia {nomeTarefa} (código {cod}): {saida}");
    }

    internal static bool EhSaidaTarefaInexistente(string? saida)
    {
        if (string.IsNullOrWhiteSpace(saida)) return false;
        return saida.Contains("cannot find the file specified", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("cannot find the path specified", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("the system cannot find", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("the specified task name", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("não pode encontrar o arquivo", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("não pode encontrar o caminho", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("pode encontrar o arquivo", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("pode encontrar o caminho", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("o sistema não pode encontrar", StringComparison.OrdinalIgnoreCase)
            || saida.Contains("não existe", StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContemSecaoOwner(string sddl)
    {
        var profundidade = 0;
        for (var i = 0; i < sddl.Length - 1; i++)
        {
            var c = sddl[i];
            if (c == '(') profundidade++;
            else if (c == ')' && profundidade > 0) profundidade--;
            else if (profundidade == 0 && c == 'O' && sddl[i + 1] == ':')
                return true;
        }
        return false;
    }

    internal static string DecodificarSaidaOem(byte[] bytes) => DecodificarSaida(bytes, CpOemcp);

    internal static string DecodificarSaida(byte[] bytes, uint codePage)
    {
        if (bytes.Length == 0) return "";
        if (!OperatingSystem.IsWindows()) return Encoding.UTF8.GetString(bytes);
        var chars = MultiByteToWideChar(codePage, 0, bytes, bytes.Length, null, 0);
        if (chars <= 0) return Encoding.UTF8.GetString(bytes);
        var buffer = new char[chars];
        var convertidos = MultiByteToWideChar(codePage, 0, bytes, bytes.Length, buffer, buffer.Length);
        return convertidos > 0 ? new string(buffer, 0, convertidos) : Encoding.UTF8.GetString(bytes);
    }

    private static (int Codigo, string Saida) ExecutarSchtasks(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            UseShellExecute = false,
        })!;
        // Sem using para evitar ObjectDisposedException se um filho retiver o pipe após o timeout.
        var msOut = new MemoryStream();
        var msErr = new MemoryStream();
        var copiaOut = p.StandardOutput.BaseStream.CopyToAsync(msOut);
        var copiaErr = p.StandardError.BaseStream.CopyToAsync(msErr);
        if (!p.WaitForExit(15_000)) { try { p.Kill(true); p.WaitForExit(2_000); } catch { } }
        try { Task.WhenAll(copiaOut, copiaErr).Wait(2_000); } catch { }
        var stdout = copiaOut.IsCompletedSuccessfully ? DecodificarSaidaOem(msOut.ToArray()) : "";
        var stderr = copiaErr.IsCompletedSuccessfully ? DecodificarSaidaOem(msErr.ToArray()) : "";
        return (p.ExitCode, stdout + stderr);
    }

    private static T ComServico<T>(string nomeServico, uint acesso, Func<IntPtr, T> acao)
    {
        var scm = OpenSCManagerW(null, null, ScManagerConnect);
        if (scm == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Falha ao abrir Service Control Manager.");
        try
        {
            var svc = OpenServiceW(scm, nomeServico, acesso);
            if (svc == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Falha ao abrir serviço {nomeServico}.");
            try
            {
                return acao(svc);
            }
            finally
            {
                CloseServiceHandle(svc);
            }
        }
        finally
        {
            CloseServiceHandle(scm);
        }
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenSCManagerW(string? machineName, string? databaseName, uint desiredAccess);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr OpenServiceW(IntPtr hScManager, string serviceName, uint desiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseServiceHandle(IntPtr hScObject);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool QueryServiceObjectSecurity(
        IntPtr hService, uint securityInformation, byte[]? securityDescriptor, uint bufSize, out uint bytesNeeded);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetServiceObjectSecurity(
        IntPtr hService, uint securityInformation, IntPtr securityDescriptor);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertSecurityDescriptorToStringSecurityDescriptorW(
        byte[] securityDescriptor, uint requestedStringRevision, uint securityInformation,
        out IntPtr stringSecurityDescriptor, out uint stringSecurityDescriptorLen);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(
        string stringSecurityDescriptor, uint stringRevision,
        out IntPtr securityDescriptor, out uint securityDescriptorSize);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int MultiByteToWideChar(
        uint codePage, uint dwFlags, byte[] lpMultiByteStr, int cbMultiByte,
        [Out] char[]? lpWideCharStr, int cchWideChar);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool GetKernelObjectSecurity(IntPtr handle, uint info, [Out] byte[]? dados, uint tamanho, out uint necessario);

    [DllImport("advapi32.dll", EntryPoint = "SetKernelObjectSecurity", SetLastError = true)]
    private static extern bool RestaurarDacl(IntPtr handle, uint info, byte[] dados);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetCurrentProcess();

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetKernelObjectSecurity(IntPtr handle, uint securityInformation, IntPtr securityDescriptor);
}

/// <summary>
/// Aplica e reverte as 4 camadas de endurecimento do W08 (SDDL do serviço, ACL do hosts, SafeBoot\Network e tarefa vigia)
/// usando manifesto atômico vinculado estritamente ao ambiente, backup imutável dos descritores originais,
/// fallback seguro conhecido do Windows e coordenação de posse da ACL compartilhada do hosts entre PROD e DEV.
/// </summary>
public sealed class AplicadorEndurecimento
{
    private const int VersaoSchemaManifesto = 2;
    private const int VersaoSchemaCoordenacao = 1;
    private static readonly JsonSerializerOptions OpcoesJson = new() { WriteIndented = true };

    private readonly string _caminhoManifesto;
    private readonly string _caminhoBackup;
    private readonly string _caminhoCoordenacaoHosts;
    private readonly ConfigServico _config;
    private readonly string _caminhoExe;
    private readonly ISistemaEndurecimento _sistema;
    private readonly Action<string> _log;
    private BackupOriginaisData? _originaisDaSessao;
    private bool _limpezaConfirmadaSemManifesto;
    private (int Pid, bool Endurecida)? _estadoDaclProcesso;
    internal TimeSpan TimeoutTravaCoordenacao { get; init; } = TimeSpan.FromSeconds(5);
    internal Func<int> ObterPidAtual { get; init; } = static () => Environment.ProcessId;

    public AplicadorEndurecimento(
        string caminhoManifesto,
        ConfigServico config,
        string caminhoExe,
        ISistemaEndurecimento sistema,
        Action<string>? log = null,
        string? caminhoCoordenacaoHosts = null)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(config.NomeServico);
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(config.NomeTarefaVigia);
        if (sistema is SistemaEndurecimentoWindows)
            ContextoExecucao.ExigirAutorizacaoSistemaReal("aplicador de endurecimento real");

        _caminhoManifesto = Path.GetFullPath(caminhoManifesto);
        var dirMan = Path.GetDirectoryName(_caminhoManifesto) ?? AppContext.BaseDirectory;
        var baseNome = Path.GetFileNameWithoutExtension(_caminhoManifesto);
        _caminhoBackup = Path.Combine(dirMan, baseNome + ".backup.json");

        var usaPastaDoConfig = string.Equals(
            dirMan.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            Path.GetFullPath(config.PastaDados).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase);
        var pastaCoord = usaPastaDoConfig
            ? Path.Combine(Path.GetDirectoryName(dirMan) ?? dirMan, "FocoCompartilhado")
            : dirMan;
        _caminhoCoordenacaoHosts = Path.GetFullPath(
            caminhoCoordenacaoHosts ?? Path.Combine(pastaCoord, "hosts-acl-coordenacao.json"));

        _config = config;
        _caminhoExe = Path.GetFullPath(caminhoExe);
        _sistema = sistema;
        _log = log ?? (_ => { });
    }

    internal bool PermitidoNoMotor => _config.EhDev; // W08 suspensa em produção até resolver R4.

    private string AmbienteAtual => _config.EhDev ? "Dev" : "Producao";

    private void ExigirAutorizacaoSeReal()
    {
        if (_sistema is SistemaEndurecimentoWindows)
            ContextoExecucao.ExigirAutorizacaoSistemaReal("operação real de endurecimento");
    }

    public bool TemPendenciasDeLimpeza()
    {
        ExigirAutorizacaoSeReal();
        if (File.Exists(_caminhoManifesto) || File.Exists(_caminhoBackup))
            return true;
        if (_sistema.SafeBootPresenteOuParcial(_config.NomeServico)
            || _sistema.TarefaVigiaPresenteOuParcial(_config.NomeTarefaVigia))
            return true;
        if (_sistema.ServicoExiste(_config.NomeServico)
            && MontadorEndurecimento.EhSddlServicoEndurecido(_sistema.ObterSddlServico(_config.NomeServico)))
            return true;
        try
        {
            return ComTravaCoordenacao(() =>
            {
                var coord = CarregarCoordenacao();
                if (coord is not null && coord.AmbientesAtivos.Contains(AmbienteAtual))
                    return true;
                // Se outro ambiente está explicitamente no controle exclusivo da ACL do hosts, não é pendência deste ambiente.
                if (coord is not null && coord.AmbientesAtivos.Count > 0)
                    return false;
                return _sistema.EstaHostsComAclEndurecida();
            });
        }
        catch (TimeoutException e)
        {
            _log($"endurecimento: não foi possível adquirir trava de coordenação para checar pendências ({e.Message}); tratando como pendente.");
            return true;
        }
    }

    // Serviço e recuperação são processos diferentes. A trava do ambiente
    // vem sempre antes da trava compartilhada do hosts e inclui a releitura.
    private ResultadoEndurecimento ComTravaManifesto(Func<ResultadoEndurecimento> operacao)
    {
        ExigirAutorizacaoSeReal();
        try
        {
            return ComTravaArquivo(Path.ChangeExtension(_caminhoManifesto, ".operacao.lock"), operacao);
        }
        catch (TimeoutException)
        {
            _log("endurecimento: manifesto ocupado, operação pendente para o próximo ciclo.");
            return new(false, 1);
        }
    }

    public ResultadoEndurecimento Aplicar() => ComTravaManifesto(AplicarInterno);

    private BackupOriginaisData? OriginaisPendentes()
    {
        // Sob a trava do ambiente, o vigia pode já ter concluído a limpeza.
        // A cópia em memória só vale enquanto restar algo daquela sessão.
        if (_originaisDaSessao is not null && !TemPendenciasDeLimpeza())
            _originaisDaSessao = null;
        return CarregarBackup() ?? _originaisDaSessao;
    }

    private ResultadoEndurecimento AplicarInterno()
    {
        _limpezaConfirmadaSemManifesto = false;
        var backup = OriginaisPendentes();
        var manifesto = CarregarManifesto() ?? NovoManifestoVazio();
        var alterou = false;
        var erros = 0;

        // 1. SDDL do serviço
        try
        {
            var sddlAtual = _sistema.ObterSddlServico(_config.NomeServico);
            if (!MontadorEndurecimento.EhSddlServicoEndurecido(sddlAtual))
            {
                var orig = manifesto.SddlServicoOriginal ?? backup?.SddlServicoOriginal ?? sddlAtual;
                if (!MontadorEndurecimento.EhSddlServicoValido(orig))
                    throw new InvalidDataException("SDDL original do serviço não recuperável.");
                backup = GarantirBackupOriginal(backup, sddlServico: orig, sddlHosts: null);
                if (manifesto.SddlServicoOriginal != orig)
                {
                    var proximo = manifesto with { SddlServicoOriginal = orig };
                    SalvarManifesto(proximo);
                    manifesto = proximo;
                }
                _sistema.AplicarSddlServico(_config.NomeServico, MontadorEndurecimento.SddlServicoEndurecido(sddlAtual));
                alterou = true;
            }
            else if (manifesto.SddlServicoOriginal is null)
            {
                // Uma ACL já restritiva pode ser a configuração administrativa original.
                var sddlBackup = backup?.SddlServicoOriginal ?? sddlAtual;
                backup = GarantirBackupOriginal(backup, sddlBackup, null);
                var proximo = manifesto with { SddlServicoOriginal = sddlBackup };
                SalvarManifesto(proximo);
                manifesto = proximo;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao endurecer SDDL do serviço {_config.NomeServico}: {e.Message}");
        }

        // 1b. DACL do processo atual (desacoplada do SDDL no SCM para garantir proteção após reinício pelo SCM)
        try
        {
            var pidAtual = ObterPidAtual();
            if (_estadoDaclProcesso != (pidAtual, true))
            {
                _sistema.AplicarDaclProcessoAtual(endurecer: true);
                _estadoDaclProcesso = (pidAtual, true);
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao endurecer DACL do processo atual {_config.NomeServico}: {e.Message}");
        }

        // 2. ACL do hosts (coordenada entre PROD e DEV)
        try
        {
            ComTravaCoordenacao(() =>
            {
                var coord = CarregarCoordenacao() ?? new CoordenacaoHostsData();
                var jaEndurecido = _sistema.EstaHostsComAclEndurecida();
                var orig = manifesto.SddlHostsOriginal ?? backup?.SddlHostsOriginal ?? coord.SddlHostsOriginal;

                if (!jaEndurecido)
                {
                    orig ??= _sistema.ObterSddlHosts();
                    if (!EndurecimentoHosts.EhSddlValido(orig))
                        throw new InvalidDataException("ACL original do hosts não recuperável.");
                    backup = GarantirBackupOriginal(backup, sddlServico: null, sddlHosts: orig);
                    if (manifesto.SddlHostsOriginal != orig)
                    {
                        var proximo = manifesto with { SddlHostsOriginal = orig };
                        SalvarManifesto(proximo);
                        manifesto = proximo;
                    }
                    coord = coord with
                    {
                        SddlHostsOriginal = coord.SddlHostsOriginal ?? orig,
                        AmbientesAtivos = [.. coord.AmbientesAtivos, AmbienteAtual]
                    };
                    SalvarCoordenacao(coord);
                    _sistema.AplicarAclHostsEndurecida();
                    alterou = true;
                }
                else
                {
                    if (orig is not null)
                    {
                        backup = GarantirBackupOriginal(backup, sddlServico: null, sddlHosts: orig);
                        if (manifesto.SddlHostsOriginal is null)
                        {
                            var proximo = manifesto with { SddlHostsOriginal = orig };
                            SalvarManifesto(proximo);
                            manifesto = proximo;
                        }
                    }

                    if (!coord.AmbientesAtivos.Contains(AmbienteAtual))
                    {
                        coord = coord with
                        {
                            SddlHostsOriginal = coord.SddlHostsOriginal ?? orig,
                            AmbientesAtivos = [.. coord.AmbientesAtivos, AmbienteAtual]
                        };
                        SalvarCoordenacao(coord);
                    }
                }
            });
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao endurecer ACL do hosts: {e.Message}");
        }

        // 3. SafeBoot\Network
        try
        {
            if (!_sistema.SafeBootExiste(_config.NomeServico))
            {
                if (!manifesto.SafeBootCriado || manifesto.NomeSafeBoot != _config.NomeServico)
                {
                    var proximo = manifesto with { SafeBootCriado = true, NomeSafeBoot = _config.NomeServico };
                    SalvarManifesto(proximo);
                    manifesto = proximo;
                }
                _sistema.GarantirSafeBoot(_config.NomeServico);
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao registrar SafeBoot para {_config.NomeServico}: {e.Message}");
        }

        // 4. Tarefa agendada vigia (SYSTEM)
        try
        {
            if (!_sistema.TarefaVigiaExiste(_config.NomeTarefaVigia, _caminhoExe))
            {
                if (!manifesto.TarefaVigiaCriada || manifesto.NomeTarefaVigia != _config.NomeTarefaVigia)
                {
                    var proximo = manifesto with { TarefaVigiaCriada = true, NomeTarefaVigia = _config.NomeTarefaVigia };
                    SalvarManifesto(proximo);
                    manifesto = proximo;
                }
                _sistema.GarantirTarefaVigia(_config.NomeTarefaVigia, _config.NomeServico, _caminhoExe);
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao criar tarefa vigia {_config.NomeTarefaVigia}: {e.Message}");
        }

        return new(alterou, erros);
    }

    public ResultadoEndurecimento Reverter(bool podeRemoverTarefaVigia = true) =>
        ComTravaManifesto(() => ReverterInterno(podeRemoverTarefaVigia));

    private ResultadoEndurecimento ReverterInterno(bool podeRemoverTarefaVigia)
    {
        var pidAtual = ObterPidAtual();
        var existeManifesto = File.Exists(_caminhoManifesto);
        var existeBackup = File.Exists(_caminhoBackup);
        if (!existeManifesto && !existeBackup && _limpezaConfirmadaSemManifesto && _estadoDaclProcesso != (pidAtual, true))
            return new(false, 0);

        var backup = OriginaisPendentes();
        var manifesto = CarregarManifesto();
        var alterou = false;
        var erros = 0;

        // 1. SDDL do serviço (usa manifesto -> backup -> cópia da sessão, sempre conferindo equivalência real)
        try
        {
            var servicoExiste = _sistema.ServicoExiste(_config.NomeServico);
            if (manifesto?.SddlServicoOriginal is { } sddlSvc)
            {
                if (servicoExiste)
                {
                    var sddlAtual = _sistema.ObterSddlServico(_config.NomeServico);
                    if (!MontadorEndurecimento.SddlServicoEquivalente(sddlAtual, sddlSvc))
                    {
                        _sistema.AplicarSddlServico(_config.NomeServico, sddlSvc);
                        var sddlRelido = _sistema.ObterSddlServico(_config.NomeServico);
                        if (!MontadorEndurecimento.SddlServicoEquivalente(sddlRelido, sddlSvc))
                            throw new InvalidOperationException($"SDDL do serviço {_config.NomeServico} após restauração diverge do alvo esperado.");
                        alterou = true;
                    }
                }
                var proximo = manifesto with { SddlServicoOriginal = null };
                SalvarManifestoOuApagar(proximo);
                manifesto = proximo;
            }
            else if (servicoExiste)
            {
                var sddlAtual = _sistema.ObterSddlServico(_config.NomeServico);
                if (backup?.SddlServicoOriginal is { } sddlBackup)
                {
                    if (!MontadorEndurecimento.SddlServicoEquivalente(sddlAtual, sddlBackup))
                    {
                        _sistema.AplicarSddlServico(_config.NomeServico, sddlBackup);
                        var sddlRelido = _sistema.ObterSddlServico(_config.NomeServico);
                        if (!MontadorEndurecimento.SddlServicoEquivalente(sddlRelido, sddlBackup))
                            throw new InvalidOperationException($"SDDL do serviço {_config.NomeServico} após restauração via backup diverge do original.");
                        alterou = true;
                        _log($"endurecimento: SDDL do serviço {_config.NomeServico} restaurado via backup.");
                    }
                }
                else if (MontadorEndurecimento.EhSddlServicoEndurecido(sddlAtual))
                {
                    throw new InvalidDataException("SDDL do serviço sem original comprovado. Permissões preservadas.");
                }
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao restaurar SDDL do serviço {_config.NomeServico}: {e.Message}");
        }

        // 1b. DACL do processo atual (restaura se foi endurecida neste PID)
        try
        {
            if (_estadoDaclProcesso == (pidAtual, true))
            {
                _sistema.AplicarDaclProcessoAtual(endurecer: false);
                _estadoDaclProcesso = (pidAtual, false);
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao restaurar DACL do processo atual {_config.NomeServico}: {e.Message}");
        }

        // 2. ACL do hosts (coordenação PROD/DEV + backup, sempre conferindo equivalência real)
        try
        {
            ComTravaCoordenacao(() =>
            {
                var coord = CarregarCoordenacao();
                var restantes = coord is null
                    ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                    : new HashSet<string>(coord.AmbientesAtivos.Where(a => !string.Equals(a, AmbienteAtual, StringComparison.OrdinalIgnoreCase)),
                        StringComparer.OrdinalIgnoreCase);

                if (restantes.Count > 0)
                {
                    var coordAtualizada = coord! with { AmbientesAtivos = restantes };
                    SalvarCoordenacao(coordAtualizada);
                    if (manifesto is not null && manifesto.SddlHostsOriginal is not null)
                    {
                        var proximo = manifesto with { SddlHostsOriginal = null };
                        SalvarManifestoOuApagar(proximo);
                        manifesto = proximo;
                    }
                    return;
                }

                var sddlOriginal = manifesto?.SddlHostsOriginal ?? backup?.SddlHostsOriginal ?? coord?.SddlHostsOriginal;
                var sddlAtual = _sistema.ObterSddlHosts();
                if (sddlOriginal is not null)
                {
                    if (!EndurecimentoHosts.SddlEquivalente(sddlAtual, sddlOriginal))
                    {
                        _sistema.AplicarSddlHosts(sddlOriginal);
                        var sddlRelido = _sistema.ObterSddlHosts();
                        if (!EndurecimentoHosts.SddlEquivalente(sddlRelido, sddlOriginal))
                            throw new InvalidOperationException("ACL do arquivo hosts após restauração diverge do alvo esperado.");
                        alterou = true;
                        if (manifesto?.SddlHostsOriginal is null)
                            _log("endurecimento: ACL do hosts restaurada via backup/coordenação.");
                    }
                }
                else if (_sistema.EstaHostsComAclEndurecida())
                {
                    throw new InvalidDataException("ACL do hosts sem original comprovado. Permissões preservadas.");
                }

                if (File.Exists(_caminhoCoordenacaoHosts))
                    File.Delete(_caminhoCoordenacaoHosts);

                if (manifesto is not null && manifesto.SddlHostsOriginal is not null)
                {
                    var proximo = manifesto with { SddlHostsOriginal = null };
                    SalvarManifestoOuApagar(proximo);
                    manifesto = proximo;
                }
            });
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao restaurar ACL do hosts: {e.Message}");
        }

        // 3. SafeBoot\Network (sempre vinculado ao nome do serviço deste ambiente)
        try
        {
            if (manifesto?.SafeBootCriado == true || _sistema.SafeBootPresenteOuParcial(_config.NomeServico))
            {
                _sistema.RemoverSafeBoot(_config.NomeServico);
                if (_sistema.SafeBootPresenteOuParcial(_config.NomeServico))
                    throw new InvalidOperationException($"Chave SafeBoot de {_config.NomeServico} permaneceu presente após remoção.");
                if (manifesto is not null)
                {
                    var proximo = manifesto with { SafeBootCriado = false, NomeSafeBoot = null };
                    SalvarManifestoOuApagar(proximo);
                    manifesto = proximo;
                }
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao remover SafeBoot de {_config.NomeServico}: {e.Message}");
        }

        // 4. Tarefa vigia (somente se todas as demais camadas terminaram com 0 erros e remoção foi autorizada)
        if (erros == 0 && podeRemoverTarefaVigia)
        {
            try
            {
                // A tarefa ainda pode repetir uma exclusão negada.
                File.Delete(_caminhoBackup);
                if (manifesto?.TarefaVigiaCriada == true || _sistema.TarefaVigiaPresenteOuParcial(_config.NomeTarefaVigia))
                {
                    _sistema.RemoverTarefaVigia(_config.NomeTarefaVigia);
                    if (_sistema.TarefaVigiaPresenteOuParcial(_config.NomeTarefaVigia))
                        throw new IOException("Tarefa vigia ainda presente após exclusão.");
                    if (manifesto is not null)
                    {
                        var proximo = manifesto with { TarefaVigiaCriada = false, NomeTarefaVigia = null };
                        SalvarManifestoOuApagar(proximo);
                        manifesto = proximo;
                    }
                    alterou = true;
                }
            }
            catch (Exception e)
            {
                erros++;
                _log($"falha ao remover tarefa vigia {_config.NomeTarefaVigia}: {e.Message}");
            }
        }
        else if (manifesto?.TarefaVigiaCriada == true || _sistema.TarefaVigiaPresenteOuParcial(_config.NomeTarefaVigia))
        {
            _log($"endurecimento: tarefa vigia {_config.NomeTarefaVigia} preservada para retentativa (erros={erros}, podeRemover={podeRemoverTarefaVigia}).");
        }

        if (erros == 0 && podeRemoverTarefaVigia && !File.Exists(_caminhoManifesto))
        {
            _originaisDaSessao = null;
            _limpezaConfirmadaSemManifesto = true;
        }

        return new(alterou, erros);
    }

    private ManifestoEndurecimentoData NovoManifestoVazio() =>
        new() { Versao = VersaoSchemaManifesto, Ambiente = AmbienteAtual, NomeServico = _config.NomeServico };

    private ManifestoEndurecimentoData? CarregarManifesto()
    {
        if (!File.Exists(_caminhoManifesto)) return null;
        try
        {
            var json = File.ReadAllText(_caminhoManifesto, Encoding.UTF8);
            var m = JsonSerializer.Deserialize<ManifestoEndurecimentoData>(json)
                ?? throw new JsonException("manifesto nulo");
            ValidarManifestoParaAmbiente(m);
            return m;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            _log($"endurecimento-manifesto.json inválido ou incompatível com {AmbienteAtual} ({e.Message}); movendo para .corrompido.");
            QuarentenarArquivo(_caminhoManifesto);
            return null;
        }
    }

    private void ValidarManifestoParaAmbiente(ManifestoEndurecimentoData m)
    {
        if (m.Versao != VersaoSchemaManifesto)
            throw new InvalidDataException($"versão de manifesto inválida ({m.Versao}).");
        if (!string.Equals(m.Ambiente, AmbienteAtual, StringComparison.Ordinal))
            throw new InvalidDataException($"ambiente do manifesto '{m.Ambiente}' diverge de '{AmbienteAtual}'.");
        if (!string.Equals(m.NomeServico, _config.NomeServico, StringComparison.Ordinal))
            throw new InvalidDataException($"nome do serviço '{m.NomeServico}' diverge de '{_config.NomeServico}'.");
        if (m.NomeSafeBoot is not null && !string.Equals(m.NomeSafeBoot, _config.NomeServico, StringComparison.Ordinal))
            throw new InvalidDataException($"SafeBoot '{m.NomeSafeBoot}' pertence a outro ambiente.");
        if (m.NomeTarefaVigia is not null && !string.Equals(m.NomeTarefaVigia, _config.NomeTarefaVigia, StringComparison.Ordinal))
            throw new InvalidDataException($"tarefa vigia '{m.NomeTarefaVigia}' pertence a outro ambiente.");
        if (m.SddlServicoOriginal is not null && !MontadorEndurecimento.EhSddlServicoValido(m.SddlServicoOriginal))
            throw new InvalidDataException("SDDL original de serviço inválido.");
        if (m.SddlHostsOriginal is not null && !EndurecimentoHosts.EhSddlValido(m.SddlHostsOriginal))
            throw new InvalidDataException("SDDL original de hosts inválido.");
        if (m.SddlServicoOriginal is null && m.SddlHostsOriginal is null && !m.SafeBootCriado && !m.TarefaVigiaCriada)
            throw new InvalidDataException("manifesto sem nenhuma camada registrada.");
    }

    private BackupOriginaisData? CarregarBackup()
    {
        if (!File.Exists(_caminhoBackup)) return null;
        try
        {
            var json = File.ReadAllText(_caminhoBackup, Encoding.UTF8);
            var b = JsonSerializer.Deserialize<BackupOriginaisData>(json)
                ?? throw new JsonException("backup nulo");
            if (b.Versao != VersaoSchemaManifesto
                || !string.Equals(b.Ambiente, AmbienteAtual, StringComparison.Ordinal)
                || !string.Equals(b.NomeServico, _config.NomeServico, StringComparison.Ordinal)
                || (b.SddlServicoOriginal is null && b.SddlHostsOriginal is null))
            {
                throw new InvalidDataException("schema ou ambiente do backup inválido.");
            }
            if (b.SddlServicoOriginal is not null && !MontadorEndurecimento.EhSddlServicoValido(b.SddlServicoOriginal))
                throw new InvalidDataException("SDDL original de serviço no backup inválido.");
            if (b.SddlHostsOriginal is not null && !EndurecimentoHosts.EhSddlValido(b.SddlHostsOriginal))
                throw new InvalidDataException("SDDL original de hosts no backup inválido.");
            return b;
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            _log($"backup de endurecimento inválido ({e.Message}); movendo para .corrompido.");
            QuarentenarArquivo(_caminhoBackup);
            return null;
        }
    }

    private BackupOriginaisData GarantirBackupOriginal(BackupOriginaisData? atual, string? sddlServico, string? sddlHosts)
    {
        var novoSvc = atual?.SddlServicoOriginal ?? sddlServico;
        var novoHosts = atual?.SddlHostsOriginal ?? sddlHosts;
        if (atual is not null && novoSvc == atual.SddlServicoOriginal && novoHosts == atual.SddlHostsOriginal)
            return atual;

        var proximo = new BackupOriginaisData
        {
            Versao = VersaoSchemaManifesto,
            Ambiente = AmbienteAtual,
            NomeServico = _config.NomeServico,
            SddlServicoOriginal = novoSvc,
            SddlHostsOriginal = novoHosts
        };
        GravarJsonAtomico(_caminhoBackup, proximo);
        _originaisDaSessao = proximo;
        return proximo;
    }

    private CoordenacaoHostsData? CarregarCoordenacao()
    {
        if (!File.Exists(_caminhoCoordenacaoHosts)) return null;
        try
        {
            var json = File.ReadAllText(_caminhoCoordenacaoHosts, Encoding.UTF8);
            var c = JsonSerializer.Deserialize<CoordenacaoHostsData>(json)
                ?? throw new JsonException("coordenação nula");
            if (c.Versao != VersaoSchemaCoordenacao)
                throw new InvalidDataException($"versão de coordenação inválida ({c.Versao}).");
            if (c.SddlHostsOriginal is not null && !EndurecimentoHosts.EhSddlValido(c.SddlHostsOriginal))
                throw new InvalidDataException("SDDL original de hosts na coordenação inválido.");
            return new CoordenacaoHostsData
            {
                Versao = VersaoSchemaCoordenacao,
                SddlHostsOriginal = c.SddlHostsOriginal,
                AmbientesAtivos = new HashSet<string>(c.AmbientesAtivos ?? [], StringComparer.OrdinalIgnoreCase)
            };
        }
        catch (Exception e) when (e is JsonException or InvalidDataException)
        {
            _log($"arquivo de coordenação de ACL do hosts inválido ({e.Message}); movendo para .corrompido.");
            QuarentenarArquivo(_caminhoCoordenacaoHosts);
            return null;
        }
    }

    private void SalvarCoordenacao(CoordenacaoHostsData coord) =>
        GravarJsonAtomico(_caminhoCoordenacaoHosts, coord);

    private void QuarentenarArquivo(string caminho)
    {
        try { File.Move(caminho, caminho + ".corrompido", overwrite: true); }
        catch (IOException ex) { _log($"falha ao mover arquivo corrompido ({caminho}): {ex.Message}"); }
    }

    private void SalvarManifesto(ManifestoEndurecimentoData manifesto) =>
        GravarJsonAtomico(_caminhoManifesto, manifesto);

    private void SalvarManifestoOuApagar(ManifestoEndurecimentoData manifesto)
    {
        if (manifesto.SddlServicoOriginal is null
            && manifesto.SddlHostsOriginal is null
            && !manifesto.SafeBootCriado
            && !manifesto.TarefaVigiaCriada)
        {
            if (File.Exists(_caminhoManifesto)) File.Delete(_caminhoManifesto);
        }
        else
        {
            SalvarManifesto(manifesto);
        }
    }

    private static void GravarJsonAtomico<T>(string caminho, T dados)
    {
        var dir = Path.GetDirectoryName(caminho);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            .GetBytes(JsonSerializer.Serialize(dados, OpcoesJson));
        var tmp = caminho + ".foco.tmp";
        var aberto = false;
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                aberto = true;
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }
            if (File.Exists(caminho))
                File.Replace(tmp, caminho, null);
            else
                File.Move(tmp, caminho);
        }
        finally
        {
            if (aberto && File.Exists(tmp)) try { File.Delete(tmp); } catch { }
        }
    }

    private void ComTravaCoordenacao(Action acao) =>
        ComTravaCoordenacao(() => { acao(); return true; });

    private T ComTravaCoordenacao<T>(Func<T> func) =>
        ComTravaArquivo(_caminhoCoordenacaoHosts + ".lock", func);

    private T ComTravaArquivo<T>(string caminhoTrava, Func<T> func)
    {
        var dir = Path.GetDirectoryName(caminhoTrava);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var sw = Stopwatch.StartNew();
        while (true)
        {
            FileStream trava;
            try
            {
                trava = new FileStream(caminhoTrava, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (sw.Elapsed < TimeoutTravaCoordenacao)
            {
                Thread.Sleep(25);
                continue;
            }
            catch (IOException e)
            {
                throw new TimeoutException(
                    $"Tempo esgotado ({TimeoutTravaCoordenacao.TotalSeconds:F1} s) ao aguardar trava exclusiva de coordenação: {e.Message}",
                    e);
            }
            using (trava) return func();
        }
    }

    private sealed record ManifestoEndurecimentoData
    {
        public int Versao { get; init; } = VersaoSchemaManifesto;
        public string Ambiente { get; init; } = "";
        public string NomeServico { get; init; } = "";
        public string? SddlServicoOriginal { get; init; }
        public string? SddlHostsOriginal { get; init; }
        public bool SafeBootCriado { get; init; }
        public string? NomeSafeBoot { get; init; }
        public bool TarefaVigiaCriada { get; init; }
        public string? NomeTarefaVigia { get; init; }
    }

    private sealed record BackupOriginaisData
    {
        public int Versao { get; init; } = VersaoSchemaManifesto;
        public string Ambiente { get; init; } = "";
        public string NomeServico { get; init; } = "";
        public string? SddlServicoOriginal { get; init; }
        public string? SddlHostsOriginal { get; init; }
    }

    private sealed record CoordenacaoHostsData
    {
        public int Versao { get; init; } = VersaoSchemaCoordenacao;
        public string? SddlHostsOriginal { get; init; }
        public HashSet<string> AmbientesAtivos { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    }
}
