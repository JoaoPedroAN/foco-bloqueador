using System.Net;
using System.Net.Sockets;

namespace Foco.Nucleo.Dns;

public sealed record ConfiguracaoDnsInterface(
    int Indice,
    string IdInterface,
    string Nome,
    bool Ipv4Suportado,
    bool Ipv4Dhcp,
    string[] ServidoresIpv4,
    bool Ipv6Suportado,
    bool Ipv6Dhcp,
    string[] ServidoresIpv6);

/// <summary>
/// Regras puras para validar configurações de DNS das placas de rede, nomes de grupo de firewall
/// e restauração segura (preservando a configuração DNS original).
/// </summary>
public static class PlanejadorRedeDns
{
    public static void ValidarGrupoFirewallPermitido(string? grupo)
    {
        if (grupo is not ("FocoBloqueador" or "FocoBloqueadorDev"))
            throw new ArgumentException($"Grupo de firewall não permitido: '{grupo}'.", nameof(grupo));
    }

    public static bool EhEnderecoLoopbackDns(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return false;
        if (!IPAddress.TryParse(ip.Trim(), out var addr)) return false;
        return IPAddress.IsLoopback(addr);
    }

    public static bool ConfiguracaoTemLoopback(ConfiguracaoDnsInterface iface) =>
        iface.ServidoresIpv4.Any(EhEnderecoLoopbackDns)
        || iface.ServidoresIpv6.Any(EhEnderecoLoopbackDns);

    public static bool FiltroIpv4(ConfiguracaoDnsInterface i) => i.Ipv4Suportado && !i.Ipv4Dhcp
        && i.ServidoresIpv4 is [var ip] && IPAddress.TryParse(ip, out var endereco) && endereco.Equals(IPAddress.Loopback);

    public static bool FiltroIpv6(ConfiguracaoDnsInterface i) => i.Ipv6Suportado && !i.Ipv6Dhcp
        && i.ServidoresIpv6 is [var ip] && IPAddress.TryParse(ip, out var endereco) && endereco.Equals(IPAddress.IPv6Loopback);

    public static bool EstaApontandoParaFiltroLocal(ConfiguracaoDnsInterface iface) =>
        (iface.Ipv4Suportado || iface.Ipv6Suportado)
        && (!iface.Ipv4Suportado || FiltroIpv4(iface))
        && (!iface.Ipv6Suportado || FiltroIpv6(iface));

    // O índice pode mudar no retorno da placa. Cada família tem sua própria
    // preferência: só substituir o endereço do filtro que o Foco aplicou nela.
    public static ConfiguracaoDnsInterface SemFiltro(ConfiguracaoDnsInterface atual, ConfiguracaoDnsInterface original)
    {
        if (original.Ipv4Suportado && FiltroIpv4(atual))
            atual = atual with { Ipv4Dhcp = original.Ipv4Dhcp, ServidoresIpv4 = original.ServidoresIpv4 };
        if (original.Ipv6Suportado && FiltroIpv6(atual))
            atual = atual with { Ipv6Dhcp = original.Ipv6Dhcp, ServidoresIpv6 = original.ServidoresIpv6 };
        return atual;
    }

    public static bool ConfiguracaoEquivalente(ConfiguracaoDnsInterface a, ConfiguracaoDnsInterface b) =>
        string.Equals(a.IdInterface, b.IdInterface, StringComparison.OrdinalIgnoreCase)
        && a.Ipv4Suportado == b.Ipv4Suportado && a.Ipv6Suportado == b.Ipv6Suportado
        && (!a.Ipv4Suportado || (a.Ipv4Dhcp == b.Ipv4Dhcp && MesmosServidores(a.ServidoresIpv4, b.ServidoresIpv4)))
        && (!a.Ipv6Suportado || (a.Ipv6Dhcp == b.Ipv6Dhcp && MesmosServidores(a.ServidoresIpv6, b.ServidoresIpv6)));

    public static bool MesmosServidores(string[] a, string[] b) =>
        a.Length == b.Length && a.Zip(b).All(par => IPAddress.TryParse(par.First, out var ip)
            && IPAddress.TryParse(par.Second, out var outro) && ip.Equals(outro));

    public static bool EhConfiguracaoValida(ConfiguracaoDnsInterface iface) =>
        iface.Indice > 0
        && !string.IsNullOrWhiteSpace(iface.IdInterface)
        && (iface.Ipv4Suportado || iface.Ipv6Suportado)
        && (!iface.Ipv4Suportado || Valida(iface.Ipv4Dhcp, iface.ServidoresIpv4, AddressFamily.InterNetwork))
        && (!iface.Ipv6Suportado || Valida(iface.Ipv6Dhcp, iface.ServidoresIpv6, AddressFamily.InterNetworkV6));

    private static bool Valida(bool automatico, string[] servidores, AddressFamily familia) =>
        servidores != null && automatico == (servidores.Length == 0)
        && servidores.All(s => IPAddress.TryParse(s, out var ip) && ip.AddressFamily == familia);
}
