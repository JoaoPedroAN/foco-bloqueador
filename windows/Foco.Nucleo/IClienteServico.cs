using Foco.Nucleo.Cotas;

namespace Foco.Nucleo;

/// <summary>Não foi possível falar com o serviço (não instalado, parado ou o cano não é dele).</summary>
public class ServicoIndisponivelException : Exception
{
    public ServicoIndisponivelException(string mensagem, Exception? interna = null) : base(mensagem, interna) { }
}

public sealed record AvisoBloqueioApp(long Sequencia, string Aplicativo, DateTimeOffset? FimUtc, DateTimeOffset MomentoUtc);
public sealed record StatusRemoto(bool Ativa, double RestanteSegundos, DateTimeOffset? FimUtc, bool Provisoria, bool Corrompida, bool SoAgenda = false, DateTimeOffset? Proxima = null, AvisoBloqueioApp? UltimoBloqueioApp = null, bool DnsIncompleto = false, string Pendencias = "", bool ChromeRecente = false, bool EdgeRecente = false);
public sealed record EstadoExtensaoRemoto(StatusRemoto Status, string[] DominiosBloqueados);
public sealed record RespostaRemota(bool Ok, string? Erro);
public sealed record RespostaIniciarRemota(bool Ok, string? Erro, StatusRemoto? Status);

/// <summary>O que a interface pode pedir ao serviço (os comandos do pipe; não existe "parar").</summary>
public interface IClienteAgenda
{
    Task<Agenda> LerAgendaAsync();
    Task<RespostaRemota> SalvarAgendaAsync(Horario[] horarios);
    Task<RespostaRemota> CancelarPendenciaAsync();
}

public interface IClienteListasExternas
{
    Task<RespostaRemota> AtualizarListasExternasAsync();
}

public interface IClienteCotas
{
    Task<ResumoCotas> LerCotasAsync();
    Task<RespostaRemota> SalvarCotasAsync(IReadOnlyList<RegraCota> regras);
    Task<RespostaRemota> AtivarCotaAsync(TipoAlvoCota tipo, string alvo);
    Task<RespostaRemota> PausarCotaAsync(TipoAlvoCota tipo, string alvo);
}

public interface IClienteServico
{
    Task<StatusRemoto> StatusAsync();
    Task<RespostaIniciarRemota> IniciarSessaoAsync(int segundos);
    Task<ListaBloqueio> LerListaAsync();
    Task<RespostaRemota> AdicionarAsync(TipoItem tipo, string valor);
    Task<RespostaRemota> SalvarListaAsync(ListaBloqueio lista);
}
