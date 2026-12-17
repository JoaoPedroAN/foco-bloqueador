using System.Reflection;
using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;

namespace Foco.Nucleo.Testes;

public class SessaoCasosCompartilhadosTestes
{
    public static IEnumerable<object[]> Casos() => CasosSessao.Nomes();

    [Theory]
    [MemberData(nameof(Casos))]
    public void SessaoCasosCompartilhados(string nome) => CasosSessao.Executar(nome);

    [Fact]
    public void Especificacao_TemPeloMenos12Casos() => Assert.True(CasosSessao.Quantidade >= 12);
}

public class SessaoRegrasTestes
{
    private static (Relogios r, MonotonicoFalso m, SistemaFalso s, RedeFalsa n) Novos()
    {
        var m = new MonotonicoFalso(TimeSpan.FromHours(1));
        var s = new SistemaFalso { AgoraUtc = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero) };
        var n = new RedeFalsa { Hora = s.AgoraUtc };
        return (new Relogios(m, s, n), m, s, n);
    }

    // R2: não existe operação de parar.
    [Fact]
    public void Sessao_NaoTemMetodoParar()
    {
        var proibidos = new[] { "Parar", "Cancelar", "Encerrar", "Interromper", "Finalizar", "Stop", "Abortar", "Pausar", "Desativar" };
        var metodos = typeof(Sessao).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(m => m.Name)
            .Concat(typeof(Sessao).GetProperties().Select(p => p.Name));
        var achados = metodos.Where(n => proibidos.Any(p => n.StartsWith(p, StringComparison.OrdinalIgnoreCase))).ToList();
        Assert.Empty(achados);
        Assert.NotEmpty(typeof(Sessao).GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)); // a reflexão enxerga a classe
    }

    [Fact]
    public void Limites_Producao_5MinA12h()
    {
        Assert.Equal(TimeSpan.FromMinutes(5), Limites.Producao.Minima);
        Assert.Equal(TimeSpan.FromHours(12), Limites.Producao.Maxima);
    }

    [Fact]
    public void Limites_Dev_1MinA5Min()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), Limites.Dev.Minima);
        Assert.Equal(TimeSpan.FromMinutes(5), Limites.Dev.Maxima);
    }

    // Seção 3.3 + revisão W01 r1 (correção 2): o build é DEV se, e somente se, FOCO_ESPERA_DEV=true.
    // O passo DEV do workflow define a variável e compila com -p:Dev=true; se a propriedade não chegasse
    // ao Foco.Nucleo, este teste ficaria vermelho.
    [Fact]
    public void Limites_BuildDev_ProvaMaximoDe5Min()
    {
        var esperaDev = Environment.GetEnvironmentVariable("FOCO_ESPERA_DEV") == "true";
        Assert.Equal(esperaDev, Limites.EhBuildDev);
        Assert.Equal(esperaDev ? TimeSpan.FromMinutes(5) : TimeSpan.FromHours(12), Limites.Atual.Maxima);
        Assert.Equal(esperaDev ? TimeSpan.FromMinutes(1) : TimeSpan.FromMinutes(5), Limites.Atual.Minima);
    }

    [Fact]
    public void Estado_GerarEstado_NaoDependeDoRelogioDoSistema()
    {
        var (r, m, s, _) = Novos();
        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(60), r, Limites.Producao).Sessao!;
        m.Avancar(TimeSpan.FromMinutes(10));
        s.AgoraUtc += TimeSpan.FromDays(365); // relógio do sistema adiantado um ano
        var estado = sessao.GerarEstado();
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 10, 10, 0, TimeSpan.Zero), estado.UltimoHorarioUtc);
        Assert.Equal(new DateTimeOffset(2026, 12, 20, 11, 0, 0, TimeSpan.Zero), estado.FimUtc);
    }

    [Fact]
    public void Estado_FazIdaEVoltaEmJson()
    {
        var (r, _, _, _) = Novos();
        var estado = Sessao.Iniciar(TimeSpan.FromMinutes(45), r, Limites.Producao).Sessao!.GerarEstado();
        var volta = JsonSerializer.Deserialize<EstadoSessao>(JsonSerializer.Serialize(estado));
        Assert.Equal(estado, volta);
    }

    [Fact]
    public void Restaurar_NuncaDevolveMaisQueADuracaoTotal()
    {
        // Rede com hora ANTES do início (rede/relógio absurdo): restante é limitado à duração total.
        var (r, _, _, n) = Novos();
        var estado = Sessao.Iniciar(TimeSpan.FromMinutes(30), r, Limites.Producao).Sessao!.GerarEstado();
        n.Hora = estado.InicioUtc - TimeSpan.FromHours(5);
        var restaurada = Sessao.Restaurar(estado, new Relogios(new MonotonicoFalso(TimeSpan.Zero), new SistemaFalso(), n));
        Assert.Equal(TimeSpan.FromMinutes(30), restaurada.TempoRestante);
    }

    [Fact]
    public void RelogiosReais_Funcionam()
    {
        var mono = new RelogioMonotonicoReal();
        var a = mono.Agora;
        Thread.Sleep(20);
        Assert.True(mono.Agora > a);
        Assert.True(Math.Abs((new RelogioSistemaReal().AgoraUtc - DateTimeOffset.UtcNow).TotalSeconds) < 5);
    }
}
