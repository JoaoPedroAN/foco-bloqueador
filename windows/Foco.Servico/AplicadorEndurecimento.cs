using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using System.Security.AccessControl;
using System.Text;
using System.Text.Json;
using Foco.Nucleo;
using Microsoft.Win32;

namespace Foco.Servico;

public sealed record ResultadoEndurecimento(bool Alterou, int Erros);

public interface ISistemaEndurecimento
{
    string ObterSddlServico(string nomeServico);
    void AplicarSddlServico(string nomeServico, string sddl);
    string ObterSddlHosts();
    bool EstaHostsComAclEndurecida();
    void AplicarAclHostsEndurecida();
    void AplicarSddlHosts(string sddl);
    bool SafeBootExiste(string nomeServico);
    void GarantirSafeBoot(string nomeServico);
    void RemoverSafeBoot(string nomeServico);
    bool TarefaVigiaExiste(string nomeTarefa, string caminhoExe);
    void GarantirTarefaVigia(string nomeTarefa, string nomeServico, string caminhoExe);
    void RemoverTarefaVigia(string nomeTarefa);
}

/// <summary>
/// Adaptador real de endurecimento no Windows (SDDL do serviço, ACL do hosts, SafeBoot\Network e Tarefa Agendada SYSTEM).
/// Recusa instanciar fora do serviço ou do GitHub Actions sem <paramref name="permitirSistemaReal"/>.
/// </summary>
public sealed class SistemaEndurecimentoWindows : ISistemaEndurecimento
{
    private const string CaminhoSafeBootNetwork = @"SYSTEM\CurrentControlSet\Control\SafeBoot\Network";
    private const uint ScManagerConnect = 0x0001;
    private const uint ReadControl = 0x00020000;
    private const uint WriteDac = 0x00040000;
    private const uint DaclSecurityInformation = 0x00000004;
    private const uint SddlRevision1 = 1;
    private const int ErrorInsufficientBuffer = 122;

    private readonly string _caminhoHosts;

    public SistemaEndurecimentoWindows(bool permitirSistemaReal = false)
        : this(permitirSistemaReal, Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), null) { }

    public SistemaEndurecimentoWindows(bool permitirSistemaReal, string? valorGithubActions, string? caminhoHosts = null)
    {
        if (!permitirSistemaReal && valorGithubActions != "true")
            throw new InvalidOperationException("Recusado: endurecimento real no sistema só é permitido no serviço ou no GitHub Actions.");
        _caminhoHosts = Path.GetFullPath(caminhoHosts ?? AplicadorHosts.CaminhoHostsDoWindows);
    }

    public string ObterSddlServico(string nomeServico)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        return ComServico(nomeServico, ReadControl, svc =>
        {
            QueryServiceObjectSecurity(svc, DaclSecurityInformation, null, 0, out var necessario);
            var err = Marshal.GetLastWin32Error();
            if (err != ErrorInsufficientBuffer || necessario == 0)
                throw new Win32Exception(err, $"Falha ao consultar tamanho do descritor de segurança de {nomeServico}.");

            var buf = new byte[necessario];
            if (!QueryServiceObjectSecurity(svc, DaclSecurityInformation, buf, (uint)buf.Length, out _))
                throw new Win32Exception(Marshal.GetLastWin32Error(), $"Falha ao ler descritor de segurança de {nomeServico}.");

            if (!ConvertSecurityDescriptorToStringSecurityDescriptorW(buf, SddlRevision1, DaclSecurityInformation, out var ptr, out _))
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
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(sddl, SddlRevision1, out var sdPtr, out _))
            throw new Win32Exception(Marshal.GetLastWin32Error(), $"SDDL inválido para serviço {nomeServico}.");
        try
        {
            ComServico(nomeServico, WriteDac, svc =>
            {
                if (!SetServiceObjectSecurity(svc, DaclSecurityInformation, sdPtr))
                    throw new Win32Exception(Marshal.GetLastWin32Error(), $"Falha ao aplicar SDDL no serviço {nomeServico}.");
                return true;
            });
        }
        finally
        {
            LocalFree(sdPtr);
        }
    }

    public string ObterSddlHosts() =>
        new FileInfo(_caminhoHosts).GetAccessControl(AccessControlSections.Access)
            .GetSecurityDescriptorSddlForm(AccessControlSections.Access)
            ?? throw new InvalidOperationException("Não foi possível obter SDDL do hosts.");

    public bool EstaHostsComAclEndurecida() =>
        EndurecimentoHosts.EhSegurancaEndurecida(new FileInfo(_caminhoHosts).GetAccessControl(AccessControlSections.Access));

    public void AplicarAclHostsEndurecida() =>
        new FileInfo(_caminhoHosts).SetAccessControl(EndurecimentoHosts.CriarSeguranca());

    public void AplicarSddlHosts(string sddl)
    {
        var fs = new FileSecurity();
        fs.SetSecurityDescriptorSddlForm(sddl, AccessControlSections.Access);
        new FileInfo(_caminhoHosts).SetAccessControl(fs);
    }

    public bool SafeBootExiste(string nomeServico)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.OpenSubKey($@"{CaminhoSafeBootNetwork}\{nomeServico}", writable: false);
        return k is not null && string.Equals(k.GetValue("") as string, "Service", StringComparison.Ordinal);
    }

    public void GarantirSafeBoot(string nomeServico)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var k = hklm.CreateSubKey($@"{CaminhoSafeBootNetwork}\{nomeServico}", writable: true)
            ?? throw new InvalidOperationException($"Não foi possível criar chave SafeBoot para {nomeServico}.");
        k.SetValue("", "Service", RegistryValueKind.String);
    }

    public void RemoverSafeBoot(string nomeServico)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var net = hklm.OpenSubKey(CaminhoSafeBootNetwork, writable: true);
        net?.DeleteSubKeyTree(nomeServico, throwOnMissingSubKey: false);
    }

    public bool TarefaVigiaExiste(string nomeTarefa, string caminhoExe)
    {
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(nomeTarefa);
        var (cod, saida) = ExecutarSchtasks($"/Query /TN \"{nomeTarefa}\" /XML");
        if (cod != 0) return false;
        return saida.Contains("--vigia", StringComparison.Ordinal)
            && saida.Contains("S-1-5-18", StringComparison.OrdinalIgnoreCase)
            && saida.Contains("PT1M", StringComparison.OrdinalIgnoreCase)
            && saida.Contains(Path.GetFullPath(caminhoExe), StringComparison.OrdinalIgnoreCase);
    }

    public void GarantirTarefaVigia(string nomeTarefa, string nomeServico, string caminhoExe)
    {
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
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(nomeTarefa);
        ExecutarSchtasks($"/Delete /TN \"{nomeTarefa}\" /F");
        var (cod, saida) = ExecutarSchtasks($"/Query /TN \"{nomeTarefa}\"");
        if (cod == 0)
            throw new InvalidOperationException($"Tarefa vigia {nomeTarefa} ainda existe após remoção: {saida}");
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
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(15_000)) { try { p.Kill(true); } catch { } }
        return (p.ExitCode, o.Result + e.Result);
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
}

/// <summary>
/// Aplica e reverte as 4 camadas de endurecimento do W08 (SDDL do serviço, ACL do hosts, SafeBoot\Network e tarefa vigia)
/// usando manifesto atômico em disco para garantir reversibilidade completa (R4) após reinício ou falha parcial.
/// </summary>
public sealed class AplicadorEndurecimento
{
    private static readonly JsonSerializerOptions OpcoesJson = new() { WriteIndented = true };

    private readonly string _caminhoManifesto;
    private readonly ConfigServico _config;
    private readonly string _caminhoExe;
    private readonly ISistemaEndurecimento _sistema;
    private readonly Action<string> _log;
    private bool _limpezaConfirmadaSemManifesto;

    public AplicadorEndurecimento(
        string caminhoManifesto,
        ConfigServico config,
        string caminhoExe,
        ISistemaEndurecimento sistema,
        Action<string>? log = null)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(config.NomeServico);
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(config.NomeTarefaVigia);
        _caminhoManifesto = Path.GetFullPath(caminhoManifesto);
        _config = config;
        _caminhoExe = Path.GetFullPath(caminhoExe);
        _sistema = sistema;
        _log = log ?? (_ => { });
    }

    public ResultadoEndurecimento Aplicar()
    {
        _limpezaConfirmadaSemManifesto = false;
        var manifesto = CarregarManifesto() ?? new ManifestoEndurecimentoData();
        var alterou = false;
        var erros = 0;

        // 1. SDDL do serviço
        try
        {
            var sddlAtual = _sistema.ObterSddlServico(_config.NomeServico);
            if (!MontadorEndurecimento.EhSddlServicoEndurecido(sddlAtual))
            {
                if (manifesto.SddlServicoOriginal is null)
                {
                    manifesto.SddlServicoOriginal = sddlAtual;
                    SalvarManifesto(manifesto);
                }
                _sistema.AplicarSddlServico(_config.NomeServico, MontadorEndurecimento.SddlServicoEndurecido(sddlAtual));
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao endurecer SDDL do serviço {_config.NomeServico}: {e.Message}");
        }

        // 2. ACL do hosts
        try
        {
            if (!_sistema.EstaHostsComAclEndurecida())
            {
                if (manifesto.SddlHostsOriginal is null)
                {
                    manifesto.SddlHostsOriginal = _sistema.ObterSddlHosts();
                    SalvarManifesto(manifesto);
                }
                _sistema.AplicarAclHostsEndurecida();
                alterou = true;
            }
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
                if (!manifesto.SafeBootCriado)
                {
                    manifesto.SafeBootCriado = true;
                    manifesto.NomeSafeBoot = _config.NomeServico;
                    SalvarManifesto(manifesto);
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
                if (!manifesto.TarefaVigiaCriada)
                {
                    manifesto.TarefaVigiaCriada = true;
                    manifesto.NomeTarefaVigia = _config.NomeTarefaVigia;
                    SalvarManifesto(manifesto);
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

    public ResultadoEndurecimento Reverter()
    {
        var existeManifesto = File.Exists(_caminhoManifesto);
        if (!existeManifesto && _limpezaConfirmadaSemManifesto)
            return new(false, 0);

        var manifesto = CarregarManifesto();
        var alterou = false;
        var erros = 0;

        if (manifesto?.SddlServicoOriginal is { } sddlSvc)
        {
            try
            {
                _sistema.AplicarSddlServico(_config.NomeServico, sddlSvc);
                manifesto.SddlServicoOriginal = null;
                SalvarManifestoOuApagar(manifesto);
                alterou = true;
            }
            catch (Exception e)
            {
                erros++;
                _log($"falha ao restaurar SDDL do serviço {_config.NomeServico}: {e.Message}");
            }
        }

        if (manifesto?.SddlHostsOriginal is { } sddlHosts)
        {
            try
            {
                _sistema.AplicarSddlHosts(sddlHosts);
                manifesto.SddlHostsOriginal = null;
                SalvarManifestoOuApagar(manifesto);
                alterou = true;
            }
            catch (Exception e)
            {
                erros++;
                _log($"falha ao restaurar ACL do hosts: {e.Message}");
            }
        }

        var nomeSafeBoot = manifesto?.NomeSafeBoot ?? _config.NomeServico;
        try
        {
            if (manifesto?.SafeBootCriado == true || _sistema.SafeBootExiste(nomeSafeBoot))
            {
                _sistema.RemoverSafeBoot(nomeSafeBoot);
                if (manifesto is not null)
                {
                    manifesto.SafeBootCriado = false;
                    manifesto.NomeSafeBoot = null;
                    SalvarManifestoOuApagar(manifesto);
                }
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao remover SafeBoot de {nomeSafeBoot}: {e.Message}");
        }

        var nomeTarefa = manifesto?.NomeTarefaVigia ?? _config.NomeTarefaVigia;
        try
        {
            if (manifesto?.TarefaVigiaCriada == true || _sistema.TarefaVigiaExiste(nomeTarefa, _caminhoExe))
            {
                _sistema.RemoverTarefaVigia(nomeTarefa);
                if (manifesto is not null)
                {
                    manifesto.TarefaVigiaCriada = false;
                    manifesto.NomeTarefaVigia = null;
                    SalvarManifestoOuApagar(manifesto);
                }
                alterou = true;
            }
        }
        catch (Exception e)
        {
            erros++;
            _log($"falha ao remover tarefa vigia {nomeTarefa}: {e.Message}");
        }

        if (erros == 0 && !File.Exists(_caminhoManifesto))
            _limpezaConfirmadaSemManifesto = true;

        return new(alterou, erros);
    }

    private ManifestoEndurecimentoData? CarregarManifesto()
    {
        if (!File.Exists(_caminhoManifesto)) return null;
        try
        {
            var json = File.ReadAllText(_caminhoManifesto, Encoding.UTF8);
            return JsonSerializer.Deserialize<ManifestoEndurecimentoData>(json)
                ?? throw new JsonException("manifesto nulo");
        }
        catch (JsonException e)
        {
            _log($"endurecimento-manifesto.json corrompido ({e.Message}); movendo para .corrompido.");
            try { File.Move(_caminhoManifesto, _caminhoManifesto + ".corrompido", overwrite: true); }
            catch (IOException ex) { _log($"falha ao mover manifesto corrompido: {ex.Message}"); }
            return null;
        }
    }

    private void SalvarManifesto(ManifestoEndurecimentoData manifesto)
    {
        var dir = Path.GetDirectoryName(_caminhoManifesto);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            .GetBytes(JsonSerializer.Serialize(manifesto, OpcoesJson));
        var tmp = _caminhoManifesto + ".foco.tmp";
        var aberto = false;
        try
        {
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                aberto = true;
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }
            if (File.Exists(_caminhoManifesto))
                File.Replace(tmp, _caminhoManifesto, null);
            else
                File.Move(tmp, _caminhoManifesto);
        }
        finally
        {
            if (aberto && File.Exists(tmp)) try { File.Delete(tmp); } catch { }
        }
    }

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

    private sealed class ManifestoEndurecimentoData
    {
        public string? SddlServicoOriginal { get; set; }
        public string? SddlHostsOriginal { get; set; }
        public bool SafeBootCriado { get; set; }
        public string? NomeSafeBoot { get; set; }
        public bool TarefaVigiaCriada { get; set; }
        public string? NomeTarefaVigia { get; set; }
    }
}
