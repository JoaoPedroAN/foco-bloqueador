using System.Globalization;
using Foco.Nucleo.Cotas;

namespace Foco.Nucleo;

public sealed record OpcaoAlvoCota(TipoAlvoCota Tipo, string Alvo, string Rotulo)
{
    public string Chave => RegraCota.ChaveDe(Tipo, Alvo);
    public override string ToString() => Rotulo;
}

public sealed record ItemCotaNaTela(
    TipoAlvoCota Tipo,
    string Alvo,
    string Chave,
    string NomeExibicao,
    int MinutosDiarios,
    int ConsumidoSegundos,
    int RestanteSegundos,
    bool EmUso,
    bool Esgotada,
    bool BloqueioAtivo)
{
    public string RestanteTexto => FormatarTempo(RestanteSegundos);
    public string RotuloAcao => EmUso ? "Bloquear agora" : "Usar cota";
    public bool PodeUsarOuPausar => BloqueioAtivo && (EmUso || !Esgotada);
    public string ResumoTexto => Esgotada
        ? $"Esgotada hoje ({MinutosDiarios} min) · volta amanhã"
        : EmUso
            ? $"Em uso · restam {RestanteTexto} de {MinutosDiarios} min"
            : $"Restam {RestanteTexto} de {MinutosDiarios} min";

    public static string FormatarTempo(int segundos)
    {
        var s = Math.Max(0, segundos);
        var ts = TimeSpan.FromSeconds(s);
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours:00}:{ts.Minutes:00}:{ts.Seconds:00}"
            : $"{ts.Minutes:00}:{ts.Seconds:00}";
    }
}

/// <summary>
/// ViewModel puro da aba Cotas e do cartão rápido na aba Sessão.
/// Camada 1 (UI): filtra completamente grupos/itens de pornografia e SafeSearch das opções de cota.
/// Todos os rótulos de botão evitam os verbos proibidos por TelaTestes.
/// </summary>
public sealed class CotasViewModel : Observavel
{
    private readonly IClienteCotas? _cliente;
    private readonly StatusViewModel _status;
    private IReadOnlyList<ItemCotaNaTela> _itens = [];
    private IReadOnlyList<OpcaoAlvoCota> _opcoes = [];
    private OpcaoAlvoCota? _alvoSelecionado;
    private string _minutosTexto = "10";
    private string _erro = "";
    private bool _ocupado;
    private bool _podeCriarOuAumentar = true;
    private ListaBloqueio? _ultimaLista;

    public CotasViewModel(IClienteCotas? cliente, StatusViewModel status)
    {
        _cliente = cliente;
        _status = status;
        _status.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(StatusViewModel.Estado) or nameof(StatusViewModel.SessaoAtiva))
            {
                NotificarEstado();
            }
        };
    }

    public int[] AtalhosMinutos { get; } = [5, 10, 15, 30];
    public IReadOnlyList<ItemCotaNaTela> Itens { get => _itens; private set { if (Definir(ref _itens, value)) { Notificar(nameof(TemCotas)); Notificar(nameof(MostrarCartaoRapido)); } } }
    public IReadOnlyList<OpcaoAlvoCota> OpcoesAlvo { get => _opcoes; private set => Definir(ref _opcoes, value); }
    public OpcaoAlvoCota? AlvoSelecionado { get => _alvoSelecionado; set => Definir(ref _alvoSelecionado, value); }
    public string MinutosTexto { get => _minutosTexto; set => Definir(ref _minutosTexto, value); }
    public string Erro { get => _erro; private set => Definir(ref _erro, value); }
    public bool TemCotas => _itens.Count > 0;
    public bool MostrarCartaoRapido => _status.SessaoAtiva && _itens.Count > 0;
    public bool PodeGerenciar => _cliente is not null && _status.ServicoDisponivel && !_ocupado;
    public bool PodeCriarOuAumentar => PodeGerenciar && _podeCriarOuAumentar && _status.Estado == EstadoServico.SemSessao;
    public string AvisoBloqueio => _status.SessaoAtiva
        ? "Novas cotas ou aumentos só fora do bloqueio; você pode usar, pausar ou reduzir cotas existentes."
        : "";

    private void NotificarEstado()
    {
        Notificar(nameof(PodeGerenciar));
        Notificar(nameof(PodeCriarOuAumentar));
        Notificar(nameof(MostrarCartaoRapido));
        Notificar(nameof(AvisoBloqueio));
    }

    public void AtualizarOpcoes(ListaBloqueio? lista)
    {
        if (lista is null || ReferenceEquals(lista, _ultimaLista)) return;
        _ultimaLista = lista;

        var opcoes = new List<OpcaoAlvoCota>();
        var chaves = new HashSet<string>(StringComparer.Ordinal);

        // Camada 1 (UI): pornografia e SafeSearch NUNCA entram nas opções selecionáveis.
        foreach (var g in lista.Grupos)
        {
            if (ClassificadorPornografia.EhGrupoPornografia(g)) continue;
            if (!ClassificadorPornografia.EhAlvoProibidoParaCota(TipoAlvoCota.Grupo, g.Id, lista))
            {
                var opGrupo = new OpcaoAlvoCota(TipoAlvoCota.Grupo, g.Id, $"Grupo: {g.Nome}");
                if (chaves.Add(opGrupo.Chave)) opcoes.Add(opGrupo);
            }

            foreach (var d in g.Dominios)
            {
                if (ClassificadorPornografia.EhAlvoProibidoParaCota(TipoAlvoCota.Dominio, d, lista)) continue;
                var opDom = new OpcaoAlvoCota(TipoAlvoCota.Dominio, d, $"Site: {d}");
                if (chaves.Add(opDom.Chave)) opcoes.Add(opDom);
            }

            foreach (var p in g.ProcessosWindows)
            {
                if (ClassificadorPornografia.EhAlvoProibidoParaCota(TipoAlvoCota.Processo, p, lista)) continue;
                var opProc = new OpcaoAlvoCota(TipoAlvoCota.Processo, p, $"App: {p}");
                if (chaves.Add(opProc.Chave)) opcoes.Add(opProc);
            }
        }

        OpcoesAlvo = opcoes;
        if (AlvoSelecionado is null || !opcoes.Any(o => o.Chave == AlvoSelecionado.Chave))
            AlvoSelecionado = opcoes.FirstOrDefault();
    }

    public void EscolherMinutos(int minutos)
    {
        MinutosTexto = minutos.ToString(CultureInfo.InvariantCulture);
        Erro = "";
    }

    public async Task CarregarAsync(ListaBloqueio? lista = null)
    {
        AtualizarOpcoes(lista);
        if (_cliente is null || _ocupado) return;
        try
        {
            var resumo = await _cliente.LerCotasAsync();
            AplicarResumo(resumo);
        }
        catch (ServicoIndisponivelException)
        {
            // A aba Sessão já sinaliza o serviço indisponível.
        }
    }

    private void AplicarResumo(ResumoCotas resumo)
    {
        _podeCriarOuAumentar = resumo.PodeCriarOuAumentar;
        Itens = resumo.Itens
            .Select(i => new ItemCotaNaTela(
                i.Tipo,
                i.Alvo,
                i.Chave,
                i.NomeExibicao,
                i.MinutosDiarios,
                i.ConsumidoSegundos,
                i.RestanteSegundos,
                i.EmUso,
                i.Esgotada,
                resumo.BloqueioAtivo))
            .ToList();
        NotificarEstado();
    }

    public async Task<bool> SalvarSelecionadaAsync()
    {
        if (!PodeGerenciar) return false;
        if (AlvoSelecionado is null)
        {
            Erro = "Escolha um grupo, site ou aplicativo para definir a cota.";
            return false;
        }
        if (!int.TryParse((MinutosTexto ?? "").Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var minutos)
            || minutos < LimitesCota.MinimoMinutos || minutos > LimitesCota.MaximoMinutos)
        {
            Erro = $"Digite um número inteiro entre {LimitesCota.MinimoMinutos} e {LimitesCota.MaximoMinutos} minutos.";
            return false;
        }

        var regras = _itens.Select(i => new RegraCota(i.Tipo, i.Alvo, i.MinutosDiarios)).ToList();
        var nova = new RegraCota(AlvoSelecionado.Tipo, AlvoSelecionado.Alvo, minutos);
        var idx = regras.FindIndex(r => string.Equals(r.Chave, nova.Chave, StringComparison.Ordinal));
        if (idx >= 0) regras[idx] = nova; else regras.Add(nova);

        return await ExecutarAsync(() => _cliente!.SalvarCotasAsync(regras));
    }

    public Task<bool> RemoverAsync(string chave)
    {
        if (!PodeGerenciar) return Task.FromResult(false);
        var regras = _itens
            .Where(i => !string.Equals(i.Chave, chave, StringComparison.Ordinal))
            .Select(i => new RegraCota(i.Tipo, i.Alvo, i.MinutosDiarios))
            .ToList();
        return ExecutarAsync(() => _cliente!.SalvarCotasAsync(regras));
    }

    public Task<bool> AlternarUsoAsync(ItemCotaNaTela item)
    {
        if (!PodeGerenciar || !item.PodeUsarOuPausar) return Task.FromResult(false);
        return ExecutarAsync(() => item.EmUso
            ? _cliente!.PausarCotaAsync(item.Tipo, item.Alvo)
            : _cliente!.AtivarCotaAsync(item.Tipo, item.Alvo));
    }

    private async Task<bool> ExecutarAsync(Func<Task<RespostaRemota>> comando)
    {
        _ocupado = true;
        Erro = "";
        NotificarEstado();
        try
        {
            var r = await comando();
            if (!r.Ok)
            {
                Erro = Textos.MensagemDoServico(r.Erro);
                return false;
            }
            var atualizado = await _cliente!.LerCotasAsync();
            AplicarResumo(atualizado);
            return true;
        }
        catch (ServicoIndisponivelException)
        {
            Erro = "Não foi possível falar com o serviço do Foco.";
            return false;
        }
        finally
        {
            _ocupado = false;
            NotificarEstado();
        }
    }
}
