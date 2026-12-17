using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;

namespace Foco.Nucleo.Testes;

/// <summary>Lê e executa especificacao/casos-lista.json (mesmo arquivo usado no Android).</summary>
public static class CasosLista
{
    public static JsonElement Raiz() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "especificacao", "casos-lista.json"))).RootElement;

    public static IEnumerable<object?[]> NormalizacaoComNulos() =>
        Raiz().GetProperty("normalizacao").EnumerateArray()
            .Select(c => new object?[] { c.GetProperty("entrada").GetString(), c.GetProperty("dominio").GetString() });

    public static IEnumerable<object?[]> Processos() =>
        Raiz().GetProperty("processos").EnumerateArray()
            .Select(c => new object?[] { c.GetProperty("entrada").GetString(), c.GetProperty("processo").GetString() });

    public static IEnumerable<object?[]> Pacotes() =>
        Raiz().GetProperty("pacotes").EnumerateArray()
            .Select(c => new object?[] { c.GetProperty("entrada").GetString(), c.GetProperty("pacote").GetString() });

    public static IEnumerable<object[]> NomesEdicao() =>
        Raiz().GetProperty("edicao").EnumerateArray().Select(c => new object[] { c.GetProperty("nome").GetString()! });

    private static ItemLista? Item(JsonElement e)
    {
        var tipo = e.GetProperty("tipo").GetString() switch
        {
            "dominio" => TipoItem.Dominio,
            "processo" => TipoItem.ProcessoWindows,
            "pacote" => TipoItem.PacoteAndroid,
            "categoria" => TipoItem.Categoria,
            "listaExterna" => TipoItem.ListaExterna,
            "redirecionamento" => TipoItem.Redirecionamento,
            var t => throw new InvalidOperationException($"tipo desconhecido: {t}")
        };
        // "semNormalizar": monta o item na marra, como um chamador mal-comportado faria (sugestão do revisor).
        if (e.TryGetProperty("semNormalizar", out var sn) && sn.GetBoolean()) return new ItemLista(tipo, e.GetProperty("valor").GetString()!);
        return ItemLista.Criar(tipo, e.GetProperty("valor").GetString());
    }

    private static void ConferirAtivos(JsonElement esperado, string campo, IEnumerable<string> reais)
    {
        if (!esperado.TryGetProperty(campo, out var arr)) return;
        var exp = arr.EnumerateArray().Select(x => x.GetString()!).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal(exp, reais.OrderBy(x => x, StringComparer.Ordinal).ToList());
    }

    public static void ExecutarEdicao(string nome)
    {
        var raiz = Raiz();
        var caso = raiz.GetProperty("edicao").EnumerateArray().Single(c => c.GetProperty("nome").GetString() == nome);
        var fuso = TimeZoneInfo.CreateCustomTimeZone("teste", TimeSpan.FromMinutes(raiz.GetProperty("fusoMinutos").GetInt32()), "teste", "teste");
        var servico = new ServicoLista(fuso);

        Sessao? sessao = null;
        if (caso.GetProperty("sessao").ValueKind == JsonValueKind.Object)
        {
            var s = caso.GetProperty("sessao");
            var inicio = DateTimeOffset.Parse(raiz.GetProperty("inicioSessaoUtc").GetString()!);
            var mono = new MonotonicoFalso(TimeSpan.FromHours(1));
            var relogios = new Relogios(mono, new SistemaFalso { AgoraUtc = inicio }, new RedeFalsa { Hora = inicio });
            sessao = Sessao.Iniciar(TimeSpan.FromMinutes(s.GetProperty("minutos").GetDouble()), relogios, Limites.Producao).Sessao!;
            if (s.TryGetProperty("avancarMinutos", out var av)) mono.Avancar(TimeSpan.FromMinutes(av.GetDouble()));
        }

        var atual = ListaBloqueio.DeJson(caso.GetProperty("lista").GetRawText());
        var op = caso.GetProperty("operacao");
        var esperado = caso.GetProperty("esperado");
        ResultadoLista resultado;
        if (op.GetProperty("tipo").GetString() == "adicionar")
        {
            var item = Item(op.GetProperty("item"));
            if (item is null)
            {
                Assert.False(esperado.GetProperty("aceita").GetBoolean());
                resultado = new ResultadoLista(false, atual, "Item inválido.", []);
            }
            else resultado = servico.Adicionar(atual, item, sessao);
        }
        else
        {
            resultado = servico.Salvar(atual, ListaBloqueio.DeJson(op.GetProperty("lista").GetRawText()), sessao);
        }

        Assert.Equal(esperado.GetProperty("aceita").GetBoolean(), resultado.Aceita);
        if (esperado.TryGetProperty("mensagem", out var msg)) Assert.Equal(msg.GetString(), resultado.Mensagem);
        // Lista resultante (quando recusada, é a anterior, intacta).
        var ativos = resultado.Lista.ItensAtivos();
        ConferirAtivos(esperado, "dominiosAtivos", ativos.Where(i => i.Tipo == TipoItem.Dominio).Select(i => i.Valor));
        ConferirAtivos(esperado, "processosAtivos", ativos.Where(i => i.Tipo == TipoItem.ProcessoWindows).Select(i => i.Valor));
        ConferirAtivos(esperado, "categoriasAtivas", ativos.Where(i => i.Tipo == TipoItem.Categoria).Select(i => i.Valor));
        ConferirAtivos(esperado, "listasExternasAtivas", ativos.Where(i => i.Tipo == TipoItem.ListaExterna).Select(i => i.Valor));
        ConferirAtivos(esperado, "redirecionamentosAtivos", ativos.Where(i => i.Tipo == TipoItem.Redirecionamento).Select(i => i.Valor));
        ConferirAtivos(esperado, "pacotesAtivos", ativos.Where(i => i.Tipo == TipoItem.PacoteAndroid).Select(i => i.Valor));
    }
}
