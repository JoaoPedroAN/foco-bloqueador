namespace Foco.Nucleo;

public sealed class DiaAgenda(string nome, int numero) : Observavel
{
    bool marcado = true;
    public string Nome => nome;
    public int Numero => numero;
    public bool Marcado { get => marcado; set => Definir(ref marcado, value); }
}

public sealed class AgendaViewModel(IClienteAgenda? cliente) : Observavel
{
    static readonly string[] nomes = ["Seg", "Ter", "Qua", "Qui", "Sex", "Sáb", "Dom"];
    Agenda estado = new([]);
    internal Agenda? Atual => carregado ? estado : null;
    string inicio = "22:00", fim = "06:00", erro = "";
    bool ligado = true, ocupado, carregado;
    int indice = -1;
    Horario[] Alvo => estado.Pendente ?? estado.Horarios;
    public DiaAgenda[] Dias { get; } = nomes.Select((n, i) => new DiaAgenda(n, i + 1)).ToArray();
    public string Inicio { get => inicio; set => Definir(ref inicio, value); }
    public string Fim { get => fim; set => Definir(ref fim, value); }
    public bool Ligado { get => ligado; set => Definir(ref ligado, value); }
    public string Erro { get => erro; private set => Definir(ref erro, value); }
    public bool PodeEditar => carregado && !ocupado;
    public bool Pendente => estado.Pendente != null;
    public string Aviso => estado.ValeEm is { } t ? $"Vale a partir de {t.ToLocalTime():dd'/'MM HH:mm}" : "";
    static string Linha(Horario h) => $"{h.Inicio}–{h.Fim}   {(h.Dias.Length == 7 ? "Todos os dias" : string.Join(" ", h.Dias.Select(d => nomes[d - 1])))}{(h.Ligado ? "" : " · desligado")}";
    public string[] Linhas => Alvo.Select(Linha).ToArray();
    public string Vigente => Pendente ? "Em vigor agora\n" + string.Join("\n", estado.Horarios.Select(Linha)) : "";
    public string Titulo => Pendente ? "Agenda após a mudança" : "Meus horários";
    public string Acao => Indice < 0 ? "Adicionar horário" : "Salvar alterações";
    public bool Selecionado => Indice >= 0;
    public int Indice
    {
        get => indice;
        set
        {
            indice = value >= 0 && value < Alvo.Length ? value : -1;
            var h = indice < 0 ? null : Alvo[indice];
            Inicio = h?.Inicio ?? "22:00"; Fim = h?.Fim ?? "06:00"; Ligado = h?.Ligado ?? true;
            foreach (var d in Dias) d.Marcado = h == null || h.Dias.Contains(d.Numero);
            Notificar(); Notificar(nameof(Acao)); Notificar(nameof(Selecionado));
        }
    }

    public async Task CarregarAsync(bool forcar = false)
    {
        if (cliente == null || ocupado || (!forcar && carregado && !Pendente)) return;
        await Executar(null);
    }

    public Task SalvarAsync()
    {
        if (!PodeEditar) return Task.CompletedTask;
        var h = new Horario(Dias.Where(d => d.Marcado).Select(d => d.Numero).ToArray(), Inicio.Trim(), Fim.Trim(), Ligado);
        if (!h.Valido()) { Erro = "Selecione os dias e use HH:mm. A duração deve ficar entre 5 minutos e 12 horas."; return Task.CompletedTask; }
        var lista = Alvo.ToList();
        if (Selecionado) lista[Indice] = h; else lista.Add(h);
        var proposta = lista.ToArray();
        if (!Agenda.TemJanelaLivreSegura(proposta))
        {
            Erro = "Deixe pelo menos um intervalo livre de 30 minutos seguidos a cada 24 horas para edição e desinstalação.";
            return Task.CompletedTask;
        }
        return Executar(() => cliente!.SalvarAgendaAsync(proposta));
    }

    public Task ApagarAsync() => PodeEditar && Selecionado
        ? Executar(() => cliente!.SalvarAgendaAsync(Alvo.Where((_, i) => i != Indice).ToArray())) : Task.CompletedTask;
    public Task CancelarAsync() => PodeEditar && Pendente ? Executar(() => cliente!.CancelarPendenciaAsync()) : Task.CompletedTask;

    async Task Executar(Func<Task<RespostaRemota>>? comando)
    {
        ocupado = true;
        if (comando != null) { Erro = ""; Notificar(nameof(PodeEditar)); }
        try
        {
            if (comando != null)
            {
                var r = await comando();
                if (!r.Ok) { Erro = Textos.MensagemDoServico(r.Erro); return; }
            }
            var novo = await cliente!.LerAgendaAsync();
            if (!carregado) Erro = "";
            if (carregado && comando == null && novo.ValeEm == estado.ValeEm) return;
            estado = novo;
            carregado = true;
            Indice = -1;
            foreach (var nome in new[] { nameof(Linhas), nameof(Pendente), nameof(Aviso), nameof(Vigente), nameof(Titulo) }) Notificar(nome);
        }
        catch (ServicoIndisponivelException) { carregado = false; Erro = "Não foi possível consultar a agenda. Confira a conexão com o serviço."; }
        finally { ocupado = false; Notificar(nameof(PodeEditar)); }
    }
}
