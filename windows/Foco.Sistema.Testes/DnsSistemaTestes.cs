using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Foco.Nucleo;
using Foco.Nucleo.Dns;
using Foco.Servico;
using Foco.Servico.Dns;
using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

/// <summary>
/// W09 no runner descartável: valida filtro DNS local (UDP/TCP 53 em 127.0.0.1), lista pornô externa (StevenBlack),
/// busca segura (www.google.com -> forcesafesearch.google.com), firewall (grupo FocoBloqueadorDev bloqueando 8.8.8.8:53 e DoT 853),
/// e restauração exata do DNS original das placas e remoção das regras de firewall fora da sessão (R4).
/// NUNCA roda no notebook ([FatoSistema]).
/// </summary>
[Collection("Sistema")]
public class DnsSistemaTestes : IClassFixture<ServicoFixture>
{
    private readonly ServicoFixture _s;
    public DnsSistemaTestes(ServicoFixture s) => _s = s;

    private static string GrupoFirewall => ConfigServico.Dev.NomeGrupoFirewall;
    private static string CaminhoManifestoDns => Path.Combine(ConfigServico.Dev.PastaDados, "dns-manifesto.json");

    private static IReadOnlyList<ConfiguracaoDnsInterface> CapturarDnsAtualDasPlacas() =>
        new SistemaDnsRedeWindows().ObterInterfacesAtivas();

    private static void RestaurarRedeEmergencia(IReadOnlyList<ConfiguracaoDnsInterface> originais)
    {
        try
        {
            var sys = new SistemaDnsRedeWindows();
            sys.RemoverRegrasFirewall(GrupoFirewall);
            foreach (var iface in originais)
                sys.RestaurarDnsInterface(iface);
            sys.LimparCacheDns();
        }
        catch { }
    }

    private async Task GarantirFimLimpoAsync(IReadOnlyList<ConfiguracaoDnsInterface> originais)
    {
        try
        {
            while ((await _s.Status()).GetProperty("ativa").GetBoolean()) await Task.Delay(1000);
            EsperarAte(() => !File.Exists(CaminhoManifestoDns), TimeSpan.FromSeconds(15));
        }
        catch
        {
            RestaurarRedeEmergencia(originais);
        }
        finally
        {
            if (new SistemaDnsRedeWindows().AlgumaRegraFirewallPresente(GrupoFirewall))
                RestaurarRedeEmergencia(originais);
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Dns_DominioDaListaPorno_Bloqueado()
    {
        var originais = CapturarDnsAtualDasPlacas();
        var arqPornoExemplo = Path.Combine(Path.GetTempPath(), $"foco-stevenblack-{Guid.NewGuid():N}.hosts");
        try
        {
            await _s.UsarListaDeProducao();
            var dominioPorno = "w09-porno-exemplo.foco.local";
            var conteudo = $"# StevenBlack sample\n0.0.0.0 {dominioPorno}\n";
            File.WriteAllText(arqPornoExemplo, conteudo, Encoding.UTF8);
            var sha = ListaPornoStevenBlack.CalcularSha256(File.ReadAllBytes(arqPornoExemplo));

            var upd = await _s.Enviar(new { cmd = "atualizar-listas", origem = arqPornoExemplo, sha256 = sha });
            Assert.True(upd.GetProperty("ok").GetBoolean(), upd.ToString());
            Assert.True(File.Exists(ConfigServico.Dev.ArquivoListaPorno));
            // Nunca vai para o arquivo hosts do Windows
            Assert.DoesNotContain(dominioPorno, File.ReadAllText(CaminhoHosts));

            await _s.GarantirSessao();
            Assert.True(EsperarAte(() =>
            {
                var r = Executar("powershell.exe", $"-NoProfile -Command \"(Resolve-DnsName {dominioPorno} -Type A -ErrorAction SilentlyContinue).IPAddress\"");
                return r.Codigo == 0 && r.Saida.Contains("0.0.0.0");
            }, TimeSpan.FromSeconds(15)), $"Domínio {dominioPorno} da lista pornô deveria resolver para 0.0.0.0 via filtro DNS local.");

            // Subdomínio e lista ativa também bloqueiam; essenciais continuam resolvendo
            var sub = Executar("powershell.exe", $"-NoProfile -Command \"(Resolve-DnsName sub.{dominioPorno} -Type A -ErrorAction Stop).IPAddress\"");
            Assert.Contains("0.0.0.0", sub.Saida);
            Assert.False(EstaBloqueado("drive.google.com"));
            Assert.False(EstaBloqueado("pubmed.ncbi.nlm.nih.gov"));

            // Atualizar listas deve ser recusado durante sessão ativa
            var updNaSessao = await _s.Enviar(new { cmd = "atualizar-listas", origem = arqPornoExemplo, sha256 = sha });
            Assert.False(updNaSessao.GetProperty("ok").GetBoolean());
        }
        finally
        {
            try { if (File.Exists(arqPornoExemplo)) File.Delete(arqPornoExemplo); } catch { }
            await GarantirFimLimpoAsync(originais);
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Dns_GoogleForcaSafeSearch()
    {
        var originais = CapturarDnsAtualDasPlacas();
        try
        {
            await _s.UsarListaDeProducao();
            await _s.GarantirSessao();
            Assert.True(EsperarAte(() =>
            {
                var r = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName www.google.com -Type A -ErrorAction SilentlyContinue | Out-String\"");
                return r.Codigo == 0 && r.Saida.Contains("forcesafesearch.google.com", StringComparison.OrdinalIgnoreCase);
            }, TimeSpan.FromSeconds(15)), "www.google.com deveria redirecionar para forcesafesearch.google.com.");

            var safeIps = Executar("powershell.exe", "-NoProfile -Command \"(Resolve-DnsName forcesafesearch.google.com -Type A -ErrorAction Stop | Where-Object Type -eq 'A').IPAddress\"");
            var googleIps = Executar("powershell.exe", "-NoProfile -Command \"(Resolve-DnsName www.google.com -Type A -ErrorAction Stop | Where-Object Type -eq 'A').IPAddress\"");
            Assert.Equal(0, safeIps.Codigo);
            Assert.Equal(0, googleIps.Codigo);
            var esperados = safeIps.Saida.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.NotEmpty(esperados);
            Assert.Contains(esperados, ip => googleIps.Saida.Contains(ip, StringComparison.Ordinal));

            Registrar("03-recurso-funcionando.png",
                "nslookup instagram.com; nslookup www.google.com; Resolve-DnsName www.google.com -Type A | Format-Table Name,Type,NameHost,IPAddress; Get-NetFirewallRule -Group '" + GrupoFirewall + "' | Format-Table Name,Enabled,Direction,Action");
        }
        finally
        {
            await GarantirFimLimpoAsync(originais);
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Dns_ServidorExternoBloqueadoPeloFirewall()
    {
        var originais = CapturarDnsAtualDasPlacas();
        try
        {
            await _s.UsarListaDeProducao();
            await _s.GarantirSessao();
            Assert.True(EsperarAte(() => new SistemaDnsRedeWindows().AlgumaRegraFirewallPresente(GrupoFirewall), TimeSpan.FromSeconds(15)));

            // Servidor externo (8.8.8.8) tem de falhar pelo firewall durante a sessão
            var ext = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName instagram.com -Server 8.8.8.8 -DnsOnly -ErrorAction Stop\"");
            Assert.NotEqual(0, ext.Codigo);

            // Consulta local (via 127.0.0.1) para domínio livre funciona normalmente
            var local = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName example.com -Type A -ErrorAction Stop\"");
            Assert.Equal(0, local.Codigo);
        }
        finally
        {
            await GarantirFimLimpoAsync(originais);
        }
    }

    [FatoSistema, Trait("Categoria", "Sistema")]
    public async Task Dns_FimRestauraConfiguracaoOriginal()
    {
        var originais = CapturarDnsAtualDasPlacas();
        Assert.NotEmpty(originais);
        try
        {
            await _s.UsarListaDeProducao();
            await _s.GarantirSessao();

            Assert.True(EsperarAte(() =>
            {
                var ativas = CapturarDnsAtualDasPlacas();
                return ativas.All(i => !i.Ipv4Suportado || i.ServidoresIpv4.SequenceEqual(["127.0.0.1"]));
            }, TimeSpan.FromSeconds(15)), "Placas ativas deveriam apontar DNS para 127.0.0.1 durante a sessão.");

            // Aguarda término da sessão DEV (1 min)
            while ((await _s.Status()).GetProperty("ativa").GetBoolean()) await Task.Delay(1000);

            Assert.True(EsperarAte(() => !new SistemaDnsRedeWindows().AlgumaRegraFirewallPresente(GrupoFirewall) && !File.Exists(CaminhoManifestoDns), TimeSpan.FromSeconds(15)),
                "Regras de firewall e manifesto DNS devem sumir fora da sessão (R4).");

            var atuais = CapturarDnsAtualDasPlacas();
            foreach (var orig in originais)
            {
                var atual = atuais.Single(a => a.Indice == orig.Indice);
                Assert.Equal(orig.Ipv4Dhcp, atual.Ipv4Dhcp);
                Assert.Equal(orig.ServidoresIpv4, atual.ServidoresIpv4);
                Assert.Equal(orig.Ipv6Dhcp, atual.Ipv6Dhcp);
                Assert.Equal(orig.ServidoresIpv6, atual.ServidoresIpv6);
            }

            var normal = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName example.com -Type A -ErrorAction Stop\"");
            Assert.Equal(0, normal.Codigo);
            var ext = Executar("powershell.exe", "-NoProfile -Command \"Resolve-DnsName example.com -Server 8.8.8.8 -DnsOnly -ErrorAction Stop\"");
            Assert.Equal(0, ext.Codigo);
        }
        finally
        {
            await GarantirFimLimpoAsync(originais);
        }
    }
}
