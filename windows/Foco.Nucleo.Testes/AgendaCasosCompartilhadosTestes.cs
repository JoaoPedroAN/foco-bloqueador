using System.Text.Json;

namespace Foco.Nucleo.Testes;

public class AgendaCasosCompartilhadosTestes
{
    public static IEnumerable<object[]> Casos()
    {
        var arquivo = Path.Combine(AppContext.BaseDirectory, "especificacao", "casos-agenda.json");
        var casos = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(arquivo)).GetProperty("casos");
        Assert.True(casos.GetArrayLength() >= 15);
        foreach (var c in casos.EnumerateArray()) yield return [c.GetProperty("id").GetString()!, c.GetRawText()];
    }

    [Theory, MemberData(nameof(Casos))]
    public void Executar(string id, string json)
    {
        var c = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
        Assert.Equal(id, c["id"].GetString());
        var fuso = TimeZoneInfo.CreateCustomTimeZone("local", TimeSpan.FromHours(c.ContainsKey("fuso") ? c["fuso"].GetInt32() : 0), "local", "local");
        var agora = c[c.ContainsKey("rede") ? "rede" : "agora"].GetDateTimeOffset();
        var a = new Agenda(c["base"].Deserialize<Horario[]>()!);
        if (c.TryGetValue("proposta", out var p))
        {
            var (novo, erro) = a.Salvar(p.Deserialize<Horario[]>()!, agora, fuso);
            Assert.Equal(c.ContainsKey("recusada"), erro != null);
            a = novo;
        }
        if (c.ContainsKey("cancelar")) a = a.Cancelar();
        if (c.TryGetValue("verificar", out var t)) agora = t.GetDateTimeOffset();
        a = a.Avancar(agora);
        if (c.TryGetValue("espera", out var espera)) Assert.Equal(espera.GetBoolean(), a.Pendente != null);
        var s = a.Consultar(agora, fuso, TimeSpan.FromMinutes(c.ContainsKey("manual") ? c["manual"].GetInt32() : 0));
        Assert.Equal(c["ativa"].GetBoolean(), s.Ativa);
        if (c.TryGetValue("mudanca", out var m)) Assert.Equal(m.GetDateTimeOffset(), s.ProximaMudanca);
    }

    [Theory]
    [InlineData("22:04", false)]
    [InlineData("22:05", true)]
    [InlineData("10:00", true)]
    [InlineData("10:01", false)]
    [InlineData("22:00", false)]
    [InlineData("24:00", false)]
    [InlineData("8:00", false)]
    public void Limites(string fim, bool valido) => Assert.Equal(valido, new Horario([1], "22:00", fim, true).Valido());

    [Fact]
    public void MistaCancelada_NaoPerdeMinutosNovos_EAmpliarPendenciaNaoAntecipaOutraReducao()
    {
        var t = DateTimeOffset.Parse("2026-12-20T20:00Z");
        var z = TimeZoneInfo.Utc;
        Horario h = new([7], "22:00", "06:00", true);
        var nova = h with { Inicio = "21:00", Fim = "05:00" };
        var a = new Agenda([h]).Salvar([nova], t, z).Estado;
        Assert.True(a.Cancelar().Consultar(t.AddHours(1), z).Ativa);
        Assert.True(a.Cancelar().Consultar(t.AddHours(9.5), z).Ativa);
        Assert.NotNull(a.Salvar([], t.AddHours(1), z).Erro);
        var b = a.Salvar([nova with { Inicio = "20:30" }], t.AddMinutes(15), z).Estado;
        Assert.Equal(a.ValeEm, b.ValeEm);
        Assert.Equal(t.AddHours(24).AddMinutes(20), b.Salvar([], t.AddMinutes(20), z).Estado.ValeEm);
    }

    [Fact]
    public void GravacaoInterrompida_MantemAnterior()
    {
        var pasta = Directory.CreateTempSubdirectory();
        try
        {
            var arquivo = Path.Combine(pasta.FullName, "agenda.json");
            var repo = new RepositorioAgenda(arquivo);
            var r = new RegistroAgenda(new([new([1], "12:00", "13:00", true)]), DateTimeOffset.UtcNow, false);
            repo.Salvar(r);
            Assert.Throws<IOException>(() => new RepositorioAgenda(arquivo, () => throw new IOException()).Salvar(r with { Agenda = new([]) }));
            Assert.Single(repo.Carregar()!.Agenda.Horarios);
        }
        finally { pasta.Delete(true); }
    }
}
