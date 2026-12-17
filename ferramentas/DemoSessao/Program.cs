using System.Reflection;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;

// Demonstração do motor de sessão (W01). Uso: dotnet run --project ferramentas/DemoSessao -- 7
// Nada aqui toca no sistema: os relógios são falsos e o tempo "passa" por comando.
var minutos = args.Length > 0 && double.TryParse(args[0], out var m) ? m : 7;
var mono = new MonotonicoFalso(TimeSpan.FromHours(50));
var sistema = new SistemaFalso { AgoraUtc = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero) };
var rede = new RedeFalsa { Hora = sistema.AgoraUtc };
var relogios = new Relogios(mono, sistema, rede);
var real = sistema.AgoraUtc;
string Hm(TimeSpan t) => $"{(int)t.TotalMinutes:00}:{t.Seconds:00}";

void Passar(double min)
{
    var dt = TimeSpan.FromMinutes(min);
    real += dt; mono.Avancar(dt);
    sistema.AgoraUtc += dt; rede.Hora = real;
}

Console.WriteLine("=== Demonstração do motor de sessão (W01) ===");
Console.WriteLine($"Limites de produção: {Limites.Producao.Minima.TotalMinutes} min a {Limites.Producao.Maxima.TotalHours} h");
Console.WriteLine();
Console.WriteLine("1) Durações recusadas:");
foreach (var d in new[] { 4.0, 721.0 })
{
    var r = Sessao.Iniciar(TimeSpan.FromMinutes(d), relogios, Limites.Producao);
    Console.WriteLine($"   iniciar {d} min -> {(r.Aceita ? "aceita" : "RECUSADA (" + r.Motivo!.Value.ParaTexto() + ")")}");
}
Console.WriteLine();
Console.WriteLine($"2) Iniciar {minutos} min:");
var resultado = Sessao.Iniciar(TimeSpan.FromMinutes(minutos), relogios, Limites.Producao);
if (!resultado.Aceita) { Console.WriteLine($"   recusada: {resultado.Motivo!.Value.ParaTexto()}"); return 1; }
var sessao = resultado.Sessao!;
Console.WriteLine($"   aceita. Termina às {sessao.FimUtc:HH:mm:ss} UTC. Restante {Hm(sessao.TempoRestante)}. Ativa: {sessao.Ativa}");
Console.WriteLine();
Passar(minutos / 2);
Console.WriteLine($"3) Passou {minutos / 2} min -> restante {Hm(sessao.TempoRestante)}");
sistema.AgoraUtc += TimeSpan.FromHours(3);
Console.WriteLine($"4) Relógio do sistema ADIANTADO em 3 h -> restante continua {Hm(sessao.TempoRestante)} (ativa: {sessao.Ativa})");
sistema.AgoraUtc -= TimeSpan.FromHours(6);
Console.WriteLine($"   Relógio ATRASADO em 3 h           -> restante continua {Hm(sessao.TempoRestante)} (ativa: {sessao.Ativa})");
sistema.AgoraUtc += TimeSpan.FromHours(3);
Console.WriteLine();

Console.WriteLine("5) Tentativa de parar a sessão:");
var nomes = typeof(Sessao).GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
    .Where(x => x.MemberType is MemberTypes.Method or MemberTypes.Property)
    .Select(x => x.Name).Where(n => !n.StartsWith("get_") && n != "ToString").Distinct().OrderBy(n => n).ToList();
Console.WriteLine($"   operações públicas de Sessao: {string.Join(", ", nomes)}");
foreach (var tentativa in new[] { "Parar", "Cancelar", "Encerrar" })
{
    var achou = typeof(Sessao).GetMethod(tentativa) is not null;
    Console.WriteLine($"   Sessao.{tentativa}() existe? {(achou ? "SIM (ERRO!)" : "não existe")}");
}
Console.WriteLine();

Console.WriteLine("6) Reinício do computador (desligado 1 min, com internet):");
var estado = sessao.GerarEstado();
real += TimeSpan.FromMinutes(1); sistema.AgoraUtc += TimeSpan.FromMinutes(1); rede.Hora = real;
mono = new MonotonicoFalso(TimeSpan.FromSeconds(2));
relogios = new Relogios(mono, sistema, rede);
sessao = Sessao.Restaurar(estado, relogios);
Console.WriteLine($"   ao ligar: restante {Hm(sessao.TempoRestante)} (o tempo desligado conta). Ativa: {sessao.Ativa}");
Console.WriteLine();

Console.WriteLine("6b) Reinício SEM internet e com o relógio do sistema adiantado em 5 h (tentativa de burlar):");
estado = sessao.GerarEstado();
real += TimeSpan.FromMinutes(0.5); sistema.AgoraUtc += TimeSpan.FromMinutes(0.5) + TimeSpan.FromHours(5); rede.Hora = null;
mono = new MonotonicoFalso(TimeSpan.FromSeconds(2));
relogios = new Relogios(mono, sistema, rede);
sessao = Sessao.Restaurar(estado, relogios);
Console.WriteLine($"   ao ligar: restante {Hm(sessao.TempoRestante)}, ativa: {sessao.Ativa}, provisória: {sessao.Provisoria} (relógio do sistema ignorado)");
rede.Hora = real; sessao.Ressincronizar(relogios);
Console.WriteLine($"   a internet volta -> ressincroniza: restante {Hm(sessao.TempoRestante)}, provisória: {sessao.Provisoria}");
sistema.AgoraUtc = real;
Console.WriteLine();

var falta = sessao.TempoRestante.TotalMinutes;
real += TimeSpan.FromMinutes(falta); mono.Avancar(TimeSpan.FromMinutes(falta));
Console.WriteLine($"7) Passou o resto do tempo -> restante {Hm(sessao.TempoRestante)}. Ativa: {sessao.Ativa} (terminou sozinha, sem ninguém pedir)");
return 0;
