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
}

public sealed record ContextoBloqueio(bool Ativo, DateTimeOffset? FimUtc, ListaBloqueio Lista);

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

    public MonitorProcessos(IProcessosSistema sistema) => _sistema = sistema;

    public static string? IdentificarAlvo(IdentidadeProcesso id, ListaBloqueio lista)
    {
        if (!string.IsNullOrWhiteSpace(id.PacoteStore) && lista.BloqueiaPacoteStore(id.PacoteStore))
            return "store:" + id.PacoteStore.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(id.NomeExe) && lista.BloqueiaProcesso(id.NomeExe))
            return ItemLista.Criar(TipoItem.ProcessoWindows, id.NomeExe)?.Valor ?? id.NomeExe.ToLowerInvariant();
        return null;
    }

    /// <summary>Avalia um processo sem executar efeitos colaterais (para testes isolados de decisão).</summary>
    public DecisaoMonitorProcesso Avaliar(ProcessoObservado proc, ContextoBloqueio ctx, int? sessaoAlvoId, string? usuarioAlvoSid)
    {
        if (!ctx.Ativo)
            return new(proc.Id, AcaoProcesso.IgnoradoForaDoBloqueio, MotivoProtecaoProcesso.Nenhum, null, "Fora do bloqueio.");

        var alvo = IdentificarAlvo(proc.Id, ctx.Lista);
        if (alvo is null)
            return new(proc.Id, AcaoProcesso.IgnoradoNaoListado, MotivoProtecaoProcesso.Nenhum, null, "Não está na lista.");

        var protecao = ProcessosProtegidos.VerificarProtecao(proc.Id, _sistema.PidAtual, _sistema.PastaAplicacaoAtual, sessaoAlvoId, usuarioAlvoSid);
        if (protecao != MotivoProtecaoProcesso.Nenhum)
            return new(proc.Id, AcaoProcesso.IgnoradoProtegido, protecao, alvo, $"Protegido ({protecao}).");

        if ((proc.Id.EhEditor || ProcessosProtegidos.EhEditor(proc.Id.NomeExe))
            && AnalisadorEditor.TemDocumentoAberto(proc.Id.NomeExe, proc.LinhaComando, proc.TituloJanela, proc.TemDialogoSalvar))
            return new(proc.Id, AcaoProcesso.IgnoradoEditorComDocumentoAberto, MotivoProtecaoProcesso.Nenhum, alvo, "Editor com documento aberto.");

        return new(proc.Id, AcaoProcesso.Nenhuma, MotivoProtecaoProcesso.Nenhum, alvo, "Elegível para encerramento.");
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
        if (!ctx.Ativo) return [];

        var (sessaoAlvo, sidAlvo) = _sistema.ObterSessaoInterativaAtiva();
        var processos = _sistema.Listar();
        var resultados = new List<DecisaoMonitorProcesso>();

        foreach (var proc in processos)
        {
            var pre = Avaliar(proc, ctx, sessaoAlvo, sidAlvo);
            if (pre.Acao != AcaoProcesso.Nenhuma)
            {
                if (pre.Acao is AcaoProcesso.IgnoradoProtegido or AcaoProcesso.IgnoradoEditorComDocumentoAberto)
                    resultados.Add(pre);
                continue;
            }

            // Revalidar sessão e identidade do processo imediatamente antes da ação.
            var ctxAtual = obterContexto();
            if (!ctxAtual.Ativo)
            {
                resultados.Add(new(proc.Id, AcaoProcesso.IgnoradoForaDoBloqueio, MotivoProtecaoProcesso.Nenhum, pre.AlvoCorrespondente, "Bloqueio terminou antes da ação."));
                break;
            }
            var alvoAtual = IdentificarAlvo(proc.Id, ctxAtual.Lista);
            if (alvoAtual is null)
            {
                resultados.Add(new(proc.Id, AcaoProcesso.IgnoradoNaoListado, MotivoProtecaoProcesso.Nenhum, null, "Removido da lista antes da ação."));
                continue;
            }

            var revalidado = _sistema.Revalidar(proc.Id.Pid);
            if (!MesmaIdentidade(proc.Id, revalidado))
            {
                resultados.Add(new(proc.Id, AcaoProcesso.IgnoradoIdentidadeAlterada, MotivoProtecaoProcesso.Nenhum, alvoAtual, "Identidade do processo mudou (PID reutilizado ou processo encerrado)."));
                continue;
            }

            var protAtual = ProcessosProtegidos.VerificarProtecao(revalidado!, _sistema.PidAtual, _sistema.PastaAplicacaoAtual, sessaoAlvo, sidAlvo);
            if (protAtual != MotivoProtecaoProcesso.Nenhum)
            {
                resultados.Add(new(revalidado!, AcaoProcesso.IgnoradoProtegido, protAtual, alvoAtual, $"Protegido na revalidação ({protAtual})."));
                continue;
            }

            var ehEditor = revalidado!.EhEditor || ProcessosProtegidos.EhEditor(revalidado.NomeExe);
            var suave = _sistema.TentarFecharSuave(revalidado, ehEditor);
            if (suave == ResultadoFechamentoSuave.Fechou)
            {
                resultados.Add(new(revalidado, AcaoProcesso.EncerradoSuave, MotivoProtecaoProcesso.Nenhum, alvoAtual, "Encerrado suavemente."));
                aoEncerrar?.Invoke(revalidado.NomeExe, ctxAtual.FimUtc);
                continue;
            }
            if (suave == ResultadoFechamentoSuave.TemDocumentoAberto || ehEditor)
            {
                var acaoEditor = suave == ResultadoFechamentoSuave.Indisponivel
                    ? AcaoProcesso.FalhaAoEncerrar
                    : AcaoProcesso.IgnoradoEditorComDocumentoAberto;
                var msgEditor = acaoEditor == AcaoProcesso.FalhaAoEncerrar
                    ? "Editor não verificado na sessão do usuário; encerramento forçado bloqueado para evitar perda de dados."
                    : "Editor mantido aberto para evitar perda de dados.";
                resultados.Add(new(revalidado, acaoEditor, MotivoProtecaoProcesso.Nenhum, alvoAtual, msgEditor));
                continue;
            }

            // App não-editor ignorou fechamento suave: revalidar contexto + identidade mais uma vez antes de encerrar à força.
            var ctxFinal = obterContexto();
            if (!ctxFinal.Ativo || IdentificarAlvo(revalidado, ctxFinal.Lista) is null)
            {
                resultados.Add(new(revalidado, AcaoProcesso.IgnoradoForaDoBloqueio, MotivoProtecaoProcesso.Nenhum, alvoAtual, "Sessão/lista mudou antes do encerramento forçado."));
                continue;
            }
            var revalidadoFinal = _sistema.Revalidar(revalidado.Pid);
            if (!MesmaIdentidade(revalidado, revalidadoFinal))
            {
                resultados.Add(new(revalidado, AcaoProcesso.IgnoradoIdentidadeAlterada, MotivoProtecaoProcesso.Nenhum, alvoAtual, "Identidade mudou antes do encerramento forçado."));
                continue;
            }

            if (!string.Equals(revalidadoFinal!.NomeExe, "telegram.exe", StringComparison.OrdinalIgnoreCase)
                || revalidadoFinal.EhEditor)
            {
                resultados.Add(new(revalidadoFinal, AcaoProcesso.FalhaAoEncerrar, MotivoProtecaoProcesso.Nenhum,
                    alvoAtual, "Aplicativo mantido aberto. Salve o trabalho e feche a janela."));
                continue;
            }
            if (_sistema.TentarEncerrarForcado(revalidadoFinal!))
            {
                resultados.Add(new(revalidadoFinal!, AcaoProcesso.EncerradoForcado, MotivoProtecaoProcesso.Nenhum, alvoAtual, "Encerrado após não responder ao fechamento suave."));
                aoEncerrar?.Invoke(revalidadoFinal!.NomeExe, ctxFinal.FimUtc);
            }
            else
            {
                resultados.Add(new(revalidadoFinal!, AcaoProcesso.FalhaAoEncerrar, MotivoProtecaoProcesso.Nenhum, alvoAtual, "Não foi possível encerrar o processo."));
            }
        }

        return resultados;
    }

    private static bool MesmaIdentidade(IdentidadeProcesso esperado, IdentidadeProcesso? atual) =>
        atual is not null
        && atual.Pid == esperado.Pid
        && atual.InicioUtc == esperado.InicioUtc
        && string.Equals(atual.NomeExe, esperado.NomeExe, StringComparison.OrdinalIgnoreCase)
        && string.Equals(atual.PacoteStore, esperado.PacoteStore, StringComparison.OrdinalIgnoreCase)
        && string.Equals(atual.UsuarioSid, esperado.UsuarioSid, StringComparison.OrdinalIgnoreCase)
        && atual.SessaoId == esperado.SessaoId;
}
