using System.Text;
using System.Text.RegularExpressions;
using Foco.Nucleo;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

public class MontadorHostsTestes
{
    private static readonly MontadorHosts Montador = new(MarcadoresHosts.Producao);
    private static readonly string[] Dominios = ["instagram.com", "youtube.com", "t.me", "bloqueio-teste.foco.local"];

    private const string PadraoWindows =
        "# Copyright (c) 1993-2009 Microsoft Corp.\r\n#\r\n# This is a sample HOSTS file used by Microsoft TCP/IP for Windows.\r\n#\r\n" +
        "#\t127.0.0.1       localhost\r\n#\t::1             localhost\r\n";

    public static IEnumerable<object[]> Originais() => new[]
    {
        PadraoWindows,
        PadraoWindows.Replace("\r\n", "\n"),                                       // só LF
        "127.0.0.1 a\r\n127.0.0.1 b\n127.0.0.1 c\r\n127.0.0.1 d\n",               // CRLF e LF misturados
        "127.0.0.1 a\n127.0.0.1 b\r\n127.0.0.1 c",                                 // mistura e sem quebra no fim
        "127.0.0.1 sem-quebra-no-fim",
        "",                                                                         // vazio
        "\r\n\r\n\r\n",                                                             // só linhas em branco
        "# só comentário",
        "\uFEFF# com BOM\r\n127.0.0.1 x\r\n",                                       // BOM UTF-8
        "# acentuação: não é ASCII — ç ã é\r\n127.0.0.1 x\r\n",
        "127.0.0.1\tcom-tab\t# comentário\r\n",
        "127.0.0.1 x\r\n\r\n\r\n",                                                  // linhas em branco no fim
        "10.0.0.5 foco-bloqueador.exemplo # a palavra FOCO fora de marcador\r\n",
        "# FOCO-INICIO-NAO-EH-MARCADOR\r\n127.0.0.1 x\r\n",
    }.Select(s => new object[] { s });

    // PROVA do objetivo da W03 (parte pura): aplicar e remover devolve o original, byte a byte.
    [Theory, MemberData(nameof(Originais))]
    public void MontadorHosts_AplicarERemover_RestauraOriginalByteAByte(string original)
    {
        var aplicado = Montador.Aplicar(original, Dominios);
        Assert.True(Montador.TemBloco(aplicado));
        Assert.StartsWith(original, aplicado, StringComparison.Ordinal); // nada do usuário foi mexido: o bloco só se acrescenta
        Assert.Equal(original, Montador.Remover(aplicado));
        Assert.Equal(Latin1Bytes(original), Latin1Bytes(Montador.Remover(aplicado)));
    }

    [Fact]
    public void MontadorHosts_AplicarERemover_RestauraArquivosAleatorios()
    {
        var rnd = new Random(20261216);
        string[] eols = ["\r\n", "\n"];
        for (var i = 0; i < 300; i++)
        {
            var sb = new StringBuilder();
            var n = rnd.Next(0, 12);
            for (var l = 0; l < n; l++)
            {
                sb.Append(rnd.Next(4) switch { 0 => "# comentário " + rnd.Next(), 1 => "127.0.0.1 host" + rnd.Next(100), 2 => "", _ => "10.0.0." + rnd.Next(255) + "\tsite" + rnd.Next(50) + ".com # x" });
                if (l < n - 1 || rnd.Next(2) == 0) sb.Append(eols[rnd.Next(2)]);
            }
            var original = sb.ToString();
            var lista = Dominios.Take(rnd.Next(1, Dominios.Length + 1));
            var aplicado = Montador.Aplicar(original, lista);
            Assert.Equal(original, Montador.Remover(aplicado));
            Assert.Equal(aplicado, Montador.Aplicar(aplicado, lista)); // idempotente
        }
    }

    [Theory, MemberData(nameof(Originais))]
    public void MontadorHosts_AplicarDuasVezes_EhIdempotente(string original)
    {
        var uma = Montador.Aplicar(original, Dominios);
        Assert.Equal(uma, Montador.Aplicar(uma, Dominios));
        Assert.Equal(1, Regex.Matches(uma, "# FOCO-INICIO").Count(m => true) - Regex.Matches(uma, "# FOCO-INICIO-NAO-EH-MARCADOR").Count);
    }

    [Fact]
    public void MontadorHosts_AplicarComOutraLista_SubstituiOBloco()
    {
        var a = Montador.Aplicar(PadraoWindows, ["instagram.com"]);
        var b = Montador.Aplicar(a, ["youtube.com"]);
        Assert.DoesNotContain("instagram.com", b);
        Assert.Contains("0.0.0.0 youtube.com", b);
        Assert.Equal(PadraoWindows, Montador.Remover(b));
    }

    [Fact]
    public void MontadorHosts_Remover_SemBloco_NaoMudaNada()
    {
        foreach (var o in Originais().Select(x => (string)x[0])) Assert.Equal(o, Montador.Remover(o));
        Assert.False(Montador.TemBloco(PadraoWindows));
    }

    [Fact]
    public void MontadorHosts_Bloco_TemOsEnderecosEExpandeSubdominiosComuns()
    {
        var s = Montador.Aplicar("", ["https://www.Instagram.com/", "t.me", "bloqueio-teste.foco.local", "lixo de texto", "instagram.com"]);
        foreach (var linha in new[] { "0.0.0.0 instagram.com", "0.0.0.0 www.instagram.com", "0.0.0.0 m.instagram.com", "0.0.0.0 api.instagram.com",
                                      ":: instagram.com", ":: www.instagram.com", "0.0.0.0 t.me", "0.0.0.0 www.t.me", "0.0.0.0 bloqueio-teste.foco.local" })
            Assert.Contains(linha + "\r\n", s);
        Assert.DoesNotContain("www.bloqueio-teste.foco.local", s); // 3+ rótulos: sem expansão
        Assert.DoesNotContain("lixo", s);
        Assert.Single(Regex.Matches(s, @"^0\.0\.0\.0 instagram\.com\r?$", RegexOptions.Multiline)); // sem repetição
    }

    [Fact]
    public void MontadorHosts_UsaAQuebraDeLinhaDoArquivo()
    {
        Assert.DoesNotContain("\r", Montador.Aplicar("127.0.0.1 a\n127.0.0.1 b\n", Dominios));
        var win = Montador.Aplicar("127.0.0.1 a\r\n", Dominios);
        Assert.Equal(win.Count(c => c == '\n'), win.Count(c => c == '\r')); // todo \n tem \r
    }

    // Bloco órfão (INICIO sem FIM, por queda no meio ou edição manual) e outros defeitos.
    [Fact]
    public void MontadorHosts_BlocoOrfaoSemFim_ERemovido()
    {
        var orfao = "127.0.0.1 meu\r\n# FOCO-INICIO\r\n0.0.0.0 instagram.com\r\n:: instagram.com\r\n";
        Assert.True(Montador.TemBloco(orfao));
        Assert.Equal("127.0.0.1 meu\r\n", Montador.Remover(orfao));
        var refeito = Montador.Aplicar(orfao, ["youtube.com"]);
        Assert.DoesNotContain("instagram.com", refeito);
        Assert.Equal("127.0.0.1 meu\r\n", Montador.Remover(refeito));
    }

    [Fact]
    public void MontadorHosts_OrfaoNaoEngoleLinhasDoUsuarioDepois()
    {
        var orfao = "# FOCO-INICIO\r\n0.0.0.0 instagram.com\r\n127.0.0.1 do-usuario\r\n";
        Assert.Equal("127.0.0.1 do-usuario\r\n", Montador.Remover(orfao));
    }

    [Fact]
    public void MontadorHosts_FimSemInicio_ELinhaSoltaERemovida()
    {
        Assert.Equal("127.0.0.1 a\r\n", Montador.Remover("127.0.0.1 a\r\n# FOCO-FIM\r\n"));
    }

    [Fact]
    public void MontadorHosts_VariosBlocos_SaoTodosRemovidos()
    {
        var um = Montador.Aplicar("127.0.0.1 a\r\n", ["instagram.com"]);
        var dois = um + "# FOCO-INICIO\r\n0.0.0.0 youtube.com\r\n# FOCO-FIM\r\n";
        Assert.Equal("127.0.0.1 a\r\n", Montador.Remover(dois));
    }

    [Fact]
    public void MontadorHosts_LinhasQueOUsuarioAcrescentouDepoisDoBloco_SobrevivemARemocao()
    {
        var ativo = Montador.Aplicar(PadraoWindows, Dominios) + "127.0.0.1 acrescentado-no-meio-da-sessao\r\n";
        Assert.Equal(PadraoWindows + "127.0.0.1 acrescentado-no-meio-da-sessao\r\n", Montador.Remover(ativo));
    }

    [Fact]
    public void MontadorHosts_MarcadoresDevEProducao_NaoSeMisturam()
    {
        var prod = new MontadorHosts(MarcadoresHosts.Producao);
        var dev = new MontadorHosts(MarcadoresHosts.Dev);
        var comAmbos = dev.Aplicar(prod.Aplicar(PadraoWindows, ["instagram.com"]), ["bloqueio-teste.foco.local"]);
        Assert.Contains("# FOCO-DEV-INICIO", comAmbos);
        Assert.Equal(dev.Aplicar(PadraoWindows, ["bloqueio-teste.foco.local"]), prod.Remover(comAmbos));
        Assert.Equal(prod.Aplicar(PadraoWindows, ["instagram.com"]), dev.Remover(comAmbos));
        Assert.Equal(PadraoWindows, dev.Remover(prod.Remover(comAmbos)));
    }

    [Fact]
    public void MontadorHosts_ListaPadrao_GeraBlocoValidoEPequeno()
    {
        var dominios = ListaPadrao.Carregar(dev: false).ItensAtivos().Where(i => i.Tipo == TipoItem.Dominio).Select(i => i.Valor);
        var s = Montador.Aplicar(PadraoWindows, dominios);
        var linhas = s.Split(["\r\n"], StringSplitOptions.None).Skip(PadraoWindows.Split(["\r\n"], StringSplitOptions.None).Length - 1).ToList();
        Assert.True(linhas.Count < 1500, $"bloco com {linhas.Count} linhas");
        Assert.All(linhas.Where(l => l.Length > 0 && !l.StartsWith('#')), l => Assert.Matches(@"^(0\.0\.0\.0|::) [a-z0-9.\-]+$", l));
        Assert.Contains("0.0.0.0 instagram.com\r\n", s);
        Assert.Contains("0.0.0.0 t.me\r\n", s);
        Assert.Equal(PadraoWindows, Montador.Remover(s));
    }

    [Fact]
    public void MontadorHosts_Nulos()
    {
        Assert.Equal("", Montador.Remover(""));
        Assert.True(Montador.TemBloco(Montador.Aplicar("", ["a.com"])));
        Assert.Equal("", Montador.Remover(Montador.Aplicar("", ["a.com"])));
    }

    private static byte[] Latin1Bytes(string s) => Encoding.Latin1.GetBytes(s);
}

public class AplicadorHostsTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-hosts-" + Guid.NewGuid().ToString("N"));
    private string Hosts => Path.Combine(_pasta, "hosts");
    private string Backup => Path.Combine(_pasta, "backup", "hosts.foco-original");
    private int _limpezasDns;
    public AplicadorHostsTestes() => Directory.CreateDirectory(_pasta);
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { /* temporário */ } }

    private AplicadorHosts Novo() => new(Hosts, Backup, new MontadorHosts(MarcadoresHosts.Producao), () => _limpezasDns++);
    private static byte[] Bytes(string s) => Encoding.Latin1.GetBytes(s);
    private static string Hash(string caminho) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(caminho)));

    [Theory]
    [InlineData("incluir")]
    [InlineData("remover")]
    [InlineData("atualizar")]
    [InlineData("divergente")]
    public void R4_Diario(string fase)
    {
        var montador = new MontadorHosts(MarcadoresHosts.Producao);
        var original = "# café";
        var antes = fase == "incluir" ? original : montador.Aplicar(original, ["um.example"]) + "# terceiro\r\n";
        var depois = fase == "remover" ? montador.Remover(antes) : montador.Aplicar(antes, ["dois.example"]);
        Directory.CreateDirectory(Path.GetDirectoryName(Backup)!);
        for (var corte = 0; corte <= depois.Length; corte++)
        {
            var parcial = depois[..corte] + antes[Math.Min(corte, antes.Length)..];
            if (fase == "divergente") parcial = "# alteração externa";
            File.WriteAllBytes(Hosts, Bytes(parcial));
            var diario = Backup + ".operacao";
            File.WriteAllText(diario, System.Text.Json.JsonSerializer.Serialize(new { Antes = Bytes(antes), Depois = Bytes(depois) }));
            if (fase == "divergente")
            {
                Assert.Throws<IOException>(() => Novo().Remover());
                Assert.Equal(Bytes(parcial), File.ReadAllBytes(Hosts));
                Assert.True(File.Exists(diario));
                return;
            }
            Novo().Remover();
            Assert.Equal(Bytes(montador.Remover(antes)), File.ReadAllBytes(Hosts));
            Assert.False(File.Exists(diario));
        }
    }

    [Fact]
    public void AplicadorHosts_IdentidadeDoArquivoPermanece()
    {
        var original = Bytes("# original\r\n127.0.0.1 local");
        File.WriteAllBytes(Hosts, original);
        using var leitor = new FileStream(Hosts, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        var aplicador = Novo();
        Assert.True(aplicador.Aplicar(["um.example"]).Alterou);
        Assert.True(leitor.Length > original.Length);
        Assert.True(aplicador.Aplicar(["dois.example"]).Alterou);
        File.AppendAllText(Hosts, "# terceiro\r\n");
        Assert.True(aplicador.Remover().Alterou);
        Assert.Equal(File.ReadAllBytes(Hosts).Length, leitor.Length);
        Assert.Contains("# terceiro", File.ReadAllText(Hosts));
        Assert.DoesNotContain("FOCO-", File.ReadAllText(Hosts));
    }

    [Fact]
    public void AplicadorHosts_IdentidadeRecusaEdicaoConcorrente()
    {
        File.WriteAllText(Hosts, "# original\n");
        IEnumerable<string> DuranteMontagem()
        {
            File.AppendAllText(Hosts, "# terceiro\n");
            yield return "um.example";
        }
        var aplicador = Novo();
        Assert.Throws<IOException>(() => aplicador.Aplicar(DuranteMontagem()));
        Assert.Equal("# original\n# terceiro\n", File.ReadAllText(Hosts));
        aplicador.Aplicar(["um.example"]);
        aplicador.Remover();
        Assert.Equal("# original\n# terceiro\n", File.ReadAllText(Hosts));
    }

    [Fact]
    public void AplicadorHosts_AplicarERemover_RestauraByteAByteEFazBackup()
    {
        var original = "\uFEFF# acentuação ç\r\n127.0.0.1 a\n127.0.0.1 b";
        File.WriteAllBytes(Hosts, Bytes(original));
        var hashAntes = Hash(Hosts);
        var a = Novo();

        Assert.True(a.Aplicar(["instagram.com", "youtube.com"]).Alterou);
        Assert.True(a.EstaAplicado());
        Assert.Contains("0.0.0.0 instagram.com", Encoding.Latin1.GetString(File.ReadAllBytes(Hosts)));
        Assert.Equal(hashAntes, Hash(Backup));            // backup = original intacto
        Assert.Equal(1, _limpezasDns);                      // limpou o cache de DNS

        Assert.True(a.Remover().Alterou);
        Assert.Equal(hashAntes, Hash(Hosts));               // idêntico, byte a byte
        Assert.False(a.EstaAplicado());
        Assert.Equal(2, _limpezasDns);
    }

    [Fact]
    public void AplicadorHosts_Idempotente_NaoRegravaNemLimpaDnsSemMudanca()
    {
        File.WriteAllBytes(Hosts, Bytes("127.0.0.1 a\r\n"));
        var a = Novo();
        a.Aplicar(["instagram.com"]);
        var hash = Hash(Hosts);
        var r = a.Aplicar(["instagram.com"]);
        Assert.False(r.Alterou);
        Assert.Equal(hash, Hash(Hosts));
        Assert.Equal(1, _limpezasDns);
        a.Remover();
        Assert.False(a.Remover().Alterou); // remover de novo: nada a fazer
        Assert.Equal(2, _limpezasDns);
    }

    [Fact]
    public void AplicadorHosts_BackupNaoEhSobrescritoComConteudoJaBloqueado()
    {
        File.WriteAllBytes(Hosts, Bytes("127.0.0.1 original\r\n"));
        var a = Novo();
        a.Aplicar(["instagram.com"]);
        var hashBackup = Hash(Backup);
        a.Aplicar(["youtube.com"]); // troca de lista com o bloco ativo
        Assert.Equal(hashBackup, Hash(Backup));
        Assert.DoesNotContain("0.0.0.0", Encoding.Latin1.GetString(File.ReadAllBytes(Backup)));
    }

    [Fact]
    public void AplicadorHosts_HostsInexistente_VivaDepoisRemove()
    {
        var a = Novo();
        Assert.True(a.Aplicar(["instagram.com"]).Alterou);
        Assert.True(File.Exists(Hosts));
        a.Remover();
        Assert.Equal("", File.ReadAllText(Hosts));
    }

    [Fact]
    public void AplicadorHosts_RecusaOHostsDeVerdadeForaDoActions()
    {
        // Defesa em profundidade: o notebook nunca tem o hosts real alterado por teste.
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
        var ex = Assert.Throws<InvalidOperationException>(() =>
            new AplicadorHosts(real, Backup, new MontadorHosts(MarcadoresHosts.Producao), () => { }, permitirSistemaReal: false, valorGithubActions: null));
        Assert.Contains("hosts", ex.Message);
        // com a permissão explícita (o serviço, W05) ou no Actions, é aceito (sem executar nada aqui)
        _ = new AplicadorHosts(real, Backup, new MontadorHosts(MarcadoresHosts.Producao), () => { }, permitirSistemaReal: true, valorGithubActions: null);
        _ = new AplicadorHosts(real, Backup, new MontadorHosts(MarcadoresHosts.Producao), () => { }, permitirSistemaReal: false, valorGithubActions: "true");
    }
}
