using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;

namespace Foco.Nucleo.Testes;

/// <summary>Lê e executa os casos de especificacao/casos-sessao.json (mesmo arquivo usado no Android).</summary>
public static class CasosSessao
{
    private static JsonElement Raiz()
    {
        var caminho = Path.Combine(AppContext.BaseDirectory, "especificacao", "casos-sessao.json");
        return JsonDocument.Parse(File.ReadAllText(caminho)).RootElement;
    }

    public static IEnumerable<object[]> Nomes() =>
        Raiz().GetProperty("casos").EnumerateArray().Select(c => new object[] { c.GetProperty("nome").GetString()! });

    public static int Quantidade => Raiz().GetProperty("casos").GetArrayLength();

    private static TimeSpan Min(JsonElement e, string campo) => TimeSpan.FromMinutes(e.GetProperty(campo).GetDouble());

    public static void Executar(string nome)
    {
        var raiz = Raiz();
        var caso = raiz.GetProperty("casos").EnumerateArray().Single(c => c.GetProperty("nome").GetString() == nome);
        var limites = caso.GetProperty("perfil").GetString() == "dev" ? Limites.Dev : Limites.Producao;

        var tempoReal = DateTimeOffset.Parse(raiz.GetProperty("inicioRealUtc").GetString()!);
        var deslocamento = TimeSpan.Zero;
        var redeDisponivel = true;
        var mono = new MonotonicoFalso(TimeSpan.FromHours(100)); // origem arbitrária
        var sistema = new SistemaFalso();
        var rede = new RedeFalsa();
        void Sincronizar()
        {
            sistema.AgoraUtc = tempoReal + deslocamento;
            rede.Hora = redeDisponivel ? tempoReal : null;
        }
        Relogios Relogios() => new(mono, sistema, rede);
        Sincronizar();

        Sessao? sessao = null;
        foreach (var passo in caso.GetProperty("passos").EnumerateArray())
        {
            var op = passo.GetProperty("op").GetString();
            switch (op)
            {
                case "iniciar":
                    var r = Sessao.Iniciar(Min(passo, "minutos"), Relogios(), limites);
                    Assert.Equal(passo.GetProperty("aceita").GetBoolean(), r.Aceita);
                    if (r.Aceita) sessao = r.Sessao;
                    else Assert.Equal(passo.GetProperty("motivo").GetString(), r.Motivo!.Value.ParaTexto());
                    break;
                case "avancar":
                    var dt = Min(passo, "minutos");
                    tempoReal += dt; mono.Avancar(dt); Sincronizar();
                    break;
                case "relogioSistema":
                    deslocamento = Min(passo, "deslocamentoMinutos"); Sincronizar();
                    break;
                case "rede":
                    redeDisponivel = passo.GetProperty("disponivel").GetBoolean(); Sincronizar();
                    break;
                case "reiniciar":
                    // Salva (passando pelo JSON, como no disco), desliga, liga com contador monotônico zerado, restaura.
                    var json = JsonSerializer.Serialize(sessao!.GerarEstado());
                    tempoReal += Min(passo, "desligadoMinutos");
                    redeDisponivel = passo.GetProperty("rede").GetBoolean();
                    mono = new MonotonicoFalso(TimeSpan.FromSeconds(3));
                    Sincronizar();
                    sessao = Sessao.Restaurar(JsonSerializer.Deserialize<EstadoSessao>(json)!, Relogios());
                    break;
                case "ressincronizar":
                    sessao!.Ressincronizar(Relogios());
                    break;
                case "verificar":
                    if (passo.TryGetProperty("semSessao", out var sem) && sem.GetBoolean()) { Assert.Null(sessao); break; }
                    Assert.NotNull(sessao);
                    if (passo.TryGetProperty("restanteMinutos", out var rest))
                        Assert.Equal(rest.GetDouble(), sessao!.TempoRestante.TotalMinutes, 4);
                    if (passo.TryGetProperty("ativa", out var at))
                        Assert.Equal(at.GetBoolean(), sessao!.Ativa);
                    if (passo.TryGetProperty("provisoria", out var pv))
                        Assert.Equal(pv.GetBoolean(), sessao!.Provisoria);
                    if (passo.TryGetProperty("fimUtc", out var fim))
                        Assert.Equal(DateTimeOffset.Parse(fim.GetString()!), sessao!.FimUtc);
                    break;
                default:
                    throw new InvalidOperationException($"Passo desconhecido no JSON: {op}");
            }
        }
    }
}
