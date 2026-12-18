using System.Diagnostics;
using System.Text.Json;
using Foco.Nucleo;
using Foco.Servico;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    private static string Manifesto => Path.Combine(ConfigServico.Dev.PastaDados, "politicas-manifesto.json");

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_W04_MantemPoliticasExternasEmTodoOCiclo()
    {
        await _s.UsarListaDeProducao();
        Assert.True(EsperarAte(() => HashHosts() == _s.HashOriginal, TimeSpan.FromSeconds(10)));
        Assert.False(File.Exists(Manifesto));
        var fonte = Path.Combine(ConfigServico.Dev.PastaDados, "hora-agenda-dev.txt");
        var inicio = new DateTimeOffset(new DateTime(2026, 12, 20, 22, 0, 0, DateTimeKind.Local));
        var arquivo = Path.Combine(Assert.Single(AplicadorPoliticas.LocalizarDiretoriosFirefoxInstalados()),
            "distribution", "policies.json");
        var arquivoOriginal = File.Exists(arquivo) ? File.ReadAllBytes(arquivo) : null;
        var diretorioExistia = Directory.Exists(Path.GetDirectoryName(arquivo)!);
        const string firefox = """{"policies":{"WebsiteFilter":{"Block":["*://sentinela.example/*"]},"DisableTelemetry":true}}""";
        var registro = new RegistroWindowsPoliticas();
        var chaves = new List<string>();
        var valores = new Stack<(string Caminho, string Nome, ValorRegistroPolitica? Original)>();
        var etapas = new List<string>();

        void Semear(string caminho, string nome, ValorRegistroPolitica valor)
        {
            valores.Push((caminho, nome, registro.LerValores(caminho).GetValueOrDefault(nome)));
            chaves.AddRange(registro.GarantirChave(caminho));
            registro.DefinirValor(caminho, nome, valor);
        }

        void Hora(int minutos)
        {
            File.WriteAllText(fonte + ".tmp", inicio.AddMinutes(minutos).ToString("o"));
            File.Move(fonte + ".tmp", fonte, overwrite: true);
        }

        try
        {
            foreach (var alvo in MontadorPoliticas.AlvosChromium)
            {
                var caminho = alvo.CaminhoChaveBase;
                Semear(caminho, alvo.NomeValorDoH, new(TipoValorRegistro.String, "automatic"));
                Semear(caminho, "SentinelaFocoTeste", new(TipoValorRegistro.QWord, 42L));
                Semear(caminho + @"\URLBlocklist", "500", new(TipoValorRegistro.String, "sentinela.example"));
            }
            var mozilla = MontadorPoliticas.CaminhoRegistroFirefox;
            Semear(mozilla + @"\DNSOverHTTPS", "Enabled", new(TipoValorRegistro.DWord, 1));
            Semear(mozilla + @"\WebsiteFilter\Block", "500", new(TipoValorRegistro.String, "*://sentinela.example/*"));
            Directory.CreateDirectory(Path.GetDirectoryName(arquivo)!);
            File.WriteAllText(arquivo, firefox);
            var bytes = File.ReadAllBytes(arquivo);
            var caminhos = valores.Select(v => v.Caminho).Append(mozilla + @"\WebsiteFilter").Distinct().ToArray();
            string Snapshot() => JsonSerializer.Serialize(caminhos.Select(c => new
            {
                chave = c, existe = registro.ChaveExiste(c),
                valores = registro.LerValores(c).OrderBy(v => v.Key).ToArray()
            }));
            var snapshot = Snapshot();
            void Conferir(string etapa)
            {
                var manifestoExiste = File.Exists(Manifesto);
                var registroIgual = Snapshot() == snapshot;
                var arquivoIgual = File.Exists(arquivo) && File.ReadAllBytes(arquivo).SequenceEqual(bytes);
                etapas.Add($"{etapa}: manifesto={manifestoExiste}; registro igual={registroIgual}; arquivo igual={arquivoIgual}");
                Assert.False(manifestoExiste, etapa + ": o serviço criou um novo manifesto W04");
                Assert.True(registroIgual, etapa + ": o serviço alterou chaves, valores ou tipos");
                Assert.True(arquivoIgual, etapa + ": o serviço alterou policies.json");
            }

            Hora(-1);
            Assert.True((await _s.Enviar(new { cmd = "salvar-agenda", horarios = new[] { new Horario([7], "22:00", "23:00", true) } }))
                .GetProperty("ok").GetBoolean());
            Conferir("fora de sessão");
            var sessao = await _s.Enviar(new { cmd = "iniciar-sessao", segundos = 60 });
            Assert.True(sessao.GetProperty("ok").GetBoolean(), sessao.ToString());
            Assert.True(EstaBloqueado("instagram.com"));
            Conferir("início manual");
            Assert.False((await _s.Enviar(new { cmd = "parar" })).GetProperty("ok").GetBoolean());

            var adicao = await _s.Enviar(new { cmd = "adicionar-a-lista", tipo = "Dominio", valor = "r3-runner.example" });
            Assert.True(adicao.GetProperty("ok").GetBoolean(), adicao.ToString());
            Assert.Contains("r3-runner.example", File.ReadAllText(CaminhoHosts));
            Conferir("adição R3");

            Hora(0);
            await Task.Delay(Trabalhador.Intervalo + TimeSpan.FromSeconds(1));
            Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
            Conferir("reaplicação com sobreposição R6");

            PararServicoW04();
            Assert.Equal(0, Executar("sc.exe", $"start {ServicoFixture.Nome}").Codigo);
            Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
            Assert.True(EstaBloqueado("instagram.com"));
            Conferir("reinício durante sobreposição R6");

            Assert.True(EsperarAte(() => _s.Status().GetAwaiter().GetResult().GetProperty("soAgenda").GetBoolean(),
                TimeSpan.FromSeconds(75)));
            Conferir("fim manual com agenda ainda ativa");
            Assert.True(EstaBloqueado("instagram.com"));

            Hora(60);
            Assert.True(EsperarAte(() => !_s.Status().GetAwaiter().GetResult().GetProperty("ativa").GetBoolean()
                && HashHosts() == _s.HashOriginal, TimeSpan.FromSeconds(15)));
            Conferir("fim da agenda");
        }
        finally
        {
            Hora(60);
            try
            {
                while ((await _s.Status()).GetProperty("ativa").GetBoolean()) await Task.Delay(1000);
                Assert.True((await _s.Enviar(new { cmd = "salvar-agenda", horarios = Array.Empty<Horario>() }))
                    .GetProperty("ok").GetBoolean());
                Hora(60 + 1440);
                Assert.Empty((await _s.Enviar(new { cmd = "ler-agenda" })).GetProperty("agenda").GetProperty("Horarios").EnumerateArray());
                Assert.True(EsperarAte(() => !File.Exists(Manifesto), TimeSpan.FromSeconds(15)));
            }
            finally
            {
                File.Delete(fonte);
                foreach (var (caminho, nome, original) in valores)
                {
                    if (original is null) registro.RemoverValor(caminho, nome);
                    else registro.DefinirValor(caminho, nome, original);
                }
                foreach (var chave in chaves.AsEnumerable().Reverse()) registro.TentarRemoverChaveSeVazia(chave);
                if (arquivoOriginal is null) File.Delete(arquivo);
                else File.WriteAllBytes(arquivo, arquivoOriginal);
                var diretorio = Path.GetDirectoryName(arquivo)!;
                if (!diretorioExistia && Directory.Exists(diretorio) && !Directory.EnumerateFileSystemEntries(diretorio).Any())
                    Directory.Delete(diretorio);
                SalvarLogW04("w04-servico-isolamento.log", etapas);
            }
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Servico_W04_RecuperaManifestoLegadoAposSessaoEPreservaTerceiros()
    {
        await _s.UsarListaDeProducao();
        var pasta = Directory.CreateTempSubdirectory("foco-w04-legado-");
        var registro = new RegistroWindowsPoliticas();
        var aplicador = new AplicadorPoliticas(Manifesto, registro, () => [pasta.FullName]);
        var chrome = MontadorPoliticas.AlvosChromium[0].CaminhoChaveBase;
        var lista = chrome + @"\URLBlocklist";
        var chaves = registro.GarantirChave(lista);
        var anterior = registro.LerValores(chrome).GetValueOrDefault("DnsOverHttpsMode");
        const string terceiro = "W04SentinelaTerceiro";
        try
        {
            Assert.False(File.Exists(Manifesto));
            registro.DefinirValor(chrome, "DnsOverHttpsMode", new(TipoValorRegistro.ExpandString, "automatic"));
            await _s.GarantirSessao();
            Assert.False(File.Exists(Manifesto));
            PararServicoW04();
            Assert.Equal(0, aplicador.Aplicar(["legado.example"]).Erros);
            registro.DefinirValor(lista, terceiro, new(TipoValorRegistro.String, "externo.example"));
            var hashLegado = HashArquivo(Manifesto);
            Assert.Equal(0, Executar("sc.exe", $"start {ServicoFixture.Nome}").Codigo);
            Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
            Assert.Equal(hashLegado, HashArquivo(Manifesto));
            Assert.Contains(registro.LerValores(lista).Values, v => Equals(v.Valor, "legado.example"));

            Assert.True(EsperarAte(() => !_s.Status().GetAwaiter().GetResult().GetProperty("ativa").GetBoolean(),
                TimeSpan.FromSeconds(75)));
            Assert.True(EsperarAte(() => !File.Exists(Manifesto) && HashHosts() == _s.HashOriginal, TimeSpan.FromSeconds(15)));
            Assert.Equal(new(TipoValorRegistro.ExpandString, "automatic"), registro.LerValores(chrome)["DnsOverHttpsMode"]);
            Assert.Equal("externo.example", registro.LerValores(lista)[terceiro].Valor);
            Assert.DoesNotContain(registro.LerValores(lista).Values, v => Equals(v.Valor, "legado.example"));
            Assert.False(Directory.Exists(Path.Combine(pasta.FullName, "distribution")));
            SalvarLogW04("w04-servico-recuperacao.log", ["Manifesto inalterado após reiniciar em sessão.",
                "Fim automático: manifesto e artefatos Firefox removidos; Registro, valor externo e hosts conferidos."]);
        }
        finally
        {
            if (_s.Estado() == "STOPPED") Executar("sc.exe", $"start {ServicoFixture.Nome}");
            while ((await _s.Status()).GetProperty("ativa").GetBoolean()) await Task.Delay(1000);
            if (File.Exists(Manifesto)) Assert.Equal(0, aplicador.Reverter().Erros);
            registro.RemoverValor(lista, terceiro);
            if (anterior is null) registro.RemoverValor(chrome, "DnsOverHttpsMode");
            else registro.DefinirValor(chrome, "DnsOverHttpsMode", anterior);
            foreach (var chave in chaves.Reverse()) registro.TentarRemoverChaveSeVazia(chave);
            pasta.Delete(recursive: true);
        }
    }

    private void PararServicoW04()
    {
        Assert.Equal(0, ExecutarComoSystem($"sc.exe stop {ServicoFixture.Nome} | Out-Null").Codigo);
        Assert.True(EsperarAte(() => _s.Estado() == "STOPPED", TimeSpan.FromSeconds(20)));
    }

    private static void SalvarLogW04(string nome, IEnumerable<string> linhas)
    {
        if (PastaEvidencias is not { } pasta) return;
        Directory.CreateDirectory(pasta);
        File.WriteAllLines(Path.Combine(pasta, nome), linhas);
    }
}
