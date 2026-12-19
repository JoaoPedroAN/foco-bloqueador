using System.Diagnostics;
using System.Text.Json;
using Foco.Nucleo;

// Piloto exclusivo dos navegadores descartáveis. Não aceita comandos do serviço nem URLs.
if (!(args.Contains("piloto@foco.invalid") || args.Contains("chrome-extension://kafpffbpnmjobbnnipbedpnacjomgeai/")) ||
    Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 1;

var cliente = ClienteServico.Para(ConfigServico.Atual);
using var entrada = Console.OpenStandardInput();
using var saida = Console.OpenStandardOutput();
var tamanho = new byte[4];
var consulta = JsonSerializer.SerializeToUtf8Bytes("estado");
var pedido = new byte[consulta.Length];
try
{
    while (true)
    {
        await entrada.ReadExactlyAsync(tamanho);
        if (BitConverter.ToInt32(tamanho) != pedido.Length) return 2;
        await entrada.ReadExactlyAsync(pedido);
        if (!pedido.SequenceEqual(consulta)) return 3;

        var tempo = Stopwatch.StartNew();
        var estado = await cliente.StatusAsync();
        string[] dominios = estado.Ativa
            ? (await cliente.LerListaAsync()).ItensAtivos()
                .Where(i => i.Tipo == TipoItem.Dominio).Select(i => i.Valor).ToArray()
            : [];
        var restanteMs = estado.Ativa
            ? Math.Max(0, (long)(estado.RestanteSegundos * 1000) - tempo.ElapsedMilliseconds) : 0;
        var dados = JsonSerializer.SerializeToUtf8Bytes(new { restanteMs, dominios });
        if (dados.Length > 1024 * 1024) return 1;
        await saida.WriteAsync(BitConverter.GetBytes(dados.Length));
        await saida.WriteAsync(dados);
        await saida.FlushAsync();
    }
}
catch (EndOfStreamException) { return 0; }
catch (Exception e) when (e is IOException or ServicoIndisponivelException or JsonException)
{
    // A extensão detecta o fechamento do canal e tenta reconectar.
    return e is ServicoIndisponivelException ? 4 : 5;
}
