using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using Foco.Nucleo;
using Microsoft.Win32;

const string id = "akdooheklcliioabjgaccpmgnifhmigk";
const string origem = $"chrome-extension://{id}/";
if (ConfigServico.Atual.EhDev) return 2;

if (args is ["--registrar" or "--retirar" or "--conferir" or "--validar", "chrome" or "edge", ..]
    && (args.Length == 2 || args is [_, _, "--silencioso"]))
{
    var (codigo, texto) = await GerenciarAsync(args[0], args[1]);
    var titulo = "Foco pessoal • " + (args[1] == "chrome" ? "Google Chrome" : "Microsoft Edge");
    // No menu Iniciar, a ponte ganha uma janela de console própria. Na CLI,
    // nos testes e no instalador, nunca aguardar uma resposta a uma caixa.
    if (args.Length == 2 && args[0] is "--registrar" or "--retirar" &&
        Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" && Environment.UserInteractive &&
        !Console.IsOutputRedirected && !Console.IsInputRedirected && GetConsoleProcessList(new uint[2], 2) == 1)
    {
        FreeConsole();
        MessageBoxW(IntPtr.Zero, texto, titulo, codigo == 0 ? 0x40u : 0x30u);
    }
    else (codigo == 0 ? Console.Out : Console.Error).WriteLine($"{titulo}: {texto}");
    return codigo;
}

// No Windows o Chromium pode acrescentar o identificador da janela pai.
const string janela = "--parent-window=";
if (args.Length is < 1 or > 2 || args[0] != origem ||
    (args.Length == 2 && (!args[1].StartsWith(janela, StringComparison.Ordinal) ||
    !ulong.TryParse(args[1].AsSpan(janela.Length), NumberStyles.None, CultureInfo.InvariantCulture, out _)))) return 2;
using var entrada = Console.OpenStandardInput();
using var saida = Console.OpenStandardOutput();
var tamanho = new byte[4];
var pedido = new byte[15];
string? navegador = null;
var cliente = ClienteServico.Para(ConfigServico.Producao);
try
{
    while (true)
    {
        if (await entrada.ReadAsync(tamanho.AsMemory(0, 1)) == 0) return 0;
        await entrada.ReadExactlyAsync(tamanho.AsMemory(1));
        var n = BitConverter.ToInt32(tamanho);
        if (n is not (13 or 15)) return 2;
        await entrada.ReadExactlyAsync(pedido.AsMemory(0, n));
        var alvo = pedido.AsSpan(0, n) switch
        {
            var p when p.SequenceEqual("\"estado:chrome\""u8) => "chrome",
            var p when p.SequenceEqual("\"estado:edge\""u8) => "edge",
            _ => null
        };
        if (alvo == null || (navegador != null && navegador != alvo)) return 2;
        // Uma retirada vale também para um canal já aberto. O Edge pode
        // procurar hosts no cadastro do Chrome: conferir o vínculo exato.
        if (navegador == null && !ManifestosValidos(alvo)) return 2;
        navegador = alvo;
        using (var raiz = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
            if (Cadastro(raiz, navegador) != 0) return 2;
        var s = await cliente.EstadoExtensaoAsync(navegador);
        string[] dominios = s.Ativa ? (await cliente.LerListaAsync()).ItensAtivos()
            .Where(i => i.Tipo == TipoItem.Dominio).Select(i => i.Valor).ToArray() : [];
        // A extensão conta a partir do envio, incluindo a latência das duas leituras.
        var restanteMs = s.Ativa ? Math.Max(0, checked((long)(s.RestanteSegundos * 1000))) : 0;
        var resposta = JsonSerializer.SerializeToUtf8Bytes(new { restanteMs, dominios });
        if (resposta.Length > 1024 * 1024) return 2;
        await saida.WriteAsync(BitConverter.GetBytes(resposta.Length));
        await saida.WriteAsync(resposta);
        await saida.FlushAsync();
    }
}
catch (EndOfStreamException) { return 2; }
catch (Exception e) when (e is not OutOfMemoryException) { return 1; }

static string Nome(string alvo) => "foco.local." + alvo;
static string Arquivo(string alvo) => Path.Combine(AppContext.BaseDirectory, Nome(alvo) + ".json");
static string Caminho(string alvo) => @"Software\" + (alvo == "edge" ? @"Microsoft\Edge" : @"Google\Chrome")
    + @"\NativeMessagingHosts\" + Nome(alvo);

static bool ManifestosValidos(string alvo)
{
    using var json = JsonDocument.Parse(File.ReadAllBytes(Arquivo(alvo)));
    var m = json.RootElement;
    using var extensao = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "extensao", "manifest.json")));
    var e = extensao.RootElement;
    var hash = SHA256.HashData(Convert.FromBase64String(e.GetProperty("key").GetString()!));
    var identidade = new string(Convert.ToHexString(hash.AsSpan(0, 16))
        .Select(c => (char)('a' + Convert.ToInt32(c.ToString(), 16))).ToArray());
    return identidade == id && e.GetProperty("manifest_version").GetInt32() == 3 &&
        e.GetProperty("background").GetProperty("service_worker").GetString() == "chromium.js" &&
        m.EnumerateObject().Count() == 5 && m.GetProperty("name").GetString() == Nome(alvo) &&
        m.GetProperty("description").GetString() == "Foco pessoal" && m.GetProperty("type").GetString() == "stdio" &&
        m.GetProperty("path").GetString() == "Foco.PonteLocal.exe" &&
        m.GetProperty("allowed_origins").GetArrayLength() == 1 && m.GetProperty("allowed_origins")[0].GetString() == origem;
}

// 0: exatamente o nosso valor REG_SZ; 1: ausente; 2: preservar o cadastro.
static int Cadastro(RegistryKey raiz, string alvo)
{
    using var chave = raiz.OpenSubKey(Caminho(alvo));
    if (chave == null) return 1;
    return chave.SubKeyCount == 0 && chave.ValueCount == 1 &&
        chave.GetValue("", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is string arquivo &&
        chave.GetValueKind("") == RegistryValueKind.String &&
        string.Equals(arquivo, Arquivo(alvo), StringComparison.OrdinalIgnoreCase) ? 0 : 2;
}

static async Task<string?> VerificarRetiradaBloqueadaAsync()
{
    try
    {
        var s = await ClienteServico.Para(ConfigServico.Producao).StatusAsync();
        if (s.Ativa || s.SoAgenda || s.Corrompida)
            return "Não é possível desconectar a ponte durante uma sessão ou horário ativo. Aguarde o término do bloqueio.";
        return null;
    }
    catch (ServicoIndisponivelException)
    {
        return ServicoWindows.PidDoServico(ConfigServico.Producao.NomeServico) is not null
            ? "Não é possível desconectar a ponte enquanto o serviço estiver indisponível durante a execução. Aguarde a normalização ou o término do bloqueio."
            : null;
    }
}

static async Task<(int, string)> GerenciarAsync(string acao, string alvo)
{
    const string conflito = "Já existe um cadastro diferente ou com dados adicionais. O Foco preservou esse cadastro. Confira a instalação antes de tentar novamente.";
    try
    {
        if (acao is "--registrar" or "--validar" && !ManifestosValidos(alvo))
            return (2, "A identidade da extensão ou da ponte diverge do pacote. Confira a instalação.");
        if (acao == "--validar") return (0, "Manifestos conferidos.");
        if (acao == "--retirar")
        {
            var motivo = await VerificarRetiradaBloqueadaAsync();
            if (motivo is not null) return (5, motivo);
        }
        using var raiz = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64);
        var atual = Cadastro(raiz, alvo);
        if (atual == 2) return (2, conflito);
        if (acao == "--conferir")
            return atual == 1 ? (1, "Ponte não registrada.") : (0, "Ponte registrada. Confira a conexão no ícone da extensão.");
        if (acao == "--retirar")
        {
            if (atual == 0) raiz.DeleteSubKey(Caminho(alvo));
            if (Cadastro(raiz, alvo) != 1) return (2, "Não foi possível confirmar a retirada. Confira o cadastro.");
            return (0, $"Ponte desvinculada desta conta. Em {alvo}://extensions, remova “Foco pessoal” de cada perfil. A sessão do Foco segue até o fim previsto.");
        }
        if (atual == 1)
        {
            using var nova = raiz.CreateSubKey(Caminho(alvo));
            if (nova.ValueCount != 0 || nova.SubKeyCount != 0) return (2, conflito);
            nova.SetValue("", Arquivo(alvo), RegistryValueKind.String);
        }
        if (Cadastro(raiz, alvo) != 0) return (2, "Não foi possível confirmar o registro. Confira a instalação.");
        return (0, $"Ponte registrada para esta conta. Em cada perfil:\n\n1. Abra {alvo}://extensions e ative o modo de desenvolvedor do navegador.\n" +
            "2. Escolha “Carregar sem compactação” e selecione a pasta:\n" + Path.Combine(AppContext.BaseDirectory, "extensao") +
            $"\n\n3. Confira “Foco pessoal” e o ID {id}.\n4. Abra o ícone da extensão e confira a conexão com o serviço.");
    }
    catch (Exception e) when (e is not OutOfMemoryException)
    {
        return (2, $"Operação inconclusiva ({e.GetType().Name}). Confira os arquivos e as permissões desta conta. Preserve a pasta do Foco.");
    }
}

[DllImport("kernel32.dll")]
static extern uint GetConsoleProcessList([Out] uint[] processos, uint capacidade);
[DllImport("kernel32.dll")]
static extern bool FreeConsole();
[DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
static extern int MessageBoxW(IntPtr janelaPai, string texto, string titulo, uint tipo);
