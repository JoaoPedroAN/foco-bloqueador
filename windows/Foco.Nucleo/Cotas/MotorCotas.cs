using System.Globalization;

namespace Foco.Nucleo.Cotas;

/// <summary>
/// Motor puro de cotas de tempo diário permitido: validação, anti-empilhamento, anti-burla durante bloqueio,
/// contagem monotônica, reset à meia-noite local resistente a manipulação de relógio/fuso e defesa inviolável contra pornografia.
/// </summary>
public static class MotorCotas
{
    public const string MensagemPornografiaProibida =
        "Cota diária não é permitida para sites, apps ou filtros relacionados a pornografia.";

    public static string DataLocalDe(DateTimeOffset instanteUtc, TimeZoneInfo fuso) =>
        TimeZoneInfo.ConvertTime(instanteUtc, fuso).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Emenda 2: cálculo seguro contra DST (IsInvalidTime / IsAmbiguousTime) da próxima meia-noite local em UTC.
    /// Em horário ambíguo (recuo de relógio), escolhe o instante UTC mais tardio para nunca resetar antecipadamente.
    /// </summary>
    public static DateTimeOffset ProximaMeiaNoiteLocalUtc(DateTimeOffset instanteUtc, TimeZoneInfo fuso)
    {
        var local = TimeZoneInfo.ConvertTime(instanteUtc, fuso);
        var amanha = DateTime.SpecifyKind(local.Date.AddDays(1), DateTimeKind.Unspecified);
        var ajustada = amanha;
        var passos = 0;
        while (fuso.IsInvalidTime(ajustada) && passos < 180)
        {
            ajustada = ajustada.AddMinutes(1);
            passos++;
        }

        if (fuso.IsAmbiguousTime(ajustada))
        {
            var offsets = fuso.GetAmbiguousTimeOffsets(ajustada);
            var menorOffset = offsets.Min(); // menor offset = instante UTC mais tardio (conservador)
            return new DateTimeOffset(ajustada, menorOffset).ToUniversalTime();
        }

        var offset = fuso.GetUtcOffset(ajustada);
        return new DateTimeOffset(ajustada, offset).ToUniversalTime();
    }

    public static string? NormalizarAlvo(TipoAlvoCota tipo, string? alvo)
    {
        if (string.IsNullOrWhiteSpace(alvo)) return null;
        return tipo switch
        {
            TipoAlvoCota.Grupo => alvo.Trim().ToLowerInvariant(),
            TipoAlvoCota.Dominio => Dominios.Normalizar(alvo),
            TipoAlvoCota.Processo => ItemLista.Criar(TipoItem.ProcessoWindows, alvo)?.Valor,
            TipoAlvoCota.Pacote => ItemLista.Criar(TipoItem.PacoteAndroid, alvo)?.Valor,
            _ => null,
        };
    }

    public static RegistroCotas CriarEstadoInicial(DateTimeOffset agoraUtc, bool semRede, TimeZoneInfo fuso)
    {
        var utc = agoraUtc.ToUniversalTime();
        var dia = new EstadoDiaCotas(
            DataLocalDe(utc, fuso),
            ProximaMeiaNoiteLocalUtc(utc, fuso),
            utc,
            semRede,
            new Dictionary<string, int>(StringComparer.Ordinal),
            []);
        return new RegistroCotas(LimitesCota.VersaoAtual, [], dia);
    }

    /// <summary>
    /// Valida e aplica uma nova lista de regras de cota.
    /// Fora do bloqueio: permite criar, editar e remover (preservando consumidoSegundos do dia).
    /// Durante bloqueio: permite apenas remover ou reduzir minutosDiarios; recusa criar ou aumentar.
    /// </summary>
    public static ResultadoOperacaoCota SalvarRegras(
        RegistroCotas atual,
        IReadOnlyList<RegraCota> proposta,
        bool bloqueioAtivo,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        if (proposta is null)
            return new(false, atual, "entrada_invalida", "Lista de cotas inválida.");
        if (proposta.Count > LimitesCota.MaximoRegras)
            return new(false, atual, "limite_regras", $"Máximo de {LimitesCota.MaximoRegras} regras de cota permitidas.");

        var normalizadas = new List<RegraCota>(proposta.Count);
        var chaves = new HashSet<string>(StringComparer.Ordinal);
        var expansoes = new List<ServicosRelacionados.ExpansaoAlvo>(proposta.Count);

        foreach (var r in proposta)
        {
            if (r is null)
                return new(false, atual, "alvo_invalido", "Regra de cota inválida.");

            // Checar pornografia/SafeSearch antes mesmo da normalização (ex.: "www.google.com")
            if (ClassificadorPornografia.EhAlvoPornografiaOuSafeSearch(r.Tipo, r.Alvo, lista, dominiosPornoExternos))
                return new(false, atual, "pornografia_proibida", MensagemPornografiaProibida);

            var alvoNorm = NormalizarAlvo(r.Tipo, r.Alvo);
            if (alvoNorm is null)
                return new(false, atual, "alvo_invalido", $"Alvo de cota inválido: '{r.Alvo}'.");

            if (ClassificadorPornografia.EhAlvoPornografiaOuSafeSearch(r.Tipo, alvoNorm, lista, dominiosPornoExternos))
                return new(false, atual, "pornografia_proibida", MensagemPornografiaProibida);

            if (ClassificadorPornografia.EhAlvoProtegidoOuEssencial(r.Tipo, alvoNorm))
                return new(false, atual, "alvo_protegido", "Esse site ou aplicativo é essencial ou protegido e não pode usar cota.");

            if (r.Tipo == TipoAlvoCota.Grupo && !lista.Grupos.Any(g => string.Equals(g.Id, alvoNorm, StringComparison.OrdinalIgnoreCase)))
                return new(false, atual, "grupo_inexistente", $"Grupo não encontrado na lista: '{alvoNorm}'.");

            if (r.MinutosDiarios is < LimitesCota.MinimoMinutos or > LimitesCota.MaximoMinutos)
                return new(false, atual, "limite_invalido", $"A cota diária deve ficar entre {LimitesCota.MinimoMinutos} e {LimitesCota.MaximoMinutos} minutos.");

            var regraNorm = new RegraCota(r.Tipo, alvoNorm, r.MinutosDiarios);
            if (!chaves.Add(regraNorm.Chave))
                return new(false, atual, "cota_duplicada", $"Já existe uma cota para '{alvoNorm}'.");

            var expansao = ServicosRelacionados.Expandir(regraNorm.Tipo, regraNorm.Alvo, lista, dominiosPornoExternos);
            if (expansoes.Any(e => e.Sobrepoe(expansao)))
                return new(false, atual, "cota_sobreposta", $"A cota para '{alvoNorm}' se sobrepõe a outra cota já configurada.");

            expansoes.Add(expansao);
            normalizadas.Add(regraNorm);
        }

        if (bloqueioAtivo)
        {
            var existentes = atual.Regras.ToDictionary(r => r.Chave, StringComparer.Ordinal);
            foreach (var r in normalizadas)
            {
                if (!existentes.TryGetValue(r.Chave, out var anterior) || r.MinutosDiarios > anterior.MinutosDiarios)
                    return new(false, atual, "bloqueio_ativo", "Cotas só podem ser criadas ou aumentadas fora do bloqueio.");
            }
        }

        // Preserva consumidoSegundos (anti-burla apagar-e-recriar no mesmo dia).
        var novoConsumido = new Dictionary<string, int>(atual.Dia.ConsumidoSegundos, StringComparer.Ordinal);
        var regrasPorChave = normalizadas.ToDictionary(r => r.Chave, StringComparer.Ordinal);
        var novosAtivos = new List<CotaAtiva>();
        foreach (var ativo in atual.Dia.Ativos)
        {
            if (!regrasPorChave.TryGetValue(ativo.Chave, out var regra))
                continue; // removida -> rebloqueia imediatamente
            var gasto = novoConsumido.GetValueOrDefault(ativo.Chave, 0);
            if (gasto >= regra.LimiteSegundos)
                continue; // limite reduzido abaixo do gasto -> rebloqueia imediatamente
            novosAtivos.Add(ativo);
        }

        var novoDia = atual.Dia with { ConsumidoSegundos = novoConsumido, Ativos = novosAtivos };
        return new(true, atual with { Versao = LimitesCota.VersaoAtual, Regras = normalizadas, Dia = novoDia });
    }

    public static ResultadoOperacaoCota Ativar(
        RegistroCotas atual,
        TipoAlvoCota tipo,
        string alvo,
        bool bloqueioAtivo,
        bool sessaoCorrompida,
        DateTimeOffset agoraConfiavelUtc,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        if (!bloqueioAtivo)
            return new(false, atual, "fora_do_bloqueio", "A cota só pode ser usada durante um bloqueio ativo.");
        if (sessaoCorrompida)
            return new(false, atual, "sessao_corrompida", "Não é possível usar cotas durante a recuperação de sessão.");

        if (ClassificadorPornografia.EhAlvoPornografiaOuSafeSearch(tipo, alvo, lista, dominiosPornoExternos))
            return new(false, atual, "pornografia_proibida", MensagemPornografiaProibida);

        var alvoNorm = NormalizarAlvo(tipo, alvo);
        if (alvoNorm is null)
            return new(false, atual, "alvo_invalido", "Alvo de cota inválido.");

        if (ClassificadorPornografia.EhAlvoPornografiaOuSafeSearch(tipo, alvoNorm, lista, dominiosPornoExternos))
            return new(false, atual, "pornografia_proibida", MensagemPornografiaProibida);

        var chave = RegraCota.ChaveDe(tipo, alvoNorm);
        var regra = atual.Regras.FirstOrDefault(r => string.Equals(r.Chave, chave, StringComparison.Ordinal));
        if (regra is null)
            return new(false, atual, "cota_inexistente", "Não há cota configurada para esse item.");

        if (ClassificadorPornografia.EhAlvoProibidoParaCota(regra.Tipo, regra.Alvo, lista, dominiosPornoExternos))
            return new(false, atual, "pornografia_proibida", MensagemPornografiaProibida);

        var gasto = atual.Dia.ConsumidoSegundos.GetValueOrDefault(chave, 0);
        if (gasto >= regra.LimiteSegundos)
            return new(false, atual, "cota_esgotada", "Cota diária esgotada. O saldo volta amanhã.");

        if (atual.Dia.Ativos.Any(a => string.Equals(a.Chave, chave, StringComparison.Ordinal)))
            return new(true, atual);

        var utc = agoraConfiavelUtc.ToUniversalTime();
        var novosAtivos = new List<CotaAtiva>(atual.Dia.Ativos) { new(chave, utc, utc) };
        var novoDia = atual.Dia with
        {
            UltimaHoraUtc = utc > atual.Dia.UltimaHoraUtc ? utc : atual.Dia.UltimaHoraUtc,
            Ativos = novosAtivos,
        };
        return new(true, atual with { Dia = novoDia });
    }

    public static ResultadoOperacaoCota Pausar(RegistroCotas atual, TipoAlvoCota tipo, string alvo)
    {
        var alvoNorm = NormalizarAlvo(tipo, alvo);
        if (alvoNorm is null)
            return new(false, atual, "alvo_invalido", "Alvo de cota inválido.");
        var chave = RegraCota.ChaveDe(tipo, alvoNorm);
        if (!atual.Dia.Ativos.Any(a => string.Equals(a.Chave, chave, StringComparison.Ordinal)))
            return new(true, atual);

        var novosAtivos = atual.Dia.Ativos.Where(a => !string.Equals(a.Chave, chave, StringComparison.Ordinal)).ToList();
        return new(true, atual with { Dia = atual.Dia with { Ativos = novosAtivos } });
    }

    public static RegistroCotas PausarTodas(RegistroCotas atual) =>
        atual.Dia.Ativos.Count == 0
            ? atual
            : atual with { Dia = atual.Dia with { Ativos = [] } };

    /// <summary>
    /// Avança consumo monotônico de cotas ativas, auto-pausa se o bloqueio global terminou e aplica reset diário
    /// somente quando AMBAS as condições valerem: dataLocal(agoraConfiavelUtc) > dia.dataLocal E agoraConfiavelUtc >= proximoResetMinimoUtc.
    /// </summary>
    public static ResultadoAvancoCotas Avancar(
        RegistroCotas atual,
        DateTimeOffset agoraConfiavelUtc,
        int segundosMonotonicos,
        bool temRede,
        bool bloqueioAtivo,
        TimeZoneInfo fuso,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null,
        bool telaInterativa = true)
    {
        var utc = agoraConfiavelUtc.ToUniversalTime();
        var novaUltimaHora = utc > atual.Dia.UltimaHoraUtc ? utc : atual.Dia.UltimaHoraUtc;
        var mudou = false;
        var algumaExpirou = false;
        var precisaCheckpoint = false;

        var consumido = new Dictionary<string, int>(atual.Dia.ConsumidoSegundos, StringComparer.Ordinal);
        var ativos = new List<CotaAtiva>(atual.Dia.Ativos.Count);
        var regrasPorChave = atual.Regras.ToDictionary(r => r.Chave, StringComparer.Ordinal);
        var deltaSeg = Math.Max(0, segundosMonotonicos);
        var podeConsumir = bloqueioAtivo && telaInterativa;

        if (atual.Dia.Ativos.Count > 0)
        {
            foreach (var a in atual.Dia.Ativos)
            {
                if (!regrasPorChave.TryGetValue(a.Chave, out var regra)
                    || ClassificadorPornografia.EhAlvoProibidoParaCota(regra.Tipo, regra.Alvo, lista, dominiosPornoExternos))
                {
                    mudou = true;
                    algumaExpirou = true;
                    continue;
                }

                var antes = consumido.GetValueOrDefault(a.Chave, 0);
                var depois = podeConsumir ? Math.Min(regra.LimiteSegundos, antes + deltaSeg) : antes;
                if (depois != antes)
                    consumido[a.Chave] = depois;

                if (depois >= regra.LimiteSegundos)
                {
                    mudou = true;
                    algumaExpirou = true;
                    continue; // esgotada: sai de ativos e rebloqueia imediatamente
                }

                if (!podeConsumir)
                {
                    mudou = true;
                    continue; // fim do bloqueio global ou tela apagada: auto-pausa e preserva saldo
                }

                if ((novaUltimaHora - a.UltimoCheckpointUtc).TotalSeconds >= LimitesCota.IntervaloCheckpointSegundos)
                    precisaCheckpoint = true;

                // Mantém UltimoCheckpointUtc alinhado ao instante já contabilizado em consumidoSegundos
                ativos.Add(a with { UltimoCheckpointUtc = novaUltimaHora });
            }
        }

        var semRedeNoDia = atual.Dia.SemRedeNoDia && !temRede;
        var dataAtual = DataLocalDe(novaUltimaHora, fuso);
        if (string.CompareOrdinal(dataAtual, atual.Dia.DataLocal) > 0 && novaUltimaHora >= atual.Dia.ProximoResetMinimoUtc)
        {
            // Virada natural de dia confirmada (anti-relógio e anti-fuso).
            var diaResetado = new EstadoDiaCotas(
                dataAtual,
                ProximaMeiaNoiteLocalUtc(novaUltimaHora, fuso),
                novaUltimaHora,
                !temRede,
                new Dictionary<string, int>(StringComparer.Ordinal),
                []);
            return new(atual with { Dia = diaResetado }, MudouEstado: true, AlgumaExpirou: atual.Dia.Ativos.Count > 0, PrecisaCheckpoint: true);
        }

        var novoDia = atual.Dia with
        {
            UltimaHoraUtc = novaUltimaHora,
            SemRedeNoDia = semRedeNoDia,
            ConsumidoSegundos = consumido,
            Ativos = ativos,
        };
        return new(atual with { Dia = novoDia }, mudou, algumaExpirou, precisaCheckpoint || mudou);
    }

    /// <summary>
    /// Recuperação pós-reinício ou queda do serviço: desconta o tempo decorrido das cotas que estavam ativas
    /// (ou penalidade mínima de 10 s offline), pausa todas (nunca reabre acesso livre após reboot) e verifica reset diário seguro.
    /// </summary>
    public static RegistroCotas RestaurarAposReinicio(
        RegistroCotas carregado,
        DateTimeOffset? agoraRedeUtc,
        TimeSpan? decorridoMesmoBoot,
        TimeZoneInfo fuso,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        var saneado = Sanear(carregado, lista, dominiosPornoExternos);
        var consumido = new Dictionary<string, int>(saneado.Dia.ConsumidoSegundos, StringComparer.Ordinal);
        var regrasPorChave = saneado.Regras.ToDictionary(r => r.Chave, StringComparer.Ordinal);

        if (saneado.Dia.Ativos.Count > 0)
        {
            foreach (var ativo in saneado.Dia.Ativos)
            {
                if (!regrasPorChave.TryGetValue(ativo.Chave, out var regra)) continue;
                int decorridoSeg;
                if (decorridoMesmoBoot is { } dBoot)
                {
                    decorridoSeg = Math.Max(0, (int)Math.Ceiling(dBoot.TotalSeconds));
                }
                else if (agoraRedeUtc is { } rede)
                {
                    var diff = (int)Math.Ceiling((rede.ToUniversalTime() - ativo.UltimoCheckpointUtc.ToUniversalTime()).TotalSeconds);
                    decorridoSeg = Math.Max(LimitesCota.PenalidadeReinicioOfflineSegundos, diff);
                }
                else
                {
                    decorridoSeg = LimitesCota.PenalidadeReinicioOfflineSegundos;
                }

                var antes = consumido.GetValueOrDefault(ativo.Chave, 0);
                consumido[ativo.Chave] = Math.Min(regra.LimiteSegundos, antes + decorridoSeg);
            }
        }

        // Sem rede e em novo boot, ignora o relógio do sistema e mantém UltimaHoraUtc (anti-burla offline).
        var agoraConfiavel = saneado.Dia.UltimaHoraUtc;
        if (decorridoMesmoBoot is { } d && d > TimeSpan.Zero)
            agoraConfiavel += d;
        if (agoraRedeUtc is { } r && r.ToUniversalTime() > agoraConfiavel)
            agoraConfiavel = r.ToUniversalTime();

        var diaSemAtivos = saneado.Dia with
        {
            UltimaHoraUtc = agoraConfiavel,
            SemRedeNoDia = saneado.Dia.SemRedeNoDia && agoraRedeUtc is null,
            ConsumidoSegundos = consumido,
            Ativos = [],
        };

        var estado = saneado with { Dia = diaSemAtivos };
        var dataAtual = DataLocalDe(agoraConfiavel, fuso);
        if (string.CompareOrdinal(dataAtual, estado.Dia.DataLocal) > 0 && agoraConfiavel >= estado.Dia.ProximoResetMinimoUtc)
        {
            var resetado = new EstadoDiaCotas(
                dataAtual,
                ProximaMeiaNoiteLocalUtc(agoraConfiavel, fuso),
                agoraConfiavel,
                agoraRedeUtc is null,
                new Dictionary<string, int>(StringComparer.Ordinal),
                []);
            return estado with { Dia = resetado };
        }

        return estado;
    }

    /// <summary>
    /// Camada 3: saneia qualquer regra/ativo proibido por pornografia ou inválido que tenha vindo do disco.
    /// </summary>
    public static RegistroCotas Sanear(
        RegistroCotas carregado,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null,
        Action<string>? log = null)
    {
        var regrasValidas = new List<RegraCota>();
        var chaves = new HashSet<string>(StringComparer.Ordinal);
        var expansoes = new List<ServicosRelacionados.ExpansaoAlvo>();

        foreach (var r in carregado.Regras ?? [])
        {
            if (r is null) continue;
            if (ClassificadorPornografia.EhAlvoProibidoParaCota(r.Tipo, r.Alvo, lista, dominiosPornoExternos))
            {
                log?.Invoke($"cotas: regra proibida descartada na leitura ({r.Tipo}:{r.Alvo}).");
                continue;
            }
            var alvoNorm = NormalizarAlvo(r.Tipo, r.Alvo);
            if (alvoNorm is null || r.MinutosDiarios is < LimitesCota.MinimoMinutos or > LimitesCota.MaximoMinutos)
            {
                log?.Invoke($"cotas: regra inválida descartada na leitura ({r.Tipo}:{r.Alvo}).");
                continue;
            }
            if (ClassificadorPornografia.EhAlvoProibidoParaCota(r.Tipo, alvoNorm, lista, dominiosPornoExternos))
            {
                log?.Invoke($"cotas: regra proibida descartada após normalização ({r.Tipo}:{alvoNorm}).");
                continue;
            }
            var regraNorm = new RegraCota(r.Tipo, alvoNorm, r.MinutosDiarios);
            if (!chaves.Add(regraNorm.Chave)) continue;
            var exp = ServicosRelacionados.Expandir(regraNorm.Tipo, regraNorm.Alvo, lista, dominiosPornoExternos);
            if (expansoes.Any(e => e.Sobrepoe(exp))) continue;
            if (regrasValidas.Count >= LimitesCota.MaximoRegras) break;
            expansoes.Add(exp);
            regrasValidas.Add(regraNorm);
        }

        var consumido = new Dictionary<string, int>(StringComparer.Ordinal);
        if (carregado.Dia.ConsumidoSegundos is not null)
        {
            foreach (var (k, v) in carregado.Dia.ConsumidoSegundos)
            {
                if (!string.IsNullOrWhiteSpace(k) && v > 0)
                    consumido[k] = v;
            }
        }

        var ativosValidos = new List<CotaAtiva>();
        var regrasPorChave = regrasValidas.ToDictionary(r => r.Chave, StringComparer.Ordinal);
        var chavesAtivas = new HashSet<string>(StringComparer.Ordinal);
        foreach (var a in carregado.Dia.Ativos ?? [])
        {
            if (a is null || string.IsNullOrWhiteSpace(a.Chave)) continue;
            if (!regrasPorChave.TryGetValue(a.Chave, out var regra)) continue;
            if (consumido.GetValueOrDefault(a.Chave, 0) >= regra.LimiteSegundos) continue;
            if (chavesAtivas.Add(a.Chave)) ativosValidos.Add(a);
        }

        var dia = carregado.Dia with
        {
            ConsumidoSegundos = consumido,
            Ativos = ativosValidos,
        };
        return carregado with { Versao = LimitesCota.VersaoAtual, Regras = regrasValidas, Dia = dia };
    }

    public static ExcecoesCotaAtivas CalcularExcecoes(
        RegistroCotas estado,
        bool bloqueioAtivo,
        bool sessaoCorrompida,
        ListaBloqueio lista,
        IReadOnlySet<string>? dominiosPornoExternos = null)
    {
        if (!bloqueioAtivo || sessaoCorrompida || estado.Dia.Ativos.Count == 0)
            return ExcecoesCotaAtivas.Vazia;

        var dominios = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var processos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var pacotes = new HashSet<string>(StringComparer.Ordinal);
        var regrasPorChave = estado.Regras.ToDictionary(r => r.Chave, StringComparer.Ordinal);

        foreach (var ativo in estado.Dia.Ativos)
        {
            if (!regrasPorChave.TryGetValue(ativo.Chave, out var regra)) continue;
            if (ClassificadorPornografia.EhAlvoProibidoParaCota(regra.Tipo, regra.Alvo, lista, dominiosPornoExternos))
                continue;
            var gasto = estado.Dia.ConsumidoSegundos.GetValueOrDefault(ativo.Chave, 0);
            if (gasto >= regra.LimiteSegundos) continue;

            var exp = ServicosRelacionados.Expandir(regra.Tipo, regra.Alvo, lista, dominiosPornoExternos);
            dominios.UnionWith(exp.Dominios);
            processos.UnionWith(exp.Processos);
            pacotes.UnionWith(exp.Pacotes);
        }

        return dominios.Count == 0 && processos.Count == 0 && pacotes.Count == 0
            ? ExcecoesCotaAtivas.Vazia
            : new ExcecoesCotaAtivas(dominios, processos, pacotes);
    }

    public static ResumoCotas GerarResumo(
        RegistroCotas estado,
        bool bloqueioAtivo,
        bool sessaoCorrompida,
        ListaBloqueio lista)
    {
        var nomesGrupo = lista.Grupos.ToDictionary(g => g.Id, g => g.Nome, StringComparer.OrdinalIgnoreCase);
        var ativas = estado.Dia.Ativos.Select(a => a.Chave).ToHashSet(StringComparer.Ordinal);
        var itens = new List<ResumoItemCota>(estado.Regras.Count);
        foreach (var r in estado.Regras)
        {
            var gasto = Math.Max(0, estado.Dia.ConsumidoSegundos.GetValueOrDefault(r.Chave, 0));
            var restante = Math.Max(0, r.LimiteSegundos - gasto);
            var emUso = bloqueioAtivo && !sessaoCorrompida && restante > 0 && ativas.Contains(r.Chave);
            var nome = r.Tipo == TipoAlvoCota.Grupo && nomesGrupo.TryGetValue(r.Alvo, out var ng) ? ng : r.Alvo;
            itens.Add(new ResumoItemCota(r.Tipo, r.Alvo, r.Chave, nome, r.MinutosDiarios, gasto, restante, emUso, restante == 0));
        }

        return new ResumoCotas(
            estado.Dia.DataLocal,
            estado.Dia.ProximoResetMinimoUtc,
            bloqueioAtivo,
            PodeCriarOuAumentar: !bloqueioAtivo && !sessaoCorrompida,
            itens);
    }
}
