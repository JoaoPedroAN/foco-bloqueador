using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Dns;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;
using Foco.Servico.Dns;

namespace Foco.Nucleo.Testes;

/// <summary>
/// W09: testes unitários do filtro DNS local (parser/montador de pacotes, UDP/TCP, cache, lista pornô StevenBlack + SHA-256,
/// busca segura, essenciais, manifesto/backup de placas e firewall, falha segura R4, R3/H4, vigia, atualização de listas e guardas).
/// Nunca toca em placas reais, firewall real ou porta 53 real no notebook.
/// </summary>
public sealed class FiltroDnsTestes : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-w09-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void W09_DoH_SomenteEnderecosDoGooglePublicDns()
    {
        const string grupo = "FocoBloqueadorDev";
        var regras = SistemaDnsRedeWindows.EspecificarRegras(grupo)
            .Where(r => r.PortaRemota == "443" && r.Acao == 0).ToArray();
        Assert.Equal(new[] { 6, 17 }, regras.Select(r => r.Protocolo).Order().ToArray());
        foreach (var r in regras)
        {
            Assert.Null(r.Programa);
            Assert.StartsWith(grupo + "-", r.Nome);
            Assert.True(new HashSet<string> { "8.8.8.8", "8.8.4.4", "2001:4860:4860::8888/128", "2001:4860:4860::8844/128" }
                .SetEquals(r.EnderecosRemotos.Split(',')));
        }
    }
    public FiltroDnsTestes() => Directory.CreateDirectory(_pasta);
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    private static byte[] MontarRespostaSimulada(
        ushort id,
        string qname,
        TipoRegistroDns qtype,
        ushort rcode = 0,
        bool tc = false,
        params (string Nome, TipoRegistroDns Tipo, uint Ttl, byte[] Dados)[] respostas)
    {
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        void U16(ushort v) { bw.Write((byte)(v >> 8)); bw.Write((byte)(v & 0xFF)); }
        void U32(uint v) { bw.Write((byte)(v >> 24)); bw.Write((byte)((v >> 16) & 0xFF)); bw.Write((byte)((v >> 8) & 0xFF)); bw.Write((byte)(v & 0xFF)); }
        void Nome(string d)
        {
            foreach (var r in d.TrimEnd('.').Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                var b = Encoding.ASCII.GetBytes(r);
                bw.Write((byte)b.Length);
                bw.Write(b);
            }
            bw.Write((byte)0);
        }

        ushort flags = (ushort)(0x8180 | (tc ? 0x0200 : 0) | (rcode & 0x0F));
        U16(id);
        U16(flags);
        U16(1);
        U16((ushort)respostas.Length);
        U16(0);
        U16(0);
        Nome(qname);
        U16((ushort)qtype);
        U16(1);
        foreach (var (nome, tipo, ttl, dados) in respostas)
        {
            Nome(nome);
            U16((ushort)tipo);
            U16(1);
            U32(ttl);
            U16((ushort)dados.Length);
            bw.Write(dados);
        }
        return ms.ToArray();
    }

    private static byte[] NomeWire(string d)
    {
        using var ms = new MemoryStream();
        foreach (var r in d.TrimEnd('.').Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            var b = Encoding.ASCII.GetBytes(r);
            ms.WriteByte((byte)b.Length);
            ms.Write(b);
        }
        ms.WriteByte(0);
        return ms.ToArray();
    }

    [Theory]
    [InlineData("drive.usercontent.google.com")]
    [InlineData("drive.googleapis.com")]
    [InlineData("docs.googleapis.com")]
    [InlineData("a.mail.google.com")]
    [InlineData("a.accounts.google.com")]
    [InlineData("workspace.google.com")]
    [InlineData("lh3.googleusercontent.com")]
    [InlineData("pubmed.ncbi.nlm.nih.gov")]
    public void R6_EssenciaisEmTodasAsCamadas(string nome)
    {
        var lista = ListaPadrao.Carregar(false);
        var item = ItemLista.Criar(TipoItem.Dominio, $"https://WWW.{nome.ToUpperInvariant()}.:443/aula")!;
        var desvio = new ItemLista(TipoItem.Redirecionamento, $"{nome}=>strict.bing.com");
        var antiga = lista.ComItem(item).ComItem(desvio);
        var servico = new ServicoLista();
        foreach (var entrada in new[] { item, desvio })
        {
            var recusa = servico.Adicionar(lista, entrada, null);
            Assert.False(recusa.Aceita);
            Assert.Contains("essencial", recusa.Mensagem);
            Assert.False(servico.Salvar(lista, lista.ComItem(entrada), null).Aceita);
        }
        var repo = new RepositorioLista(Path.Combine(_pasta, "lista.json"));
        repo.Salvar(antiga);
        var lida = repo.Carregar()!;
        Assert.DoesNotContain(item, lida.ItensAtivos());
        Assert.DoesNotContain(desvio, lida.ItensAtivos());
        Assert.False(lida.Bloqueia(nome));
        Assert.Empty(MontadorHosts.Hospedeiros([nome, $"www.{nome}."]));
        var dns = new RegrasFiltroDns(lida, new HashSet<string> { nome });
        Assert.Equal(AcaoFiltroDns.RepassarUpstream, dns.Decidir(nome).Acao);
        Assert.Equal(AcaoFiltroDns.Bloquear, dns.Decidir("r1.googlevideo.com").Acao);
        Assert.Equal(AcaoFiltroDns.RedirecionarBuscaSegura, dns.Decidir("www.google.com").Acao);
    }

    [Fact]
    public void R6_AncestralNormalizadoNaListaExternaENaPonte()
    {
        Assert.True(DominiosEssenciais.Conflita("https://NIH.GOV./"));
        var externa = ListaPornoStevenBlack.Analisar("0.0.0.0 nih.gov\n:: googleapis.com\n:: distração.com\n"u8);
        Assert.True(externa.Valida);
        Assert.Equal(Dominios.Normalizar("distração.com"), Assert.Single(externa.Dominios));
        var antiga = new ListaBloqueio { Grupos = [new() { Id = "antiga", Dominios = ["nih.gov.", "googleapis.com", "linkedin.com"] }] };
        Assert.Equal("linkedin.com", Assert.Single(antiga.ItensAtivos()).Valor);
        Assert.True(antiga.Bloqueia("www.linkedin.com"));
        Assert.False(DominiosEssenciais.Conflita("naodrive.google.com"));
        Assert.False(DominiosEssenciais.Conflita("drive.google.com.exemplo.org"));
    }

    private sealed class DohSimulado(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage pedido, CancellationToken ct) =>
            responder(pedido, ct);
    }

    [Theory]
    [InlineData(true, "lento")]
    [InlineData(false, "lento")]
    [InlineData(true, "servfail")]
    [InlineData(true, "truncado")]
    public async Task R6_DoH_SegundoResolveDentroDoMesmoPrazo(bool familia, string falha)
    {
        var cancelado = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var urls = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var http = new HttpClient(new DohSimulado(async (pedido, ct) =>
        {
            var host = pedido.RequestUri!.Host;
            urls.Add(host);
            var consulta = PacoteDns.Ler(await pedido.Content!.ReadAsByteArrayAsync(ct));
            var q = consulta.Perguntas.Single();
            var primeiro = host.StartsWith("1.1.");
            if (primeiro && falha == "lento")
            {
                try { await Task.Delay(Timeout.Infinite, ct); }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    cancelado.TrySetResult();
                    throw;
                }
            }
            var bytes = primeiro
                ? MontarRespostaSimulada(consulta.Id, q.Nome, q.Tipo, rcode: (ushort)(falha == "servfail" ? 2 : 0), tc: falha == "truncado")
                : MontarRespostaSimulada(consulta.Id, q.Nome, q.Tipo, respostas: [(q.Nome, q.Tipo, 30, [192, 0, 2, 55])]);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }));
        using var externo = new UpstreamDnsCloudflare(http);
        using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(1.5));
        var bytes = await externo.ConsultarAsync(PacoteDns.CriarConsulta(42, "drive.google.com", TipoRegistroDns.A), familia, prazo.Token);
        var resposta = PacoteDns.Ler(Assert.IsType<byte[]>(bytes));
        Assert.Equal(42, resposta.Id);
        Assert.Equal(IPAddress.Parse("192.0.2.55"), Assert.Single(resposta.Respostas).Endereco);
        Assert.Equal(familia ? new[] { "1.0.0.3", "1.1.1.3" } : ["1.0.0.1", "1.1.1.1"], urls.Order());
        if (falha == "lento") await cancelado.Task.WaitAsync(prazo.Token);
    }

    [Fact]
    public async Task R6_QuedaDosDoisEncaminhadoresExigeSondaUtilParaConfirmarRetorno()
    {
        var voltou = false;
        var rotas = new System.Collections.Concurrent.ConcurrentBag<string>();
        using var http = new HttpClient(new DohSimulado(async (pedido, ct) =>
        {
            rotas.Add(pedido.RequestUri!.Host);
            var consulta = PacoteDns.Ler(await pedido.Content!.ReadAsByteArrayAsync(ct));
            var q = consulta.Perguntas.Single();
            if (!voltou && q.Nome == "drive.google.com")
                return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
            var bytes = q.Nome == "negativo.example"
                ? MontarRespostaSimulada(consulta.Id, q.Nome, q.Tipo, rcode: 3)
                : MontarRespostaSimulada(consulta.Id, q.Nome, q.Tipo, respostas: [(q.Nome, q.Tipo, 30, [192, 0, 2, 80])]);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
        }));
        using var externo = new UpstreamDnsCloudflare(http);
        await using var servidor = new ServidorDnsLocal(0, new RegrasFiltroDns(ListaPadrao.Carregar(false), null),
            externo, new CacheDns(new MonotonicoFalso(TimeSpan.Zero)));
        servidor.GarantirIniciado();
        Assert.False(servidor.VerificarResolucao());
        Assert.Equal(new[] { "1.0.0.3", "1.1.1.3" }, rotas.Order());
        Assert.Equal(3, (await ConsultarUdpAsync(servidor.PortaUdp, "negativo.example", TipoRegistroDns.A)).CodigoResposta);
        Assert.True(servidor.FalhaEncaminhamento);
        voltou = true;
        Assert.True(servidor.VerificarResolucao());
        Assert.False(servidor.FalhaEncaminhamento);
    }

    [Theory]
    [InlineData("truncada")]
    [InlineData("outra-pergunta")]
    [InlineData("outra-familia")]
    [InlineData("cname")]
    public void R6_SondaExigeEnderecoDaPerguntaESinalizaRetorno(string caso)
    {
        var voltou = false;
        var externo = new UpstreamFalso((nome, tipo, _) =>
        {
            const string alias = "alvo.example";
            if (voltou || caso == "cname")
                return MontarRespostaSimulada(1, nome, tipo, respostas:
                    [(nome, TipoRegistroDns.CNAME, 30, NomeWire(alias)), (alias, tipo, 30, [192, 0, 2, 80])]);
            return MontarRespostaSimulada(1, nome, tipo, tc: caso == "truncada", respostas:
                [(caso == "outra-pergunta" ? alias : nome, caso == "outra-familia" ? TipoRegistroDns.AAAA : tipo, 30,
                    caso == "outra-familia" ? IPAddress.Parse("2001:db8::1").GetAddressBytes() : [192, 0, 2, 80])]);
        });
        using var servidor = new ServidorDnsLocal(0, new RegrasFiltroDns(ListaPadrao.Carregar(false), null),
            externo, new CacheDns(new MonotonicoFalso(TimeSpan.Zero)));
        Assert.Equal(caso == "cname", servidor.VerificarResolucao());
        Assert.Equal(caso != "cname", servidor.FalhaEncaminhamento);
        voltou = true;
        Assert.True(servidor.VerificarResolucao());
        Assert.False(servidor.FalhaEncaminhamento);
    }

    private AplicadorDnsRede NovoDns(SistemaDnsRedeFalso rede, Action<string>? log = null) =>
        new(Path.Combine(_pasta, "dns.json"), ConfigServico.Dev, "teste.exe", rede, log, Path.Combine(_pasta, "coord.json"));

    private static readonly ConfiguracaoDnsInterface Dupla = new(10, "{A}", "Rede", true, false,
        ["192.0.2.1", "192.0.2.2"], true, false, ["2001:db8::1", "2001:db8::2"]);

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void R6_ReaplicarSalvaEscolhaMaisRecenteDeCadaFamilia(bool ipv4, bool auto)
    {
        var rede = new SistemaDnsRedeFalso([Dupla]);
        Assert.Equal(0, NovoDns(rede).Aplicar().Erros);
        var filtrada = rede.RetirarInterface(10);
        var escolha = ipv4
            ? filtrada with { Ipv4Dhcp = auto, ServidoresIpv4 = auto ? [] : ["192.0.2.99", "192.0.2.98"] }
            : filtrada with { Ipv6Dhcp = auto, ServidoresIpv6 = auto ? [] : ["2001:db8::99", "2001:db8::98"] };
        rede.InserirInterface(escolha with { Indice = 12 });
        Assert.Equal(0, NovoDns(rede).Aplicar().Erros);
        Assert.True(PlanejadorRedeDns.EstaApontandoParaFiltroLocal(rede.ObterInterface(12)));
        Assert.True(rede.FirewallAtivo(ConfigServico.Dev.NomeGrupoFirewall));
        Assert.Equal(0, NovoDns(rede).Reverter().Erros);
        var resultado = rede.ObterInterface(12);
        Assert.Equal(ipv4 && auto, resultado.Ipv4Dhcp);
        Assert.Equal(!ipv4 && auto, resultado.Ipv6Dhcp);
        Assert.Equal(ipv4 ? escolha.ServidoresIpv4 : Dupla.ServidoresIpv4, resultado.ServidoresIpv4);
        Assert.Equal(ipv4 ? Dupla.ServidoresIpv6 : escolha.ServidoresIpv6, resultado.ServidoresIpv6);
        Assert.False(NovoDns(rede).TemPendenciasDeLimpeza());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public void R6_RetornoComTerceiroPreservaEscolhaEDevolveSomenteFamiliaPropria(bool ipv4, bool auto)
    {
        var rede = new SistemaDnsRedeFalso([Dupla]);
        Assert.Equal(0, NovoDns(rede).Aplicar().Erros);
        var fora = rede.RetirarInterface(10);
        var outra = Dupla with { IdInterface = "{B}", ServidoresIpv4 = ["192.0.2.44"] };
        rede.InserirInterface(outra);
        Assert.True(NovoDns(rede).Reverter().Erros > 0);
        Assert.True(NovoDns(rede).TemPendenciasDeLimpeza());
        // A escolha estática contém só o primeiro dos dois servidores anteriores.
        var escolha = ipv4
            ? fora with { Ipv4Dhcp = auto, ServidoresIpv4 = auto ? [] : [Dupla.ServidoresIpv4[0]] }
            : fora with { Ipv6Dhcp = auto, ServidoresIpv6 = auto ? [] : [Dupla.ServidoresIpv6[0]] };
        rede.InserirInterface(escolha with { Indice = 12 });
        for (var i = 0; i < 2; i++)
        {
            Assert.True(NovoDns(rede).Reverter().Erros > 0);
            Assert.True(NovoDns(rede).TemPendenciasDeLimpeza());
            Assert.Same(outra, rede.ObterInterface(10));
            var resultado = rede.ObterInterface(12);
            Assert.Equal(ipv4 && auto, resultado.Ipv4Dhcp);
            Assert.Equal(!ipv4 && auto, resultado.Ipv6Dhcp);
            Assert.Equal(ipv4 ? escolha.ServidoresIpv4 : Dupla.ServidoresIpv4, resultado.ServidoresIpv4);
            Assert.Equal(ipv4 ? Dupla.ServidoresIpv6 : escolha.ServidoresIpv6, resultado.ServidoresIpv6);
        }
    }

    [Fact]
    public void R6_FamiliaAusenteNaoPerdeOriginalAteVoltar()
    {
        var rede = new SistemaDnsRedeFalso([Dupla]);
        Assert.Equal(0, NovoDns(rede).Aplicar().Erros);
        var fora = rede.RetirarInterface(10);
        rede.InserirInterface(fora with { Ipv6Suportado = false, Ipv6Dhcp = true, ServidoresIpv6 = [] });
        Assert.True(NovoDns(rede).Reverter().Erros > 0);
        var parcial = rede.RetirarInterface(10);
        Assert.False(parcial.Ipv6Suportado);
        Assert.Equal(Dupla.ServidoresIpv4, parcial.ServidoresIpv4);
        rede.InserirInterface(parcial with { Ipv6Suportado = true, Ipv6Dhcp = false, ServidoresIpv6 = ["::1"] });
        Assert.Equal(0, NovoDns(rede).Reverter().Erros);
        Assert.True(PlanejadorRedeDns.ConfiguracaoEquivalente(Dupla, rede.ObterInterface(10)));
    }

    [Fact]
    public void R6_RecusaOriginalDeFamiliaErradaAntesDeAlterarRede()
    {
        var invalida = Dupla with { ServidoresIpv6 = ["192.0.2.3"] };
        var rede = new SistemaDnsRedeFalso([invalida]);
        Assert.True(NovoDns(rede).Aplicar().Erros > 0);
        Assert.Same(invalida, rede.ObterInterface(10));
        Assert.False(rede.FirewallAtivo(ConfigServico.Dev.NomeGrupoFirewall));
    }

    [Fact]
    public void R6_ConflitoTransitorioDeLeituraDoManifesto()
    {
        var rede = new SistemaDnsRedeFalso([Dupla]);
        Assert.Equal(0, NovoDns(rede).Aplicar().Erros);
        var log = new List<string>();
        using var trava = File.Open(Path.Combine(_pasta, "dns.json"), FileMode.Open, FileAccess.Read, FileShare.None);
        var liberar = new Thread(() => { Thread.Sleep(75); trava.Dispose(); });
        liberar.Start();
        var resultado = NovoDns(rede, log.Add).Reverter();
        liberar.Join();
        Assert.Equal(0, resultado.Erros);
        Assert.Contains(log, l => l.Contains("dns.json") && l.Contains("ms"));
        Assert.True(PlanejadorRedeDns.ConfiguracaoEquivalente(Dupla, rede.ObterInterface(10)));
    }

    [Fact]
    public void W09_PacoteDns_LeEMontaConsultasERespostas_A_AAAA_CNAME_NXDOMAIN_CasoInsensivel()
    {
        var consultaA = PacoteDns.CriarConsulta(0x4A2B, "Sub.InStAgRaM.CoM", TipoRegistroDns.A);
        Assert.True(PacoteDns.TentarLer(consultaA, out var pA));
        Assert.Equal((ushort)0x4A2B, pA!.Id);
        Assert.False(pA.EhResposta);
        Assert.Single(pA.Perguntas);
        Assert.Equal("sub.instagram.com", pA.Perguntas[0].Nome);
        Assert.Equal(TipoRegistroDns.A, pA.Perguntas[0].Tipo);

        var respBloqA = PacoteDns.CriarRespostaBloqueio(consultaA, ttl: 2);
        Assert.True(PacoteDns.TentarLer(respBloqA, out var rA));
        Assert.True(rA!.EhResposta);
        Assert.Equal((ushort)0x4A2B, rA.Id);
        Assert.Equal((ushort)0, rA.CodigoResposta);
        Assert.Single(rA.Respostas);
        Assert.Equal(TipoRegistroDns.A, rA.Respostas[0].Tipo);
        Assert.Equal(IPAddress.Any, rA.Respostas[0].Endereco);

        var consultaAAAA = PacoteDns.CriarConsulta(0x1122, "WWW.YouTube.COM", TipoRegistroDns.AAAA);
        var respBloqAAAA = PacoteDns.CriarRespostaBloqueio(consultaAAAA, ttl: 2);
        Assert.True(PacoteDns.TentarLer(respBloqAAAA, out var rAAAA));
        Assert.Single(rAAAA!.Respostas);
        Assert.Equal(TipoRegistroDns.AAAA, rAAAA.Respostas[0].Tipo);
        Assert.Equal(IPAddress.IPv6Any, rAAAA.Respostas[0].Endereco);

        var nx = MontarRespostaSimulada(0x9988, "nao-existe.example.com", TipoRegistroDns.A, rcode: 3);
        Assert.True(PacoteDns.TentarLer(nx, out var pNx));
        Assert.Equal((ushort)3, pNx!.CodigoResposta);

        var upstreamSafe = MontarRespostaSimulada(
            0x3344,
            "forcesafesearch.google.com",
            TipoRegistroDns.A,
            respostas:
            [
                ("forcesafesearch.google.com", TipoRegistroDns.CNAME, 120, NomeWire("forcesafesearch.l.google.com")),
                ("forcesafesearch.l.google.com", TipoRegistroDns.A, 60, [216, 239, 38, 120])
            ]);
        Assert.True(PacoteDns.TentarLer(upstreamSafe, out var pSafe));
        Assert.Equal(2, pSafe!.Respostas.Count);
        Assert.Equal("forcesafesearch.l.google.com", pSafe.Respostas[0].AlvoDominio);
        Assert.Equal(IPAddress.Parse("216.239.38.120"), pSafe.Respostas[1].Endereco);

        var consultaGoogle = PacoteDns.CriarConsulta(0x5566, "www.google.com", TipoRegistroDns.A);
        var respRedirect = PacoteDns.CriarRespostaRedirecionamento(consultaGoogle, "forcesafesearch.google.com", pSafe.Respostas, ttlCname: 2);
        Assert.True(PacoteDns.TentarLer(respRedirect, out var pRed));
        Assert.Equal((ushort)0x5566, pRed!.Id);
        Assert.Equal(3, pRed.Respostas.Count);
        Assert.Equal(TipoRegistroDns.CNAME, pRed.Respostas[0].Tipo);
        Assert.Equal("forcesafesearch.google.com", pRed.Respostas[0].AlvoDominio);
        Assert.Equal(IPAddress.Parse("216.239.38.120"), pRed.Respostas[2].Endereco);
    }

    [Fact]
    public void W09_PacoteDns_TcpEnquadramentoETruncamentoUdp()
    {
        var consulta = PacoteDns.CriarConsulta(0x1234, "exemplo.com", TipoRegistroDns.TXT);
        var enq = PacoteDns.EnquadrarTcp(consulta);
        Assert.Equal(consulta.Length + 2, enq.Length);
        Assert.Equal((ushort)consulta.Length, PacoteDns.LerTamanhoTcp(enq.AsSpan(0, 2)));

        var grande = MontarRespostaSimulada(
            0x1234,
            "grande.example.com",
            TipoRegistroDns.TXT,
            respostas: Enumerable.Range(0, 15).Select(i => ("grande.example.com", TipoRegistroDns.TXT, 60u, new byte[40])).ToArray());
        Assert.True(grande.Length > 512);
        var truncada = PacoteDns.TruncarParaUdpSeNecessario(grande, 512);
        Assert.True(truncada.Length <= 512);
        Assert.True(PacoteDns.TentarLer(truncada, out var pTrunc));
        Assert.True(pTrunc!.Truncado);
        Assert.Empty(pTrunc.Respostas);
    }

    [Fact]
    public void W09_PacoteDns_ProtegeContraPonteiroCiclicoOuMalformado()
    {
        // Cabeçalho com 1 pergunta cujo QNAME tem ponteiro apontando para si mesmo (offset 12 = 0xC0 0x0C)
        var ciclico = new byte[] { 0x00, 0x01, 0x01, 0x00, 0x00, 0x01, 0, 0, 0, 0, 0, 0, 0xC0, 0x0C, 0x00, 0x01, 0x00, 0x01 };
        Assert.False(PacoteDns.TentarLer(ciclico, out _));
        Assert.False(PacoteDns.TentarLer([0x01, 0x02], out _));
    }

    [Fact]
    public void W09_ListaPornoStevenBlack_AnalisaFormatoHostsEConfereSha256()
    {
        var conteudo = string.Join("\n",
        [
            "# Title: StevenBlack/hosts with the porn extension",
            "# License: MIT",
            "127.0.0.1 localhost",
            "::1 localhost",
            "0.0.0.0 0.0.0.0",
            "0.0.0.0 Adult-Example.com # inline comment",
            "0.0.0.0 sub.bad-adult.org",
            "127.0.0.1 another-porn.net",
            "0.0.0.0 drive.google.com", // essencial nunca pode entrar
            "0.0.0.0 pubmed.ncbi.nlm.nih.gov" // essencial nunca pode entrar
        ]);
        var bytes = Encoding.UTF8.GetBytes(conteudo);
        var sha = ListaPornoStevenBlack.CalcularSha256(bytes);

        var r = ListaPornoStevenBlack.Analisar(bytes, sha256Esperado: sha);
        Assert.True(r.Valida, r.Erro);
        Assert.Equal(sha, r.Sha256);
        Assert.Contains("adult-example.com", r.Dominios);
        Assert.Contains("sub.bad-adult.org", r.Dominios);
        Assert.Contains("another-porn.net", r.Dominios);
        Assert.DoesNotContain("localhost", r.Dominios);
        Assert.DoesNotContain("drive.google.com", r.Dominios);
        Assert.DoesNotContain("pubmed.ncbi.nlm.nih.gov", r.Dominios);
    }

    [Fact]
    public void W09_ListaPornoStevenBlack_RejeitaHashIncorretoOuFormatoInvalido()
    {
        var bytes = Encoding.UTF8.GetBytes("0.0.0.0 adult-example.com\n");
        var errado = ListaPornoStevenBlack.Analisar(bytes, sha256Esperado: new string('0', 64));
        Assert.False(errado.Valida);
        Assert.Contains("SHA-256", errado.Erro!, StringComparison.OrdinalIgnoreCase);

        var html = Encoding.UTF8.GetBytes("<!DOCTYPE html><html><body>404 Not Found</body></html>");
        var rHtml = ListaPornoStevenBlack.Analisar(html);
        Assert.False(rHtml.Valida);
    }

    [Fact]
    public void W09_RegrasFiltroDns_BloqueiaListaPornoEssenciaisEBuscaSegura()
    {
        var padrao = ListaPadrao.Carregar(dev: false);
        var listaPorno = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "porno-teste.com", "drive.google.com" };
        var regras = new RegrasFiltroDns(padrao, listaPorno, padrao);

        Assert.Equal(AcaoFiltroDns.Bloquear, regras.Decidir("instagram.com").Acao);
        Assert.Equal(AcaoFiltroDns.Bloquear, regras.Decidir("deep.sub.instagram.com").Acao);
        Assert.Equal(AcaoFiltroDns.Bloquear, regras.Decidir("porno-teste.com").Acao);
        Assert.Equal(AcaoFiltroDns.Bloquear, regras.Decidir("sub.porno-teste.com").Acao);

        // Busca segura
        var g = regras.Decidir("WWW.Google.Com");
        Assert.Equal(AcaoFiltroDns.RedirecionarBuscaSegura, g.Acao);
        Assert.Equal("forcesafesearch.google.com", g.DestinoRedirecionamento);
        var b = regras.Decidir("www.bing.com");
        Assert.Equal(AcaoFiltroDns.RedirecionarBuscaSegura, b.Acao);
        Assert.Equal("strict.bing.com", b.DestinoRedirecionamento);

        // Essenciais nunca bloqueados
        foreach (var essencial in new[] { "drive.google.com", "docs.google.com", "lh3.googleusercontent.com", "googleusercontent.com", "google.com", "gmail.com", "whatsapp.com", "web.whatsapp.com", "pubmed.ncbi.nlm.nih.gov" })
        {
            var d = regras.Decidir(essencial);
            Assert.Equal(AcaoFiltroDns.RepassarUpstream, d.Acao);
            Assert.True(d.ModoFamilia);
        }

        // Pornografia desligada -> desliga lista pornô, categoria família e busca segura
        var semPorno = padrao.ComGrupoAtivo("pornografia", false);
        var regrasSemPorno = new RegrasFiltroDns(semPorno, listaPorno, padrao);
        Assert.Equal(AcaoFiltroDns.RepassarUpstream, regrasSemPorno.Decidir("porno-teste.com").Acao);
        var gSem = regrasSemPorno.Decidir("www.google.com");
        Assert.Equal(AcaoFiltroDns.RepassarUpstream, gSem.Acao);
        Assert.False(gSem.ModoFamilia);
    }

    [Fact]
    public void W09_RegrasFiltroDns_ConflitoDeRedirecionamento_PreferePadraoOuMaisAntigo_ENuncaDestinoInseguro()
    {
        var padrao = ListaPadrao.Carregar(dev: false);
        var listaComConflito = new ListaBloqueio
        {
            Grupos =
            [
                .. padrao.Grupos,
                new GrupoBloqueio
                {
                    Id = "personalizados",
                    Nome = "Adicionados",
                    Ativo = true,
                    Redirecionamentos =
                    [
                        new("www.google.com", "google.com"),
                        new("www.bing.com", "evil-bing.com")
                    ]
                }
            ]
        };

        var regras = new RegrasFiltroDns(listaComConflito, null, padrao);
        Assert.Equal("forcesafesearch.google.com", regras.Decidir("www.google.com").DestinoRedirecionamento);
        Assert.Equal("strict.bing.com", regras.Decidir("www.bing.com").DestinoRedirecionamento);

        // Validar() e ServicoLista.Adicionar() recusam redirecionamento duplicado para o mesmo 'de'
        Assert.NotEmpty(listaComConflito.Validar());
        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(30),
            new Relogios(new MonotonicoFalso(TimeSpan.FromHours(1)), new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = T0 }),
            Limites.Producao).Sessao!;
        var resAdd = new ServicoLista().Adicionar(padrao, ItemLista.Criar(TipoItem.Redirecionamento, "www.google.com=>google.com")!, sessao);
        Assert.False(resAdd.Aceita);
    }

    [Fact]
    public void W09_CacheDns_RespeitaTtlEReescreveId()
    {
        var mono = new MonotonicoFalso(TimeSpan.FromMinutes(1));
        var cache = new CacheDns(mono);
        var resp = MontarRespostaSimulada(0x1111, "example.com", TipoRegistroDns.A,
            respostas: [("example.com", TipoRegistroDns.A, 10, [93, 184, 216, 34])]);

        cache.Armazenar("example.com", TipoRegistroDns.A, modoFamilia: true, resp, ttlSegundos: 10);
        Assert.True(cache.TentarObter("example.com", TipoRegistroDns.A, modoFamilia: true, novoId: 0xABCD, out var hit));
        Assert.True(PacoteDns.TentarLer(hit, out var pHit));
        Assert.Equal((ushort)0xABCD, pHit!.Id);
        Assert.Equal(IPAddress.Parse("93.184.216.34"), pHit.Respostas[0].Endereco);

        // Modo diferente não acerta cache
        Assert.False(cache.TentarObter("example.com", TipoRegistroDns.A, modoFamilia: false, novoId: 0xABCD, out _));

        // Após expirar TTL (10 s), expira
        mono.Avancar(TimeSpan.FromSeconds(11));
        Assert.False(cache.TentarObter("example.com", TipoRegistroDns.A, modoFamilia: true, novoId: 0xABCD, out _));
    }

    [Fact]
    public async Task W09_ServidorDnsLocal_LoopbackEfemero_UdpETcp_BloqueioSafeSearchCacheER3()
    {
        var padrao = ListaPadrao.Carregar(dev: false);
        var porno = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "porno-local.test" };
        var regras = new RegrasFiltroDns(padrao, porno, padrao);
        var mono = new MonotonicoFalso(TimeSpan.FromMinutes(1));

        int chamadasUpstream = 0;
        var upstream = new UpstreamFalso((nome, tipo, familia) =>
        {
            Interlocked.Increment(ref chamadasUpstream);
            if (nome == "forcesafesearch.google.com" && tipo == TipoRegistroDns.A)
                return MontarRespostaSimulada(1, nome, tipo, respostas: [(nome, TipoRegistroDns.A, 120, [216, 239, 38, 120])]);
            if (nome == "example.com" && tipo == TipoRegistroDns.A)
                return MontarRespostaSimulada(1, nome, tipo, respostas: [(nome, TipoRegistroDns.A, 30, [93, 184, 216, 34])]);
            return MontarRespostaSimulada(1, nome, tipo, rcode: 3);
        });

        await using var srv = new ServidorDnsLocal(0, regras, upstream, new CacheDns(mono), _ => { });
        srv.GarantirIniciado();
        Assert.True(srv.EstaAtivo);
        var porta = srv.PortaUdp;
        Assert.True(porta > 0);

        // 1. UDP: domínio da lista pornô retorna 0.0.0.0
        var respPorno = await ConsultarUdpAsync(porta, "porno-local.test", TipoRegistroDns.A);
        Assert.Equal(IPAddress.Any, respPorno.Respostas[0].Endereco);

        // 2. TCP: domínio da lista ativa (instagram.com) retorna 0.0.0.0
        var respInstaTcp = await ConsultarTcpAsync(porta, "www.instagram.com", TipoRegistroDns.A);
        Assert.Equal(IPAddress.Any, respInstaTcp.Respostas[0].Endereco);

        // 3. UDP: www.google.com retorna CNAME forcesafesearch.google.com + IP 216.239.38.120
        var respSafe = await ConsultarUdpAsync(porta, "www.google.com", TipoRegistroDns.A);
        Assert.Equal(TipoRegistroDns.CNAME, respSafe.Respostas[0].Tipo);
        Assert.Equal("forcesafesearch.google.com", respSafe.Respostas[0].AlvoDominio);
        Assert.Equal(IPAddress.Parse("216.239.38.120"), respSafe.Respostas[1].Endereco);

        // 4. Cache: example.com 2x só chama upstream 1x
        var antes = chamadasUpstream;
        var ex1 = await ConsultarUdpAsync(porta, "example.com", TipoRegistroDns.A);
        var ex2 = await ConsultarTcpAsync(porta, "example.com", TipoRegistroDns.A);
        Assert.Equal(IPAddress.Parse("93.184.216.34"), ex1.Respostas[0].Endereco);
        Assert.Equal(IPAddress.Parse("93.184.216.34"), ex2.Respostas[0].Endereco);
        Assert.Equal(antes + 1, chamadasUpstream);

        // 5. R3: atualizar regras passa a bloquear imediatamente na próxima consulta (e limpa cache)
        var listaComExample = padrao.ComItem(ItemLista.Criar(TipoItem.Dominio, "example.com")!);
        srv.AtualizarRegras(new RegrasFiltroDns(listaComExample, porno, padrao));
        var exBloq = await ConsultarUdpAsync(porta, "example.com", TipoRegistroDns.A);
        Assert.Equal(IPAddress.Any, exBloq.Respostas[0].Endereco);
    }

    [Fact]
    public void W09_AplicadorDnsRede_AplicaERestauraDhcpEEstatico_ComManifestoEBackup()
    {
        var falso = new SistemaDnsRedeFalso(
        [
            new(10, "{GUID-1}", "Wi-Fi", true, true, [], true, true, []),
            new(11, "{GUID-2}", "Ethernet", true, false, ["8.8.8.8", "8.8.4.4"], true, false, ["2001:4860:4860::8888"])
        ]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados-dev") };
        var aplicador = new AplicadorDnsRede(
            Path.Combine(cfg.PastaDados, "dns-manifesto.json"),
            cfg,
            @"C:\Foco\Foco.Servico.exe",
            falso,
            _ => { },
            Path.Combine(_pasta, "coord", "dns-coordenacao.json"));

        aplicador.Aplicar();
        Assert.True(File.Exists(Path.Combine(cfg.PastaDados, "dns-manifesto.json")));
        Assert.True(File.Exists(Path.Combine(cfg.PastaDados, "dns-manifesto.backup.json")));
        Assert.True(falso.FirewallAtivo(cfg.NomeGrupoFirewall));
        Assert.Equal(["127.0.0.1"], falso.ObterInterface(10).ServidoresIpv4);
        Assert.Equal(["127.0.0.1"], falso.ObterInterface(11).ServidoresIpv4);

        // Reverter restaura exatamente DHCP na 10 e estático na 11, e remove grupo de firewall
        var rev = aplicador.Reverter();
        Assert.Equal(0, rev.Erros);
        Assert.True(rev.Alterou);
        Assert.True(falso.ObterInterface(10).Ipv4Dhcp);
        Assert.Empty(falso.ObterInterface(10).ServidoresIpv4);
        Assert.False(falso.ObterInterface(11).Ipv4Dhcp);
        Assert.Equal(["8.8.8.8", "8.8.4.4"], falso.ObterInterface(11).ServidoresIpv4);
        Assert.Equal(["2001:4860:4860::8888"], falso.ObterInterface(11).ServidoresIpv6);
        Assert.False(falso.FirewallAtivo(cfg.NomeGrupoFirewall));
        Assert.False(File.Exists(Path.Combine(cfg.PastaDados, "dns-manifesto.json")));
        Assert.False(File.Exists(Path.Combine(cfg.PastaDados, "dns-manifesto.backup.json")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("outra")]
    [InlineData("duplicada")]
    public void W09_Propriedade_PreservaTerceiros(string? caso)
    {
        const string grupo = "FocoBloqueadorDev";
        dynamic regra = new System.Dynamic.ExpandoObject();
        regra.Grouping = grupo;
        regra.Name = grupo + "-Block-Ext-UDP53";
        regra.Description = "terceiro";
        object[] inventario = [regra];
        if (caso == "duplicada")
        {
            dynamic propria = new System.Dynamic.ExpandoObject();
            propria.Name = regra.Name;
            propria.Grouping = grupo;
            propria.Description = "marca";
            Assert.Throws<InvalidOperationException>(() =>
                SistemaDnsRedeWindows.SelecionarParaRemocao(grupo, new object[] { regra, propria }, "marca"));
            return;
        }
        Assert.Throws<InvalidOperationException>(() =>
            SistemaDnsRedeWindows.SelecionarParaRemocao(grupo, inventario, caso));
        regra.Grouping = "Terceiro";
        Assert.Empty(SistemaDnsRedeWindows.SelecionarParaRemocao(grupo, inventario, caso));
        regra.Grouping = grupo;
        regra.Description = "marca";
        Assert.Single(SistemaDnsRedeWindows.SelecionarParaRemocao(grupo, inventario, "marca"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void W09_Propriedade_Escopo(bool restringirTipo)
    {
        dynamic regra = new System.Dynamic.ExpandoObject();
        regra.Enabled = true;
        regra.Action = 0;
        regra.Protocol = 17;
        regra.Direction = 2;
        regra.Profiles = int.MaxValue;
        regra.ApplicationName = null;
        regra.RemotePorts = "53";
        regra.RemoteAddresses = "192.0.2.53";
        regra.LocalAddresses = "*";
        regra.LocalPorts = "*";
        regra.serviceName = null;
        regra.InterfaceTypes = "All";
        regra.Interfaces = null;
        var esp = new SistemaDnsRedeWindows.EspecificacaoRegraFw("teste", 0, 17, "53", "192.0.2.53", null);
        Assert.True(SistemaDnsRedeWindows.Corresponde((object)regra, esp));
        regra.RemoteAddresses = "192.0.2.53/255.255.255.0";
        Assert.False(SistemaDnsRedeWindows.Corresponde((object)regra, esp));
        regra.RemoteAddresses = "192.0.2.53/255.255.255.255";
        Assert.True(SistemaDnsRedeWindows.Corresponde((object)regra, esp));
        if (restringirTipo) regra.InterfaceTypes = "Wireless";
        else regra.Interfaces = new[] { "outra" };
        Assert.False(SistemaDnsRedeWindows.Corresponde((object)regra, esp));
    }

    [Fact]
    public void W09_AplicadorDnsRede_SemManifestoRemoveRegraFocoEPreservaLoopback()
    {
        var falso = new SistemaDnsRedeFalso(
        [
            new(10, "{GUID-1}", "Wi-Fi", true, false, ["127.0.0.1"], true, false, ["::1"])
        ]);
        falso.GarantirRegrasFirewall(ConfigServico.Dev.NomeGrupoFirewall, @"C:\Foco\Foco.Servico.exe");

        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados-dev") };
        var aplicador = new AplicadorDnsRede(
            Path.Combine(cfg.PastaDados, "dns-manifesto.json"),
            cfg,
            @"C:\Foco\Foco.Servico.exe",
            falso,
            _ => { },
            Path.Combine(_pasta, "coord", "dns-coordenacao.json"));

        var rev = aplicador.Reverter();
        Assert.Equal(0, rev.Erros);
        Assert.Equal(["127.0.0.1"], falso.ObterInterface(10).ServidoresIpv4);
        Assert.Equal(["::1"], falso.ObterInterface(10).ServidoresIpv6);
        Assert.False(falso.FirewallAtivo(cfg.NomeGrupoFirewall));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void W09_R2_AplicadorDnsRede_PreservaDnsLoopbackPreexistente(bool aplicarSessao)
    {
        var original = new ConfiguracaoDnsInterface(
            10, "{GUID-1}", "Ethernet", true, false, ["127.0.0.2", "192.0.2.53"], true, false, ["::1"]);
        var rede = new SistemaDnsRedeFalso([original]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados-dev") };
        var aplicador = new AplicadorDnsRede(
            Path.Combine(cfg.PastaDados, "dns-manifesto.json"),
            cfg,
            @"C:\Foco\Foco.Servico.exe",
            rede,
            _ => { },
            Path.Combine(_pasta, "coord", "dns-coordenacao.json"));

        if (aplicarSessao)
            aplicador.Aplicar();

        var resultado = aplicador.Reverter();

        var atual = rede.ObterInterface(original.Indice);
        Assert.Equal(0, resultado.Erros);
        Assert.Equal(original.Ipv4Dhcp, atual.Ipv4Dhcp);
        Assert.Equal(original.ServidoresIpv4, atual.ServidoresIpv4);
        Assert.Equal(original.Ipv6Dhcp, atual.Ipv6Dhcp);
        Assert.Equal(original.ServidoresIpv6, atual.ServidoresIpv6);
        Assert.False(rede.FirewallAtivo(cfg.NomeGrupoFirewall));
    }

    [Fact]
    public void W09_R2_AplicadorDnsRede_RestauraPlacaReconectadaPeloGuid()
    {
        var original = new ConfiguracaoDnsInterface(
            10, "{GUID-1}", "Ethernet", true, false, ["192.0.2.53"], false, true, []);
        var rede = new SistemaDnsRedeFalso([original]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados-dev") };
        var manifesto = Path.Combine(cfg.PastaDados, "dns-manifesto.json");
        var aplicador = new AplicadorDnsRede(
            manifesto, cfg, @"C:\Foco\Foco.Servico.exe", rede, _ => { },
            Path.Combine(_pasta, "coord", "dns-coordenacao.json"));
        aplicador.Aplicar();
        var desconectada = rede.RetirarInterface(10);
        var outra = new ConfiguracaoDnsInterface(
            10, "{GUID-2}", "Wi-Fi", true, false, ["192.0.2.54"], false, true, []);
        rede.InserirInterface(outra);

        aplicador.Reverter();

        Assert.True(File.Exists(manifesto));
        Assert.Equal(outra.ServidoresIpv4, rede.ObterInterface(10).ServidoresIpv4);
        rede.InserirInterface(desconectada with { Indice = 11 });

        Assert.Equal(0, aplicador.Reverter().Erros);
        Assert.Equal(original.ServidoresIpv4, rede.ObterInterface(11).ServidoresIpv4);
        Assert.Equal(outra.ServidoresIpv4, rede.ObterInterface(10).ServidoresIpv4);
        Assert.False(File.Exists(manifesto));
    }

    [Fact]
    public void W09_R2_AplicadorDnsRede_RestauracaoParcialPreservaManifestoERepete()
    {
        var original = new ConfiguracaoDnsInterface(
            10, "{GUID-1}", "Ethernet", true, false, ["192.0.2.53", "192.0.2.54"], true, false, ["2001:db8::53"]);
        var rede = new SistemaDnsRedeFalso([original]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados-dev") };
        var manifesto = Path.Combine(cfg.PastaDados, "dns-manifesto.json");
        var aplicador = new AplicadorDnsRede(
            manifesto, cfg, @"C:\Foco\Foco.Servico.exe", rede, _ => { },
            Path.Combine(_pasta, "coord", "dns-coordenacao.json"));
        aplicador.Aplicar();
        rede.SimularRestauracaoParcial = true;

        Assert.True(aplicador.Reverter().Erros > 0);
        Assert.True(File.Exists(manifesto));

        rede.SimularRestauracaoParcial = false;
        Assert.Equal(0, aplicador.Reverter().Erros);
        Assert.Equal(original.ServidoresIpv4, rede.ObterInterface(10).ServidoresIpv4);
        Assert.Equal(original.ServidoresIpv6, rede.ObterInterface(10).ServidoresIpv6);
        Assert.False(File.Exists(manifesto));
    }

    [Theory]
    [InlineData("sem-coordenacao")]
    [InlineData("antes-de-confirmar")]
    [InlineData("originais-ilegíveis")]
    [InlineData("coordenacao-vazia")]
    public void R4_InterrupcaoPreservaEscolhaPosterior(string cenario)
    {
        var original = new ConfiguracaoDnsInterface(10, "{A}", "A", true, false, ["192.0.2.53"], false, true, []);
        var rede = new SistemaDnsRedeFalso([original]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados") };
        var coord = Path.Combine(_pasta, "coord.json");
        var man = Path.Combine(cfg.PastaDados, "dns.json");
        var bak = Path.Combine(cfg.PastaDados, "dns.backup.json");
        AplicadorDnsRede Novo() => new(man, cfg, "fake.exe", rede, caminhoCoordenacao: coord);
        Assert.Equal(0, Novo().Aplicar().Erros);
        var integra = File.ReadAllText(coord);
        var filtrada = rede.ObterInterface(10);
        if (cenario == "coordenacao-vazia")
        {
            var estado = System.Text.Json.Nodes.JsonNode.Parse(integra)!;
            estado["Interfaces"] = new System.Text.Json.Nodes.JsonArray();
            File.WriteAllText(coord, estado.ToJsonString());
        }
        else if (cenario == "originais-ilegíveis")
        {
            File.Delete(coord);
            File.WriteAllText(man, "{");
            File.WriteAllText(bak, "{");
        }
        else
        {
            // A escrita no adaptador teve efeito, mas o arquivo ainda indica pendência.
            rede.RestaurarDnsInterface(original);
            rede.RestaurarDnsInterface(original with { ServidoresIpv4 = ["192.0.2.99"] });
            if (cenario == "sem-coordenacao") File.Delete(coord);
        }
        var escolha = rede.ObterInterface(10);
        for (var tentativa = 0; tentativa < 2; tentativa++)
        {
            Assert.True(Novo().Reverter().Erros > 0);
            Assert.True(Novo().TemPendenciasDeLimpeza());
            Assert.Equal(escolha.ServidoresIpv4, rede.ObterInterface(10).ServidoresIpv4);
        }
        // A reconciliação exige uma origem confiável. Não adivinhar a preferência.
        File.WriteAllText(coord, integra);
        rede.RestaurarDnsInterface(filtrada);
        Assert.Equal(0, Novo().Reverter().Erros);
        Assert.False(Novo().TemPendenciasDeLimpeza());
        Assert.Equal(original.ServidoresIpv4, rede.ObterInterface(10).ServidoresIpv4);
    }

    [Theory]
    [InlineData("aplicar")]
    [InlineData("residual")]
    [InlineData("ausente")]
    [InlineData("coord")]
    [InlineData("manifesto")]
    [InlineData("truncado")]
    [InlineData("incompleto")]
    [InlineData("obsoleto")]
    public void W09_R3_Recuperacao(string falha)
    {
        var placa = new ConfiguracaoDnsInterface(10, "{A}", "A", true, false, ["192.0.2.53"], false, true, []);
        var rede = new SistemaDnsRedeFalso([placa, placa with { Indice = 11, IdInterface = "{B}" }]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados") };
        AplicadorDnsRede Novo() => new(Path.Combine(cfg.PastaDados, "dns.json"), cfg,
            @"C:\Foco\Foco.Servico.exe", rede, caminhoCoordenacao: Path.Combine(_pasta, "coord.json"));
        var dns = Novo();
        if (falha == "aplicar")
        {
            rede.IgnorarLoopback = true;
            Assert.True(dns.Aplicar().Erros > 0);
            Assert.False(rede.FirewallAtivo(cfg.NomeGrupoFirewall));
            rede.IgnorarLoopback = false;
        }
        Assert.Equal(0, dns.Aplicar().Erros);
        if (falha == "residual")
        {
            rede.IgnorarRemocao = true;
            Assert.True(dns.Reverter().Erros > 0);
            Assert.True(PlanejadorRedeDns.EstaApontandoParaFiltroLocal(rede.ObterInterface(10)));
            rede.IgnorarRemocao = false;
        }
        if (falha == "obsoleto")
        {
            var caminho = Path.Combine(_pasta, "coord.json");
            File.WriteAllText(caminho, File.ReadAllText(caminho).Replace("\"Dev\"", "\"Dev\", \"Producao\""));
        }
        if (falha is "ausente" or "coord" or "manifesto" or "truncado" or "incompleto")
        {
            var man = Path.Combine(cfg.PastaDados, "dns.json");
            var bak = Path.Combine(cfg.PastaDados, "dns.backup.json");
            var velho = File.ReadAllText(man);
            var copia = File.ReadAllText(bak);
            var b = rede.RetirarInterface(11);
            Assert.True(dns.Reverter().Erros > 0);
            if (falha == "coord") File.WriteAllText(man, velho);
            if (falha != "ausente") File.WriteAllText(bak, copia);
            Assert.Equal(placa.ServidoresIpv4, rede.RetirarInterface(10).ServidoresIpv4);
            placa = placa with { ServidoresIpv4 = ["192.0.2.99"] };
            rede.InserirInterface(placa);
            rede.InserirInterface(b);
            if (falha is "truncado" or "incompleto")
            {
                // A já foi devolvida. Mesmo com réplicas antigas, preservar a escolha nova
                // até recuperar a coordenação válida e devolver somente B.
                var caminho = Path.Combine(_pasta, "coord.json");
                var valida = File.ReadAllText(caminho);
                var invalida = falha == "truncado" ? "{" : """{"Versao":1,"AmbientesAtivos":["Dev"]}""";
                File.WriteAllText(man, velho);
                File.WriteAllText(caminho, invalida);
                for (var i = 0; i < 2; i++)
                {
                    Assert.True(Novo().Reverter().Erros > 0);
                    Assert.True(Novo().TemPendenciasDeLimpeza());
                    Assert.Equal(placa.ServidoresIpv4, rede.ObterInterface(10).ServidoresIpv4);
                    Assert.Equal(invalida, File.ReadAllText(caminho));
                }
                File.WriteAllText(caminho, valida);
            }
        }
        Assert.Equal(0, Novo().Reverter().Erros);
        Assert.False(dns.TemPendenciasDeLimpeza());
        Assert.Equal(placa.ServidoresIpv4, rede.ObterInterface(10).ServidoresIpv4);
        Assert.Equal("192.0.2.53", Assert.Single(rede.ObterInterface(11).ServidoresIpv4));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void R4_TrocaSemEntregaImplicita(bool primeiroDev)
    {
        var original = new ConfiguracaoDnsInterface(10, "{A}", "A", true, false, ["192.0.2.53"], false, true, []);
        var rede = new SistemaDnsRedeFalso([original]);
        AplicadorDnsRede Novo(bool dev) => new(Path.Combine(_pasta, dev ? "dev.json" : "prod.json"),
            ConfigServico.Para(dev), "fake.exe", rede, caminhoCoordenacao: Path.Combine(_pasta, "coord.json"));
        Assert.Equal(0, Novo(primeiroDev).Aplicar().Erros);
        Assert.True(Novo(!primeiroDev).Aplicar().Erros > 0);
        Assert.False(rede.FirewallAtivo(ConfigServico.Para(!primeiroDev).NomeGrupoFirewall));
        Assert.Equal(0, Novo(primeiroDev).Reverter().Erros);
        Assert.True(PlanejadorRedeDns.ConfiguracaoEquivalente(original, rede.ObterInterface(10)));
        Assert.Equal(0, Novo(!primeiroDev).Aplicar().Erros);
        Assert.Equal(0, Novo(!primeiroDev).Reverter().Erros);
        Assert.True(PlanejadorRedeDns.ConfiguracaoEquivalente(original, rede.ObterInterface(10)));
    }

    [Fact]
    public async Task R4_Contencao()
    {
        var caminho = Path.Combine(_pasta, "coord.json");
        var cfg = ConfigServico.Dev with { PastaDados = _pasta };
        var rede = new SistemaDnsRedeFalso([new(10, "{A}", "A", true, true, [], false, false, [])]);
        var dns = new AplicadorDnsRede(Path.Combine(_pasta,"dns.json"), cfg, "fake.exe", rede, caminhoCoordenacao: caminho);
        Assert.Equal(0, dns.Aplicar().Erros);
        Task<ResultadoDnsRede> tarefa;
        using (File.Open(caminho + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            tarefa = Task.Run(dns.Reverter);
            await Task.Delay(5500);
            Assert.True(rede.FirewallAtivo(cfg.NomeGrupoFirewall));
        }
        Assert.Equal(0, (await tarefa).Erros);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("nova")]
    public void R4_Legado(string? marca)
    {
        const string grupo = "FocoBloqueadorDev";
        dynamic regra = new System.Dynamic.ExpandoObject();
        regra.Grouping = grupo;
        regra.Name = grupo + "-Block-Ext-UDP53";
        regra.Description = "";
        Assert.Throws<InvalidOperationException>(() =>
            SistemaDnsRedeWindows.SelecionarParaRemocao(grupo, new object[] { regra }, marca));
    }

    [Fact]
    public void R5_OfflineRecusaEstadoIncertoEPreservaOriginais()
    {
        var arq = Path.Combine(_pasta, "hosts");
        var cfg = ConfigServico.Producao with { PastaDados = _pasta };
        File.WriteAllText(arq, "# local\n");
        var h = new AplicadorHosts(arq, Path.Combine(_pasta, "backup"), new MontadorHosts(MarcadoresHosts.Producao), () => { });
        var rede = new SistemaDnsRedeFalso([new(10, "{A}", "A", true, false, ["192.0.2.55"], true, true, [])]);
        var dns = new AplicadorDnsRede(Path.Combine(_pasta, "dns-manifesto.json"), cfg, @"C:\Foco\Foco.Servico.exe", rede,
            caminhoCoordenacao: Path.Combine(_pasta, "coord", "dns-coordenacao.json"));
        int Operar(bool reparar = true, bool parado = true) =>
            RecuperacaoOffline.ConferirOuReparar(_pasta, reparar, () => parado, h, dns);
        Assert.Equal(0, Operar(false));
        h.Aplicar(["example.org"]);
        Assert.Equal(0, dns.Aplicar().Erros);
        Assert.Equal(1, Operar(false));
        Assert.Equal(2, Operar(parado: false));
        var sessao = new RepositorioSessao(cfg.ArquivoSessao);
        File.WriteAllText(cfg.ArquivoSessao, "{");
        Assert.Equal(2, Operar());
        sessao.Salvar(new(T0, T0.AddMinutes(5), 300, T0));
        Assert.Equal(2, Operar());
        sessao.Salvar(new(T0, T0.AddMinutes(5), 300, T0.AddMinutes(5)));
        var agenda = new RepositorioAgenda(Path.Combine(_pasta, "agenda.json"));
        agenda.Salvar(new(new([new([1], "08:00", "09:00", true)]), T0, false));
        Assert.Equal(2, Operar());
        Assert.True(h.EstaAplicado());
        Assert.True(rede.FirewallAtivo(cfg.NomeGrupoFirewall));
        agenda.Salvar(new(new([]), T0, false));
        rede.IgnorarRemocao = true;
        Assert.Equal(1, Operar());
        Assert.True(h.EstaAplicado());
        rede.IgnorarRemocao = false;
        Assert.Equal(0, Operar());
        Assert.Equal(["192.0.2.55"], rede.ObterInterface(10).ServidoresIpv4);
        Assert.Equal("# local\n", File.ReadAllText(arq));
        var data = File.GetLastWriteTimeUtc(arq);
        Assert.Equal(0, Operar());
        Assert.Equal(data, File.GetLastWriteTimeUtc(arq));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void W09_R2_MotorServico_FalhaNoFimMantemDnsSemFiltroAteRestaurar(bool excecao)
    {
        var hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\r\n");
        var rede = new SistemaDnsRedeFalso(
            [new(10, "{GUID-1}", "Ethernet", true, false, ["192.0.2.53", "192.0.2.54"], true, false, ["2001:db8::53"])]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados") };
        var dns = new AplicadorDnsRede(
            Path.Combine(cfg.PastaDados, "dns-manifesto.json"), cfg, @"C:\Foco\Foco.Servico.exe", rede,
            caminhoCoordenacao: Path.Combine(_pasta, "coord", "dns-coordenacao.json"));
        var servidor = new ServidorDnsLocalFalso();
        var monotono = new MonotonicoFalso(TimeSpan.FromHours(1));
        var sistema = new SistemaFalso { AgoraUtc = T0 };
        var horaRede = new RedeFalsa { Hora = T0 };
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(hosts, Path.Combine(_pasta, "hosts.bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(monotono, sistema, horaRede),
            Limites.Producao,
            () => ListaPadrao.Carregar(dev: false),
            _ => { },
            servidorDns: servidor,
            dnsRede: dns);

        var duracao = TimeSpan.FromMinutes(30);
        motor.IniciarSessao(duracao);
        Assert.True(servidor.EstaAtivo);
        servidor.SimularQueda();
        using var bloqueio = excecao ? File.Open(Path.Combine(cfg.PastaDados, "dns-manifesto.json"),
            FileMode.Open, FileAccess.Read, FileShare.None) : null;
        rede.SimularRestauracaoParcial = !excecao;
        var avancar = duracao + TimeSpan.FromSeconds(1);
        monotono.Avancar(avancar);
        sistema.AgoraUtc += avancar;
        horaRede.Hora += avancar;

        motor.Tick();

        Assert.False(motor.Status().Ativa);
        Assert.True(dns.TemPendenciasDeLimpeza());
        Assert.True(servidor.EstaAtivo);
        Assert.Equal(AcaoFiltroDns.RepassarUpstream, servidor.RegrasAtuais!.Decidir("instagram.com").Acao);
        Assert.False(servidor.RegrasAtuais.UsarCategoriaPornografia);

        bloqueio?.Dispose();
        rede.SimularRestauracaoParcial = false;
        motor.Tick();
        Assert.False(dns.TemPendenciasDeLimpeza());
        Assert.False(servidor.EstaAtivo);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task W09_StatusDuranteRedeLenta(bool fim)
    {
        var mono = new MonotonicoFalso(TimeSpan.FromHours(1));
        var sistema = new SistemaFalso { AgoraUtc = T0 };
        var hora = new RedeFalsa { Hora = T0 };
        var hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\r\n");
        var rede = new SistemaDnsRedeFalso([new(10, "{A}", "A", true, true, [], false, false, [])]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados") };
        var dns = new AplicadorDnsRede(Path.Combine(cfg.PastaDados, "dns.json"), cfg, @"C:\Foco\Foco.Servico.exe", rede);
        var motor = new MotorServico(_pasta,
            new AplicadorHosts(hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(mono, sistema, hora), Limites.Producao, () => ListaPadrao.Carregar(false), _ => { },
            servidorDns: new ServidorDnsLocalFalso(), dnsRede: dns);
        void Iniciar() => Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        void Expirar()
        {
            var tempo = TimeSpan.FromMinutes(11);
            mono.Avancar(tempo);
            sistema.AgoraUtc += tempo;
            hora.Hora += tempo;
        }
        if (fim) { Iniciar(); Expirar(); }
        var entrou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var liberar = new ManualResetEventSlim();
        rede.AoLimpar = () => { entrou.TrySetResult(); liberar.Wait(TimeSpan.FromSeconds(10)); };
        var ciclo = Task.Run(() => { if (fim) motor.Tick(); else Iniciar(); });
        try
        {
            await entrou.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var status = await Task.Run(motor.Status).WaitAsync(TimeSpan.FromSeconds(1));
            Assert.Equal(!fim, status.Ativa);
        }
        finally
        {
            liberar.Set();
            await ciclo;
        }
        if (!fim)
        {
            Expirar();
            using (File.Open(Path.Combine(_pasta, "sessao.json.tmp"), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                Assert.Throws<IOException>(motor.Tick);
                Assert.True(rede.ObterInterface(10).Ipv4Dhcp);
            }
            motor.Tick();
        }
        Assert.False(dns.TemPendenciasDeLimpeza());
        Assert.True(rede.ObterInterface(10).Ipv4Dhcp);
    }

    [Fact]
    public async Task W09_ConsultaSemFiltroEnquantoFirewallPendente()
    {
        var mono = new MonotonicoFalso(TimeSpan.FromHours(1));
        var sistema = new SistemaFalso { AgoraUtc = T0 };
        var hora = new RedeFalsa { Hora = T0 };
        var hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\r\n");
        var rede = new SistemaDnsRedeFalso([new(10, "{A}", "A", true, true, [], false, false, [])]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados") };
        var dns = new AplicadorDnsRede(Path.Combine(cfg.PastaDados, "dns.json"), cfg, @"C:\Foco\Foco.Servico.exe", rede);
        var externo = new UpstreamFalso((dominio, tipo, familia) => familia && dominio != "drive.google.com" ? null :
            MontarRespostaSimulada(1, dominio, tipo, respostas: [(dominio, tipo, 30, [192, 0, 2, 80])]));
        var lista = ListaPadrao.Carregar(false);
        await using var srv = new ServidorDnsLocal(0, new RegrasFiltroDns(lista, null), externo, new CacheDns(mono));
        var motor = new MotorServico(_pasta,
            new AplicadorHosts(hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(mono, sistema, hora), Limites.Producao, () => lista, _ => { },
            servidorDns: srv, dnsRede: dns);
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        async Task<IPAddress?> Resolver() =>
            Assert.Single((await ConsultarUdpAsync(srv.PortaUdp, "instagram.com", TipoRegistroDns.A)).Respostas).Endereco;
        Assert.Equal(IPAddress.Any, await Resolver());
        rede.IgnorarRemocao = true;
        var tempo = TimeSpan.FromMinutes(11);
        mono.Avancar(tempo);
        sistema.AgoraUtc += tempo;
        hora.Hora += tempo;
        motor.Tick();
        Assert.True(PlanejadorRedeDns.EstaApontandoParaFiltroLocal(rede.ObterInterface(10)));
        Assert.Equal(IPAddress.Parse("192.0.2.80"), await Resolver());
        rede.IgnorarRemocao = false;
        motor.Tick();
        Assert.True(rede.ObterInterface(10).Ipv4Dhcp);
        Assert.False(srv.EstaAtivo);
        Assert.False(dns.TemPendenciasDeLimpeza());
    }

    [Theory]
    [InlineData("normal.example")]
    [InlineData("www.google.com")]
    public async Task W09_SaudeDoEncaminhamento(string nome)
    {
        var mono = new MonotonicoFalso(TimeSpan.FromHours(1));
        var sistema = new SistemaFalso { AgoraUtc = T0 };
        var hora = new RedeFalsa { Hora = T0 };
        var hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\r\n");
        var rede = new SistemaDnsRedeFalso([new(10, "{A}", "A", true, true, [], false, false, [])]);
        var cfg = ConfigServico.Dev with { PastaDados = Path.Combine(_pasta, "dados") };
        var dns = new AplicadorDnsRede(Path.Combine(cfg.PastaDados, "dns.json"), cfg, @"C:\Foco\Foco.Servico.exe", rede);
        var voltou = false;
        var externo = new UpstreamFalso((dominio, tipo, _) => voltou && dominio == "drive.google.com"
            ? MontarRespostaSimulada(1, dominio, tipo, respostas: [(dominio, tipo, 30, [192, 0, 2, 80])])
            : dominio == "negativo.example"
            ? MontarRespostaSimulada(1, dominio, tipo, rcode: 3) : null);
        var lista = ListaPadrao.Carregar(false);
        await using var srv = new ServidorDnsLocal(0, new RegrasFiltroDns(lista, null), externo, new CacheDns(mono));
        var motor = new MotorServico(_pasta,
            new AplicadorHosts(hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(mono, sistema, hora), Limites.Producao, () => lista, _ => { },
            servidorDns: srv, dnsRede: dns);
        Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(10)).Aceita);
        async Task<ushort> Codigo(string alvo) =>
            (await ConsultarUdpAsync(srv.PortaUdp, alvo, TipoRegistroDns.A)).CodigoResposta;
        Assert.Equal(2, await Codigo(nome));
        Assert.True(srv.EstaAtivo);
        Assert.True(motor.Status().DnsIncompleto);
        Assert.Equal(0, await Codigo("instagram.com"));
        Assert.True(motor.Status().DnsIncompleto);
        Assert.Equal(3, await Codigo("negativo.example"));
        Assert.True(motor.Status().DnsIncompleto);
        Assert.True(rede.ObterInterface(10).Ipv4Dhcp);
        Assert.False(rede.FirewallAtivo(cfg.NomeGrupoFirewall));
        voltou = true;
        motor.Tick();
        Assert.True(PlanejadorRedeDns.EstaApontandoParaFiltroLocal(rede.ObterInterface(10)));
        Assert.False(motor.Status().DnsIncompleto);
        Assert.Equal(2, await Codigo(nome));
        var tempo = TimeSpan.FromMinutes(11);
        mono.Avancar(tempo);
        sistema.AgoraUtc += tempo;
        hora.Hora += tempo;
        motor.Tick();
        Assert.True(rede.ObterInterface(10).Ipv4Dhcp);
        Assert.False(srv.EstaAtivo);
        Assert.False(motor.Status().DnsIncompleto);
    }

    [Fact]
    public void W09_MotorServico_FalhaNoFiltroDns_RestauraDnsEFirewall_EReiniciaQuandoCaiNaSessao()
    {
        var hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\r\n");
        var falsoRede = new SistemaDnsRedeFalso([new(10, "{GUID-1}", "Wi-Fi", true, true, [], false, false, [])]);
        var cfg = ConfigServico.Dev with { PastaDados = _pasta };
        var dnsRede = new AplicadorDnsRede(Path.Combine(_pasta, "dns-manifesto.json"), cfg, @"C:\Foco\Foco.Servico.exe", falsoRede, _ => { });
        var srvDnsFalso = new ServidorDnsLocalFalso { FalharAoIniciar = false };

        var mensagens = new List<string>();
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(hosts, Path.Combine(_pasta, "hosts.bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.FromHours(1)), new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = T0 }),
            Limites.Producao,
            () => ListaPadrao.Carregar(dev: false),
            mensagens.Add,
            servidorDns: srvDnsFalso,
            dnsRede: dnsRede);

        motor.IniciarSessao(TimeSpan.FromMinutes(30));
        Assert.True(srvDnsFalso.EstaAtivo);
        Assert.Equal(["127.0.0.1"], falsoRede.ObterInterface(10).ServidoresIpv4);
        Assert.True(falsoRede.FirewallAtivo(cfg.NomeGrupoFirewall));

        srvDnsFalso.FalhaEncaminhamento = true;
        motor.Tick();
        Assert.True(falsoRede.FirewallAtivo(cfg.NomeGrupoFirewall));
        motor.Tick();
        Assert.True(falsoRede.ObterInterface(10).Ipv4Dhcp);
        Assert.False(falsoRede.FirewallAtivo(cfg.NomeGrupoFirewall));
        Assert.True(motor.Status().DnsIncompleto);
        srvDnsFalso.FalhaEncaminhamento = false;
        motor.Tick();
        Assert.True(falsoRede.FirewallAtivo(cfg.NomeGrupoFirewall));

        // Simula queda do filtro DNS durante sessão ativa -> Tick reinicia automaticamente
        srvDnsFalso.SimularQueda();
        Assert.False(srvDnsFalso.EstaAtivo);
        motor.Tick();
        Assert.True(srvDnsFalso.EstaAtivo);
        Assert.Equal(["127.0.0.1"], falsoRede.ObterInterface(10).ServidoresIpv4);

        mensagens.Clear();
        // Simula impossibilidade de religar o filtro DNS -> falha segura restaura DNS original e remove firewall (R4)
        srvDnsFalso.SimularQueda();
        srvDnsFalso.FalharAoIniciar = true;
        falsoRede.IgnorarRemocao = true;
        motor.Tick();
        Assert.DoesNotContain(mensagens, m => m.Contains("DNS original e firewall restaurados"));
        Assert.Contains(mensagens, m => m.Contains("pendente"));
        falsoRede.IgnorarRemocao = false;
        motor.Tick();
        Assert.False(srvDnsFalso.EstaAtivo);
        Assert.True(falsoRede.ObterInterface(10).Ipv4Dhcp);
        Assert.False(falsoRede.FirewallAtivo(cfg.NomeGrupoFirewall));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void W09_VigiaServico_BloqueioExpiraComServicoParado_LimpaDnsEFirewall_R4(bool dependeDoDns)
    {
        var pastaDados = Path.Combine(_pasta, "dados");
        Directory.CreateDirectory(pastaDados);
        var hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\r\n");

        // Sessão já expirada no disco
        var mono = new MonotonicoFalso(TimeSpan.FromHours(1));
        var rel = new Relogios(mono, new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = T0 });
        var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(10), rel, Limites.Producao).Sessao!;
        new RepositorioSessao(Path.Combine(pastaDados, "sessao.json")).Salvar(sessao.GerarEstado());
        var hora = new RedeFalsa { Hora = dependeDoDns ? null : T0.AddMinutes(20) };
        var relExpirado = new Relogios(new MonotonicoFalso(TimeSpan.FromHours(2)), new SistemaFalso { AgoraUtc = T0.AddMinutes(20) }, hora);

        var cfg = ConfigServico.Dev with { PastaDados = pastaDados };
        var falsoDns = new SistemaDnsRedeFalso([new(10, "{GUID-1}", "Wi-Fi", true, true, [], false, false, [])]);
        var dnsRede = new AplicadorDnsRede(Path.Combine(pastaDados, "dns-manifesto.json"), cfg, @"C:\Foco\Foco.Servico.exe", falsoDns, _ => { });
        dnsRede.Aplicar();
        Assert.Equal(["127.0.0.1"], falsoDns.ObterInterface(10).ServidoresIpv4);
        Assert.True(falsoDns.FirewallAtivo(cfg.NomeGrupoFirewall));

        falsoDns.AoLimpar = () => hora.Hora = T0.AddMinutes(20);
        var acoes = new AcoesVigiaFalsa { Existe = true, Rodando = false };
        var res = VigiaServico.Executar(
            cfg,
            @"C:\Foco\Foco.Servico.exe",
            acoes,
            new SistemaEndurecimentoFalso(),
            new AplicadorHosts(hosts, Path.Combine(pastaDados, "hosts.bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            relExpirado,
            Path.Combine(_pasta, "hosts-coord.json"),
            dnsRede);

        Assert.False(res.BloqueioAtivo);
        Assert.False(acoes.Rodando);
        Assert.True(falsoDns.ObterInterface(10).Ipv4Dhcp);
        Assert.False(falsoDns.FirewallAtivo(cfg.NomeGrupoFirewall));
    }

    [Fact]
    public async Task W09_AtualizarListas_RecusadoDuranteSessao_AceitoForaComArquivoLocal_SemTocarHosts()
    {
        var hosts = Path.Combine(_pasta, "hosts");
        const string hostsOriginal = "127.0.0.1 localhost\r\n";
        File.WriteAllText(hosts, hostsOriginal);

        var origemPorno = Path.Combine(_pasta, "origem-stevenblack.txt");
        var conteudoPorno = "# StevenBlack porn sample\n0.0.0.0 teste-adulto-w09.example\n";
        File.WriteAllBytes(origemPorno, Encoding.UTF8.GetBytes(conteudoPorno));
        var shaEsperado = ListaPornoStevenBlack.CalcularSha256(File.ReadAllBytes(origemPorno));

        var cfg = ConfigServico.Dev with { PastaDados = _pasta };
        var atualizador = new AtualizadorListasExternas(cfg.PastaListasExternas, _ => File.ReadAllBytesAsync(origemPorno), _ => { }, shaEsperado);
        var srvDnsFalso = new ServidorDnsLocalFalso();

        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(hosts, Path.Combine(_pasta, "hosts.bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.FromHours(1)), new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = T0 }),
            Limites.Producao,
            () => ListaPadrao.Carregar(dev: false),
            _ => { },
            servidorDns: srvDnsFalso,
            atualizadorListas: atualizador);

        var proc = new ProcessadorComandos(motor);

        // Fora da sessão: aceita, grava na pasta de dados e não mexe no arquivo hosts
        var resFora = JsonDocument.Parse(proc.Executar(JsonSerializer.Serialize(new { cmd = "atualizar-listas" }))).RootElement;
        Assert.True(resFora.GetProperty("ok").GetBoolean(), resFora.ToString());
        Assert.True(File.Exists(cfg.ArquivoListaPorno));
        Assert.Equal(hostsOriginal, File.ReadAllText(hosts));

        // Durante a sessão: recusado via pipe
        motor.IniciarSessao(TimeSpan.FromMinutes(30));
        var resDurante = JsonDocument.Parse(proc.Executar("{\"cmd\":\"atualizar-listas\"}")).RootElement;
        Assert.False(resDurante.GetProperty("ok").GetBoolean());
        Assert.Contains("bloqueio", resDurante.GetProperty("erro").GetString()!, StringComparison.OrdinalIgnoreCase);

        // A lista carregada pelo filtro DNS local bloqueia o domínio pornô sem colocá-lo no arquivo hosts
        Assert.Equal(AcaoFiltroDns.Bloquear, srvDnsFalso.RegrasAtuais!.Decidir("teste-adulto-w09.example").Acao);
        Assert.DoesNotContain("teste-adulto-w09.example", File.ReadAllText(hosts));
        await Task.CompletedTask;
    }

    [Fact]
    public void W09_GuardasSeguranca_RecusaSistemaRealEPorta53ForaDoServicoEActions()
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true") return;
        Assert.Throws<InvalidOperationException>(() => new SistemaDnsRedeWindows());
        Assert.Throws<InvalidOperationException>(() =>
        {
            using var srv = new ServidorDnsLocal(53, new RegrasFiltroDns(ListaPadrao.Carregar(false), null), new UpstreamFalso((_, _, _) => null), new CacheDns(new MonotonicoFalso(TimeSpan.Zero)), _ => { });
            srv.GarantirIniciado();
        });
    }

    [Fact]
    public void W09_IsolamentoDevVsProd_GrupoFirewallEPastaListasSeparados()
    {
        Assert.Equal("FocoBloqueador", ConfigServico.Producao.NomeGrupoFirewall);
        Assert.Equal("FocoBloqueadorDev", ConfigServico.Dev.NomeGrupoFirewall);
        Assert.NotEqual(ConfigServico.Producao.PastaListasExternas, ConfigServico.Dev.PastaListasExternas);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void W09_Encaminhamento_PerguntaUnicaInternet(bool duplicada)
    {
        var pacote = PacoteDns.Ler(MontarRespostaSimulada(1, "teste.example", TipoRegistroDns.A));
        var q = Assert.Single(pacote.Perguntas);
        var invalido = pacote with { Perguntas = duplicada ? [q, q] : [q with { Classe = 3 }] };
        Assert.False(invalido.EhRespostaValidaPara(1, q.Nome, q.Tipo));
    }

    [Theory]
    [InlineData("porta")]
    [InlineData("id")]
    [InlineData("normal")]
    public async Task W09_Encaminhamento_AguardaRespostaCorrespondente(string caso)
    {
        using var servidor = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var outro = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var upstream = new UpstreamDnsCloudflare(upstreamsUdpTcp: [(IPEndPoint)servidor.Client.LocalEndPoint!]);
        const string nome = "teste.example";
        var consulta = PacoteDns.CriarConsulta(123, nome, TipoRegistroDns.A);
        var tarefa = upstream.ConsultarAsync(consulta, false, cts.Token);
        var pedido = await servidor.ReceiveAsync(cts.Token);
        var id = PacoteDns.Ler(pedido.Buffer).Id;
        if (caso != "normal")
        {
            var anterior = MontarRespostaSimulada(caso == "id" ? (ushort)(id ^ 1) : id, nome, TipoRegistroDns.A, rcode: 3);
            await (caso == "porta" ? outro : servidor).SendAsync(anterior, pedido.RemoteEndPoint, cts.Token);
        }
        await servidor.SendAsync(MontarRespostaSimulada(id, nome, TipoRegistroDns.A), pedido.RemoteEndPoint, cts.Token);
        var resposta = PacoteDns.Ler(Assert.IsType<byte[]>(await tarefa));
        Assert.Equal(0, resposta.CodigoResposta);
        Assert.Equal(123, resposta.Id);
        Assert.Equal(123, PacoteDns.Ler(consulta).Id);
        Assert.NotEqual(123, id);
    }

    [Fact]
    public async Task W09_UpstreamDns_RetryTcpQuandoUdpTruncado()
    {
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var porta = ((IPEndPoint)udp.Client.LocalEndPoint!).Port;
        using var tcp = new TcpListener(IPAddress.Loopback, porta);
        tcp.Start();

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var tUdp = Task.Run(async () =>
        {
            var r = await udp.ReceiveAsync(cts.Token);
            var req = PacoteDns.Ler(r.Buffer);
            var trunc = MontarRespostaSimulada(req.Id, req.Perguntas[0].Nome, req.Perguntas[0].Tipo, tc: true);
            await udp.SendAsync(trunc, r.RemoteEndPoint, cts.Token);
        });
        var tTcp = Task.Run(async () =>
        {
            using var cli = await tcp.AcceptTcpClientAsync(cts.Token);
            using var s = cli.GetStream();
            var lenBuf = new byte[2];
            await s.ReadExactlyAsync(lenBuf, cts.Token);
            var reqBuf = new byte[PacoteDns.LerTamanhoTcp(lenBuf)];
            await s.ReadExactlyAsync(reqBuf, cts.Token);
            var req = PacoteDns.Ler(reqBuf);
            var completa = MontarRespostaSimulada(req.Id, req.Perguntas[0].Nome, req.Perguntas[0].Tipo,
                respostas: [(req.Perguntas[0].Nome, TipoRegistroDns.A, 42, [93, 184, 216, 34])]);
            await s.WriteAsync(PacoteDns.EnquadrarTcp(completa), cts.Token);
        });

        using var upstream = new UpstreamDnsCloudflare(upstreamsUdpTcp: [new IPEndPoint(IPAddress.Loopback, porta)]);
        var consulta = PacoteDns.CriarConsulta(0x7788, "example.com", TipoRegistroDns.A);
        var respBytes = await upstream.ConsultarAsync(consulta, modoFamilia: true, cts.Token);
        await Task.WhenAll(tUdp, tTcp);

        Assert.NotNull(respBytes);
        var resp = PacoteDns.Ler(respBytes!);
        Assert.False(resp.Truncado);
        Assert.Equal(IPAddress.Parse("93.184.216.34"), resp.Respostas[0].Endereco);
    }

    [Fact]
    public async Task W09_AtualizadorListasExternas_PreservaListaValidaSeHashFalharEQuarentenaCorrupcao()
    {
        var pastaListas = Path.Combine(_pasta, "listas-ext");
        var valida = Encoding.UTF8.GetBytes("# StevenBlack\n0.0.0.0 adulto-valido.example\n");
        var shaValido = ListaPornoStevenBlack.CalcularSha256(valida);

        var atualizadorOk = new AtualizadorListasExternas(pastaListas, _ => Task.FromResult(valida), _ => { }, shaValido);
        var r1 = await atualizadorOk.AtualizarAsync();
        Assert.True(r1.Sucesso);
        Assert.Contains("adulto-valido.example", atualizadorOk.CarregarConjuntoAtual());

        // Tentativa com hash errado não sobrescreve o arquivo válido existente
        var invalida = Encoding.UTF8.GetBytes("0.0.0.0 outro-site.example\n");
        var atualizadorRuim = new AtualizadorListasExternas(pastaListas, _ => Task.FromResult(invalida), _ => { }, shaValido);
        var r2 = await atualizadorRuim.AtualizarAsync();
        Assert.False(r2.Sucesso);
        Assert.Contains("adulto-valido.example", atualizadorOk.CarregarConjuntoAtual());

        // Adulteração do arquivo em disco é detectada pelo SHA-256 esperado e colocada em quarentena (.corrompido)
        File.WriteAllText(atualizadorOk.CaminhoHosts, "0.0.0.0 adulterado.example\n");
        Assert.Empty(atualizadorOk.CarregarConjuntoAtual());
        Assert.True(File.Exists(atualizadorOk.CaminhoHosts + ".corrompido"));
    }

    [Fact]
    public async Task W09_R2_AtualizarListas_ExigeShaConfiavelSemValorDoCliente()
    {
        var dados = Encoding.UTF8.GetBytes("0.0.0.0 entrada-externa.example\n");
        var atualizador = new AtualizadorListasExternas(_pasta, _ => Task.FromResult(dados));

        var resultado = await atualizador.AtualizarAsync();

        Assert.False(resultado.Sucesso);
        Assert.False(File.Exists(atualizador.CaminhoHosts));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task W09_R2_AtualizarListas_SessaoIniciadaDuranteDownloadPreservaListaAnterior(bool agenda)
    {
        var hosts = Path.Combine(_pasta, "hosts");
        File.WriteAllText(hosts, "127.0.0.1 localhost\r\n");
        var dados = Encoding.UTF8.GetBytes("0.0.0.0 entrada-externa.example\n");
        var iniciouDownload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var download = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var pastaListas = Path.Combine(_pasta, "lista");
        var atualizador = new AtualizadorListasExternas(pastaListas, _ =>
        {
            iniciouDownload.SetResult();
            return download.Task;
        }, sha256Esperado: ListaPornoStevenBlack.CalcularSha256(dados));
        var motor = new MotorServico(
            _pasta,
            new AplicadorHosts(hosts, Path.Combine(_pasta, "hosts.bk"), new MontadorHosts(MarcadoresHosts.Dev), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.FromHours(1)), new SistemaFalso { AgoraUtc = T0 }, new RedeFalsa { Hora = T0 }),
            Limites.Producao,
            () => ListaPadrao.Carregar(dev: false),
            _ => { }, atualizadorListas: atualizador);
        var atualizacao = Task.Run(() => motor.AtualizarListas());
        try
        {
            await iniciouDownload.Task.WaitAsync(TimeSpan.FromSeconds(5));
            if (agenda)
            {
                var agora = T0.ToLocalTime();
                Assert.Null(motor.AlterarAgenda([new Horario([1, 2, 3, 4, 5, 6, 7],
                    agora.AddMinutes(-5).ToString("HH:mm"), agora.AddMinutes(30).ToString("HH:mm"), true)]));
                Assert.True(motor.Status().SoAgenda);
            }
            else Assert.True(motor.IniciarSessao(TimeSpan.FromMinutes(30)).Aceita);
        }
        finally
        {
            download.SetResult(dados);
        }

        var resultado = await atualizacao.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(resultado.Sucesso);
        Assert.False(File.Exists(atualizador.CaminhoHosts));
    }

    [Fact]
    public void W09_R2_ServidorDnsLocal_PortaTcpOcupadaLiberaUdp()
    {
        using var ocupado = new TcpListener(IPAddress.Loopback, 0);
        ocupado.Start();
        var porta = ((IPEndPoint)ocupado.LocalEndpoint).Port;
        using var servidor = new ServidorDnsLocal(
            porta, new RegrasFiltroDns(new ListaBloqueio(), null),
            new UpstreamFalso((_, _, _) => null), new CacheDns(new MonotonicoFalso(TimeSpan.Zero)));

        Assert.Throws<SocketException>(servidor.GarantirIniciado);
        using (var controle = new UdpClient(new IPEndPoint(IPAddress.Loopback, porta)))
        {
            Assert.False(servidor.EstaAtivo);
        }

        ocupado.Stop();
        servidor.GarantirIniciado();
        Assert.True(servidor.EstaAtivo);
    }

    [Fact]
    public async Task W09_R2_ServidorDnsLocal_MesmasRegrasPreservamCache()
    {
        var regras = new RegrasFiltroDns(new ListaBloqueio(), null);
        var mono = new MonotonicoFalso(TimeSpan.Zero);
        var chamadas = 0;
        using var servidor = new ServidorDnsLocal(
            0, regras, new UpstreamFalso((nome, tipo, _) =>
            {
                chamadas++;
                return MontarRespostaSimulada(0, nome, tipo, respostas: [(nome, tipo, 120, [192, 0, 2, 1])]);
            }), new CacheDns(mono));
        var consulta = PacoteDns.CriarConsulta(0x1133, "teste-cache.example", TipoRegistroDns.A);

        await servidor.ProcessarConsultaAsync(consulta, true, CancellationToken.None);
        mono.Avancar(TimeSpan.FromSeconds(5));
        servidor.AtualizarRegras(regras);
        await servidor.ProcessarConsultaAsync(consulta, true, CancellationToken.None);
        Assert.Equal(1, chamadas);
    }

    private static async Task<PacoteDns> ConsultarUdpAsync(int porta, string dominio, TipoRegistroDns tipo)
    {
        using var udp = new UdpClient();
        var consulta = PacoteDns.CriarConsulta(0x2233, dominio, tipo);
        await udp.SendAsync(consulta, new IPEndPoint(IPAddress.Loopback, porta));
        var r = await udp.ReceiveAsync().WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(PacoteDns.TentarLer(r.Buffer, out var pacote));
        return pacote!;
    }

    private static async Task<PacoteDns> ConsultarTcpAsync(int porta, string dominio, TipoRegistroDns tipo)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, porta).WaitAsync(TimeSpan.FromSeconds(5));
        using var stream = tcp.GetStream();
        var enq = PacoteDns.EnquadrarTcp(PacoteDns.CriarConsulta(0x4455, dominio, tipo));
        await stream.WriteAsync(enq);
        var lenBuf = new byte[2];
        await stream.ReadExactlyAsync(lenBuf);
        var len = PacoteDns.LerTamanhoTcp(lenBuf);
        var respBuf = new byte[len];
        await stream.ReadExactlyAsync(respBuf);
        Assert.True(PacoteDns.TentarLer(respBuf, out var pacote));
        return pacote!;
    }

    private sealed class UpstreamFalso(Func<string, TipoRegistroDns, bool, byte[]?> responder) : IUpstreamDns
    {
        public Task<byte[]?> ConsultarAsync(byte[] consultaDns, bool modoFamilia, CancellationToken ct)
        {
            if (!PacoteDns.TentarLer(consultaDns, out var p) || p!.Perguntas.Count == 0)
                return Task.FromResult<byte[]?>(null);
            var q = p.Perguntas[0];
            var r = responder(q.Nome, q.Tipo, modoFamilia);
            if (r is not null) r = PacoteDns.AlterarIdETtl(r, p.Id);
            return Task.FromResult(r);
        }
    }

    private sealed class ServidorDnsLocalFalso : IServidorDnsLocal
    {
        public bool FalhaEncaminhamento { get; set; }
        public bool FalharAoIniciar { get; set; }
        public bool EstaAtivo { get; private set; }
        public RegrasFiltroDns? RegrasAtuais { get; private set; }
        public void AtualizarRegras(RegrasFiltroDns regras) => RegrasAtuais = regras;
        public void GarantirIniciado()
        {
            if (FalharAoIniciar) throw new SocketException((int)SocketError.AddressAlreadyInUse);
            EstaAtivo = true;
        }
        public void Parar() => EstaAtivo = false;
        public void SimularQueda() => EstaAtivo = false;
        public void Dispose() => EstaAtivo = false;
        public ValueTask DisposeAsync() { EstaAtivo = false; return ValueTask.CompletedTask; }
    }

    private sealed class SistemaDnsRedeFalso : ISistemaDnsRede
    {
        private readonly Dictionary<int, ConfiguracaoDnsInterface> _ifaces;
        private readonly Dictionary<string, bool> _firewall = new(StringComparer.OrdinalIgnoreCase);

        public SistemaDnsRedeFalso(IEnumerable<ConfiguracaoDnsInterface> iniciais) =>
            _ifaces = iniciais.ToDictionary(i => i.Indice);

        public ConfiguracaoDnsInterface ObterInterface(int indice) => _ifaces[indice];
        public bool FirewallAtivo(string grupo) => _firewall.TryGetValue(grupo, out var v) && v;
        public IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesAtivas() => _ifaces.Values.ToList();

        public bool IgnorarLoopback, IgnorarRemocao;
        public void AplicarDnsLoopback(ConfiguracaoDnsInterface iface)
        {
            if (IgnorarLoopback) return;
            var atual = _ifaces[iface.Indice];
            _ifaces[iface.Indice] = atual with
            {
                Ipv4Dhcp = !atual.Ipv4Suportado,
                ServidoresIpv4 = atual.Ipv4Suportado ? ["127.0.0.1"] : [],
                Ipv6Dhcp = !atual.Ipv6Suportado,
                ServidoresIpv6 = atual.Ipv6Suportado ? ["::1"] : []
            };
        }

        public bool SimularRestauracaoParcial { get; set; }

        public ConfiguracaoDnsInterface RetirarInterface(int indice)
        {
            var iface = _ifaces[indice];
            _ifaces.Remove(indice);
            return iface;
        }

        public void InserirInterface(ConfiguracaoDnsInterface iface) => _ifaces.Add(iface.Indice, iface);

        public void RestaurarDnsInterface(ConfiguracaoDnsInterface iface) =>
            _ifaces[iface.Indice] = SimularRestauracaoParcial
                ? iface with { ServidoresIpv4 = [iface.ServidoresIpv4[0]], ServidoresIpv6 = ["::1"] }
                : iface;
        public Action? AoLimpar { get; set; }
        public void LimparCacheDns() => AoLimpar?.Invoke();
        public bool RegrasFirewallAtivas(string nomeGrupo, string exeServico) => FirewallAtivo(nomeGrupo);
        public void GarantirRegrasFirewall(string nomeGrupo, string exeServico) => _firewall[nomeGrupo] = true;
        public void RemoverRegrasFirewall(string nomeGrupo) { if (!IgnorarRemocao) _firewall[nomeGrupo] = false; }
        public bool AlgumaRegraFirewallPresente(string nomeGrupo) => FirewallAtivo(nomeGrupo);
    }

    private sealed class AcoesVigiaFalsa : IAcoesVigia
    {
        public bool Existe { get; set; }
        public bool Rodando { get; set; }
        public bool ExisteServico(string nomeServico) => Existe;
        public bool ServicoEstaRodando(string nomeServico) => Rodando;
        public void InstalarServico(string nomeServico, string caminhoExe) => Existe = true;
        public void IniciarServico(string nomeServico) => Rodando = true;
    }

    private sealed class SistemaEndurecimentoFalso : ISistemaEndurecimento
    {
        public bool ServicoExiste(string nomeServico) => true;
        public string ObterSddlServico(string nomeServico) => "O:SYD:(A;;CCLCSWRPWPDTLOCRRC;;;SY)(A;;CCDCLCSWRPWPDTLOCRSDRCWDWO;;;BA)";
        public void AplicarSddlServico(string nomeServico, string sddl) { }
        public void AplicarDaclProcessoAtual(bool endurecer) { }
        public string ObterSddlHosts() => "D:AI";
        public bool EstaHostsComAclEndurecida() => false;
        public void AplicarAclHostsEndurecida() { }
        public void AplicarSddlHosts(string sddl) { }
        public bool SafeBootExiste(string nomeServico) => false;
        public bool SafeBootPresenteOuParcial(string nomeServico) => false;
        public void GarantirSafeBoot(string nomeServico) { }
        public void RemoverSafeBoot(string nomeServico) { }
        public bool TarefaVigiaExiste(string nomeTarefa, string caminhoExe) => false;
        public bool TarefaVigiaPresenteOuParcial(string nomeTarefa) => false;
        public void GarantirTarefaVigia(string nomeTarefa, string nomeServico, string caminhoExe) { }
        public void RemoverTarefaVigia(string nomeTarefa) { }
    }
}
