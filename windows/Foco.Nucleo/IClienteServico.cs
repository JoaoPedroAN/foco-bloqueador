namespace Foco.Nucleo;

/// <summary>Não foi possível falar com o serviço (não instalado, parado ou o cano não é dele).</summary>
public class ServicoIndisponivelException : Exception
{
    public ServicoIndisponivelException(string mensagem, Exception? interna = null) : base(mensagem, interna) { }
}

public sealed record StatusRemoto(bool Ativa, double RestanteSegundos, DateTimeOffset? FimUtc, bool Provisoria, bool Corrompida);
public sealed record RespostaRemota(bool Ok, string? Erro);
public sealed record RespostaIniciarRemota(bool Ok, string? Erro, StatusRemoto? Status);

/// <summary>O que a interface pode pedir ao serviço (os mesmos 5 comandos do pipe; não existe "parar").</summary>
public interface IClienteServico
{
    Task<StatusRemoto> StatusAsync();
    Task<RespostaIniciarRemota> IniciarSessaoAsync(int segundos);
    Task<ListaBloqueio> LerListaAsync();
    Task<RespostaRemota> AdicionarAsync(TipoItem tipo, string valor);
    Task<RespostaRemota> SalvarListaAsync(ListaBloqueio lista);
}
