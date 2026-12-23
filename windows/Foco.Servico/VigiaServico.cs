using System.Diagnostics;
using System.Text.RegularExpressions;
using Foco.Nucleo;
using Foco.Servico.Dns;

namespace Foco.Servico;

public interface IAcoesVigia
{
    bool ExisteServico(string nomeServico);
    bool ServicoEstaRodando(string nomeServico);
    bool ParadaConfirmada(string nomeServico) => ExisteServico(nomeServico) && !ServicoEstaRodando(nomeServico);
    void InstalarServico(string nomeServico, string caminhoExe);
    void IniciarServico(string nomeServico);
}

public sealed record ResultadoVigia(bool BloqueioAtivo, bool Agiu, int CodigoSaida = 0);

public sealed class AcoesVigiaWindows : IAcoesVigia
{
    public AcoesVigiaWindows()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("ações do vigia no Windows");
    }

    public bool ExisteServico(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("consulta de serviço pelo vigia");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        return ExecutarSc($"query {nomeServico}").Codigo == 0;
    }

    public bool ServicoEstaRodando(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("consulta de estado do serviço pelo vigia");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        var (cod, saida) = ExecutarSc($"query {nomeServico}");
        return cod == 0 && Regex.IsMatch(saida, @"STATE\s*:\s*\d+\s+RUNNING");
    }

    public bool ParadaConfirmada(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("confirmação de parada para recuperação de DNS");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        try
        {
            using var servico = new System.ServiceProcess.ServiceController(nomeServico);
            return servico.Status == System.ServiceProcess.ServiceControllerStatus.Stopped;
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    public void InstalarServico(string nomeServico, string caminhoExe)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("reinstalação do serviço pelo vigia");
        MontadorEndurecimento.ValidarNomeServicoPermitido(nomeServico);
        var exe = Path.GetFullPath(caminhoExe);
        var criar = ExecutarSc($"create {nomeServico} binPath= \"\\\"{exe}\\\"\" start= auto obj= LocalSystem DisplayName= \"Foco Bloqueador\"");
        if (criar.Codigo != 0 && !ExisteServico(nomeServico))
            throw new InvalidOperationException($"Vigia falhou ao recriar serviço {nomeServico}: {criar.Saida}");
        ExecutarSc($"description {nomeServico} \"Aplica e mantém as sessões de bloqueio do Foco.\"");
        ExecutarSc($"failure {nomeServico} reset= 0 actions= restart/1000/restart/1000/restart/1000");
        ExecutarSc($"failureflag {nomeServico} 1");
    }

    public void IniciarServico(string nomeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("inicialização do serviço pelo vigia");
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
/// quando há bloqueio confirmado (sessão manual ou janela agendada), reinstala e religa o serviço;
/// quando o bloqueio expirou com serviço parado/ausente ou há proteções residuais, limpa todas as camadas e remove a própria tarefa.
/// </summary>
public static class VigiaServico
{
    private enum EstadoLeituraBloqueio { Ativo, Inativo, Inconclusivo }

    public static ResultadoVigia Executar(ConfigServico cfg)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("execução do vigia do serviço");
        MontadorEndurecimento.ValidarNomeServicoPermitido(cfg.NomeServico);
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(cfg.NomeTarefaVigia);

        var mono = new RelogioMonotonicoReal();
        var rede = RelogioRedeHttp.Padrao(mono);
        var relogios = new Relogios(mono, new RelogioSistemaReal(), rede);
        var exe = Environment.ProcessPath ?? AppContext.BaseDirectory;
        var hosts = new AplicadorHosts(
            AplicadorHosts.CaminhoHostsDoWindows,
            Path.Combine(cfg.PastaDados, "hosts.foco-original"),
            new MontadorHosts(cfg.EhDev ? MarcadoresHosts.Dev : MarcadoresHosts.Producao),
            AplicadorHosts.LimparCacheDns,
            permitirSistemaReal: ContextoExecucao.EhAutorizadoSistemaReal());
        var logDns = new LogArquivo(cfg.ArquivoLog);
        var dnsRede = new AplicadorDnsRede(
            Path.Combine(cfg.PastaDados, "dns-manifesto.json"),
            cfg,
            exe,
            new SistemaDnsRedeWindows(),
            logDns.Escrever);

        var politicas = new AplicadorPoliticas(Path.Combine(cfg.PastaDados, "politicas-manifesto.json"),
            new RegistroWindowsPoliticas(permitirSistemaReal: ContextoExecucao.EhAutorizadoSistemaReal()),
            AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados, logDns.Escrever,
            permitirSistemaReal: ContextoExecucao.EhAutorizadoSistemaReal());
        return Executar(
            cfg,
            exe,
            new AcoesVigiaWindows(),
            new SistemaEndurecimentoWindows(),
            hosts,
            relogios,
            dnsRede: dnsRede, atualizarHora: rede.Atualizar, politicas: politicas);
    }

    internal static ResultadoVigia Executar(
        ConfigServico cfg,
        string? caminhoExe,
        IAcoesVigia acoes,
        ISistemaEndurecimento sistemaEndurecimento,
        AplicadorHosts hosts,
        Relogios relogios,
        string? caminhoCoordenacaoHosts = null,
        AplicadorDnsRede? dnsRede = null, Action? atualizarHora = null, AplicadorPoliticas? politicas = null)
    {
        if (acoes is AcoesVigiaWindows || sistemaEndurecimento is SistemaEndurecimentoWindows || hosts.EhHostsReal)
            ContextoExecucao.ExigirAutorizacaoSistemaReal("execução real do vigia do serviço");

        MontadorEndurecimento.ValidarNomeServicoPermitido(cfg.NomeServico);
        MontadorEndurecimento.ValidarNomeTarefaVigiaPermitido(cfg.NomeTarefaVigia);

        var exe = caminhoExe ?? Environment.ProcessPath ?? AppContext.BaseDirectory;
        var log = new LogArquivo(cfg.ArquivoLog);
        var endurecimento = new AplicadorEndurecimento(
            Path.Combine(cfg.PastaDados, "endurecimento-manifesto.json"),
            cfg,
            exe,
            sistemaEndurecimento,
            log.Escrever,
            caminhoCoordenacaoHosts);

        // O relógio HTTP não resolve nomes se o DNS aponta ao serviço parado.
        // A restauração usa apenas os originais salvos e preserva a sessão.
        if (dnsRede is not null && acoes.ParadaConfirmada(cfg.NomeServico))
        {
            try
            {
                if (dnsRede.Reverter().Erros != 0)
                    log.Escrever("vigia: recuperação de DNS pendente antes de consultar a hora.");
            }
            catch (Exception e) { log.Escrever($"vigia: recuperação de DNS indisponível ({e.GetType().Name})."); }
        }
        atualizarHora?.Invoke();

        var estado = ConsultarEstadoBloqueioComRetentativa(cfg.PastaDados, relogios, log.Escrever);
        if (estado == EstadoLeituraBloqueio.Inconclusivo)
            return new(false, false);

        if (estado == EstadoLeituraBloqueio.Ativo)
        {
            var agiu = false;
            if (!acoes.ExisteServico(cfg.NomeServico))
            {
                var recheckInstalar = ConsultarEstadoBloqueioComRetentativa(cfg.PastaDados, relogios, log.Escrever);
                if (recheckInstalar == EstadoLeituraBloqueio.Inconclusivo) return new(false, false);
                if (recheckInstalar == EstadoLeituraBloqueio.Inativo)
                    return ExecutarLimpezaInativa(cfg, acoes, hosts, endurecimento, dnsRede, relogios, log.Escrever, politicas);

                acoes.InstalarServico(cfg.NomeServico, exe);

                var recheckIniciar = ConsultarEstadoBloqueioComRetentativa(cfg.PastaDados, relogios, log.Escrever);
                if (recheckIniciar == EstadoLeituraBloqueio.Inconclusivo) return new(false, false);
                if (recheckIniciar == EstadoLeituraBloqueio.Inativo)
                    return ExecutarLimpezaInativa(cfg, acoes, hosts, endurecimento, dnsRede, relogios, log.Escrever, politicas);

                acoes.IniciarServico(cfg.NomeServico);
                agiu = true;
                log.Escrever($"vigia: serviço {cfg.NomeServico} reinstalado e religado.");
            }
            else if (!acoes.ServicoEstaRodando(cfg.NomeServico))
            {
                var recheckIniciar = ConsultarEstadoBloqueioComRetentativa(cfg.PastaDados, relogios, log.Escrever);
                if (recheckIniciar == EstadoLeituraBloqueio.Inconclusivo) return new(false, false);
                if (recheckIniciar == EstadoLeituraBloqueio.Inativo)
                    return ExecutarLimpezaInativa(cfg, acoes, hosts, endurecimento, dnsRede, relogios, log.Escrever, politicas);

                acoes.IniciarServico(cfg.NomeServico);
                agiu = true;
                log.Escrever($"vigia: serviço {cfg.NomeServico} religado.");
            }

            return new(true, agiu);
        }

        return ExecutarLimpezaInativa(cfg, acoes, hosts, endurecimento, dnsRede, relogios, log.Escrever, politicas);
    }

    private static ResultadoVigia ExecutarLimpezaInativa(
        ConfigServico cfg,
        IAcoesVigia acoes,
        AplicadorHosts hosts,
        AplicadorEndurecimento endurecimento,
        AplicadorDnsRede? dnsRede,
        Relogios relogios,
        Action<string> log,
        AplicadorPoliticas? politicas)
    {
        var servicoAtivo = acoes.ExisteServico(cfg.NomeServico) && acoes.ServicoEstaRodando(cfg.NomeServico);
        var caminhoPoliticas = Path.Combine(cfg.PastaDados, "politicas-manifesto.json");
        if (servicoAtivo && !File.Exists(caminhoPoliticas) && !File.Exists(caminhoPoliticas + ".corrompido")
            && !hosts.EstaAplicado() && !endurecimento.TemPendenciasDeLimpeza() && dnsRede?.TemPendenciasDeLimpeza() != true)
            return new(false, false);

        var agiu = false;

        var antesHosts = ConsultarEstadoBloqueioComRetentativa(cfg.PastaDados, relogios, log);
        if (antesHosts != EstadoLeituraBloqueio.Inativo)
            return new(antesHosts == EstadoLeituraBloqueio.Ativo, false);

        var hostsOk = true;
        try
        {
            if (hosts.Remover().Alterou) agiu = true;
        }
        catch (Exception e)
        {
            hostsOk = false;
            log($"vigia: falha ao remover bloco do hosts fora de bloqueio: {e.Message}");
        }

        var dnsOk = true;
        if (dnsRede is not null)
        {
            var antesDns = ConsultarEstadoBloqueioComRetentativa(cfg.PastaDados, relogios, log);
            if (antesDns != EstadoLeituraBloqueio.Inativo)
                return new(antesDns == EstadoLeituraBloqueio.Ativo, agiu);
            try
            {
                var rDns = dnsRede.Reverter();
                if (rDns.Alterou) agiu = true;
                dnsOk = rDns.Erros == 0;
            }
            catch (Exception e)
            {
                dnsOk = false;
                log($"vigia: falha ao restaurar DNS/firewall fora de bloqueio: {e.Message}");
            }
        }

        var antesEndurecimento = ConsultarEstadoBloqueioComRetentativa(cfg.PastaDados, relogios, log);
        if (antesEndurecimento != EstadoLeituraBloqueio.Inativo)
            return new(antesEndurecimento == EstadoLeituraBloqueio.Ativo, agiu);

        var politicasOk = false;
        try
        {
            if (File.Exists(caminhoPoliticas))
            {
                if (politicas is null) throw new IOException("Adaptador de políticas indisponível.");
                if (politicas.Reverter().Erros != 0) throw new IOException("Políticas pendentes.");
            }
            politicasOk = !File.Exists(caminhoPoliticas) && !File.Exists(caminhoPoliticas + ".corrompido");
        }
        catch (Exception e) { log($"vigia: falha ao recuperar políticas: {e.Message}"); }

        var endurecimentoOk = false;
        try
        {
            var res = endurecimento.Reverter(podeRemoverTarefaVigia: hostsOk && dnsOk && politicasOk);
            if (res.Alterou) agiu = true;
            endurecimentoOk = res.Erros == 0;
        }
        catch (Exception e)
        {
            log($"vigia: falha ao reverter endurecimento fora de bloqueio: {e.Message}");
        }

        if (hostsOk && dnsOk && politicasOk && endurecimentoOk)
        {
            if (agiu)
                log($"vigia: limpeza concluída fora de bloqueio para {cfg.NomeServico}.");
        }
        else
        {
            log($"vigia: limpeza pendente para {cfg.NomeServico} (hostsOk={hostsOk}, dnsOk={dnsOk}, politicasOk={politicasOk}, endurecimentoOk={endurecimentoOk}); tarefa vigia preservada.");
        }

        return new(false, agiu);
    }

    private static EstadoLeituraBloqueio ConsultarEstadoBloqueioComRetentativa(string pastaDados, Relogios rel, Action<string> log)
    {
        for (var tentativa = 0; tentativa < 3; tentativa++)
        {
            var estado = ConsultarEstadoBloqueio(pastaDados, rel, log);
            if (estado != EstadoLeituraBloqueio.Inconclusivo) return estado;
            if (tentativa < 2) Thread.Sleep(150);
        }
        return EstadoLeituraBloqueio.Inconclusivo;
    }

    private static EstadoLeituraBloqueio ConsultarEstadoBloqueio(string pastaDados, Relogios rel, Action<string> log)
    {
        var caminhoSessao = Path.Combine(pastaDados, "sessao.json");
        var repoSessao = new RepositorioSessao(caminhoSessao);
        try
        {
            var estado = repoSessao.Carregar();
            if (estado is not null && Sessao.Restaurar(estado, rel).Ativa)
                return EstadoLeituraBloqueio.Ativo;
        }
        catch (SessaoCorrompidaException)
        {
            var ultima = new DateTimeOffset(File.GetLastWriteTimeUtc(caminhoSessao), TimeSpan.Zero);
            var agora = rel.Rede.ObterHoraUtc() ?? rel.Sistema.AgoraUtc;
            if (agora < ultima + MotorServico.LimiteSessaoCorrompida)
                return EstadoLeituraBloqueio.Ativo;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"vigia: falha transitória ao ler sessao.json ({e.Message}); leitura inconclusiva, mantendo estado atual.");
            return EstadoLeituraBloqueio.Inconclusivo;
        }

        try
        {
            var agenda = new AgendaServico(pastaDados, rel, log);
            var reg = agenda.Ler();
            return reg.Agenda.Consultar(reg.UltimaHora, TimeZoneInfo.Local).Ativa
                ? EstadoLeituraBloqueio.Ativo
                : EstadoLeituraBloqueio.Inativo;
        }
        catch (AgendaInseguraException)
        {
            log("vigia: agenda legada sem janela mínima de segurança ignorada para permitir recuperação.");
            return EstadoLeituraBloqueio.Inativo;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            log($"vigia: falha transitória ao ler agenda.json ({e.Message}); leitura inconclusiva, mantendo estado atual.");
            return EstadoLeituraBloqueio.Inconclusivo;
        }
    }
}
