using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Foco.Nucleo;

namespace Foco.Servico;

/// <summary>
/// Implementação Windows de inspeção, revalidação por handle e encerramento seguro de processos.
/// </summary>
public sealed partial class SistemaProcessosWindows : IProcessosSistema
{
    private const uint PROCESS_TERMINATE = 0x0001;
    private const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;
    private const uint SYNCHRONIZE = 0x00100000;
    private const uint TOKEN_QUERY = 0x0008;
    private const uint TOKEN_DUPLICATE = 0x0002;
    private const uint TOKEN_ASSIGN_PRIMARY = 0x0001;
    private const int TokenUser = 1;
    private const int ProcessCommandLineInformation = 60;
    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;
    private const int ERROR_INSUFFICIENT_BUFFER = 122;
    private const uint WM_CLOSE = 0x0010;
    private const uint STARTF_USESHOWWINDOW = 0x00000001;
    private const ushort SW_HIDE = 0;
    private const uint CREATE_NO_WINDOW = 0x08000000;
    private const uint CREATE_UNICODE_ENVIRONMENT = 0x00000400;
    private const uint WAIT_OBJECT_0 = 0x00000000;

    internal static bool PublicadorTelegram(string nome) =>
        nome is "Telegram FZ-LLC" or "Telegram Messenger Inc.";

    internal static bool DentroDoPrazo(StatusRemoto status, long inicio, long consulta, long agora) =>
        status.Ativa && double.IsFinite(status.RestanteSegundos)
        && inicio >= 0 && inicio <= consulta && consulta <= agora && agora - inicio < 3000
        && status.RestanteSegundos * 1000 > agora - consulta;

    public int PidAtual => Environment.ProcessId;
    public string? PastaAplicacaoAtual => AppContext.BaseDirectory;

    public (int? SessaoId, string? UsuarioSid) ObterSessaoInterativaAtiva()
    {
        if (!OperatingSystem.IsWindows()) return (null, null);

        var consoleId = WTSGetActiveConsoleSessionId();
        if (consoleId != 0xFFFFFFFF && consoleId > 0)
        {
            var sid = SidDaSessaoWts(consoleId);
            if (sid is not null && !ProcessosProtegidos.EhSidDeSistema(sid))
                return ((int)consoleId, sid);
        }

        if (WTSEnumerateSessionsW(IntPtr.Zero, 0, 1, out var pSessions, out var count))
        {
            try
            {
                var size = Marshal.SizeOf<WTS_SESSION_INFO>();
                for (var i = 0; i < count; i++)
                {
                    var info = Marshal.PtrToStructure<WTS_SESSION_INFO>(IntPtr.Add(pSessions, i * size));
                    if (info.SessionId > 0 && info.State == WTS_CONNECTSTATE_CLASS.WTSActive)
                    {
                        var sid = SidDaSessaoWts(info.SessionId);
                        if (sid is not null && !ProcessosProtegidos.EhSidDeSistema(sid))
                            return ((int)info.SessionId, sid);
                    }
                }
            }
            finally { WTSFreeMemory(pSessions); }
        }

        // Fallback conservador: explorer.exe em sessão interativa (> 0).
        foreach (var p in Process.GetProcessesByName("explorer"))
        {
            using (p)
            {
                if (p.SessionId <= 0) continue;
                var id = LerIdentidade(p.Id, p.SessionId);
                if (id is not null && !ProcessosProtegidos.EhSidDeSistema(id.UsuarioSid))
                    return (id.SessaoId, id.UsuarioSid);
            }
        }
        return (null, null);
    }

    public IReadOnlyList<ProcessoObservado> Listar()
    {
        if (!OperatingSystem.IsWindows()) return [];
        var lista = new List<ProcessoObservado>();
        foreach (var p in Process.GetProcesses())
        {
            using (p)
            {
                if (p.Id <= 4 || p.SessionId <= 0) continue;
                var id = LerIdentidade(p.Id, p.SessionId, out var cmdLine);
                if (id is null) continue;
                string? titulo = null;
                if (p.SessionId == Process.GetCurrentProcess().SessionId)
                {
                    try { titulo = p.MainWindowTitle; } catch { }
                }
                lista.Add(new ProcessoObservado(id, cmdLine, titulo));
            }
        }
        return lista;
    }

    public IdentidadeProcesso? Revalidar(int pid)
    {
        if (!OperatingSystem.IsWindows() || pid <= 4) return null;
        try
        {
            using var p = Process.GetProcessById(pid);
            return LerIdentidade(pid, p.SessionId);
        }
        catch { return null; }
    }

    public ResultadoFechamentoSuave TentarFecharSuave(IdentidadeProcesso processo, bool verificarEditorSemDocumento) =>
        Solicitar(processo, verificarEditorSemDocumento, false);

    public bool TentarEncerrarForcado(IdentidadeProcesso processo) =>
        ProcessosProtegidos.CandidatoTelegram(processo)
        && Solicitar(processo, false, true) == ResultadoFechamentoSuave.Fechou;

    // Mesmo a última etapa roda no desktop do usuário, sem TerminateProcess como SYSTEM.
    private ResultadoFechamentoSuave Solicitar(IdentidadeProcesso processo, bool editor, bool confirmarTelegram)
    {
        var inicio = Environment.TickCount64;
        var (sessao, sid) = ObterSessaoInterativaAtiva();
        if (!OperatingSystem.IsWindows() || processo.Pid <= 4 || Revalidar(processo.Pid) != processo
            || ProcessosProtegidos.VerificarProtecao(processo, PidAtual, PastaAplicacaoAtual, sessao, sid) != MotivoProtecaoProcesso.Nenhum)
            return ResultadoFechamentoSuave.Indisponivel;
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe) || !File.Exists(exe)) return ResultadoFechamentoSuave.Indisponivel;
        var modo = editor ? "--fechar-editor-seguro" : "--fechar-janela-suave";
        var pedido = $"{processo.InicioUtc.ToFileTime()}:{inicio}:{(confirmarTelegram ? 1 : 0)}";
        using var atual = Process.GetCurrentProcess();
        var codigo = processo.SessaoId == atual.SessionId
            ? ExecutarAuxiliarJanela([modo, processo.Pid.ToString(), pedido])
            : ExecutarAuxiliarNaSessao(processo.SessaoId, exe, $"{modo} {processo.Pid} {pedido}");
        return codigo switch
        {
            0 when Revalidar(processo.Pid) != processo => ResultadoFechamentoSuave.Fechou,
            1 => ResultadoFechamentoSuave.AindaAberto,
            3 => ResultadoFechamentoSuave.TemDocumentoAberto,
            4 when !confirmarTelegram => ResultadoFechamentoSuave.TelegramAutenticadoOculto,
            _ => ResultadoFechamentoSuave.Indisponivel
        };
    }

    internal static bool JanelaSegura(string classe, string titulo) =>
        !string.IsNullOrWhiteSpace(classe) && classe != "#32770" && !AnalisadorEditor.TemMarcadorDeAlteracao(titulo);

    public static int ExecutarAuxiliarJanela(string[] args)
    {
        if (args.Length != 3 || !OperatingSystem.IsWindows()
            || args[0] is not ("--fechar-editor-seguro" or "--fechar-janela-suave")
            || !int.TryParse(args[1], out var pid) || pid <= 4) return 2;
        var dados = args[2].Split(':');
        if (dados.Length != 3 || !long.TryParse(dados[0], out var ft) || !long.TryParse(dados[1], out var inicio)
            || dados[2] is not ("0" or "1") || inicio < 0 || Environment.TickCount64 - inicio is < 0 or >= 3000) return 2;
        var confirmar = dados[2] == "1";
        using var atual = Process.GetCurrentProcess();
        using var usuario = System.Security.Principal.WindowsIdentity.GetCurrent();
        var sistema = new SistemaProcessosWindows();
        var id = sistema.Revalidar(pid);
        if (id is null || id.InicioUtc.ToFileTime() != ft || atual.SessionId <= 0
            || ProcessosProtegidos.VerificarProtecao(id, atual.Id, AppContext.BaseDirectory, atual.SessionId, usuario.User?.Value)
                != MotivoProtecaoProcesso.Nenhum) return 2;
        var editor = id.EhEditor || args[0] == "--fechar-editor-seguro";
        var telegram = !editor && ProcessosProtegidos.CandidatoTelegram(id);
        if (confirmar && !telegram) return 2;
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | SYNCHRONIZE | (confirmar ? PROCESS_TERMINATE : 0u), false, pid);
        if (h == IntPtr.Zero) return 2;
        try
        {
            if (!LerDadosHandle(h, out var criado, out var caminho, out var nome, out var pacote, out var sid, out var linha)
                || caminho is null || new IdentidadeProcesso(pid, criado, nome, caminho, pacote, atual.SessionId, sid,
                    ProcessosProtegidos.EhEditor(nome)) != id) return 2;
            if (telegram && !TelegramAssinado(caminho)) return 2;
            if (editor && AnalisadorEditor.TemArgumentoDeArquivo(linha)) return 3;
            var cliente = ClienteServico.Para(ConfigServico.Atual);
            var processosEfetivos = new HashSet<string>(
                cliente.LerProcessosEfetivosAsync().GetAwaiter().GetResult(),
                StringComparer.OrdinalIgnoreCase);
            var alvoStore = string.IsNullOrWhiteSpace(id.PacoteStore) ? null : "store:" + id.PacoteStore.Trim().ToLowerInvariant();
            var alvoExe = ItemLista.Criar(TipoItem.ProcessoWindows, id.NomeExe)?.Valor ?? id.NomeExe.ToLowerInvariant();
            if ((alvoStore is null || !processosEfetivos.Contains(alvoStore)) && !processosEfetivos.Contains(alvoExe)) return 2;
            if (!confirmar)
            {
                for (var i = 0; i < 10 && JanelasDoProcesso(pid) is { Count: 0 }; i++)
                    if (WaitForSingleObject(h, 50) == WAIT_OBJECT_0) return 2;
            }
            var consulta = Environment.TickCount64;
            var status = cliente.StatusAsync().GetAwaiter().GetResult();
            var janelas = JanelasDoProcesso(pid);
            if (janelas is null || sistema.Revalidar(pid) != id) return 2;
            if (confirmar)
            {
                if (janelas.Count != 0 || !DentroDoPrazo(status, inicio, consulta, Environment.TickCount64)) return 2;
                return TerminateProcess(h, 1) && WaitForSingleObject(h, 1000) == WAIT_OBJECT_0 ? 0 : 2;
            }
            if (janelas.Count == 0) return 2;
            if (janelas.Count != 1) return 3;
            var janela = janelas[0];
            if (!JanelaSegura(janela.Classe, janela.Titulo)
                || (editor && (string.IsNullOrWhiteSpace(janela.Titulo)
                    || AnalisadorEditor.TemDocumentoAberto(nome, linha, janela.Titulo, false)))) return 3;
            if (!DentroDoPrazo(status, inicio, consulta, Environment.TickCount64)
                || GetWindowThreadProcessId(janela.Hwnd, out var dono) == 0 || dono != pid
                || !PostMessageW(janela.Hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero)) return 2;
            if (WaitForSingleObject(h, editor ? 800u : 350u) == WAIT_OBJECT_0) return 0;
            return telegram && JanelasDoProcesso(pid) is { Count: 0 } ? 4 : 1;
        }
        catch (Exception e) when (e is ServicoIndisponivelException or IOException or TimeoutException or InvalidOperationException)
        {
            return 2;
        }
        finally { CloseHandle(h); }
    }

    private static List<(IntPtr Hwnd, string Titulo, string Classe)>? JanelasDoProcesso(int pid)
    {
        var lista = new List<(IntPtr, string, string)>();
        var ok = EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd)) return true;
            GetWindowThreadProcessId(hwnd, out var winPid);
            if (winPid != (uint)pid) return true;
            var tituloSb = new StringBuilder(512);
            GetWindowTextW(hwnd, tituloSb, tituloSb.Capacity);
            var classeSb = new StringBuilder(128);
            GetClassNameW(hwnd, classeSb, classeSb.Capacity);
            lista.Add((hwnd, tituloSb.ToString(), classeSb.ToString()));
            return true;
        }, IntPtr.Zero);
        return ok ? lista : null;
    }

    private static int ExecutarAuxiliarNaSessao(int sessaoId, string exe, string argumentos)
    {
        if (!WTSQueryUserToken((uint)sessaoId, out var hToken)) return 2;
        var hEnv = IntPtr.Zero;
        try
        {
            CreateEnvironmentBlock(out hEnv, hToken, false);
            var si = new STARTUPINFOW
            {
                cb = Marshal.SizeOf<STARTUPINFOW>(),
                lpDesktop = "winsta0\\default",
                dwFlags = STARTF_USESHOWWINDOW,
                wShowWindow = SW_HIDE,
            };
            var flags = CREATE_NO_WINDOW | (hEnv != IntPtr.Zero ? CREATE_UNICODE_ENVIRONMENT : 0);
            var cmd = new StringBuilder($"\"{exe}\" {argumentos}");
            if (!CreateProcessAsUserW(hToken, exe, cmd, IntPtr.Zero, IntPtr.Zero, false, flags, hEnv, Path.GetDirectoryName(exe), ref si, out var pi))
                return 2;
            try
            {
                if (WaitForSingleObject(pi.hProcess, 3000) != WAIT_OBJECT_0) return 2;
                return GetExitCodeProcess(pi.hProcess, out var code) ? (int)code : 2;
            }
            finally
            {
                CloseHandle(pi.hProcess);
                CloseHandle(pi.hThread);
            }
        }
        finally
        {
            if (hEnv != IntPtr.Zero) DestroyEnvironmentBlock(hEnv);
            CloseHandle(hToken);
        }
    }

    private static IdentidadeProcesso? LerIdentidade(int pid, int sessaoId) => LerIdentidade(pid, sessaoId, out _);

    private static IdentidadeProcesso? LerIdentidade(int pid, int sessaoId, out string? cmdLine)
    {
        cmdLine = null;
        var h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            if (!LerDadosHandle(h, out var inicioUtc, out var caminho, out var nomeExe, out var pfn, out var sid, out cmdLine))
                return null;
            return new IdentidadeProcesso(pid, inicioUtc, nomeExe, caminho, pfn, sessaoId, sid, ProcessosProtegidos.EhEditor(nomeExe));
        }
        finally { CloseHandle(h); }
    }

    private static bool LerDadosHandle(IntPtr hProcess, out DateTimeOffset inicioUtc, out string? caminho,
        out string nomeExe, out string? pfn, out string? sid, out string? cmdLine)
    {
        inicioUtc = default;
        caminho = null;
        nomeExe = "";
        pfn = null;
        sid = null;
        cmdLine = null;

        if (!GetProcessTimes(hProcess, out var ftCreate, out _, out _, out _)) return false;
        var ft = ((long)(uint)ftCreate.dwHighDateTime << 32) | (uint)ftCreate.dwLowDateTime;
        inicioUtc = DateTimeOffset.FromFileTime(ft).ToUniversalTime();

        var sb = new char[1024];
        var len = sb.Length;
        if (!QueryFullProcessImageNameW(hProcess, 0, sb, ref len) || len <= 0) return false;
        caminho = new string(sb, 0, len);
        nomeExe = Path.GetFileName(caminho).ToLowerInvariant();
        if (string.IsNullOrEmpty(nomeExe)) return false;

        pfn = LerPacoteStore(hProcess);
        sid = LerSidDoProcesso(hProcess);
        cmdLine = LerLinhaComando(hProcess);
        return true;
    }

    private static string? LerPacoteStore(IntPtr hProcess)
    {
        try
        {
            int len = 0;
            var res = GetPackageFamilyName(hProcess, ref len, null);
            if (res == APPMODEL_ERROR_NO_PACKAGE || res != ERROR_INSUFFICIENT_BUFFER || len <= 1) return null;
            var buf = new char[len];
            res = GetPackageFamilyName(hProcess, ref len, buf);
            if (res != 0 || len <= 1) return null;
            return new string(buf, 0, len - 1).TrimEnd('\0').ToLowerInvariant();
        }
        catch (EntryPointNotFoundException) { return null; }
    }

    private static string? LerSidDoProcesso(IntPtr hProcess)
    {
        if (!OpenProcessToken(hProcess, TOKEN_QUERY, out var hToken)) return null;
        try { return LerSidDoToken(hToken); }
        finally { CloseHandle(hToken); }
    }

    private static string? SidDaSessaoWts(uint sessionId)
    {
        if (!WTSQueryUserToken(sessionId, out var hToken)) return null;
        try { return LerSidDoToken(hToken); }
        finally { CloseHandle(hToken); }
    }

    private static string? LerSidDoToken(IntPtr hToken)
    {
        GetTokenInformation(hToken, TokenUser, IntPtr.Zero, 0, out var len);
        if (len <= 0) return null;
        var buf = Marshal.AllocHGlobal(len);
        try
        {
            if (!GetTokenInformation(hToken, TokenUser, buf, len, out _)) return null;
            var sidPtr = Marshal.ReadIntPtr(buf);
            if (!ConvertSidToStringSidW(sidPtr, out var strPtr)) return null;
            try { return Marshal.PtrToStringUni(strPtr); }
            finally { LocalFree(strPtr); }
        }
        finally { Marshal.FreeHGlobal(buf); }
    }

    private static string? LerLinhaComando(IntPtr hProcess)
    {
        try
        {
            var tam = 2048;
            var buf = Marshal.AllocHGlobal(tam);
            try
            {
                var st = NtQueryInformationProcess(hProcess, ProcessCommandLineInformation, buf, tam, out var ret);
                if (st == unchecked((int)0xC0000004) || st == unchecked((int)0xC0000023))
                {
                    Marshal.FreeHGlobal(buf);
                    tam = Math.Clamp(ret + 64, 2048, 65536);
                    buf = Marshal.AllocHGlobal(tam);
                    st = NtQueryInformationProcess(hProcess, ProcessCommandLineInformation, buf, tam, out _);
                }
                if (st != 0) return null;
                var us = Marshal.PtrToStructure<UNICODE_STRING>(buf);
                return us.Length > 0 && us.Buffer != IntPtr.Zero ? Marshal.PtrToStringUni(us.Buffer, us.Length / 2) : null;
            }
            finally { Marshal.FreeHGlobal(buf); }
        }
        catch { return null; }
    }

    private delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    private struct FILETIME { public int dwLowDateTime; public int dwHighDateTime; }

    [StructLayout(LayoutKind.Sequential)]
    private struct UNICODE_STRING { public ushort Length; public ushort MaximumLength; public IntPtr Buffer; }

    private enum WTS_CONNECTSTATE_CLASS { WTSActive, WTSConnected, WTSConnectQuery, WTSShadow, WTSDisconnected, WTSIdle, WTSListen, WTSReset, WTSDown, WTSInit }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WTS_SESSION_INFO { public uint SessionId; public string pWinStationName; public WTS_CONNECTSTATE_CLASS State; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFOW
    {
        public int cb; public string? lpReserved; public string? lpDesktop; public string? lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute;
        public uint dwFlags; public ushort wShowWindow, cbReserved2; public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(IntPtr hProcess, out FILETIME creation, out FILETIME exit, out FILETIME kernel, out FILETIME user);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageNameW(IntPtr hProcess, int flags, [Out] char[] exeName, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetPackageFamilyName(IntPtr hProcess, ref int length, [Out] char[]? packageFamilyName);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool TerminateProcess(IntPtr hProcess, uint exitCode);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetExitCodeProcess(IntPtr hProcess, out uint exitCode);
    [DllImport("kernel32.dll")] private static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("kernel32.dll")] private static extern IntPtr LocalFree(IntPtr hMem);

    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr hProcess, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool GetTokenInformation(IntPtr token, int infoClass, IntPtr info, int len, out int retLen);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool ConvertSidToStringSidW(IntPtr sid, out IntPtr strSid);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUserW(IntPtr hToken, string? appName, StringBuilder cmdLine, IntPtr procAttr, IntPtr threadAttr,
        bool inherit, uint flags, IntPtr env, string? currentDir, ref STARTUPINFOW startupInfo, out PROCESS_INFORMATION procInfo);

    [DllImport("wtsapi32.dll", SetLastError = true)] private static extern bool WTSQueryUserToken(uint sessionId, out IntPtr phToken);
    [DllImport("wtsapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)] private static extern bool WTSEnumerateSessionsW(IntPtr hServer, int reserved, int version, out IntPtr ppSessionInfo, out int count);
    [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr pMemory);

    [DllImport("userenv.dll", SetLastError = true)] private static extern bool CreateEnvironmentBlock(out IntPtr lpEnvironment, IntPtr hToken, bool bInherit);
    [DllImport("userenv.dll", SetLastError = true)] private static extern bool DestroyEnvironmentBlock(IntPtr lpEnvironment);

    [DllImport("ntdll.dll")] private static extern int NtQueryInformationProcess(IntPtr hProcess, int infoClass, IntPtr info, int len, out int retLen);

    [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc lpEnumFunc, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowTextW(IntPtr hWnd, StringBuilder lpString, int nMaxCount);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassNameW(IntPtr hWnd, StringBuilder lpClassName, int nMaxCount);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
}