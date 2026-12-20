namespace Foco.Nucleo;

public enum MotivoProtecaoProcesso
{
    Nenhum,
    Foco,
    Sistema,
    Seguranca,
    Administracao,
    Acessibilidade,
    OutroUsuario,
    HostCompartilhado,
    Navegador,
}

/// <summary>
/// Classificação pura de processos protegidos e detecção de editores com documentos abertos.
/// Impede que o bloqueio de apps encerre componentes do Windows, segurança, administração,
/// acessibilidade, sessões de outros usuários, o próprio Foco, hosts compartilhados ou navegadores.
/// </summary>
public static class ProcessosProtegidos
{
    private static readonly HashSet<string> ExecutaveisFoco = new(StringComparer.OrdinalIgnoreCase)
    {
        "foco.servico.exe", "foco.app.exe", "foco.instalador.exe", "focoinstalar.exe",
    };

    private static readonly HashSet<string> ExecutaveisSistema = new(StringComparer.OrdinalIgnoreCase)
    {
        "system", "idle", "registry", "memory compression", "secure system", "vmmem", "vmmemwsl",
        "ntoskrnl.exe", "smss.exe", "csrss.exe", "wininit.exe", "winlogon.exe", "services.exe",
        "lsass.exe", "lsaiso.exe", "lsm.exe", "fontdrvhost.exe", "dwm.exe", "explorer.exe",
        "shellexperiencehost.exe", "startmenuexperiencehost.exe", "searchhost.exe", "searchapp.exe",
        "searchindexer.exe", "textinputhost.exe", "lockapp.exe", "logonui.exe", "spoolsv.exe",
        "audiodg.exe", "werfault.exe", "wermgr.exe", "userinit.exe", "dashost.exe", "wlanext.exe",
        "sppsvc.exe", "trustedinstaller.exe", "tiworker.exe", "wuauclt.exe", "usoclient.exe",
        "musnotification.exe", "mousocoreworker.exe", "uhssvc.exe", "ctfmon.exe", "tabtip.exe",
        "systemsettings.exe", "upfc.exe", "wudfhost.exe", "chkdsk.exe",
    };

    private static readonly HashSet<string> ExecutaveisSeguranca = new(StringComparer.OrdinalIgnoreCase)
    {
        "msmpeng.exe", "mpcmdrun.exe", "mpdefendercoreservice.exe", "nissrv.exe",
        "securityhealthservice.exe", "securityhealthsystray.exe", "securityhealthhost.exe",
        "smartscreen.exe", "consent.exe", "sgrmbroker.exe",
    };

    private static readonly HashSet<string> ExecutaveisAdministracao = new(StringComparer.OrdinalIgnoreCase)
    {
        "taskmgr.exe", "mmc.exe", "perfmon.exe", "resmon.exe", "procexp.exe", "procexp64.exe",
        "procmon.exe", "procmon64.exe", "regedit.exe", "regedt32.exe", "cmd.exe",
        "powershell.exe", "pwsh.exe", "powershell_ise.exe", "wt.exe", "openconsole.exe",
        "sc.exe", "net.exe", "net1.exe", "netsh.exe", "schtasks.exe", "control.exe",
        "msconfig.exe", "dism.exe", "sfc.exe", "bcdedit.exe", "wmic.exe",
    };

    private static readonly HashSet<string> ExecutaveisAcessibilidade = new(StringComparer.OrdinalIgnoreCase)
    {
        "narrator.exe", "narratorquickstart.exe", "magnify.exe", "osk.exe", "atbroker.exe",
        "sapisvr.exe", "speechruntime.exe", "voiceaccess.exe", "livecaptions.exe",
        "nvda.exe", "nvda_slave.exe", "jfw.exe", "zoomtext.exe",
    };

    private static readonly HashSet<string> ExecutaveisHostsCompartilhados = new(StringComparer.OrdinalIgnoreCase)
    {
        "svchost.exe", "applicationframehost.exe", "runtimebroker.exe", "dllhost.exe",
        "conhost.exe", "backgroundtaskhost.exe", "taskhostw.exe", "sihost.exe",
        "wwahost.exe", "msedgewebview2.exe", "webviewhost.exe", "rundll32.exe",
        "regsvr32.exe", "msiexec.exe", "openwith.exe", "pickerhost.exe",
        "wscript.exe", "cscript.exe", "dotnet.exe",
    };

    private static readonly HashSet<string> ExecutaveisNavegadores = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome.exe", "msedge.exe", "firefox.exe", "brave.exe", "opera.exe", "opera_gx.exe",
        "vivaldi.exe", "arc.exe", "chromium.exe", "iexplore.exe", "librewolf.exe",
        "waterfox.exe", "zen.exe", "floorp.exe", "tor.exe", "safari.exe", "maxthon.exe",
        "yandex.exe", "whale.exe",
    };

    private static readonly HashSet<string> ExecutaveisEditores = new(StringComparer.OrdinalIgnoreCase)
    {
        "notepad.exe", "wordpad.exe", "notepad++.exe", "code.exe", "code - insiders.exe",
        "devenv.exe", "winword.exe", "excel.exe", "powerpnt.exe", "onenote.exe",
        "msaccess.exe", "mspub.exe", "soffice.bin", "soffice.exe", "swriter.exe",
        "scalc.exe", "simpress.exe", "obsidian.exe", "sublime_text.exe", "atom.exe",
        "mspaint.exe", "paintdotnet.exe", "gimp.exe", "writer.exe",
    };

    private static readonly string[] PrefixosStoreSistema =
    [
        "microsoft.windows.", "microsoftwindows.", "microsoft.desktopappinstaller_",
        "microsoft.aad.brokerplugin_", "microsoft.accountscontrol_",
    ];

    private static readonly string[] PrefixosStoreSeguranca = ["microsoft.sechealthui_"];
    private static readonly string[] PrefixosStoreAdmin = ["microsoft.windowsterminal_"];
    private static readonly string[] PrefixosStoreNavegadores = ["microsoft.microsoftedge", "mozilla.firefox"];

    public static bool EhSidDeSistema(string? sid)
    {
        if (string.IsNullOrWhiteSpace(sid)) return false;
        return sid.Equals("S-1-5-18", StringComparison.OrdinalIgnoreCase)
            || sid.Equals("S-1-5-19", StringComparison.OrdinalIgnoreCase)
            || sid.Equals("S-1-5-20", StringComparison.OrdinalIgnoreCase)
            || sid.StartsWith("S-1-5-80-", StringComparison.OrdinalIgnoreCase)
            || sid.StartsWith("S-1-5-90-", StringComparison.OrdinalIgnoreCase)
            || sid.StartsWith("S-1-5-96-", StringComparison.OrdinalIgnoreCase);
    }

    public static bool EhEditor(string? nomeExe) =>
        !string.IsNullOrWhiteSpace(nomeExe) && ExecutaveisEditores.Contains(NormalizarExe(nomeExe));

    // Filtro preliminar. O nome e o pacote, isoladamente, nunca autenticam o executável.
    public static bool CandidatoTelegram(IdentidadeProcesso id) =>
        !id.EhEditor && !id.EhFoco && id.Pid > 4
        && string.Equals(id.NomeExe, "telegram.exe", StringComparison.OrdinalIgnoreCase)
        && string.Equals(Path.GetFileName(id.CaminhoExe), id.NomeExe, StringComparison.OrdinalIgnoreCase)
        && (id.PacoteStore is null || string.Equals(id.PacoteStore,
            "TelegramMessengerLLP.TelegramDesktop_t4vj0pshhgkwm", StringComparison.OrdinalIgnoreCase));

    public static MotivoProtecaoProcesso ClassificarNomeOuPacote(string? nomeExe, string? pacoteStore)
    {
        if (!string.IsNullOrWhiteSpace(nomeExe))
        {
            var exe = NormalizarExe(nomeExe);
            if (ExecutaveisFoco.Contains(exe)) return MotivoProtecaoProcesso.Foco;
            if (ExecutaveisSistema.Contains(exe) || ExecutaveisSistema.Contains(nomeExe.Trim())) return MotivoProtecaoProcesso.Sistema;
            if (ExecutaveisSeguranca.Contains(exe)) return MotivoProtecaoProcesso.Seguranca;
            if (ExecutaveisAdministracao.Contains(exe)) return MotivoProtecaoProcesso.Administracao;
            if (ExecutaveisAcessibilidade.Contains(exe)) return MotivoProtecaoProcesso.Acessibilidade;
            if (ExecutaveisHostsCompartilhados.Contains(exe)) return MotivoProtecaoProcesso.HostCompartilhado;
            if (ExecutaveisNavegadores.Contains(exe)) return MotivoProtecaoProcesso.Navegador;
        }
        if (!string.IsNullOrWhiteSpace(pacoteStore))
        {
            var p = pacoteStore.Trim().ToLowerInvariant();
            if (PrefixosStoreSistema.Any(p.StartsWith)) return MotivoProtecaoProcesso.Sistema;
            if (PrefixosStoreSeguranca.Any(p.StartsWith)) return MotivoProtecaoProcesso.Seguranca;
            if (PrefixosStoreAdmin.Any(p.StartsWith)) return MotivoProtecaoProcesso.Administracao;
            if (PrefixosStoreNavegadores.Any(p.StartsWith)) return MotivoProtecaoProcesso.Navegador;
        }
        return MotivoProtecaoProcesso.Nenhum;
    }

    public static MotivoProtecaoProcesso VerificarProtecao(
        IdentidadeProcesso processo, int pidAtual, string? pastaAtual, int? sessaoAlvoId, string? usuarioAlvoSid)
    {
        if (processo.EhFoco || processo.Pid == pidAtual || MesmoDiretorio(processo.CaminhoExe, pastaAtual))
            return MotivoProtecaoProcesso.Foco;

        var porNome = ClassificarNomeOuPacote(processo.NomeExe, processo.PacoteStore);
        if (porNome == MotivoProtecaoProcesso.Foco) return MotivoProtecaoProcesso.Foco;

        // Nota: para apps da Store, hosts compartilhados como wwahost.exe carregam o PacoteStore específico do app;
        // ainda assim nunca permitimos bloqueio pelo nome genérico do host sem PacoteStore, e hosts do sistema
        // como applicationframehost/svchost/msedgewebview2 seguem sempre protegidos.
        if (porNome != MotivoProtecaoProcesso.Nenhum) return porNome;

        if (processo.SessaoId <= 0 || string.IsNullOrWhiteSpace(processo.UsuarioSid) || EhSidDeSistema(processo.UsuarioSid))
            return MotivoProtecaoProcesso.Sistema;

        if (string.IsNullOrWhiteSpace(usuarioAlvoSid)
            || !string.Equals(processo.UsuarioSid, usuarioAlvoSid, StringComparison.OrdinalIgnoreCase)
            || processo.SessaoId != sessaoAlvoId)
            return MotivoProtecaoProcesso.OutroUsuario;

        return MotivoProtecaoProcesso.Nenhum;
    }

    /// <summary>Usado pela interface para impedir que o usuário adicione um processo protegido à lista.</summary>
    public static bool EhProtegidoNaLista(string valorNormalizado)
    {
        var pfn = ItemLista.ExtrairPacoteStore(valorNormalizado);
        return pfn is not null
            ? ClassificarNomeOuPacote(null, pfn) != MotivoProtecaoProcesso.Nenhum
            : ClassificarNomeOuPacote(valorNormalizado, null) != MotivoProtecaoProcesso.Nenhum;
    }

    private static string NormalizarExe(string nome)
    {
        var t = nome.Trim();
        var sep = t.LastIndexOfAny(['\\', '/']);
        if (sep >= 0) t = t[(sep + 1)..];
        return t.Contains('.') ? t.ToLowerInvariant() : t.ToLowerInvariant() + ".exe";
    }

    private static bool MesmoDiretorio(string? caminhoExe, string? pastaAtual)
    {
        if (string.IsNullOrWhiteSpace(caminhoExe) || string.IsNullOrWhiteSpace(pastaAtual)) return false;
        try
        {
            var dirExe = Path.GetFullPath(Path.GetDirectoryName(caminhoExe) ?? "").TrimEnd('\\', '/');
            var dirAtual = Path.GetFullPath(pastaAtual).TrimEnd('\\', '/');
            return dirExe.Length > 0 && string.Equals(dirExe, dirAtual, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }
}

/// <summary>Heurística conservadora para detectar editores com documento aberto ou alterações não salvas.</summary>
public static class AnalisadorEditor
{
    private static readonly HashSet<string> TitulosBlocoDeNotasVazio = new(StringComparer.OrdinalIgnoreCase)
    {
        "Untitled - Notepad", "Sem título - Bloco de Notas", "Sem título - Bloco de notas",
        "Untitled", "Sem título", "Notepad", "Bloco de Notas",
    };

    private static readonly HashSet<string> TitulosOutrosEditoresVazios = new(StringComparer.OrdinalIgnoreCase)
    {
        "Notepad++", "Visual Studio Code", "Microsoft Visual Studio", "Word", "Microsoft Word",
        "Excel", "Microsoft Excel", "PowerPoint", "Microsoft PowerPoint", "LibreOffice",
        "Obsidian", "Sublime Text", "Paint", "Untitled - Paint", "Sem título - Paint",
    };

    public static bool TemArgumentoDeArquivo(string? linhaComando)
    {
        if (string.IsNullOrWhiteSpace(linhaComando)) return false;
        var span = linhaComando.AsSpan().Trim();
        if (span.IsEmpty) return false;

        int pos = 0;
        if (span[0] == '"')
        {
            var fecha = span[1..].IndexOf('"');
            pos = fecha < 0 ? span.Length : fecha + 2;
        }
        else
        {
            var exeIdx = span.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIdx >= 0 && (exeIdx + 4 == span.Length || char.IsWhiteSpace(span[exeIdx + 4])))
                pos = exeIdx + 4;
            else
            {
                var espaco = span.IndexOf(' ');
                pos = espaco < 0 ? span.Length : espaco;
            }
        }

        var resto = span[pos..].Trim();
        if (resto.IsEmpty) return false;

        // Percorre argumentos restantes: qualquer argumento que não seja flag pura ("-..." ou "/w") indica documento/pasta.
        while (!resto.IsEmpty)
        {
            ReadOnlySpan<char> arg;
            if (resto[0] == '"')
            {
                var fecha = resto[1..].IndexOf('"');
                if (fecha < 0) { arg = resto[1..]; resto = []; }
                else { arg = resto.Slice(1, fecha); resto = resto[(fecha + 2)..].TrimStart(); }
            }
            else
            {
                var espaco = resto.IndexOf(' ');
                if (espaco < 0) { arg = resto; resto = []; }
                else { arg = resto[..espaco]; resto = resto[(espaco + 1)..].TrimStart(); }
            }
            if (arg.IsEmpty) continue;
            var txt = arg.ToString();
            if (!(txt.StartsWith('-') || (txt.StartsWith('/') && txt.Length <= 4 && !txt.Contains('\\') && !txt.Contains('.'))))
                return true;
        }
        return false;
    }

    public static bool TemMarcadorDeAlteracao(string? tituloJanela)
    {
        if (string.IsNullOrWhiteSpace(tituloJanela)) return false;
        var t = tituloJanela.Trim();
        return t.StartsWith('*') || t.StartsWith('●') || t.StartsWith('•')
            || t.Contains("* - ", StringComparison.Ordinal)
            || t.Contains("[Modified]", StringComparison.OrdinalIgnoreCase)
            || t.Contains("(Modificado)", StringComparison.OrdinalIgnoreCase)
            || t.Contains("(Unsaved)", StringComparison.OrdinalIgnoreCase);
    }

    public static bool TemDocumentoAberto(string? nomeExe, string? linhaComando, string? tituloJanela, bool temDialogoSalvar)
    {
        if (temDialogoSalvar || TemArgumentoDeArquivo(linhaComando) || TemMarcadorDeAlteracao(tituloJanela)) return true;
        if (string.IsNullOrWhiteSpace(tituloJanela)) return false;
        var t = tituloJanela.Trim();
        var exe = (nomeExe ?? "").Trim().ToLowerInvariant();
        if (exe == "notepad.exe")
            return !TitulosBlocoDeNotasVazio.Contains(t);

        return !TitulosOutrosEditoresVazios.Contains(t);
    }
}
