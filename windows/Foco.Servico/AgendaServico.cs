using Foco.Nucleo;

namespace Foco.Servico;

// Chamado sob a mesma trava de sessão e lista. Nunca aceita hora ou prazo do pipe.
internal sealed class AgendaServico(string pasta, Relogios rel, Action<string> log, Func<bool>? haResiduos = null)
{
    readonly RepositorioAgenda repo = new(Path.Combine(pasta, "agenda.json"));
    RegistroAgenda? registro;
    TimeSpan ancora;
    DateTimeOffset ultimaGravacao;
    public bool GravacaoPendente { get; private set; }
    public bool AgendaLegadaEmQuarentena { get; private set; }

    DateTimeOffset? Rede()
    {
#if DEV
        var arquivo=Path.Combine(pasta,"hora-agenda-dev.txt");
        if(File.Exists(arquivo)) return DateTimeOffset.Parse(File.ReadAllText(arquivo),System.Globalization.CultureInfo.InvariantCulture);
#endif
        return rel.Rede.ObterHoraUtc();
    }

    void Gravar(RegistroAgenda novo)
    {
        if (rel.Monotonico is RelogioMonotonicoReal) novo = novo with { Marca = MarcaDeTempo.Capturar() };
        MotorServico.ComRetentativa("gravar agenda", () => { repo.Salvar(novo); return true; }, log);
        GravacaoPendente = false;
        registro = novo;
        ultimaGravacao = novo.UltimaHora;
    }

    public RegistroAgenda Ler(bool ciclo = false)
    {
        var mono = rel.Monotonico.Agora;
        var rede = Rede();
        if (registro is null)
        {
            ancora = mono;
            try { registro = repo.Carregar(); }
            catch (PendenciaInvalidaException e)
            {
                // Copiar antes da troca atômica mantém o original se a recuperação falhar.
                var caminho = Path.Combine(pasta, "agenda.json");
                File.Copy(caminho, caminho + ".corrompida", true);
                registro = e.Vigente;
                if (registro.UltimaHora.Year is 1 or 9999)
                    registro = registro with { UltimaHora = rede ?? rel.Sistema.AgoraUtc, Marca = null };
                GravacaoPendente = true;
                log("Pendência inválida preservada em agenda.json.corrompida. Mantidos os horários em vigor.");
            }
            catch (AgendaInseguraException)
            {
                var caminho = Path.Combine(pasta, "agenda.json");
                if (File.Exists(caminho))
                    File.Move(caminho, caminho + ".corrompida", overwrite: true);
                AgendaLegadaEmQuarentena = true;
                log("Agenda legada sem janela mínima de 30 min livres a cada 24 h foi colocada em quarentena em agenda.json.corrompida para evitar travamento permanente.");
            }
            catch (System.Text.Json.JsonException)
            {
                var caminho = Path.Combine(pasta, "agenda.json");
                if (haResiduos?.Invoke() != false) throw new IOException("agenda ilegível com recuperação pendente");
                File.Move(caminho, caminho + ".corrompida", false);
                log("agenda.json inválida, preservada em agenda.json.corrompida. Sem horários recuperáveis.");
            }
            registro ??= new(new([]), rede ?? rel.Sistema.AgoraUtc, false);
            if (rel.Monotonico is RelogioMonotonicoReal && registro.Marca?.Decorrido(MarcaDeTempo.Capturar()) is { } decorrido)
                ancora -= decorrido;
            ultimaGravacao = registro.UltimaHora;
        }
        var estimada = registro.UltimaHora + (mono - ancora);
        var agora = rede ?? estimada;
        var a = registro.Agenda;
        // Uma solicitação feita sem hora confiável nunca ganha horas na reconexão.
        var reancorar = rede != null && a.ValeEm != null &&
            (registro.PrazoSemRede || agora < registro.UltimaHora);
        if (reancorar) a = a with { ValeEm = agora + (a.ValeEm - estimada) };
        var vigente = a.Avancar(agora);
        var novo = new RegistroAgenda(vigente, agora, registro.PrazoSemRede && rede == null && vigente.Pendente != null);
        // Avaliar o prazo mesmo quando o checkpoint falhar. Alterar continua
        // exigindo gravação síncrona antes de publicar uma edição do usuário.
        var vencida = GravacaoPendente ||
            vigente.Horarios.Length > 0 && (agora - ultimaGravacao).Duration() >= TimeSpan.FromMinutes(1);
        registro = novo;
        if (reancorar || vigente != a || ciclo && vencida)
        {
            try { Gravar(novo); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                GravacaoPendente = true;
                log($"Gravação da agenda pendente ({e.GetType().Name}, código {e.HResult:X8}). Nova tentativa no próximo ciclo.");
            }
        }
        ancora = mono;
        return novo;
    }

    public string? Alterar(Horario[]? horarios)
    {
        var r = Ler();
        var (agenda, erro) = horarios is null ? (r.Agenda.Cancelar(), null)
            : r.Agenda.Salvar(horarios, r.UltimaHora, TimeZoneInfo.Local);
        if (erro != null) return erro;
        var semRede = agenda.ValeEm != null && (agenda.ValeEm == r.Agenda.ValeEm ? r.PrazoSemRede : Rede() == null);
        Gravar(new(agenda, r.UltimaHora, semRede));
        log($"Agenda salva: {agenda.Horarios.Length} horários. Prazo: {agenda.ValeEm:u}.");
        return null;
    }
}
