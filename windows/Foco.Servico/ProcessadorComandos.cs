using System.Text.Json;
using System.Text.Json.Nodes;
using Foco.Nucleo;
using Foco.Nucleo.Cotas;

namespace Foco.Servico;

/// <summary>
/// Protocolo do named pipe (uma linha JSON por pedido, uma por resposta). Comandos: ler-agenda, salvar-agenda, cancelar-pendencia,
/// status, estado-extensao, iniciar-sessao, ler-lista, adicionar-a-lista, salvar-lista, atualizar-listas,
/// ler-cotas, salvar-cotas, ativar-cota, pausar-cota, ler-processos-efetivos. Qualquer outro (incluindo "parar") é recusado.
/// </summary>
public sealed class ProcessadorComandos
{
    private readonly MotorServico _motor;
    private readonly Action<string>? _log;
    private readonly IRelogioMonotonico _tempo;
    private long _chrome = -1, _edge = -1;
    public ProcessadorComandos(MotorServico motor, Action<string>? log = null, IRelogioMonotonico? tempo = null) =>
        (_motor, _log, _tempo) = (motor, log, tempo ?? new RelogioMonotonicoReal());

    private bool Recente(long ticks) => ticks >= 0 && _tempo.Agora - TimeSpan.FromTicks(ticks) < TimeSpan.FromSeconds(15);

    private static string Ok(JsonObject? extra = null)
    {
        var o = new JsonObject { ["ok"] = true };
        if (extra is not null) foreach (var (k, v) in extra.ToList()) { extra.Remove(k); o[k] = v; }
        return o.ToJsonString();
    }
    private static string Erro(string erro, JsonObject? extra = null)
    {
        var o = new JsonObject { ["ok"] = false, ["erro"] = erro };
        if (extra is not null) foreach (var (k, v) in extra.ToList()) { extra.Remove(k); o[k] = v; }
        return o.ToJsonString();
    }

    private JsonObject ParaJson(StatusServico s) => new()
    {
        ["ativa"] = s.Ativa,
        ["soAgenda"] = s.SoAgenda,
        ["agendaPendente"] = s.AgendaPendente,
        ["proxima"] = s.Proxima?.ToString("o"),
        ["restanteSegundos"] = Math.Round(s.RestanteSegundos, 1),
        ["fimUtc"] = s.FimUtc?.ToString("o"),
        ["provisoria"] = s.Provisoria,
        ["corrompida"] = s.Corrompida,
        ["dnsIncompleto"] = s.DnsIncompleto,
        ["pendencias"] = s.Pendencias,
        ["chromeRecente"] = Recente(Interlocked.Read(ref _chrome)),
        ["edgeRecente"] = Recente(Interlocked.Read(ref _edge)),
        ["ultimoBloqueioApp"] = s.UltimoBloqueioApp is { } u ? new JsonObject
        {
            ["sequencia"] = u.Sequencia,
            ["aplicativo"] = u.Aplicativo,
            ["fimUtc"] = u.FimUtc?.ToString("o"),
            ["momentoUtc"] = u.MomentoUtc.ToString("o"),
        } : null,
    };

    public string Executar(string linha)
    {
        try
        {
            JsonObject? pedido;
            try { pedido = JsonNode.Parse(linha) as JsonObject; }
            catch (JsonException) { return Erro("json_invalido"); }
            if (pedido is null) return Erro("entrada_invalida");
            if (pedido["cmd"] is not JsonValue v || !v.TryGetValue<string>(out var cmd)) return Erro("entrada_invalida");

            switch (cmd)
            {
                case "estado-extensao":
                    if (pedido.Count != 2 || pedido["navegador"] is not JsonValue n ||
                        !n.TryGetValue<string>(out var navegador) || navegador is not ("chrome" or "edge"))
                        return Erro("entrada_invalida");
                    if (navegador == "chrome") Interlocked.Exchange(ref _chrome, _tempo.Agora.Ticks);
                    else Interlocked.Exchange(ref _edge, _tempo.Agora.Ticks);
                    {
                        var stExt = _motor.Status();
                        var doms = stExt.Ativa ? _motor.DominiosEfetivamenteBloqueados() : [];
                        return Ok(new JsonObject
                        {
                            ["status"] = ParaJson(stExt),
                            ["dominiosBloqueados"] = new JsonArray(doms.Select(d => JsonValue.Create(d)).ToArray()),
                        });
                    }
                case "status":
                    return Ok(new JsonObject { ["status"] = ParaJson(_motor.Status()) });
                case "iniciar-sessao":
                    {
                        if (pedido["segundos"] is not JsonValue s || !s.TryGetValue<double>(out var segundos) || double.IsNaN(segundos) || segundos is < 0 or > 10 * 86400)
                            return Erro("duracao_invalida");
                        var r = _motor.IniciarSessao(TimeSpan.FromSeconds(segundos));
                        var st = new JsonObject { ["status"] = ParaJson(r.Status) };
                        return r.Aceita ? Ok(st) : Erro(r.Motivo!, st);
                    }
                case "ler-agenda":
                    return Ok(new JsonObject { ["agenda"] = JsonSerializer.SerializeToNode(_motor.LerAgenda()) });
                case "salvar-agenda":
                case "cancelar-pendencia":
                    {
                        Horario[]? horarios = null;
                        if (cmd == "salvar-agenda")
                        {
                            if (pedido["horarios"] is not JsonArray dados) return Erro("Horários inválidos.");
                            try { horarios = dados.Deserialize<Horario[]>(); }
                            catch (JsonException) { return Erro("Horários inválidos."); }
                            if (horarios is null) return Erro("Horários inválidos.");
                        }
                        var erro = _motor.AlterarAgenda(horarios);
                        return erro == null ? Ok() : Erro(erro);
                    }
                case "ler-lista":
                    return Ok(new JsonObject { ["lista"] = JsonNode.Parse(_motor.LerLista().ParaJson()) });
                case "adicionar-a-lista":
                    {
                        var tipoTxt = pedido["tipo"]?.GetValue<string>();
                        var valor = pedido["valor"]?.GetValue<string>();
                        if (!Enum.TryParse<TipoItem>(tipoTxt, ignoreCase: false, out var tipo) || valor is null) return Erro("item_invalido");
                        var item = ItemLista.Criar(tipo, valor);
                        if (item is null) return Erro("item_invalido");
                        var r = _motor.AdicionarALista(item);
                        return r.Aceita ? Ok() : Erro(r.Mensagem ?? "recusado");
                    }
                case "salvar-lista":
                    {
                        if (pedido["lista"] is not JsonObject lista) return Erro("lista_invalida");
                        ListaBloqueio nova;
                        try { nova = ListaBloqueio.DeJson(lista.ToJsonString()); }
                        catch (JsonException) { return Erro("lista_invalida"); }
                        var r = _motor.SalvarLista(nova);
                        return r.Aceita ? Ok() : Erro(r.Mensagem ?? "recusado");
                    }
                case "atualizar-listas":
                    {
                        if (pedido.ContainsKey("origem") || pedido.ContainsKey("sha256"))
                            return Erro("A origem e o SHA-256 da lista são definidos pelo serviço.");
                        var r = _motor.AtualizarListas();
                        return r.Sucesso
                            ? Ok(new JsonObject { ["dominios"] = r.Dominios, ["sha256"] = r.Sha256 })
                            : Erro(r.Erro ?? "falha_atualizar_listas");
                    }
                case "ler-processos-efetivos":
                    return Ok(new JsonObject
                    {
                        ["processos"] = new JsonArray(_motor.ProcessosEfetivamenteBloqueados().Select(p => JsonValue.Create(p)).ToArray()),
                    });
                case "ler-cotas":
                    return Ok(new JsonObject
                    {
                        ["cotas"] = JsonSerializer.SerializeToNode(_motor.LerCotas(), RepositorioCotas.OpcoesJson),
                    });
                case "salvar-cotas":
                    {
                        if (pedido["regras"] is not JsonArray arr) return Erro("entrada_invalida");
                        List<RegraCota> regras;
                        try
                        {
                            regras = arr.Deserialize<List<RegraCota>>(RepositorioCotas.OpcoesJson)
                                ?? throw new JsonException("regras nulas");
                        }
                        catch (JsonException) { return Erro("entrada_invalida"); }
                        var r = _motor.SalvarCotas(regras);
                        return r.Ok
                            ? Ok(new JsonObject { ["cotas"] = JsonSerializer.SerializeToNode(_motor.LerCotas(), RepositorioCotas.OpcoesJson) })
                            : Erro(r.CodigoErro ?? "recusado", r.Mensagem is null ? null : new JsonObject { ["mensagem"] = r.Mensagem });
                    }
                case "ativar-cota":
                case "pausar-cota":
                    {
                        var tipoTxt = pedido["tipo"]?.GetValue<string>();
                        var alvo = pedido["alvo"]?.GetValue<string>();
                        if (!TipoAlvoCotaExtensoes.TentarLer(tipoTxt, out var tipo) || string.IsNullOrWhiteSpace(alvo))
                            return Erro("alvo_invalido");
                        var r = cmd == "ativar-cota" ? _motor.AtivarCota(tipo, alvo) : _motor.PausarCota(tipo, alvo);
                        return r.Ok
                            ? Ok(new JsonObject { ["cotas"] = JsonSerializer.SerializeToNode(_motor.LerCotas(), RepositorioCotas.OpcoesJson) })
                            : Erro(r.CodigoErro ?? "recusado", r.Mensagem is null ? null : new JsonObject { ["mensagem"] = r.Mensagem });
                    }
                default:
                    return Erro("comando_desconhecido");
            }
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            _log?.Invoke($"comando falhou: {e.GetType().Name}: {e.Message}");
            return Erro("falha_interna");
        }
    }
}
