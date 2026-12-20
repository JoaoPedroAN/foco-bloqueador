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
        if (cfg.EhDev || !OperatingSystem.IsWindows() || !WindowsIdentity.GetCurrent().IsSystem) return 2;
        var log = new LogArquivo(cfg.ArquivoLog);
        try
        {
            var exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "FocoBloqueador", "servico", "Foco.Servico.exe");
            if (!string.Equals(Environment.ProcessPath, exe, StringComparison.OrdinalIgnoreCase)) return 2;
            var acoes = new AcoesVigiaWindows();
            bool Parado() => acoes.ParadaConfirmada(cfg.NomeServico);
            var dns = new AplicadorDnsRede(Path.Combine(cfg.PastaDados, "dns-manifesto.json"), cfg,
                exe, new SistemaDnsRedeWindows(), log.Escrever);
            var hosts = new AplicadorHosts(AplicadorHosts.CaminhoHostsDoWindows,
                Path.Combine(cfg.PastaDados, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Producao),
                AplicadorHosts.LimparCacheDns, permitirSistemaReal: true);
            if (!Parado()) return 2;
            if (modo == "--recuperar-rede")
            {
                if (dns.Reverter().Erros != 0 || dns.TemPendenciasDeLimpeza()) return 1;
                return 0;
            }
            return ConferirOuReparar(cfg.PastaDados, modo == "--recuperar", Parado, hosts, dns, MarcaDeTempo.Capturar());
        }
        catch (Exception e)
        {
            log.Escrever($"Recuperação inconclusiva ({e.GetType().Name}).");
            return 2;
        }
    }

    internal static int ConferirOuReparar(string pasta, bool reparar, Func<bool> parado,
        AplicadorHosts hosts, AplicadorDnsRede dns, MarcaDeTempo? atual = null)
    {
        var repo = new RepositorioSessao(Path.Combine(pasta, "sessao.json"));
        var horarios = new RepositorioAgenda(Path.Combine(pasta, "agenda.json"));
        bool Seguro(out EstadoSessao? sessao)
        {
            sessao = repo.Carregar();
            var r = horarios.Carregar();
            if (!parado()) return false;
            if (sessao != null && sessao.UltimoHorarioUtc < sessao.FimUtc &&
                (sessao.Marca?.Decorrido(atual) is not { } tempo || tempo < sessao.FimUtc - sessao.UltimoHorarioUtc)) return false;
            if (r?.Agenda.Pendente != null) return false;
            if (r?.Agenda.Horarios.Any(h => h.Ligado) == true)
            {
                if (r.Marca?.Decorrido(atual) is not { } intervalo ||
                    r.Agenda.Consultar(r.UltimaHora + intervalo, TimeZoneInfo.Local).Ativa) return false;
            }
            else if (reparar && sessao == null && (hosts.EstaAplicado() || dns.TemPendenciasDeLimpeza())) return false;
            return true;
        }
        try
        {
            if (!Seguro(out var estado)) return 2;
            if (reparar)
            {
                if (!Seguro(out var confirmado) || confirmado != estado) return 2;
                if (dns.TemPendenciasDeLimpeza() && dns.Reverter().Erros != 0) return 1;
                if (!Seguro(out confirmado) || confirmado != estado) return 2;
                if (hosts.EstaAplicado()) hosts.Remover();
                if (estado != null && estado.UltimoHorarioUtc < estado.FimUtc && !File.Exists(Path.Combine(pasta, "sessao.json.tmp")))
                {
                    if (!Seguro(out confirmado) || confirmado != estado) return 2;
                    try { repo.Salvar(estado with { UltimoHorarioUtc = estado.FimUtc }); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return 1; }
                }
            }
            if (!Seguro(out var fim)) return 2;
            return fim?.UltimoHorarioUtc < fim?.FimUtc || hosts.EstaAplicado() || dns.TemPendenciasDeLimpeza() ||
                Directory.EnumerateFiles(pasta).Select(Path.GetFileName).Any(n => n != null &&
                    (n.Contains(".corrompid", StringComparison.OrdinalIgnoreCase) || n.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) ||
                     n.EndsWith("manifesto.json", StringComparison.OrdinalIgnoreCase))) ? 1 : 0;
        }
        catch (Exception) { return 2; }
    }
}
