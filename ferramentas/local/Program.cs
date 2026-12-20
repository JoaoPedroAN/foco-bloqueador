using System.Diagnostics;
using System.Text.Json;
using Foco.Nucleo;
using Microsoft.Win32;

const string origem = "chrome-extension://akdooheklcliioabjgaccpmgnifhmigk/";
const string nome = "foco.local";
var arquivo = Path.Combine(AppContext.BaseDirectory, nome + ".json");
if (args is ["--registrar" or "--retirar" or "--conferir", "chrome" or "edge"])
{
    var navegador = args[1] == "chrome" ? @"Google\Chrome" : @"Microsoft\Edge";
    var caminho = $@"Software\{navegador}\NativeMessagingHosts\{nome}";
    try
    {
        using var raiz = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        using var chave = raiz.OpenSubKey(caminho, writable: args[0] == "--retirar");
        if (chave != null && (chave.GetValue("") as string != arquivo ||
            chave.SubKeyCount != 0 || chave.ValueCount != 1))
        {
            Console.Error.WriteLine("Registro de outra instalação. Nenhuma alteração.");
            return 2;
        }
        if (args[0] == "--retirar")
        {
            if (chave != null) raiz.DeleteSubKey(caminho);
            Console.WriteLine("Ponte local desvinculada deste navegador.");
            return 0;
        }
        using var json = JsonDocument.Parse(File.ReadAllBytes(arquivo));
        var m = json.RootElement;
        if (m.GetProperty("name").GetString() != nome ||
            m.GetProperty("path").GetString() != "Foco.PonteLocal.exe" ||
            m.GetProperty("allowed_origins").GetArrayLength() != 1 ||
            m.GetProperty("allowed_origins")[0].GetString() != origem) return 2;
        if (args[0] == "--conferir")
        {
            Console.WriteLine(chave == null ? "Ponte não registrada." : "Registro confirmado. Confira a conexão no navegador.");
            return chave == null ? 1 : 0;
        }
        if (chave == null)
        {
            using var nova = raiz.CreateSubKey(caminho);
            if (nova.ValueCount != 0 || nova.SubKeyCount != 0) return 2;
            nova.SetValue("", arquivo);
        }
        Console.WriteLine("Ponte de leitura registrada. Carregue a pasta extensao no navegador.");
        return 0;
    }
    catch (Exception e)
    {
        Console.Error.WriteLine($"Operação inconclusiva ({e.GetType().Name}).");
        return 2;
    }
}
if (args.Length == 0 || args[0] != origem || ConfigServico.Atual.EhDev) return 2;
var cliente = ClienteServico.Para(ConfigServico.Producao);
using var entrada = Console.OpenStandardInput();
using var saida = Console.OpenStandardOutput();
var tamanho = new byte[4];
var pedido = new byte[8];
try
{
    while (true)
    {
        await entrada.ReadExactlyAsync(tamanho);
        if (BitConverter.ToInt32(tamanho) != pedido.Length) return 2;
        await entrada.ReadExactlyAsync(pedido);
        if (!pedido.AsSpan().SequenceEqual("\"estado\""u8)) return 2;
        var tempo = Stopwatch.StartNew();
        var s = await cliente.StatusAsync();
        string[] dominios = s.Ativa ? (await cliente.LerListaAsync()).ItensAtivos()
            .Where(i => i.Tipo == TipoItem.Dominio).Select(i => i.Valor).ToArray() : [];
        var restanteMs = s.Ativa ? Math.Max(0, (long)(s.RestanteSegundos * 1000) - tempo.ElapsedMilliseconds) : 0;
        var resposta = JsonSerializer.SerializeToUtf8Bytes(new { restanteMs, dominios });
        if (resposta.Length > 1024 * 1024) return 2;
        await saida.WriteAsync(BitConverter.GetBytes(resposta.Length));
        await saida.WriteAsync(resposta);
        await saida.FlushAsync();
    }
}
catch (EndOfStreamException) { return 0; }
catch (Exception e) when (e is IOException or ServicoIndisponivelException or JsonException) { return 1; }
