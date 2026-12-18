using System.Diagnostics;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Foco.Nucleo;

namespace Foco.Servico;

public interface IAcoesVigia
{
    bool ExisteServico(string nomeServico);
    bool ServicoEstaRodando(string nomeServico);
    void InstalarServico(string nomeServico, string caminhoExe);
    void IniciarServico(string nomeServico);
}

public sealed record ResultadoVigia(bool BloqueioAtivo, bool Agiu, int CodigoSaida = 0);

public sealed class AcoesVigiaWindows : IAcoesVigia
{
    public bool ExisteServico(string nomeServico)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        return ExecutarSc($"query {nomeServico}").Codigo == 0;
    }

    public bool ServicoEstaRodando(string nomeServico)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        var (cod, saida) = ExecutarSc($"query {nomeServico}");
        return cod == 0 && Regex.IsMatch(saida, @"STATE\s*:\s*\d+\s+RUNNING");
    }

    public void InstalarServico(string nomeServico, string caminhoExe)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        var exe = Path.GetFullPath(caminhoExe);
        var criar = ExecutarSc($"create {nomeServico} binPath= \"\\\"{exe}\\\"\" start= auto obj= LocalSystem DisplayName= \"Foco Bloqueador\"");
        if (criar.Codigo != 0 && ExisteServico(nomeServico) == false)
            throw new InvalidOperationException($"Vigia falhou ao recriar serviço {nomeServico}: {criar.Saida}");
        ExecutarSc($"description {nomeServico} \"Aplica e mantém as sessões de bloqueio do Foco.\"");
        ExecutarSc($"failure {nomeServico} reset= 0 actions= restart/1000/restart/1000/restart/1000");
        ExecutarSc($"failureflag {nomeServico} 1");
    }

    public void IniciarServico(string nomeServico)
    {
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        if (ServicoEstaRodando(nomeServico)) return;
        var r = ExecutarSc($"start {nomeServico}");
        if (r.Codigo != 0 && !ServicoEstaRodando(nomeServico))
            throw new InvalidOperationException($"Vigia falhou ao iniciar serviço {nomeServico}: {r.Saida}");
    }

    private static (int Codigo, string Saida) ExecutarSc(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("sc.exe", args)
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
}

/// <summary>
/// Executado pela tarefa agendada vigia (--vigia) como SYSTEM a cada minuto e no logon/boot:
/// verifica se há sessão manual ou janela agendada ativa e, em caso afirmativo, reinstala e religa o serviço se tiver sumido ou parado.
/// </summary>
public static class VigiaServico
{
    public static ResultadoVigia Executar(ConfigServico cfg) =>
        Executar(
            cfg,
            caminhoExe: null,
            acoes: null,
            relogios: null,
            limites: null,
            permitirSistemaReal: false,
            valorGithubActions: Environment.GetEnvironmentVariable("GITHUB_ACTIONS"),
            ehSystem: OperatingSystem.IsWindows() && WindowsIdentity.GetCurrent().IsSystem);

    public static ResultadoVigia Executar(
        ConfigServico cfg,
        string? caminhoExe = null,
        IAcoesVigia? acoes = null,
        Relogios? relogios = null,
        Limites? limites = null,
        bool permitirSistemaReal = false,
        string? valorGithubActions = null,
        bool ehSystem = false)
    {
        var noActions = valorGithubActions == "true";
        if (!permitirSistemaReal && !ehSystem && !noActions)
            throw new InvalidOperationException("Recusado: o vigia do serviço só pode executar como SYSTEM ou no GitHub Actions.");

        MontadorEndurecimento.ValidarNomeServicoPermitido(cfg.NomeServico);
        var exe = caminhoExe ?? Environment.ProcessPath ?? AppContext.BaseDirectory;
        var log = new LogArquivo(cfg.ArquivoLog);

        if (relogios is null)
        {
            var mono = new RelogioMonotonicoReal();
            var rede = RelogioRedeHttp.Padrao(mono);
            rede.Atualizar();
            relogios = new Relogios(mono, new RelogioSistemaReal(), rede);
        }

        if (!BloqueioEstaAtivo(cfg.PastaDados, relogios, log.Escrever))
            return new(false, false);

        acoes ??= new AcoesVigiaWindows();
        var agiu = false;
        if (!acoes.ExisteServico(cfg.NomeServico))
        {
            acoes.InstalarServico(cfg.NomeServico, exe);
            acoes.IniciarServico(cfg.NomeServico);
            agiu = true;
            log.Escrever($"vigia: serviço {cfg.NomeServico} reinstalado e religado.");
        }
        else if (!acoes.ServicoEstaRodando(cfg.NomeServico))
        {
            acoes.IniciarServico(cfg.NomeServico);
            agiu = true;
            log.Escrever($"vigia: serviço {cfg.NomeServico} religado.");
        }

        return new(true, agiu);
    }

    private static bool BloqueioEstaAtivo(string pastaDados, Relogios rel, Action<string> log)
    {
        var caminhoSessao = Path.Combine(pastaDados, "sessao.json");
        var repoSessao = new RepositorioSessao(caminhoSessao);
        try
        {
            var estado = repoSessao.Carregar();
            if (estado is not null && Sessao.Restaurar(estado, rel).Ativa)
                return true;
        }
        catch (SessaoCorrompidaException)
        {
            var ultima = new DateTimeOffset(File.GetLastWriteTimeUtc(caminhoSessao), TimeSpan.Zero);
            var agora = rel.Rede.ObterHoraUtc() ?? rel.Sistema.AgoraUtc;
            if (agora < ultima + MotorServico.LimiteSessaoCorrompida)
                return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Se não deu para ler o sessao.json por bloqueio transitório, assume que pode haver sessão ativa.
            log($"vigia: falha transitória ao ler sessao.json ({e.Message}); mantendo vigilância.");
            return true;
        }

        var agenda = new AgendaServico(pastaDados, rel, log);
        var reg = agenda.Ler();
        return reg.Agenda.Consultar(reg.UltimaHora, TimeZoneInfo.Local).Ativa;
    }
}
