namespace Foco.Nucleo;

/// <summary>O que é gravado em sessao.json para a sessão sobreviver a reinícios.</summary>
/// <param name="InicioUtc">Quando começou.</param>
/// <param name="FimUtc">Horário absoluto de término (P2).</param>
/// <param name="DuracaoSegundos">Duração total escolhida.</param>
/// <param name="IniciadaSemRede">Verdadeiro se a sessão nasceu sem hora da rede: o FimUtc veio do relógio do sistema e é refeito quando a rede aparecer (W05).</param>
/// <param name="UltimoHorarioUtc">Último instante "visto" pela sessão, estimado só pelo contador monotônico (nunca pelo relógio do sistema).</param>
public sealed record EstadoSessao(
    DateTimeOffset InicioUtc,
    DateTimeOffset FimUtc,
    long DuracaoSegundos,
    DateTimeOffset UltimoHorarioUtc,
    bool IniciadaSemRede = false)
{
    public MarcaDeTempo? Marca { get; init; }
}
