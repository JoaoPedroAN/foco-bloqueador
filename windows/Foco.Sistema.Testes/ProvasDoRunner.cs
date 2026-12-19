using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foco.Nucleo;

namespace Foco.Sistema.Testes;

/// <summary>Os testes de sistema que mexem no hosts / serviço não rodam em paralelo (só existe um hosts).</summary>
[CollectionDefinition("Sistema", DisableParallelization = true)]
public class ColecaoSistema { }

/// <summary>Auxiliares dos testes de sistema do runner: comandos, DNS, hosts, evidências.</summary>
public static class ProvasDoRunner
{
    public static readonly string CaminhoHosts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
    public static string? PastaEvidencias => Environment.GetEnvironmentVariable("FOCO_EVIDENCIAS");
    public static string HashHosts() => HashArquivo(CaminhoHosts);

    /// <summary>Calcula SHA-256 tolerando leitura concorrente (ex.: serviço DNS do Windows lendo o hosts).</summary>
    public static string HashArquivo(string caminho)
    {
        for (var tentativa = 0; ; tentativa++)
        {
            try
            {
                using var fs = new FileStream(caminho, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                return Convert.ToHexString(SHA256.HashData(fs));
            }
            catch (IOException) when (tentativa < 6) { Thread.Sleep(50); }
        }
    }

    public static string RaizDoRepositorio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "ferramentas"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("pasta ferramentas");
    }

    public static bool EstaBloqueado(string host)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(host, @"\A[a-zA-Z0-9.-]+\z"))
            throw new ArgumentException("Domínio inválido.");
        // getaddrinfo pode ocultar zeros. Confirmar o registro pelo resolvedor do Windows.
        var r = Executar("powershell.exe", $"-NoProfile -Command \"(Resolve-DnsName -Name '{host}' -Type A -ErrorAction Stop | Where-Object Type -eq 'A').IPAddress\"");
        if (r.Codigo != 0) throw new IOException("Consulta DNS inconclusiva.");
        var ips = r.Saida.Split(['\r','\n'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(IPAddress.Parse).ToArray();
        if (ips.Length == 0) throw new IOException("Consulta sem registros A.");
        return ConferirDns(() => ips);
    }

    internal static bool ConferirDns(Func<IPAddress[]> obter)
    {
        try
        {
            var ips = obter();
            return ips.Length > 0 && ips.All(a => a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any));
        }
        catch (System.Net.Sockets.SocketException e) when (e.SocketErrorCode == System.Net.Sockets.SocketError.NoData) { return false; }
    }

    public static bool EsperarAte(Func<bool> condicao, TimeSpan limite, int passoMs = 250)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < limite) { if (condicao()) return true; Thread.Sleep(passoMs); }
        return condicao();
    }

    public static (int Codigo, string Saida) Executar(string exe, string args, int timeoutMs = 120_000)
    {
        var psi = new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEndAsync(); var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(timeoutMs))
        {
            try { p.Kill(true); } catch (InvalidOperationException) when (p.HasExited) { }
            if (!p.WaitForExit(5000)) throw new TimeoutException("Processo de teste ainda ativo após o prazo.");
            return (124, "FOCO_PRAZO\n" + o.Result + e.Result);
        }
        return (p.ExitCode, o.Result + e.Result);
    }

    /// <summary>Roda um comando PowerShell pelo print-teste.ps1 (PNG + log em FOCO_EVIDENCIAS); devolve o texto.</summary>
    public static string Registrar(string nomePng, string comando)
    {
        if (PastaEvidencias is null) return "";
        Directory.CreateDirectory(PastaEvidencias);
        var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "print-teste.ps1");
        var saida = Path.Combine(PastaEvidencias, nomePng);
        Executar("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\" -Comando \"{comando.Replace("\"", "\\\"")}\" -Saida \"{saida}\"");
        var log = Path.ChangeExtension(saida, ".log");
        return File.Exists(log) ? File.ReadAllText(log) : "";
    }

    /// <summary>
    /// Executa um script PowerShell como NT AUTHORITY\SYSTEM via tarefa agendada pontual no runner descartável.
    /// Permite simular medidas extremas (ex.: editar hosts ou parar serviço protegido) e garantir limpeza no finally.
    /// </summary>
    public static (int Codigo, string Saida) ExecutarComoSystem(string scriptPowerShell)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Recusado: ExecutarComoSystem só pode rodar no GitHub Actions.");
        var id = "FocoSys-" + Guid.NewGuid().ToString("N")[..10];
        var pasta = Path.Combine(Path.GetTempPath(), id);
        Directory.CreateDirectory(pasta);
        var ps1 = Path.Combine(pasta, "acao.ps1");
        var log = Path.Combine(pasta, "acao.log");
        var codigoArq = Path.Combine(pasta, "acao.exit");
        var corpo = $$"""
            $ErrorActionPreference = 'Continue'
            try {
              {{scriptPowerShell}}
              $code = if ($null -ne $LASTEXITCODE) { $LASTEXITCODE } else { 0 }
            } catch {
              $_ | Out-String | Add-Content -LiteralPath '{{log}}'
              $code = 1
            }
            Set-Content -LiteralPath '{{codigoArq}}' -Value $code
            """;
        File.WriteAllText(ps1, corpo, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        try
        {
            var tr = $"powershell.exe -NoProfile -ExecutionPolicy Bypass -File \"{ps1}\"";
            var criar = Executar("schtasks.exe", $"/Create /TN \"{id}\" /TR \"{tr.Replace("\"", "\\\"")}\" /SC ONCE /ST 00:00 /RU SYSTEM /RL HIGHEST /F");
            if (criar.Codigo != 0) return (criar.Codigo, criar.Saida);
            var rodar = Executar("schtasks.exe", $"/Run /TN \"{id}\"");
            if (rodar.Codigo != 0) return (rodar.Codigo, rodar.Saida);
            EsperarAte(() => File.Exists(codigoArq), TimeSpan.FromSeconds(45), 200);
            var exit = File.Exists(codigoArq) && int.TryParse(File.ReadAllText(codigoArq).Trim(), out var c) ? c : 1;
            var saida = File.Exists(log) ? File.ReadAllText(log) : "";
            return (exit, saida);
        }
        finally
        {
            Executar("schtasks.exe", $"/Delete /TN \"{id}\" /F");
            try { Directory.Delete(pasta, true); } catch { }
        }
    }

    /// <summary>
    /// Para o serviço como SYSTEM pausando a tarefa vigia durante o ensaio (usado apenas por testes que simulam estado parado
    /// sem interferência do vigia; ao religar o serviço, o laço de 5 s recria a tarefa vigia).
    /// </summary>
    public static void PararServicoSemVigiaComoSystem(string nomeServico, string nomeTarefaVigia)
    {
        var r = ExecutarComoSystem(
            $"schtasks.exe /End /TN \"{nomeTarefaVigia}\" 2>$null; " +
            $"schtasks.exe /Delete /TN \"{nomeTarefaVigia}\" /F 2>$null; " +
            $"Get-CimInstance Win32_Process -Filter \"Name='Foco.Servico.exe'\" | Where-Object {{ $_.CommandLine -like '*--vigia*' }} | ForEach-Object {{ Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }}; " +
            $"sc.exe stop {nomeServico} | Out-Null");
        Assert.Equal(0, r.Codigo);
    }

    public static async Task<JsonElement> Pipe(string nomePipe, object pedido, int segundos = 20)
    {
        var json = await ClientePipe.EnviarAsync(nomePipe, JsonSerializer.Serialize(pedido), TimeSpan.FromSeconds(segundos));
        return JsonDocument.Parse(json).RootElement.Clone();
    }

    /// <summary>
    /// Executa um comando usando um token restrito do processo atual (DISABLE_MAX_PRIVILEGE, removendo SeDebugPrivilege)
    /// via CreateProcessAsUserW sob LocalSystem, validando negação de acesso sem depender do serviço seclogon.
    /// </summary>
    public static (int Codigo, string Saida) ExecutarSemDebugPrivilege(string comando, int timeoutMs = 15_000)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true")
            throw new InvalidOperationException("Recusado: ExecutarSemDebugPrivilege só pode rodar no GitHub Actions.");
        if (!OperatingSystem.IsWindows())
            throw new PlatformNotSupportedException();

        var runnerPid = Environment.ProcessId;
        var saidaArq = Path.Combine(Path.GetTempPath(), $"foco-semdebug-{Guid.NewGuid():N}.log");
        var codigoArq = Path.Combine(Path.GetTempPath(), $"foco-semdebug-{Guid.NewGuid():N}.exit");
        var cmdEsc = comando.Replace("\"", "`\"");
        var script = $$"""
            $src = @"
            using System;
            using System.ComponentModel;
            using System.Runtime.InteropServices;

            public static class FocoTokenRestrito
            {
                [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
                struct STARTUPINFOW
                {
                    public int cb;
                    public string lpReserved, lpDesktop, lpTitle;
                    public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
                    public short wShowWindow, cbReserved2;
                    public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
                }
                [StructLayout(LayoutKind.Sequential)]
                struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }
                [StructLayout(LayoutKind.Sequential)]
                struct LUID { public uint LowPart; public int HighPart; }
                [StructLayout(LayoutKind.Sequential)]
                struct LUID_AND_ATTRIBUTES { public LUID Luid; public uint Attributes; }
                [StructLayout(LayoutKind.Sequential)]
                struct TOKEN_PRIVILEGES { public uint PrivilegeCount; public LUID_AND_ATTRIBUTES Privileges; }

                [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr GetCurrentProcess();
                [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
                [DllImport("advapi32.dll", SetLastError = true)] static extern bool OpenProcessToken(IntPtr hProc, uint access, out IntPtr hTok);
                [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool LookupPrivilegeValueW(string sys, string name, out LUID luid);
                [DllImport("advapi32.dll", SetLastError = true)] static extern bool AdjustTokenPrivileges(IntPtr tok, bool disableAll, ref TOKEN_PRIVILEGES newState, int bufLen, IntPtr prev, IntPtr retLen);
                [DllImport("advapi32.dll", SetLastError = true)] static extern bool CreateRestrictedToken(IntPtr tok, uint flags, uint dsc, IntPtr dsd, uint dpc, IntPtr dpd, uint rsc, IntPtr rsd, out IntPtr newTok);
                [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern bool CreateProcessAsUserW(IntPtr tok, string app, string cmd, IntPtr pa, IntPtr ta, bool inherit, uint flags, IntPtr env, string dir, ref STARTUPINFOW si, out PROCESS_INFORMATION pi);
                [DllImport("kernel32.dll", SetLastError = true)] static extern uint WaitForSingleObject(IntPtr h, uint ms);
                [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetExitCodeProcess(IntPtr h, out uint code);
                [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);

                public static int Executar(int pidAlvo, string cmdLine, int timeoutMs)
                {
                    IntPtr hSys;
                    if (!OpenProcessToken(GetCurrentProcess(), 0x0020 | 0x0008, out hSys))
                        throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken(SYSTEM)");
                    try
                    {
                        HabilitarPrivilegio(hSys, "SeAssignPrimaryTokenPrivilege");
                        HabilitarPrivilegio(hSys, "SeIncreaseQuotaPrivilege");
                    }
                    finally { CloseHandle(hSys); }

                    var hProc = OpenProcess(0x1000, false, pidAlvo);
                    if (hProc == IntPtr.Zero) throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcess(runner)");
                    try
                    {
                        IntPtr hTok;
                        if (!OpenProcessToken(hProc, 0x0002 | 0x0001 | 0x0008, out hTok))
                            throw new Win32Exception(Marshal.GetLastWin32Error(), "OpenProcessToken(runner)");
                        try
                        {
                            IntPtr hRest;
                            if (!CreateRestrictedToken(hTok, 1, 0, IntPtr.Zero, 0, IntPtr.Zero, 0, IntPtr.Zero, out hRest))
                                throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateRestrictedToken");
                            try
                            {
                                var si = new STARTUPINFOW { cb = Marshal.SizeOf(typeof(STARTUPINFOW)), dwFlags = 1, wShowWindow = 0 };
                                PROCESS_INFORMATION pi;
                                if (!CreateProcessAsUserW(hRest, null, cmdLine, IntPtr.Zero, IntPtr.Zero, false, 0x08000000, IntPtr.Zero, null, ref si, out pi))
                                    throw new Win32Exception(Marshal.GetLastWin32Error(), "CreateProcessAsUserW");
                                try
                                {
                                    WaitForSingleObject(pi.hProcess, (uint)timeoutMs);
                                    uint code;
                                    return GetExitCodeProcess(pi.hProcess, out code) ? unchecked((int)code) : 1;
                                }
                                finally { CloseHandle(pi.hThread); CloseHandle(pi.hProcess); }
                            }
                            finally { CloseHandle(hRest); }
                        }
                        finally { CloseHandle(hTok); }
                    }
                    finally { CloseHandle(hProc); }
                }

                static void HabilitarPrivilegio(IntPtr hSysTok, string nome)
                {
                    LUID luid;
                    if (!LookupPrivilegeValueW(null, nome, out luid)) return;
                    var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Privileges = new LUID_AND_ATTRIBUTES { Luid = luid, Attributes = 2 } };
                    AdjustTokenPrivileges(hSysTok, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
                }
            }
            "@
            Add-Type -TypeDefinition $src -Language CSharp
            $cmdLine = 'cmd.exe /c {{cmdEsc}} > "{{saidaArq}}" 2>&1'
            $c = [FocoTokenRestrito]::Executar({{runnerPid}}, $cmdLine, {{timeoutMs}})
            Set-Content -LiteralPath '{{codigoArq}}' -Value $c
            $LASTEXITCODE = 0
            """;

        try
        {
            var (codSys, saidaSys) = ExecutarComoSystem(script);
            if (codSys != 0 || !File.Exists(codigoArq))
                throw new InvalidOperationException($"Falha ao executar comando com token restrito (sys={codSys}): {saidaSys}");
            var codigo = int.Parse(File.ReadAllText(codigoArq).Trim());
            var saida = File.Exists(saidaArq) ? File.ReadAllText(saidaArq) : "";
            return (codigo, saida);
        }
        finally
        {
            try { if (File.Exists(saidaArq)) File.Delete(saidaArq); } catch { }
            try { if (File.Exists(codigoArq)) File.Delete(codigoArq); } catch { }
        }
    }
}
