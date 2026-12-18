using System.Net;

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
/// e restauração segura (nunca preservando 127.0.0.1/::1 como DNS original após falha).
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

    public static bool EstaApontandoParaFiltroLocal(ConfiguracaoDnsInterface iface)
    {
        var v4Ok = !iface.Ipv4Suportado || (!iface.Ipv4Dhcp && iface.ServidoresIpv4.Length > 0 && iface.ServidoresIpv4.All(EhEnderecoLoopbackDns));
        var v6Ok = !iface.Ipv6Suportado || iface.ServidoresIpv6.Length == 0 || iface.ServidoresIpv6.All(EhEnderecoLoopbackDns);
        return (iface.Ipv4Suportado || iface.Ipv6Suportado) && v4Ok && v6Ok && ConfiguracaoTemLoopback(iface);
    }

    public static bool ConfiguracaoEquivalente(ConfiguracaoDnsInterface a, ConfiguracaoDnsInterface b) =>
        a.Indice == b.Indice
        && a.Ipv4Dhcp == b.Ipv4Dhcp
        && a.ServidoresIpv4.SequenceEqual(b.ServidoresIpv4, StringComparer.OrdinalIgnoreCase)
        && a.Ipv6Dhcp == b.Ipv6Dhcp
        && a.ServidoresIpv6.SequenceEqual(b.ServidoresIpv6, StringComparer.OrdinalIgnoreCase);

    public static ConfiguracaoDnsInterface SanitizarParaBackup(ConfiguracaoDnsInterface atual)
    {
        var v4Loopback = atual.ServidoresIpv4.Any(EhEnderecoLoopbackDns);
        var v6Loopback = atual.ServidoresIpv6.Any(EhEnderecoLoopbackDns);
        return atual with
        {
            Ipv4Dhcp = v4Loopback ? true : atual.Ipv4Dhcp,
            ServidoresIpv4 = v4Loopback ? [] : [.. atual.ServidoresIpv4.Where(s => IPAddress.TryParse(s, out _))],
            Ipv6Dhcp = v6Loopback ? true : atual.Ipv6Dhcp,
            ServidoresIpv6 = v6Loopback ? [] : [.. atual.ServidoresIpv6.Where(s => IPAddress.TryParse(s, out _))]
        };
    }

    public static ConfiguracaoDnsInterface FallbackDhcpSeguro(ConfiguracaoDnsInterface atual) => atual with
    {
        Ipv4Dhcp = true,
        ServidoresIpv4 = [],
        Ipv6Dhcp = true,
        ServidoresIpv6 = []
    };

    public static bool EhConfiguracaoValida(ConfiguracaoDnsInterface iface) =>
        iface.Indice > 0
        && !string.IsNullOrWhiteSpace(iface.IdInterface)
        && (iface.Ipv4Dhcp || (iface.ServidoresIpv4.Length > 0 && iface.ServidoresIpv4.All(s => IPAddress.TryParse(s, out var ip) && !IPAddress.IsLoopback(ip))))
        && (iface.Ipv6Dhcp || (iface.ServidoresIpv6.Length > 0 && iface.ServidoresIpv6.All(s => IPAddress.TryParse(s, out var ip) && !IPAddress.IsLoopback(ip))));
}
