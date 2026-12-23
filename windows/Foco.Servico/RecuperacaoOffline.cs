using Foco.Nucleo;
using Foco.Servico.Dns;
using System.Security.Principal;

namespace Foco.Servico;

// Caminhos fixos do pacote. Nunca cria, inicia ou reconfigura um serviço.
// O SCM chama apenas a devolução da rede após falhas consecutivas.
internal static class RecuperacaoOffline
{
    internal static int Executar(ConfigServico cfg, string modo)
    {
        if (cfg != ConfigServico.Producao || !OperatingSystem.IsWindows()) return 2;
        try
        {
            using var identidade = WindowsIdentity.GetCurrent();
            if (!identidade.IsSystem)
                return ContextoExecucao.ComAutorizacaoPessoal(cfg, () => Operar(cfg, modo, true));
            var resultado = Operar(cfg, modo, false);
            // Apenas no pacote pessoal. Não manter a trava durante a espera nem reiniciar o serviço.
            if (modo == "--recuperar-rede" && File.Exists(Path.Combine(cfg.PastaDados, "dono.txt")))
            {
                var relogio = System.Diagnostics.Stopwatch.StartNew();
                var repo = new RepositorioSessao(cfg.ArquivoSessao);
                while (relogio.Elapsed < TimeSpan.FromHours(13) && AssistenteRecuperacao.ParadoOuAusente(cfg.NomeServico))
                {
                    if (resultado == 1) resultado = Operar(cfg, modo, false);
                    var estado = repo.Carregar();
                    if (estado == null || estado.Marca?.Decorrido(MarcaDeTempo.Capturar()) is not { } tempo) break;
                    var falta = estado.FimUtc - estado.UltimoHorarioUtc - tempo;
                    if (falta <= TimeSpan.Zero)
                    {
                        resultado = Operar(cfg, "--recuperar", false);
                        if (resultado == 0) return 0;
                    }
                    Thread.Sleep(falta > TimeSpan.Zero && falta < TimeSpan.FromSeconds(5) ? falta : TimeSpan.FromSeconds(5));
                }
            }
            return resultado;
        }
        catch (Exception) { return 2; }
    }

    internal static FileStream Travar(string pasta) => new(Path.Combine(pasta, "servico.lock"),
        FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

    private static int Operar(ConfigServico cfg, string modo, bool pessoal)
    {
        var log = new LogArquivo(cfg.ArquivoLog);
        try
        {
            var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "FocoBloqueador", "servico", "Foco.Servico.exe");
            if (!string.Equals(Environment.ProcessPath, exe, StringComparison.OrdinalIgnoreCase)) return 2;
            var acoes = new AcoesVigiaWindows();
            bool Parado() => pessoal ? AssistenteRecuperacao.ParadoOuAusente(cfg.NomeServico) : acoes.ParadaConfirmada(cfg.NomeServico);
            var dns = new AplicadorDnsRede(Path.Combine(cfg.PastaDados, "dns-manifesto.json"), cfg,
                exe, new SistemaDnsRedeWindows(), log.Escrever);
            var hosts = new AplicadorHosts(AplicadorHosts.CaminhoHostsDoWindows,
                Path.Combine(cfg.PastaDados, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Producao),
                AplicadorHosts.LimparCacheDns, permitirSistemaReal: true);
            var endurecimento = new AplicadorEndurecimento(Path.Combine(cfg.PastaDados, "endurecimento-manifesto.json"),
                cfg, exe, new SistemaEndurecimentoWindows(), log.Escrever);
            if (!Parado()) return 2;
            if (modo == "--recuperar-rede")
            {
                using var trava = Travar(cfg.PastaDados);
                if (!Parado()) return 2;
                if (dns.Reverter().Erros != 0 || dns.TemPendenciasDeLimpeza()) return 1;
                return 0;
            }
            return ConferirOuReparar(cfg.PastaDados, modo == "--recuperar", Parado, hosts, dns, MarcaDeTempo.Capturar(), endurecimento);
        }
        catch (Exception e)
        {
            log.Escrever($"Recuperação inconclusiva ({e.GetType().Name}).");
            return 2;
        }
    }

    internal static int ConferirOuReparar(string pasta, bool reparar, Func<bool> parado,
        AplicadorHosts hosts, AplicadorDnsRede dns, MarcaDeTempo? atual = null, AplicadorEndurecimento? endurecimento = null)
    {
        var repo = new RepositorioSessao(Path.Combine(pasta, "sessao.json"));
        var caminhoAgenda = Path.Combine(pasta, "agenda.json");
        var horarios = new RepositorioAgenda(caminhoAgenda);
        bool Seguro(out EstadoSessao? sessao, out bool agendaInsegura)
        {
            sessao = repo.Carregar();
            RegistroAgenda? r = null;
            agendaInsegura = false;
            try { r = horarios.Carregar(); }
            catch (AgendaInseguraException) { agendaInsegura = true; }
            if (!parado()) return false;
            if (sessao != null && sessao.UltimoHorarioUtc < sessao.FimUtc &&
                (sessao.Marca?.Decorrido(atual) is not { } tempo || tempo < sessao.FimUtc - sessao.UltimoHorarioUtc)) return false;
            if (r?.Agenda.Pendente != null) return false;
            if (r?.Agenda.Horarios.Any(h => h.Ligado) == true)
            {
                if (r.Marca?.Decorrido(atual) is not { } intervalo ||
                    r.Agenda.Consultar(r.UltimaHora + intervalo, TimeZoneInfo.Local).Ativa) return false;
            }
            else if (!agendaInsegura && reparar && sessao == null && (hosts.EstaAplicado() || dns.TemPendenciasDeLimpeza())) return false;
            return true;
        }
        try
        {
            using var trava = reparar ? Travar(pasta) : null;
            if (!Seguro(out var estado, out var agendaInsegura)) return 2;
            if (reparar)
            {
                if (!Seguro(out var confirmado, out var inseguraConfirmada) || confirmado != estado || inseguraConfirmada != agendaInsegura) return 2;
                if (dns.TemPendenciasDeLimpeza() && dns.Reverter().Erros != 0) return 1;
                if (!Seguro(out confirmado, out inseguraConfirmada) || confirmado != estado || inseguraConfirmada != agendaInsegura) return 2;
                if (hosts.EstaAplicado()) hosts.Remover();
                if (!Seguro(out confirmado, out inseguraConfirmada) || confirmado != estado || inseguraConfirmada != agendaInsegura) return 2;
                if (endurecimento?.TemPendenciasDeLimpeza() == true && endurecimento.Reverter(podeRemoverTarefaVigia: true).Erros != 0) return 1;
                if (agendaInsegura && File.Exists(caminhoAgenda))
                {
                    if (!Seguro(out confirmado, out inseguraConfirmada) || confirmado != estado || !inseguraConfirmada) return 2;
                    try { File.Move(caminhoAgenda, caminhoAgenda + ".corrompida", overwrite: true); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 1; }
                }
                if (estado != null && estado.UltimoHorarioUtc < estado.FimUtc && !File.Exists(Path.Combine(pasta, "sessao.json.tmp")))
                {
                    if (!Seguro(out confirmado, out _) || confirmado != estado) return 2;
                    try { repo.Salvar(estado with { UltimoHorarioUtc = estado.FimUtc }); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 1; }
                }
            }
            if (!Seguro(out var fim, out var inseguraFim)) return 2;
            return inseguraFim || fim?.UltimoHorarioUtc < fim?.FimUtc || hosts.EstaAplicado() || dns.TemPendenciasDeLimpeza() ||
                endurecimento?.TemPendenciasDeLimpeza() == true ||
                Directory.EnumerateFiles(pasta).Select(Path.GetFileName).Any(n => n != null &&
                    (n.Contains(".corrompid", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                     n.Contains("manifesto", StringComparison.OrdinalIgnoreCase) && n.EndsWith(".json", StringComparison.OrdinalIgnoreCase))) ? 1 : 0;
        }
        catch (Exception) { return 2; }
    }
}
