using System.Text.Json;
using Foco.Nucleo.Cotas;
using Foco.Nucleo.Dns;

namespace Foco.Nucleo.Testes;

public sealed class CotasCasosCompartilhadosTestes
{
    private sealed record EspecificacaoCotas(
        DateTimeOffset InicioRealUtc,
        int FusoMinutosPadrao,
        HashSet<string> DominiosPornoExternos,
        JsonElement[] Casos);

    private static EspecificacaoCotas CarregarEspecificacao()
    {
        var arquivo = Path.Combine(AppContext.BaseDirectory, "especificacao", "casos-cotas.json");
        var raiz = JsonSerializer.Deserialize<JsonElement>(File.ReadAllText(arquivo));
        var inicio = raiz.GetProperty("inicioRealUtc").GetDateTimeOffset();
        var fusoMin = raiz.GetProperty("fusoMinutosPadrao").GetInt32();
        var porno = raiz.GetProperty("dominiosPornoExternos")
            .EnumerateArray()
            .Select(e => e.GetString()!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var casos = raiz.GetProperty("casos").EnumerateArray().Select(c => c.Clone()).ToArray();
        Assert.True(casos.Length >= 32, $"Esperava >= 32 casos compartilhados em casos-cotas.json, encontrei {casos.Length}.");
        return new(inicio, fusoMin, porno, casos);
    }

    public static IEnumerable<object[]> Casos()
    {
        var esp = CarregarEspecificacao();
        foreach (var c in esp.Casos)
            yield return [c.GetProperty("nome").GetString()!, c.GetRawText()];
    }

    [Theory, MemberData(nameof(Casos))]
    public void ExecutarCasoCompartilhado(string nome, string jsonCaso)
    {
        var esp = CarregarEspecificacao();
        var caso = JsonSerializer.Deserialize<JsonElement>(jsonCaso);
        Assert.Equal(nome, caso.GetProperty("nome").GetString());

        var lista = ListaPadrao.Carregar(false);
        if (caso.TryGetProperty("gruposExtras", out var extras))
        {
            var grupos = lista.Grupos.ToList();
            foreach (var gJson in extras.EnumerateArray())
            {
                var g = JsonSerializer.Deserialize<GrupoBloqueio>(gJson.GetRawText(), RepositorioCotas.OpcoesJson)!;
                grupos.Add(g);
            }
            lista = new ListaBloqueio { Versao = lista.Versao, Grupos = grupos };
        }

        var porno = esp.DominiosPornoExternos;
        var tempoRealUtc = caso.TryGetProperty("inicioRealUtc", out var ini)
            ? ini.GetDateTimeOffset().ToUniversalTime()
            : esp.InicioRealUtc.ToUniversalTime();
        var fusoMin = caso.TryGetProperty("fusoMinutos", out var fm) ? fm.GetInt32() : esp.FusoMinutosPadrao;
        TimeZoneInfo FusoAtual() => TimeZoneInfo.CreateCustomTimeZone("fuso", TimeSpan.FromMinutes(fusoMin), "fuso", "fuso");

        var deslocamentoSistemaSeg = 0L;
        var redeDisponivel = true;
        var bloqueioAtivo = false;
        var sessaoCorrompida = false;
        var telaInterativa = true;

        var estado = MotorCotas.CriarEstadoInicial(tempoRealUtc, semRede: !redeDisponivel, FusoAtual());

        DateTimeOffset AgoraConfiavel(int segundosAdicionais = 0)
        {
            if (redeDisponivel) return tempoRealUtc;
            return estado.Dia.UltimaHoraUtc.AddSeconds(segundosAdicionais);
        }

        var pasta = Path.Combine(Path.GetTempPath(), "foco-cotas-spec-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var repo = new RepositorioCotas(Path.Combine(pasta, "cotas.json"));

            foreach (var passo in caso.GetProperty("passos").EnumerateArray())
            {
                var op = passo.GetProperty("op").GetString()!;
                switch (op)
                {
                    case "bloqueio":
                    {
                        var novoAtivo = passo.GetProperty("ativo").GetBoolean();
                        sessaoCorrompida = passo.TryGetProperty("corrompida", out var corr) && corr.GetBoolean();
                        if (bloqueioAtivo && !novoAtivo)
                            estado = MotorCotas.PausarTodas(estado);
                        bloqueioAtivo = novoAtivo;
                        break;
                    }
                    case "salvarRegras":
                    {
                        var regras = new List<RegraCota>();
                        foreach (var r in passo.GetProperty("regras").EnumerateArray())
                        {
                            var tipoStr = r.GetProperty("tipo").GetString()!;
                            Assert.True(TipoAlvoCotaExtensoes.TentarLer(tipoStr, out var tipo), $"Tipo inválido no caso {nome}: {tipoStr}");
                            regras.Add(new RegraCota(tipo, r.GetProperty("alvo").GetString()!, r.GetProperty("minutosDiarios").GetInt32()));
                        }
                        var res = MotorCotas.SalvarRegras(estado, regras, bloqueioAtivo, lista, porno);
                        var aceitaEsperada = passo.GetProperty("aceita").GetBoolean();
                        Assert.Equal(aceitaEsperada, res.Ok);
                        if (passo.TryGetProperty("codigoErro", out var cod))
                            Assert.Equal(cod.GetString(), res.CodigoErro);
                        estado = res.Estado;
                        break;
                    }
                    case "ativar":
                    {
                        Assert.True(TipoAlvoCotaExtensoes.TentarLer(passo.GetProperty("tipo").GetString(), out var tipo));
                        var alvo = passo.GetProperty("alvo").GetString()!;
                        var res = MotorCotas.Ativar(estado, tipo, alvo, bloqueioAtivo, sessaoCorrompida, AgoraConfiavel(), lista, porno);
                        Assert.Equal(passo.GetProperty("aceita").GetBoolean(), res.Ok);
                        if (passo.TryGetProperty("codigoErro", out var cod))
                            Assert.Equal(cod.GetString(), res.CodigoErro);
                        estado = res.Estado;
                        break;
                    }
                    case "pausar":
                    {
                        Assert.True(TipoAlvoCotaExtensoes.TentarLer(passo.GetProperty("tipo").GetString(), out var tipo));
                        var alvo = passo.GetProperty("alvo").GetString()!;
                        var res = MotorCotas.Pausar(estado, tipo, alvo);
                        if (passo.TryGetProperty("aceita", out var ac))
                            Assert.Equal(ac.GetBoolean(), res.Ok);
                        estado = res.Estado;
                        break;
                    }
                    case "avancar":
                    {
                        var segs = passo.GetProperty("segundos").GetInt32();
                        tempoRealUtc = tempoRealUtc.AddSeconds(segs);
                        var agora = AgoraConfiavel(segs);
                        var av = MotorCotas.Avancar(estado, agora, segs, redeDisponivel, bloqueioAtivo, FusoAtual(), lista, porno, telaInterativa);
                        estado = av.Estado;
                        break;
                    }
                    case "tela":
                    {
                        telaInterativa = passo.GetProperty("interativa").GetBoolean();
                        if (!telaInterativa)
                        {
                            var av = MotorCotas.Avancar(estado, AgoraConfiavel(), 0, redeDisponivel, bloqueioAtivo, FusoAtual(), lista, porno, telaInterativa: false);
                            estado = av.Estado;
                        }
                        break;
                    }
                    case "relogioSistema":
                    {
                        deslocamentoSistemaSeg += passo.GetProperty("deslocamentoSegundos").GetInt64();
                        _ = tempoRealUtc.AddSeconds(deslocamentoSistemaSeg); // relógio civil deslocado não deve afetar o motor
                        break;
                    }
                    case "fuso":
                    {
                        fusoMin = passo.GetProperty("minutos").GetInt32();
                        break;
                    }
                    case "rede":
                    {
                        redeDisponivel = passo.GetProperty("disponivel").GetBoolean();
                        break;
                    }
                    case "reiniciar":
                    {
                        repo.Salvar(estado, lista, porno);
                        var desligado = passo.GetProperty("desligadoSegundos").GetInt32();
                        redeDisponivel = passo.GetProperty("rede").GetBoolean();
                        var mesmoBoot = passo.TryGetProperty("mesmoBoot", out var mb) && mb.GetBoolean();
                        tempoRealUtc = tempoRealUtc.AddSeconds(desligado);
                        var carregado = repo.Carregar(lista, porno)!;
                        estado = MotorCotas.RestaurarAposReinicio(
                            carregado,
                            redeDisponivel ? tempoRealUtc : null,
                            mesmoBoot ? TimeSpan.FromSeconds(desligado) : null,
                            FusoAtual(),
                            lista,
                            porno);
                        break;
                    }
                    case "carregarJsonAdulterado":
                    {
                        File.WriteAllText(repo.Caminho, passo.GetProperty("json").GetString()!);
                        var carregado = repo.Carregar(lista, porno);
                        estado = carregado ?? MotorCotas.CriarEstadoInicial(tempoRealUtc, !redeDisponivel, FusoAtual());
                        break;
                    }
                    case "verificar":
                    {
                        var resumo = MotorCotas.GerarResumo(estado, bloqueioAtivo, sessaoCorrompida, lista);
                        var excecoes = MotorCotas.CalcularExcecoes(estado, bloqueioAtivo, sessaoCorrompida, lista, porno);
                        var regrasDns = new RegrasFiltroDns(lista, porno, ListaPadrao.Carregar(false), excecoes);

                        if (passo.TryGetProperty("regrasCount", out var rc))
                            Assert.Equal(rc.GetInt32(), resumo.Itens.Count);

                        if (passo.TryGetProperty("chave", out var ch))
                        {
                            var item = Assert.Single(resumo.Itens, i => i.Chave == ch.GetString());
                            if (passo.TryGetProperty("emUso", out var eu))
                                Assert.Equal(eu.GetBoolean(), item.EmUso);
                            if (passo.TryGetProperty("consumidoSegundos", out var cs))
                                Assert.Equal(cs.GetInt32(), item.ConsumidoSegundos);
                            if (passo.TryGetProperty("restanteSegundos", out var rs))
                                Assert.Equal(rs.GetInt32(), item.RestanteSegundos);
                        }

                        if (passo.TryGetProperty("permiteDominios", out var pd))
                        {
                            foreach (var d in pd.EnumerateArray().Select(x => x.GetString()!))
                            {
                                Assert.True(excecoes.PermiteDominio(d, porno), $"[{nome}] Esperava permitir domínio '{d}'.");
                                Assert.Equal(AcaoFiltroDns.RepassarUpstream, regrasDns.Decidir(d).Acao);
                            }
                        }

                        if (passo.TryGetProperty("bloqueiaDominios", out var bd))
                        {
                            foreach (var d in bd.EnumerateArray().Select(x => x.GetString()!))
                            {
                                Assert.False(excecoes.PermiteDominio(d, porno), $"[{nome}] Domínio '{d}' não pode ter exceção de cota.");
                                Assert.Equal(AcaoFiltroDns.Bloquear, regrasDns.Decidir(d).Acao);
                            }
                        }

                        if (passo.TryGetProperty("permiteProcessos", out var pp))
                        {
                            foreach (var p in pp.EnumerateArray().Select(x => x.GetString()!))
                                Assert.True(excecoes.PermiteProcesso(p), $"[{nome}] Esperava permitir processo '{p}'.");
                        }

                        if (passo.TryGetProperty("bloqueiaProcessos", out var bp))
                        {
                            foreach (var p in bp.EnumerateArray().Select(x => x.GetString()!))
                                Assert.False(excecoes.PermiteProcesso(p), $"[{nome}] Processo '{p}' deveria estar bloqueado.");
                        }

                        if (passo.TryGetProperty("permitePacotes", out var pk))
                        {
                            foreach (var p in pk.EnumerateArray().Select(x => x.GetString()!))
                                Assert.True(excecoes.PermitePacote(p), $"[{nome}] Esperava permitir pacote '{p}'.");
                        }

                        if (passo.TryGetProperty("bloqueiaPacotes", out var bpk))
                        {
                            foreach (var p in bpk.EnumerateArray().Select(x => x.GetString()!))
                                Assert.False(excecoes.PermitePacote(p), $"[{nome}] Pacote '{p}' deveria estar bloqueado.");
                        }

                        if (passo.TryGetProperty("ehPornografiaDominios", out var epd))
                        {
                            foreach (var d in epd.EnumerateArray().Select(x => x.GetString()!))
                                Assert.True(ClassificadorPornografia.EhDominioPornografia(d, porno), $"[{nome}] Esperava EhDominioPornografia('{d}') == true.");
                        }

                        if (passo.TryGetProperty("naoEhPornografiaDominios", out var nepd))
                        {
                            foreach (var d in nepd.EnumerateArray().Select(x => x.GetString()!))
                                Assert.False(ClassificadorPornografia.EhDominioPornografia(d, porno), $"[{nome}] Falso positivo em EhDominioPornografia('{d}').");
                        }

                        if (passo.TryGetProperty("ehSafeSearchProtegido", out var ess))
                        {
                            foreach (var d in ess.EnumerateArray().Select(x => x.GetString()!))
                                Assert.True(ClassificadorPornografia.EhDominioProtegidoSafeSearch(d), $"[{nome}] Esperava EhDominioProtegidoSafeSearch('{d}') == true.");
                        }
                        break;
                    }
                    default:
                        throw new InvalidOperationException($"Operação desconhecida em casos-cotas.json: {op}");
                }
            }
        }
        finally
        {
            try { Directory.Delete(pasta, true); } catch { }
        }
    }

    [Fact]
    public void Emenda2_ProximaMeiaNoiteLocalUtc_ResisteADstInvalidaEAmbiguaNaMeiaNoite()
    {
        // Fuso sintético com DST pulando 00:00 -> 01:00 em 18/10/2026 e recuando 01:00 -> 00:00 em 21/02/2027 (como antigo horário de verão BR)
        var regraDst = TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(
            new DateTime(2026, 1, 1),
            new DateTime(2028, 12, 31),
            TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 0, 0, 0), 10, 18),
            TimeZoneInfo.TransitionTime.CreateFixedDateRule(new DateTime(1, 1, 1, 1, 0, 0), 2, 21));
        var fuso = TimeZoneInfo.CreateCustomTimeZone("BR-DST-MeiaNoite", TimeSpan.FromHours(-3), "BR", "BR", "BRST", [regraDst]);

        // 17/10/2026 22:00 local (UTC-3 = 18/10 01:00Z) -> amanhã 18/10 00:00 é INVÁLIDA (pula para 01:00 em UTC-2 = 18/10 03:00Z)
        var antesPuloUtc = new DateTimeOffset(2026, 10, 18, 1, 0, 0, TimeSpan.Zero);
        Assert.True(fuso.IsInvalidTime(new DateTime(2026, 10, 18, 0, 0, 0)));
        var resetPulo = MotorCotas.ProximaMeiaNoiteLocalUtc(antesPuloUtc, fuso);
        Assert.Equal(new DateTimeOffset(2026, 10, 18, 3, 0, 0, TimeSpan.Zero), resetPulo);

        // 20/02/2027 22:00 local (UTC-2 = 21/02 00:00Z) -> amanhã 21/02 00:00 é AMBÍGUA (UTC-2 = 02:00Z e UTC-3 = 03:00Z)
        // Conservador: escolhe 03:00Z (instante mais tardio) para nunca antecipar reset!
        var antesRecuoUtc = new DateTimeOffset(2027, 2, 21, 0, 0, 0, TimeSpan.Zero);
        Assert.True(fuso.IsAmbiguousTime(new DateTime(2027, 2, 21, 0, 0, 0)));
        var resetRecuo = MotorCotas.ProximaMeiaNoiteLocalUtc(antesRecuoUtc, fuso);
        Assert.Equal(new DateTimeOffset(2027, 2, 21, 3, 0, 0, TimeSpan.Zero), resetRecuo);
    }
}
