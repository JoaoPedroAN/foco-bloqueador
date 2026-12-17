namespace Foco.Nucleo;

public sealed record GrupoNaTela(string Id, string Nome, bool Ativo, IReadOnlyList<string> Dominios);

/// <summary>
/// A lista de bloqueios na tela. Fora da sessão tudo pode; durante a sessão só se ADICIONA (R3/Q4):
/// remover e desligar grupo ficam desabilitados e nem chegam ao serviço.
/// </summary>
public sealed class ListaViewModel : Observavel
{
    private readonly IClienteServico _cliente;
    private readonly StatusViewModel _status;
    private readonly TimeZoneInfo _fuso;
    private ListaBloqueio? _lista;
    private IReadOnlyList<GrupoNaTela> _grupos = [];
    private string? _erro;
    private string _novoItem = "";

    public ListaViewModel(IClienteServico cliente, StatusViewModel status, TimeZoneInfo? fuso = null)
    {
        (_cliente, _status, _fuso) = (cliente, status, fuso ?? TimeZoneInfo.Local);
        _status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StatusViewModel.Estado)) { Notificar(nameof(PodeRemover)); Notificar(nameof(PodeDesligarGrupo)); Notificar(nameof(PodeAdicionar)); }
        };
    }

    public IReadOnlyList<GrupoNaTela> Grupos { get => _grupos; private set => Definir(ref _grupos, value); }
    public string? Erro { get => _erro; private set => Definir(ref _erro, value); }
    public string NovoItem { get => _novoItem; set => Definir(ref _novoItem, value); }
    public bool PodeAdicionar => _status.ServicoDisponivel;
    public bool PodeRemover => _status.Estado == EstadoServico.SemSessao;
    public bool PodeDesligarGrupo => _status.Estado == EstadoServico.SemSessao;

    private string AteQuando => _status.BloqueioAteTexto;
    private string MensagemTravada => string.IsNullOrEmpty(AteQuando) ? "Remoção travada: há uma sessão em andamento." : $"Remoção travada até {AteQuando}";

    public async Task CarregarAsync()
    {
        try
        {
            _lista = await _cliente.LerListaAsync();
            Grupos = _lista.Grupos.Select(g => new GrupoNaTela(g.Id, g.Nome, g.Ativo, g.Dominios)).ToList();
        }
        catch (ServicoIndisponivelException) { /* a tela mostra o aviso do serviço; a lista fica como estava */ }
    }

    public async Task<bool> AdicionarAsync(string texto)
    {
        var item = ItemLista.Criar(TipoItem.Dominio, texto ?? "");
        if (item is null) { Erro = "Endereço inválido. Digite algo como exemplo.com."; return false; }
        try
        {
            var r = await _cliente.AdicionarAsync(TipoItem.Dominio, item.Valor);
            if (!r.Ok) { Erro = Textos.MensagemDoServico(r.Erro); return false; }
            Erro = null; NovoItem = "";
            await CarregarAsync();
            return true;
        }
        catch (ServicoIndisponivelException) { Erro = "Não foi possível falar com o serviço do Foco."; return false; }
    }

    public async Task<bool> RemoverDominioAsync(string dominio)
    {
        if (!PodeRemover) { Erro = MensagemTravada; return false; }
        if (_lista is null) return false;
        return await SalvarAsync(_lista.SemDominio(dominio));
    }

    public async Task<bool> AlternarGrupoAsync(string id)
    {
        if (!PodeDesligarGrupo) { Erro = MensagemTravada; return false; }
        var g = _lista?.Grupos.FirstOrDefault(x => x.Id == id);
        if (g is null) return false;
        return await SalvarAsync(_lista!.ComGrupoAtivo(id, !g.Ativo));
    }

    private async Task<bool> SalvarAsync(ListaBloqueio nova)
    {
        try
        {
            var r = await _cliente.SalvarListaAsync(nova);
            if (!r.Ok) { Erro = Textos.MensagemDoServico(r.Erro); return false; }
            Erro = null;
            await CarregarAsync();
            return true;
        }
        catch (ServicoIndisponivelException) { Erro = "Não foi possível falar com o serviço do Foco."; return false; }
    }
}
