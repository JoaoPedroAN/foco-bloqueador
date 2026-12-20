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
            return ConferirOuReparar(cfg.PastaDados, modo == "--recuperar", Parado, hosts, dns);
        }
        catch (Exception e)
        {
            log.Escrever($"Recuperação inconclusiva ({e.GetType().Name}).");
            return 2;
        }
    }

    internal static int ConferirOuReparar(string pasta, bool reparar, Func<bool> parado,
        AplicadorHosts hosts, AplicadorDnsRede dns)
    {
        bool Seguro()
        {
            if (!parado() || Directory.EnumerateFiles(pasta).Any(p =>
                p.Contains(".corrompid", StringComparison.OrdinalIgnoreCase) ||
                p.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase))) return false;
            var sessao = new RepositorioSessao(Path.Combine(pasta, "sessao.json")).Carregar();
            var agenda = new RepositorioAgenda(Path.Combine(pasta, "agenda.json")).Carregar()?.Agenda;
            // Sem rede, só o saldo zero gravado prova o fim. Qualquer agenda
            // ligada ou transição futura exige reconciliação pelo serviço.
            return (sessao == null || sessao.UltimoHorarioUtc == sessao.FimUtc)
                && agenda?.Pendente == null && agenda?.Horarios.Any(h => h.Ligado) != true;
        }
        try
        {
            if (!Seguro()) return 2;
            if (reparar)
            {
                if (dns.TemPendenciasDeLimpeza() && dns.Reverter().Erros != 0) return 1;
                if (!Seguro()) return 2;
                if (hosts.EstaAplicado()) hosts.Remover();
            }
            if (!Seguro()) return 2;
            return hosts.EstaAplicado() || dns.TemPendenciasDeLimpeza() ||
                Directory.EnumerateFiles(pasta, "*manifesto*.json").Any() ? 1 : 0;
        }
        catch (Exception) { return 2; }
    }
}
