using System.Text;
using System.Text.Json.Nodes;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

public class PoliticasTestes
{
    private static readonly string[] DominiosBase = ["instagram.com", "youtube.com", "t.me"];

    // ---- 1. MontadorPoliticas (puro) ----

    [Fact]
    public void W04_MontadorPoliticas_AlvosChromium_CobreChromeEdgeEBraveComCaminhosOficiais()
    {
        var alvos = MontadorPoliticas.AlvosChromium;
        Assert.Equal(3, alvos.Count);
        Assert.Contains(alvos, a => a.Navegador == NavegadorPolitica.Chrome && a.CaminhoChaveBase == @"SOFTWARE\Policies\Google\Chrome" && a.NomeValorDoH == "DnsOverHttpsMode" && a.ValorDoH == "off" && a.SubchaveBloqueio == "URLBlocklist");
        Assert.Contains(alvos, a => a.Navegador == NavegadorPolitica.Edge && a.CaminhoChaveBase == @"SOFTWARE\Policies\Microsoft\Edge" && a.NomeValorDoH == "DnsOverHttpsMode" && a.ValorDoH == "off" && a.SubchaveBloqueio == "URLBlocklist");
        Assert.Contains(alvos, a => a.Navegador == NavegadorPolitica.Brave && a.CaminhoChaveBase == @"SOFTWARE\Policies\BraveSoftware\Brave" && a.NomeValorDoH == "DnsOverHttpsMode" && a.ValorDoH == "off" && a.SubchaveBloqueio == "URLBlocklist");
        Assert.Equal(@"SOFTWARE\Policies\Mozilla\Firefox", MontadorPoliticas.CaminhoRegistroFirefox);
    }

    [Fact]
    public void W04_MontadorPoliticas_NormalizaDeduplicaERespeitaLimiteFirefox()
    {
        var chromium = MontadorPoliticas.RegrasUrlChromium(["https://www.Instagram.com/", "instagram.com", "YOUTUBE.com", "lixo-invalido", ""]);
        Assert.Equal(["instagram.com", "youtube.com"], chromium);

        var muitos = Enumerable.Range(1, 1200).Select(i => $"site{i}.example");
        var firefox = MontadorPoliticas.PadroesFirefox(muitos);
        Assert.Equal(MontadorPoliticas.LimitePadroesFirefox, firefox.Count);
        Assert.All(firefox, p => Assert.Matches(@"^\*://\*\..+/\*$", p));
        Assert.Contains("*://*.site1.example/*", firefox);
    }

    [Fact]
    public void W04_MontadorPoliticas_PlanejarAplicacaoLista_PreservaPreexistentesESlotsExternos()
    {
        var existentes = new Dictionary<string, ValorRegistroPolitica>(StringComparer.OrdinalIgnoreCase)
        {
            ["1"] = new(TipoValorRegistro.String, "empresa-bloqueada.com"),
            ["2"] = new(TipoValorRegistro.String, "youtube.com"), // já bloqueado por terceiro
            ["9"] = new(TipoValorRegistro.DWord, 42), // valor não-string legado/terceiro
        };
        var plano = MontadorPoliticas.PlanejarAplicacaoLista(
            existentes,
            new Dictionary<string, string>(),
            ["instagram.com", "t.me", "youtube.com"]);

        Assert.Empty(plano.RemoverNomes);
        // Não sobrescreve "1", "2" nem "9"; preenche "3" e "4" (sem duplicar youtube.com que já existe em "2")
        Assert.Equal(2, plano.DefinirValores.Count);
        Assert.Equal("instagram.com", plano.DefinirValores["3"]);
        Assert.Equal("t.me", plano.DefinirValores["4"]);
        Assert.Equal(new Dictionary<string, string> { ["3"] = "instagram.com", ["4"] = "t.me" }, plano.NovoMapaFoco);
    }

    [Fact]
    public void W04_MontadorPoliticas_PlanejarReversaoLista_PreservaAlteracaoExternaEmSlotDoFoco()
    {
        var existentes = new Dictionary<string, ValorRegistroPolitica>(StringComparer.OrdinalIgnoreCase)
        {
            ["1"] = new(TipoValorRegistro.String, "preexistente.com"),
            ["2"] = new(TipoValorRegistro.String, "instagram.com"),      // intacto do Foco -> remover
            ["3"] = new(TipoValorRegistro.String, "alterado-terceiro.com"), // alterado fora -> preservar!
            ["4"] = new(TipoValorRegistro.DWord, 1), // tipo alterado fora -> preservar!
        };
        var owned = new Dictionary<string, string>
        {
            ["2"] = "instagram.com",
            ["3"] = "youtube.com",
            ["4"] = "t.me",
        };
        var remover = MontadorPoliticas.PlanejarReversaoLista(existentes, owned);
        Assert.Equal(["2"], remover);
    }

    [Fact]
    public void W04_MontadorPoliticas_PoliciesJson_PreservaPoliticasPreexistentesERestauraExato()
    {
        const string original = """
        {
          "policies": {
            "DisableTelemetry": true,
            "DNSOverHTTPS": {
              "Enabled": false,
              "ProviderURL": "https://dns.example/dns-query",
              "ExcludedDomains": ["intranet.local"]
            },
            "WebsiteFilter": {
              "Block": ["*://*.preexistente.com/*"],
              "Exceptions": ["https://intranet.local/*"]
            }
          }
        }
        """;

        var r1 = MontadorPoliticas.AplicarEmPoliciesJson(original, null, ["*://*.instagram.com/*", "*://*.youtube.com/*"]);
        Assert.True(r1.Alterou);
        var doc1 = JsonNode.Parse(r1.NovoJson)!.AsObject();
        var pol = doc1["policies"]!.AsObject();
        Assert.True(pol["DisableTelemetry"]!.GetValue<bool>());
        Assert.False(pol["DNSOverHTTPS"]!["Enabled"]!.GetValue<bool>());
        Assert.True(pol["DNSOverHTTPS"]!["Locked"]!.GetValue<bool>());
        var blocks = pol["WebsiteFilter"]!["Block"]!.AsArray().Select(n => n!.GetValue<string>()).ToList();
        Assert.Contains("*://*.preexistente.com/*", blocks);
        Assert.Contains("*://*.instagram.com/*", blocks);
        Assert.Contains("*://*.youtube.com/*", blocks);
        Assert.Contains("https://intranet.local/*", pol["WebsiteFilter"]!["Exceptions"]!.AsArray().Select(n => n!.GetValue<string>()));

        // Simula alteração externa durante a sessão (terceiro adiciona outra política e outro bloqueio)
        pol["BlockAboutConfig"] = true;
        pol["WebsiteFilter"]!["Block"]!.AsArray().Add("*://*.adicionado-terceiro.com/*");

        var rev = MontadorPoliticas.ReverterDePoliciesJson(doc1.ToJsonString(), r1.Manifesto);
        Assert.False(rev.RemoverArquivo);
        var docRev = JsonNode.Parse(rev.NovoJson!)!.AsObject()["policies"]!.AsObject();
        Assert.True(docRev["DisableTelemetry"]!.GetValue<bool>());
        Assert.True(docRev["BlockAboutConfig"]!.GetValue<bool>()); // alteração externa mantida
        Assert.Equal("https://dns.example/dns-query", docRev["DNSOverHTTPS"]!["ProviderURL"]!.GetValue<string>());
        Assert.Null(docRev["DNSOverHTTPS"]!["Locked"]); // restaurado ao original
        var blocksRev = docRev["WebsiteFilter"]!["Block"]!.AsArray().Select(n => n!.GetValue<string>()).ToList();
        Assert.Contains("*://*.preexistente.com/*", blocksRev);
        Assert.Contains("*://*.adicionado-terceiro.com/*", blocksRev);
        Assert.DoesNotContain("*://*.instagram.com/*", blocksRev);
        Assert.DoesNotContain("*://*.youtube.com/*", blocksRev);
    }

    [Fact]
    public void W04_MontadorPoliticas_PoliciesJsonInvalido_NaoSobrescreveArquivoTerceiro()
    {
        Assert.Throws<PoliticaExternaInvalidaException>(() =>
            MontadorPoliticas.AplicarEmPoliciesJson("{ json invalido", null, ["*://*.instagram.com/*"]));
    }

    // ---- 2. Guardas de segurança e AplicadorPoliticas (falso + temp) ----

    [Fact]
    public void W04_Guarda_RegistroWindowsRecusaForaDoActionsSemPermissaoExplicita()
    {
        Assert.Throws<InvalidOperationException>(() =>
            new RegistroWindowsPoliticas(permitirSistemaReal: false, valorGithubActions: "false"));
        Assert.Throws<InvalidOperationException>(() =>
            new RegistroWindowsPoliticas(permitirSistemaReal: false, valorGithubActions: null));
    }

    [Fact]
    public void W04_Guarda_AplicadorRecusaCaminhoFirefoxRealForaDoActionsSemPermissao()
    {
        var reg = new RegistroFalsoPoliticas();
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-g-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        try
        {
            var aplicador = new AplicadorPoliticas(
                Path.Combine(pasta, "manifesto.json"),
                reg,
                () => [@"C:\Program Files\Mozilla Firefox"],
                _ => { },
                permitirSistemaReal: false,
                valorGithubActions: "false");

            Assert.Throws<InvalidOperationException>(() => aplicador.Aplicar(DominiosBase));
        }
        finally { try { Directory.Delete(pasta, true); } catch { } }
    }

    [Fact]
    public void W04_AplicadorPoliticas_CicloCompleto_PreservaTiposPreexistentesERemoveSemResiduo()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-c-" + Guid.NewGuid().ToString("N"));
        var dirFirefox = Path.Combine(pasta, "firefox");
        Directory.CreateDirectory(dirFirefox);
        var reg = new RegistroFalsoPoliticas();

        // Chrome com políticas prévias (incluindo tipos distintos e chave pré-existente)
        reg.SemearChave(@"SOFTWARE\Policies\Google\Chrome");
        reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome", "DnsOverHttpsMode", new(TipoValorRegistro.String, "automatic"));
        reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome", "HomepageLocation", new(TipoValorRegistro.String, "https://intranet.local"));
        reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome", "RestoreOnStartup", new(TipoValorRegistro.DWord, 4));
        reg.DefinirValor(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist", "1", new(TipoValorRegistro.String, "site-empresa.com"));

        // Edge com chave existente e DnsOverHttpsMode tipo não-padrão (DWord)
        reg.SemearChave(@"SOFTWARE\Policies\Microsoft\Edge");
        reg.DefinirValor(@"SOFTWARE\Policies\Microsoft\Edge", "DnsOverHttpsMode", new(TipoValorRegistro.DWord, 1));

        // Brave não existe no registro inicialmente -> chaves devem sumir por completo ao reverter
        // Firefox sem chave no registro -> não deve criar chave no registro, só policies.json
        var caminhoManifesto = Path.Combine(pasta, "politicas-manifesto.json");
        var logs = new List<string>();
        var aplicador = new AplicadorPoliticas(caminhoManifesto, reg, () => [dirFirefox], logs.Add, permitirSistemaReal: false);

        try
        {
            var r1 = aplicador.Aplicar(DominiosBase);
            Assert.True(r1.Alterou);
            Assert.Equal(0, r1.Erros);
            Assert.True(File.Exists(caminhoManifesto));

            // Chrome/Edge/Brave aplicados
            foreach (var alvo in MontadorPoliticas.AlvosChromium)
            {
                var vals = reg.LerValores(alvo.CaminhoChaveBase);
                Assert.Equal("off", vals[alvo.NomeValorDoH].Valor);
                var bl = reg.LerValores(alvo.CaminhoChaveBase + "\\" + alvo.SubchaveBloqueio);
                Assert.Contains(bl.Values, v => Equals(v.Valor, "instagram.com"));
                Assert.Contains(bl.Values, v => Equals(v.Valor, "youtube.com"));
                Assert.Contains(bl.Values, v => Equals(v.Valor, "t.me"));
            }

            // Firefox usou policies.json e NÃO criou HKLM\...\Mozilla\Firefox
            Assert.False(reg.ChaveExiste(MontadorPoliticas.CaminhoRegistroFirefox));
            var policiesJsonPath = Path.Combine(dirFirefox, "distribution", "policies.json");
            Assert.True(File.Exists(policiesJsonPath));
            var ffText = File.ReadAllText(policiesJsonPath);
            Assert.Contains("*://*.instagram.com/*", ffText);

            // Idempotência na segunda chamada
            Assert.False(aplicador.Aplicar(DominiosBase).Alterou);

            // Adição em sessão (R3)
            var rAdd = aplicador.Aplicar([.. DominiosBase, "novo-bloqueio.org"]);
            Assert.True(rAdd.Alterou);
            Assert.Contains(reg.LerValores(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist").Values, v => Equals(v.Valor, "novo-bloqueio.org"));
            Assert.Contains("*://*.novo-bloqueio.org/*", File.ReadAllText(policiesJsonPath));

            // Terceiro adiciona uma chave externa em Brave durante a sessão -> chave pai Brave deve ser preservada na reversão
            reg.DefinirValor(@"SOFTWARE\Policies\BraveSoftware\Brave", "ThirdPartyFlag", new(TipoValorRegistro.DWord, 7));

            // Reversão (simulando novo processo após reinício lendo apenas o manifesto persistido)
            var aplicadorPosReinicio = new AplicadorPoliticas(caminhoManifesto, reg, () => [dirFirefox], logs.Add, permitirSistemaReal: false);
            var rev = aplicadorPosReinicio.Reverter();
            Assert.True(rev.Alterou);
            Assert.Equal(0, rev.Erros);
            Assert.False(File.Exists(caminhoManifesto));

            // Chrome restaurado exatamente nos valores e tipos
            var chrome = reg.LerValores(@"SOFTWARE\Policies\Google\Chrome");
            Assert.Equal(new ValorRegistroPolitica(TipoValorRegistro.String, "automatic"), chrome["DnsOverHttpsMode"]);
            Assert.Equal("https://intranet.local", chrome["HomepageLocation"].Valor);
            Assert.Equal(new ValorRegistroPolitica(TipoValorRegistro.DWord, 4), chrome["RestoreOnStartup"]);
            var chromeBl = reg.LerValores(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist");
            Assert.Single(chromeBl);
            Assert.Equal("site-empresa.com", chromeBl["1"].Valor);

            // Edge restaurado exatamente no tipo DWord original
            var edge = reg.LerValores(@"SOFTWARE\Policies\Microsoft\Edge");
            Assert.Equal(new ValorRegistroPolitica(TipoValorRegistro.DWord, 1), edge["DnsOverHttpsMode"]);
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\Microsoft\Edge\URLBlocklist"));

            // Brave preservou ThirdPartyFlag mas removeu DnsOverHttpsMode e URLBlocklist
            Assert.True(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware\Brave"));
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware\Brave\URLBlocklist"));
            var brave = reg.LerValores(@"SOFTWARE\Policies\BraveSoftware\Brave");
            Assert.Single(brave);
            Assert.Equal(7, brave["ThirdPartyFlag"].Valor);

            // Firefox policies.json criado pelo Foco foi removido junto com distribution vazia
            Assert.False(File.Exists(policiesJsonPath));
            Assert.False(Directory.Exists(Path.Combine(dirFirefox, "distribution")));
        }
        finally { try { Directory.Delete(pasta, true); } catch { } }
    }

    [Fact]
    public void W04_AplicadorPoliticas_BraveSemTerceiros_RemoveTodasAsChavesCriadasNaReversao()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-b-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var reg = new RegistroFalsoPoliticas();
        var aplicador = new AplicadorPoliticas(Path.Combine(pasta, "m.json"), reg, () => [], _ => { });
        try
        {
            aplicador.Aplicar(DominiosBase);
            Assert.True(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware\Brave\URLBlocklist"));
            aplicador.Reverter();
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware\Brave\URLBlocklist"));
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware\Brave"));
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware"));
        }
        finally { try { Directory.Delete(pasta, true); } catch { } }
    }

    // Regressão (W04 rodada 1, Actions 50180523377): RegistroWindowsPoliticas recusava limpar chaves-pai vazias
    // do fornecedor (ex.: SOFTWARE\Policies\BraveSoftware) que ele mesmo criara ao garantir a subchave do navegador.
    [Fact]
    public void W04_Regressao_RegistroWindowsPoliticas_PermiteChavePaiFornecedorParaLimpezaVaziaENegaValoresForaDoNavegador()
    {
        Assert.True(RegistroWindowsPoliticas.CaminhoPermitidoParaChave(@"SOFTWARE\Policies\BraveSoftware"));
        Assert.True(RegistroWindowsPoliticas.CaminhoPermitidoParaChave(@"SOFTWARE\Policies\Google"));
        Assert.True(RegistroWindowsPoliticas.CaminhoPermitidoParaChave(@"SOFTWARE\Policies\Microsoft"));
        Assert.True(RegistroWindowsPoliticas.CaminhoPermitidoParaChave(@"SOFTWARE\Policies\Mozilla"));
        Assert.True(RegistroWindowsPoliticas.CaminhoPermitidoParaChave(@"SOFTWARE\Policies\BraveSoftware\Brave\URLBlocklist"));

        // Escrita/leitura de valores continua restrita apenas às chaves dos 4 navegadores (nunca na raiz do fornecedor nem em terceiros)
        Assert.False(RegistroWindowsPoliticas.CaminhoPermitidoParaValor(@"SOFTWARE\Policies\BraveSoftware"));
        Assert.False(RegistroWindowsPoliticas.CaminhoPermitidoParaValor(@"SOFTWARE\Policies\Microsoft"));
        Assert.False(RegistroWindowsPoliticas.CaminhoPermitidoParaChave(@"SOFTWARE\Policies\OutroFornecedor"));
        Assert.False(RegistroWindowsPoliticas.CaminhoPermitidoParaValor(@"SOFTWARE\Microsoft\Windows"));
        Assert.True(RegistroWindowsPoliticas.CaminhoPermitidoParaValor(@"SOFTWARE\Policies\BraveSoftware\Brave\URLBlocklist"));
    }

    [Fact]
    public void W04_AplicadorPoliticas_FirefoxComChaveNoRegistroPreexistente_AplicaERestauraNoRegistroTambem()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-ffr-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var reg = new RegistroFalsoPoliticas();
        reg.SemearChave(MontadorPoliticas.CaminhoRegistroFirefox);
        reg.DefinirValor(MontadorPoliticas.CaminhoRegistroFirefox, "DisableTelemetry", new(TipoValorRegistro.DWord, 1));
        reg.DefinirValor(MontadorPoliticas.CaminhoRegistroFirefox + @"\WebsiteFilter\Block", "1", new(TipoValorRegistro.String, "*://*.pre.com/*"));

        var aplicador = new AplicadorPoliticas(Path.Combine(pasta, "m.json"), reg, () => [], _ => { });
        try
        {
            aplicador.Aplicar(["instagram.com"]);
            var doh = reg.LerValores(MontadorPoliticas.CaminhoRegistroFirefox + @"\DNSOverHTTPS");
            Assert.Equal(0, doh["Enabled"].Valor);
            Assert.Equal(TipoValorRegistro.DWord, doh["Enabled"].Tipo);
            Assert.Equal(1, doh["Locked"].Valor);
            var wf = reg.LerValores(MontadorPoliticas.CaminhoRegistroFirefox + @"\WebsiteFilter\Block");
            Assert.Equal("*://*.pre.com/*", wf["1"].Valor);
            Assert.Equal("*://*.instagram.com/*", wf["2"].Valor);

            aplicador.Reverter();
            Assert.False(reg.ChaveExiste(MontadorPoliticas.CaminhoRegistroFirefox + @"\DNSOverHTTPS"));
            var wfPos = reg.LerValores(MontadorPoliticas.CaminhoRegistroFirefox + @"\WebsiteFilter\Block");
            Assert.Single(wfPos);
            Assert.Equal("*://*.pre.com/*", wfPos["1"].Valor);
            Assert.Equal(1, reg.LerValores(MontadorPoliticas.CaminhoRegistroFirefox)["DisableTelemetry"].Valor);
        }
        finally { try { Directory.Delete(pasta, true); } catch { } }
    }

    [Fact]
    public void W04_AplicadorPoliticas_FalhaParcialEmUmNavegador_NaoImpedeDemaisENovaTentativaConcluiReversao()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-fp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var reg = new RegistroFalsoPoliticas();
        var manifesto = Path.Combine(pasta, "m.json");
        var logs = new List<string>();
        var aplicador = new AplicadorPoliticas(manifesto, reg, () => [], logs.Add);

        try
        {
            // Falha ao aplicar Edge; Chrome e Brave devem funcionar e gravar manifesto
            reg.CaminhoQueFalha = @"SOFTWARE\Policies\Microsoft\Edge";
            var r = aplicador.Aplicar(DominiosBase);
            Assert.True(r.Alterou);
            Assert.True(r.Erros > 0);
            Assert.True(File.Exists(manifesto));
            Assert.Equal("off", reg.LerValores(@"SOFTWARE\Policies\Google\Chrome")["DnsOverHttpsMode"].Valor);
            Assert.Equal("off", reg.LerValores(@"SOFTWARE\Policies\BraveSoftware\Brave")["DnsOverHttpsMode"].Valor);

            // Corrige Edge e reaplica -> Edge passa a ficar protegido
            reg.CaminhoQueFalha = null;
            var r2 = aplicador.Aplicar(DominiosBase);
            Assert.Equal(0, r2.Erros);
            Assert.Equal("off", reg.LerValores(@"SOFTWARE\Policies\Microsoft\Edge")["DnsOverHttpsMode"].Valor);

            // Falha parcial na reversão (Chrome falha primeiro; Edge e Brave revertem e manifesto fica salvo para retentativa)
            reg.CaminhoQueFalha = @"SOFTWARE\Policies\Google\Chrome";
            var rev1 = aplicador.Reverter();
            Assert.True(rev1.Erros > 0);
            Assert.True(File.Exists(manifesto));
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\Microsoft\Edge"));
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\BraveSoftware\Brave"));

            // Segunda tentativa sem falha conclui reversão de Chrome e apaga manifesto
            reg.CaminhoQueFalha = null;
            var rev2 = aplicador.Reverter();
            Assert.Equal(0, rev2.Erros);
            Assert.False(File.Exists(manifesto));
            Assert.False(reg.ChaveExiste(@"SOFTWARE\Policies\Google\Chrome"));
        }
        finally { try { Directory.Delete(pasta, true); } catch { } }
    }

    [Fact]
    public void W04_Manifesto_CriacaoInicialUsaTemporarioESemResiduo()
    {
        var pasta = Directory.CreateTempSubdirectory("foco-w04-atomico-");
        try
        {
            var manifesto = Path.Combine(pasta.FullName, "manifesto.json");
            var temporario = manifesto + ".foco.tmp";
            var registro = new RegistroFalsoPoliticas();
            var aplicador = new AplicadorPoliticas(manifesto, registro, () => []);
            Directory.CreateDirectory(temporario);

            Assert.Equal(3, aplicador.Aplicar([]).Erros);
            Assert.False(File.Exists(manifesto));
            Assert.All(MontadorPoliticas.AlvosChromium, alvo =>
                Assert.False(registro.ChaveExiste(alvo.CaminhoChaveBase)));

            Directory.Delete(temporario);
            Assert.Equal(0, aplicador.Aplicar([]).Erros);
            using var json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(manifesto));
            Assert.NotEmpty(json.RootElement.GetProperty("Registros").EnumerateObject());
            Assert.False(File.Exists(temporario));
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Theory]
    [InlineData(@"SOFTWARE\Policies\Google\Chrome\URLBlocklist")]
    [InlineData(@"SOFTWARE\Policies\Mozilla\Firefox\WebsiteFilter\Block")]
    public void W04_Manifesto_SegundaAplicacaoInterrompidaRastreiaSubchaveCriada(string subchave)
    {
        var pasta = Directory.CreateTempSubdirectory("foco-w04-subchave-");
        try
        {
            var manifesto = Path.Combine(pasta.FullName, "manifesto.json");
            var registro = new RegistroFalsoPoliticas();
            registro.SemearChave(MontadorPoliticas.CaminhoRegistroFirefox);
            var aplicador = new AplicadorPoliticas(manifesto, registro, () => [],
                _ => throw new IOException("Interrupção simulada antes da gravação final."));
            Assert.Equal(0, aplicador.Aplicar([]).Erros);
            Assert.False(registro.ChaveExiste(subchave));

            registro.CaminhoQueFalhaNaLeitura = subchave;
            Assert.Throws<IOException>(() => aplicador.Aplicar(["example.com"]));
            Assert.True(registro.ChaveExiste(subchave));

            registro.CaminhoQueFalhaNaLeitura = null;
            var reiniciado = new AplicadorPoliticas(manifesto, registro, () => []);
            Assert.Equal(0, reiniciado.Reverter().Erros);
            Assert.False(registro.ChaveExiste(subchave));
            Assert.False(reiniciado.TemManifesto);
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Fact]
    public void W04_Registro_TipoDesconhecidoPermaneceIntacto()
    {
        var pasta = Directory.CreateTempSubdirectory("foco-w04-tipo-");
        try
        {
            const string chave = @"SOFTWARE\Policies\Google\Chrome";
            const string nome = "DnsOverHttpsMode";
            var registro = new RegistroFalsoPoliticas();
            var original = new ValorRegistroPolitica(TipoValorRegistro.Outro, new byte[] { 1, 2 });
            registro.DefinirValor(chave, nome, original);
            var aplicador = new AplicadorPoliticas(Path.Combine(pasta.FullName, "manifesto.json"), registro, () => []);

            Assert.Equal(1, aplicador.Aplicar(["example.com"]).Erros);
            Assert.Equal(original, registro.LerValores(chave)[nome]);
            Assert.Equal(0, aplicador.Reverter().Erros);
            Assert.Equal(original, registro.LerValores(chave)[nome]);
        }
        finally { pasta.Delete(recursive: true); }
    }

    [Theory]
    [InlineData("123")]
    [InlineData("null")]
    [InlineData("{}")]
    public void W04_PoliciesJson_BlockRecusaElementoQueNaoSejaTexto(string item)
    {
        var json = "{\"policies\":{\"WebsiteFilter\":{\"Block\":[" + item + "]}}}";
        var aplicado = MontadorPoliticas.AplicarEmPoliciesJson("{}", null, ["*://*.example.com/*"]);
        Assert.Throws<PoliticaExternaInvalidaException>(() =>
            MontadorPoliticas.AplicarEmPoliciesJson(json, null, ["*://*.example.com/*"]));
        Assert.Throws<PoliticaExternaInvalidaException>(() =>
            MontadorPoliticas.ReverterDePoliciesJson(json, aplicado.Manifesto));
    }

    [Theory]
    [InlineData("{incompleto")]
    [InlineData("null")]
    public void W04_Recuperacao_ConservaManifestoIlegivelQuandoQuarentenaFalha(string original)
    {
        var pasta = Directory.CreateTempSubdirectory("foco-w04-quarentena-");
        var manifesto = Path.Combine(pasta.FullName, "manifesto.json");
        try
        {
            File.WriteAllText(manifesto, original);
            using var quarentenaOcupada = new FileStream(manifesto + ".corrompido", FileMode.CreateNew, FileAccess.Write, FileShare.None);
            var aplicador = new AplicadorPoliticas(manifesto, new RegistroFalsoPoliticas(), () => []);
            var erro = Record.Exception(() => aplicador.Reverter());
            Assert.True(File.Exists(manifesto), "O manifesto foi apagado antes de ser colocado em quarentena.");
            Assert.Equal(original, File.ReadAllText(manifesto));
            Assert.NotNull(erro);

            quarentenaOcupada.Dispose();
            aplicador.Reverter();
            Assert.False(File.Exists(manifesto));
            Assert.Equal(original, File.ReadAllText(manifesto + ".corrompido"));
        }
        finally { pasta.Delete(recursive: true); }
    }

    // ---- 3. Integração MotorServico (sessão, agenda, sobreposição, R3, reinício, reaplicação) ----

    [Fact]
    public void W04_MotorServico_SobreposicaoAgendaEManual_AdicaoR3_ReaplicacaoEReinicioSemResiduos()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-w04-m-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(pasta);
        var hostsPath = Path.Combine(pasta, "hosts");
        File.WriteAllText(hostsPath, "127.0.0.1 localhost\r\n");
        var dirFirefox = Path.Combine(pasta, "firefox");
        Directory.CreateDirectory(dirFirefox);
        var reg = new RegistroFalsoPoliticas();
        var manifesto = Path.Combine(pasta, "politicas-manifesto.json");

        var t0 = new DateTimeOffset(new DateTime(2026, 12, 20, 21, 55, 0, DateTimeKind.Utc));
        var mono = new MonotonicoFalso(TimeSpan.Zero);
        var sistema = new SistemaFalso { AgoraUtc = t0 };
        var rede = new RedeFalsa { Hora = t0 };
        var logs = new List<string>();

        MotorServico CriarMotor(MonotonicoFalso? m = null) => new(
            pasta,
            new AplicadorHosts(hostsPath, Path.Combine(pasta, "hosts.orig"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(m ?? mono, sistema, rede),
            Limites.Producao,
            () => ListaPadrao.Carregar(false),
            logs.Add,
            politicas: new AplicadorPoliticas(manifesto, reg, () => [dirFirefox], logs.Add));

        var chrome = MontadorPoliticas.AlvosChromium[0].CaminhoChaveBase;
        reg.GarantirChave(chrome);
        reg.DefinirValor(chrome, "DnsOverHttpsMode", new(TipoValorRegistro.String, "automatic"));
        var policies = Path.Combine(dirFirefox, "distribution", "policies.json");
        var hostsOriginal = File.ReadAllText(hostsPath);

        void ConferirIsolamento()
        {
            Assert.False(File.Exists(manifesto), "O motor criou um manifesto de políticas.");
            Assert.Equal("automatic", reg.LerValores(chrome)["DnsOverHttpsMode"].Valor);
            Assert.False(reg.ChaveExiste(chrome + @"\URLBlocklist"));
            Assert.False(File.Exists(policies));
        }

        void Avancar(TimeSpan tempo)
        {
            mono.Avancar(tempo);
            rede.Hora = rede.Hora!.Value + tempo;
            sistema.AgoraUtc = rede.Hora.Value;
        }

        try
        {
            var motor = CriarMotor();
            var inicio = TimeZoneInfo.ConvertTime(t0, TimeZoneInfo.Local).AddMinutes(5);
            var diaIso = inicio.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)inicio.DayOfWeek;
            Assert.Null(motor.AlterarAgenda([new Horario([diaIso], inicio.ToString("HH:mm"),
                inicio.AddMinutes(10).ToString("HH:mm"), true)]));
            motor.Tick();
            ConferirIsolamento();

            Avancar(TimeSpan.FromMinutes(5));
            motor.Tick();
            Assert.True(motor.Status().SoAgenda);
            Assert.Contains("instagram.com", File.ReadAllText(hostsPath));
            ConferirIsolamento();

            Assert.True(motor.AdicionarALista(ItemLista.Criar(TipoItem.Dominio, "r3-politica.example")!).Aceita);
            Assert.Contains("r3-politica.example", File.ReadAllText(hostsPath));
            ConferirIsolamento();

            Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(20)).Aceita);
            ConferirIsolamento();

            File.WriteAllText(hostsPath, hostsOriginal);
            motor.Tick();
            Assert.Contains("r3-politica.example", File.ReadAllText(hostsPath));
            ConferirIsolamento();

            motor = CriarMotor();
            motor.Tick();
            Assert.True(motor.Status().Ativa);
            ConferirIsolamento();

            Avancar(TimeSpan.FromMinutes(11));
            motor.Tick();
            Assert.True(motor.Status().Ativa);
            Assert.Contains("r3-politica.example", File.ReadAllText(hostsPath));
            ConferirIsolamento();

            Avancar(TimeSpan.FromMinutes(10));
            motor.Tick();
            Assert.False(motor.Status().Ativa);
            Assert.Equal(hostsOriginal, File.ReadAllText(hostsPath));
            ConferirIsolamento();
        }
        finally { Directory.Delete(pasta, true); }
    }
}
