using Foco.Nucleo.Cotas;

namespace Foco.Nucleo;

public sealed record IdentidadeProcesso(
    int Pid,
    DateTimeOffset InicioUtc,
    string NomeExe,
    string? CaminhoExe,
    string? PacoteStore,
    int SessaoId,
    string? UsuarioSid,
    bool EhEditor,
    bool EhFoco = false);

public sealed record ProcessoObservado(
    IdentidadeProcesso Id,
    string? LinhaComando = null,
    string? TituloJanela = null,
    bool TemDialogoSalvar = false);

public enum AcaoProcesso
{
    Nenhuma,
    IgnoradoForaDoBloqueio,
    IgnoradoNaoListado,
    IgnoradoProtegido,
    IgnoradoEditorComDocumentoAberto,
    IgnoradoIdentidadeAlterada,
    EncerradoSuave,
    EncerradoForcado,
    FalhaAoEncerrar,
}

public sealed record DecisaoMonitorProcesso(
    IdentidadeProcesso Processo,
    AcaoProcesso Acao,
    MotivoProtecaoProcesso MotivoProtecao,
    string? AlvoCorrespondente,
    string Detalhe);

public enum ResultadoFechamentoSuave
{
    Fechou,
    AindaAberto,
    TemDocumentoAberto,
    Indisponivel,
    TelegramAutenticadoOculto,
}

public sealed record ContextoBloqueio(
    bool Ativo,
    DateTimeOffset? FimUtc,
    ListaBloqueio Lista,
    ExcecoesCotaAtivas? ExcecoesCota = null);

public interface IProcessosSistema
{
    int PidAtual { get; }
    string? PastaAplicacaoAtual { get; }
    (int? SessaoId, string? UsuarioSid) ObterSessaoInterativaAtiva();
    IReadOnlyList<ProcessoObservado> Listar();
    IdentidadeProcesso? Revalidar(int pid);
    ResultadoFechamentoSuave TentarFecharSuave(IdentidadeProcesso processo, bool verificarEditorSemDocumento);
    bool TentarEncerrarForcado(IdentidadeProcesso processo);
}

/// <summary>
/// Motor puro de monitoramento e encerramento seguro de apps de distração no Windows (W07).
/// Separa decisão isolada testável das chamadas reais ao sistema operacional (<see cref="IProcessosSistema"/>).
/// </summary>
public sealed class MonitorProcessos
{
    private readonly IProcessosSistema _sistema;
    private readonly HashSet<IdentidadeProcesso> _recusas = [];

    public MonitorProcessos(IProcessosSistema sistema) => _sistema = sistema;

    public static string? IdentificarAlvo(IdentidadeProcesso id, ListaBloqueio lista) =>
        IdentificarAlvo(id, lista, null);

    public static string? IdentificarAlvo(IdentidadeProcesso id, ListaBloqueio lista, ExcecoesCotaAtivas? excecoesCota)
    {
        if (!string.IsNullOrWhiteSpace(id.PacoteStore) && lista.BloqueiaPacoteStore(id.PacoteStore))
        {
            var alvoStore = "store:" + id.PacoteStore.Trim().ToLowerInvariant();
            if (excecoesCota is not null && excecoesCota.PermiteProcesso(alvoStore) && !ClassificadorPornografia.EhAppPornografia(alvoStore))
                return null;
            return alvoStore;
        }
        if (!string.IsNullOrWhiteSpace(id.NomeExe) && lista.BloqueiaProcesso(id.NomeExe))
        {
            var alvoExe = ItemLista.Criar(TipoItem.ProcessoWindows, id.NomeExe)?.Valor ?? id.NomeExe.ToLowerInvariant();
            if (excecoesCota is not null && excecoesCota.PermiteProcesso(alvoExe) && !ClassificadorPornografia.EhAppPornografia(alvoExe))
                return null;
            return alvoExe;
        }
        return null;
    }

    /// <summary>Avalia um processo sem executar efeitos colaterais (para testes isolados de decisão).</summary>
    public DecisaoMonitorProcesso Avaliar(ProcessoObservado proc, ContextoBloqueio ctx, int? sessaoAlvoId, string? usuarioAlvoSid)
    {
        if (!ctx.Ativo)
            return new(proc.Id, AcaoProcesso.IgnoradoForaDoBloqueio, MotivoProtecaoProcesso.Nenhum, null, "Fora do bloqueio.");

        var alvo = IdentificarAlvo(proc.Id, ctx.Lista, ctx.ExcecoesCota);
        if (alvo is null)
            return new(proc.Id, AcaoProcesso.IgnoradoNaoListado, MotivoProtecaoProcesso.Nenhum, null, "Não está na lista.");

        var protecao = ProcessosProtegidos.VerificarProtecao(proc.Id, _sistema.PidAtual, _sistema.PastaAplicacaoAtual, sessaoAlvoId, usuarioAlvoSid);
        if (protecao != MotivoProtecaoProcesso.Nenhum)
            return new(proc.Id, AcaoProcesso.IgnoradoProtegido, protecao, alvo, $"Protegido ({protecao}).");

        if ((proc.Id.EhEditor || ProcessosProtegidos.EhEditor(proc.Id.NomeExe))
            && AnalisadorEditor.TemDocumentoAberto(proc.Id.NomeExe, proc.LinhaComando, proc.TituloJanela, proc.TemDialogoSalvar))
            return new(proc.Id, AcaoProcesso.IgnoradoEditorComDocumentoAberto, MotivoProtecaoProcesso.Nenhum, alvo, "Editor com documento aberto.");

        if (proc.TemDialogoSalvar || AnalisadorEditor.TemMarcadorDeAlteracao(proc.TituloJanela))
            return new(proc.Id, AcaoProcesso.FalhaAoEncerrar, MotivoProtecaoProcesso.Nenhum, alvo, "Salve o trabalho e feche a janela.");

        return new(proc.Id, AcaoProcesso.Nenhuma, MotivoProtecaoProcesso.Nenhum, alvo, "Elegível para encerramento.");
    }

    private DecisaoMonitorProcesso Revalidar(ProcessoObservado proc, Func<ContextoBloqueio> obterContexto)
    {
        // A igualdade do record inclui o caminho completo e as proteções, além do PID e do instante de criação.
        var atual = _sistema.Revalidar(proc.Id.Pid);
        var (sessao, sid) = _sistema.ObterSessaoInterativaAtiva();
        var ctx = obterContexto();
        if (ctx.Ativo && atual != proc.Id)
            return new(proc.Id, AcaoProcesso.IgnoradoIdentidadeAlterada, MotivoProtecaoProcesso.Nenhum, null,
                "O processo terminou ou mudou de identidade.");
        return Avaliar(proc, ctx, sessao, sid);
    }

    /// <summary>
    /// Executa um ciclo completo de verificação: fora do bloqueio não consulta nem interfere;
    /// durante o bloqueio, valida proteção, preserva editores com documento aberto,
    /// revalida sessão e identidade antes de fechar suavemente ou encerrar.
    /// </summary>
    public IReadOnlyList<DecisaoMonitorProcesso> Verificar(
        Func<ContextoBloqueio> obterContexto,
        Action<string, DateTimeOffset?>? aoEncerrar = null)
    {
        var ctx = obterContexto();
        if (!ctx.Ativo)
        {
            _recusas.Clear();
            return [];
        }

        var (sessaoAlvo, sidAlvo) = _sistema.ObterSessaoInterativaAtiva();
        var processos = _sistema.Listar();
        if (_recusas.Count > 0) _recusas.IntersectWith(processos.Select(p => p.Id));
        var resultados = new List<DecisaoMonitorProcesso>();

        foreach (var proc in processos)
        {
            var pre = Avaliar(proc, ctx, sessaoAlvo, sidAlvo);
            if (pre.Acao == AcaoProcesso.IgnoradoNaoListado) continue;
            if (pre.Acao == AcaoProcesso.Nenhuma) pre = Revalidar(proc, obterContexto);
            if (pre.Acao != AcaoProcesso.Nenhuma)
            {
                resultados.Add(pre);
                if (pre.Acao == AcaoProcesso.IgnoradoForaDoBloqueio) break;
                continue;
            }

            // Uma recusa pode ser um diálogo ainda aberto ou o usuário tentando salvar.
            // Não insistir com WM_CLOSE a cada segundo nessa mesma instância.
            if (_recusas.Contains(proc.Id)) continue;
            var ehEditor = proc.Id.EhEditor || ProcessosProtegidos.EhEditor(proc.Id.NomeExe);
            var suave = _sistema.TentarFecharSuave(proc.Id, ehEditor);
            var forcado = false;
            if (suave != ResultadoFechamentoSuave.Fechou)
            {
                var final = Revalidar(proc, obterContexto);
                if (final.Acao != AcaoProcesso.Nenhuma)
                {
                    resultados.Add(final);
                    if (final.Acao == AcaoProcesso.IgnoradoForaDoBloqueio) break;
                    continue;
                }

                if (suave == ResultadoFechamentoSuave.TelegramAutenticadoOculto
                    && ProcessosProtegidos.CandidatoTelegram(proc.Id))
                    forcado = _sistema.TentarEncerrarForcado(proc.Id);
                else
                {
                    // TemDocumentoAberto é uma inspeção sem envio. Só memorizar recusas efetivas.
                    if (suave == ResultadoFechamentoSuave.AindaAberto)
                        _recusas.Add(proc.Id);
                    resultados.Add(pre with
                    {
                        Acao = ehEditor && suave != ResultadoFechamentoSuave.Indisponivel
                            ? AcaoProcesso.IgnoradoEditorComDocumentoAberto : AcaoProcesso.FalhaAoEncerrar,
                        Detalhe = "Aplicativo mantido aberto. Salve o trabalho e feche a janela."
                    });
                    continue;
                }
            }

            var ctxFinal = obterContexto();
            if (!ctxFinal.Ativo || IdentificarAlvo(proc.Id, ctxFinal.Lista, ctxFinal.ExcecoesCota) is null)
            {
                resultados.Add(pre with { Acao = AcaoProcesso.IgnoradoForaDoBloqueio, Detalhe = "Bloqueio terminou durante a ação." });
                break;
            }
            if (!forcado && suave != ResultadoFechamentoSuave.Fechou)
            {
                resultados.Add(pre with { Acao = AcaoProcesso.FalhaAoEncerrar, Detalhe = "Não foi possível confirmar o encerramento." });
                continue;
            }
            resultados.Add(pre with
            {
                Acao = forcado ? AcaoProcesso.EncerradoForcado : AcaoProcesso.EncerradoSuave,
                Detalhe = forcado ? "Telegram autenticado sem janela visível." : "Encerrado suavemente."
            });
            aoEncerrar?.Invoke(proc.Id.NomeExe, ctxFinal.FimUtc);
        }

        return resultados;
    }

}
