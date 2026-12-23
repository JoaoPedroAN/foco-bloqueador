using System.Text.Json;
using System.Text.Json.Nodes;
using Foco.Nucleo.Cotas;

namespace Foco.Nucleo;

/// <summary>Cliente de verdade: fala com o serviço pelo named pipe e confere que o servidor do cano é o processo do serviço.</summary>
public sealed class ClienteServico : IClienteServico, IClienteAgenda, IClienteListasExternas, IClienteCotas
{
    private readonly string _pipe;
    private readonly Func<int, bool>? _validar;
    private readonly TimeSpan _limite;

    /// <param name="validarServidor">Confere o PID do servidor do cano (em produção: igual ao PID do serviço). Null só em testes.</param>
    public ClienteServico(string nomePipe, Func<int, bool>? validarServidor, TimeSpan? limite = null)
    {
        (_pipe, _validar, _limite) = (nomePipe, validarServidor, limite ?? TimeSpan.FromSeconds(3));
    }

    /// <summary>Cliente para o serviço instalado: o dono do cano tem de ser o processo do serviço (<c>sc queryex</c>).</summary>
    public static ClienteServico Para(ConfigServico cfg) =>
        new(cfg.NomePipe, pid => ServicoWindows.PidDoServico(cfg.NomeServico) is int servico && servico == pid);

    private async Task<JsonObject> EnviarAsync(object pedido, TimeSpan? limite = null)
    {
        string resposta;
        try { resposta = await ClientePipe.EnviarAsync(_pipe, JsonSerializer.Serialize(pedido), limite ?? _limite, _validar); }
        catch (ServicoIndisponivelException) { throw; }
        catch (Exception e) when (e is IOException or TimeoutException or OperationCanceledException or UnauthorizedAccessException)
        {
            throw new ServicoIndisponivelException("Sem resposta do serviço do Foco.", e);
        }
        return JsonNode.Parse(resposta) as JsonObject ?? throw new ServicoIndisponivelException("Resposta inesperada do serviço.");
    }

    private static StatusRemoto LerStatus(JsonNode? n)
    {
        var o = n as JsonObject ?? throw new ServicoIndisponivelException("Resposta sem status.");
        AvisoBloqueioApp? aviso = null;
        if (o["ultimoBloqueioApp"] is JsonObject a)
        {
            aviso = new AvisoBloqueioApp(
                a["sequencia"]?.GetValue<long>() ?? 0,
                a["aplicativo"]?.GetValue<string>() ?? "",
                a["fimUtc"]?.GetValue<string>() is { } af ? DateTimeOffset.Parse(af) : null,
                a["momentoUtc"]?.GetValue<string>() is { } am ? DateTimeOffset.Parse(am) : DateTimeOffset.MinValue);
        }
        return new StatusRemoto(
            o["ativa"]?.GetValue<bool>() ?? false,
            o["restanteSegundos"]?.GetValue<double>() ?? 0,
            o["fimUtc"]?.GetValue<string>() is { } s ? DateTimeOffset.Parse(s) : null,
            o["provisoria"]?.GetValue<bool>() ?? false,
            o["corrompida"]?.GetValue<bool>() ?? false,
            o["soAgenda"]?.GetValue<bool>() ?? false,
            o["proxima"]?.GetValue<string>() is { } p ? DateTimeOffset.Parse(p) : null,
            aviso,
            o["dnsIncompleto"]?.GetValue<bool>() ?? false,
            o["pendencias"]?.GetValue<string>() ?? "",
            o["chromeRecente"]?.GetValue<bool>() ?? false,
            o["edgeRecente"]?.GetValue<bool>() ?? false);
    }

    public async Task<StatusRemoto> StatusAsync() => LerStatus((await EnviarAsync(new { cmd = "status" }))["status"]);

    public async Task<StatusRemoto> EstadoExtensaoAsync(string navegador) =>
        LerStatus((await EnviarAsync(new { cmd = "estado-extensao", navegador }))["status"]);

    public async Task<EstadoExtensaoRemoto> EstadoExtensaoComDominiosAsync(string navegador)
    {
        var r = await EnviarAsync(new { cmd = "estado-extensao", navegador });
        var st = LerStatus(r["status"]);
        var dominios = r["dominiosBloqueados"] is JsonArray arr
            ? arr.Select(x => x?.GetValue<string>()).OfType<string>().ToArray()
            : [];
        return new(st, dominios);
    }

    public async Task<string[]> LerProcessosEfetivosAsync()
    {
        var r = await EnviarAsync(new { cmd = "ler-processos-efetivos" });
        if (r["ok"]?.GetValue<bool>() != true) throw new ServicoIndisponivelException("O serviço não devolveu a lista efetiva de processos.");
        return r["processos"] is JsonArray arr
            ? arr.Select(x => x?.GetValue<string>()).OfType<string>().ToArray()
            : [];
    }

    public async Task<RespostaIniciarRemota> IniciarSessaoAsync(int segundos)
    {
        var r = await EnviarAsync(new { cmd = "iniciar-sessao", segundos }, TimeSpan.FromSeconds(15));
        return new(r["ok"]?.GetValue<bool>() ?? false, r["erro"]?.GetValue<string>(), r["status"] is null ? null : LerStatus(r["status"]));
    }

    public async Task<Agenda> LerAgendaAsync() =>
        (await EnviarAsync(new { cmd = "ler-agenda" }))["agenda"]?.Deserialize<Agenda>()
            ?? throw new ServicoIndisponivelException("Não foi possível ler a agenda.");

    public async Task<RespostaRemota> SalvarAgendaAsync(Horario[] horarios) =>
        Simples(await EnviarAsync(new { cmd = "salvar-agenda", horarios }, TimeSpan.FromSeconds(12)));

    public async Task<RespostaRemota> CancelarPendenciaAsync() =>
        Simples(await EnviarAsync(new { cmd = "cancelar-pendencia" }));

    public async Task<ListaBloqueio> LerListaAsync()
    {
        var r = await EnviarAsync(new { cmd = "ler-lista" });
        if (r["ok"]?.GetValue<bool>() != true || r["lista"] is null) throw new ServicoIndisponivelException("O serviço não devolveu a lista.");
        return ListaBloqueio.DeJson(r["lista"]!.ToJsonString());
    }

    private static RespostaRemota Simples(JsonObject r) => new(r["ok"]?.GetValue<bool>() ?? false, r["erro"]?.GetValue<string>());

    public async Task<RespostaRemota> AdicionarAsync(TipoItem tipo, string valor) =>
        Simples(await EnviarAsync(new { cmd = "adicionar-a-lista", tipo = tipo.ToString(), valor }));

    public async Task<RespostaRemota> SalvarListaAsync(ListaBloqueio lista) =>
        Simples(await EnviarAsync(new { cmd = "salvar-lista", lista = JsonNode.Parse(lista.ParaJson()) }));

    public async Task<RespostaRemota> AtualizarListasExternasAsync() =>
        Simples(await EnviarAsync(new { cmd = "atualizar-listas" }, TimeSpan.FromSeconds(30)));

    public async Task<ResumoCotas> LerCotasAsync()
    {
        var r = await EnviarAsync(new { cmd = "ler-cotas" });
        if (r["ok"]?.GetValue<bool>() != true || r["cotas"] is null)
            throw new ServicoIndisponivelException("O serviço não devolveu as cotas.");
        return r["cotas"]!.Deserialize<ResumoCotas>(RepositorioCotas.OpcoesJson)
            ?? throw new ServicoIndisponivelException("Cotas inválidas recebidas do serviço.");
    }

    public async Task<RespostaRemota> SalvarCotasAsync(IReadOnlyList<RegraCota> regras)
    {
        var payload = regras.Select(r => new { tipo = r.Tipo.ParaTexto(), alvo = r.Alvo, minutosDiarios = r.MinutosDiarios }).ToArray();
        return Simples(await EnviarAsync(new { cmd = "salvar-cotas", regras = payload }, TimeSpan.FromSeconds(12)));
    }

    public async Task<RespostaRemota> AtivarCotaAsync(TipoAlvoCota tipo, string alvo) =>
        Simples(await EnviarAsync(new { cmd = "ativar-cota", tipo = tipo.ParaTexto(), alvo }, TimeSpan.FromSeconds(12)));

    public async Task<RespostaRemota> PausarCotaAsync(TipoAlvoCota tipo, string alvo) =>
        Simples(await EnviarAsync(new { cmd = "pausar-cota", tipo = tipo.ParaTexto(), alvo }, TimeSpan.FromSeconds(12)));
}
