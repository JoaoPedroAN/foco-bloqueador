using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Foco.Nucleo.Dns;
using Microsoft.Win32;

namespace Foco.Servico.Dns;

public interface ISistemaDnsRede
{
    IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesAtivas();
    void AplicarDnsLoopback(ConfiguracaoDnsInterface iface);
    void RestaurarDnsInterface(ConfiguracaoDnsInterface iface);
    void LimparCacheDns();
    bool RegrasFirewallAtivas(string nomeGrupo, string exeServico);
    void GarantirRegrasFirewall(string nomeGrupo, string exeServico);
    void RemoverRegrasFirewall(string nomeGrupo);
    bool AlgumaRegraFirewallPresente(string nomeGrupo);
}

/// <summary>
/// Adaptador real de placas de rede (netsh + registro Tcpip/Tcpip6) e firewall do Windows (COM HNetCfg.FwPolicy2).
/// Impõe guarda estrita via ContextoExecucao em sua construção e em cada operação real.
/// </summary>
public sealed class SistemaDnsRedeWindows : ISistemaDnsRede
{
    private const int NetFwProfileAll = int.MaxValue;
    private const int NetFwDirOut = 2;
    private const int NetFwActionBlock = 0;
    private const int NetFwActionAllow = 1;
    private const int ProtocolTcp = 6;
    private const int ProtocolUdp = 17;
    private const string EnderecosExternos = "0.0.0.0-126.255.255.255,128.0.0.0-255.255.255.255,::/128,::2-ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff";

    public SistemaDnsRedeWindows()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("operações reais de DNS de rede e firewall");
    }

    public IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesAtivas()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("consulta de interfaces de rede");
        var resultado = new List<ConfiguracaoDnsInterface>();
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

            var props = ni.GetIPProperties();
            var v4Suportado = ni.Supports(NetworkInterfaceComponent.IPv4);
            var v6Suportado = ni.Supports(NetworkInterfaceComponent.IPv6);
            int? idx4 = null;
            int? idx6 = null;
            try { if (v4Suportado) idx4 = props.GetIPv4Properties().Index; } catch (NetworkInformationException) { v4Suportado = false; }
            try { if (v6Suportado) idx6 = props.GetIPv6Properties().Index; } catch (NetworkInformationException) { v6Suportado = false; }

            var indice = idx4 ?? idx6 ?? 0;
            if (indice <= 0) continue;

            var v4 = v4Suportado ? LerNameServerRegistro(hklm, $@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\{ni.Id}") : [];
            var v6 = v6Suportado ? LerNameServerRegistro(hklm, $@"SYSTEM\CurrentControlSet\Services\Tcpip6\Parameters\Interfaces\{ni.Id}") : [];

            resultado.Add(new ConfiguracaoDnsInterface(
                indice,
                ni.Id,
                ni.Name,
                v4Suportado,
                Ipv4Dhcp: v4.Length == 0,
                ServidoresIpv4: v4,
                v6Suportado,
                Ipv6Dhcp: v6.Length == 0,
                ServidoresIpv6: v6));
        }

        return resultado;
    }

    private static string[] LerNameServerRegistro(RegistryKey hklm, string subchave)
    {
        using var k = hklm.OpenSubKey(subchave, writable: false);
        var bruto = k?.GetValue("NameServer") as string;
        if (string.IsNullOrWhiteSpace(bruto)) return [];
        return bruto
            .Split([',', ' ', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(s => IPAddress.TryParse(s, out _))
            .ToArray();
    }

    public void AplicarDnsLoopback(ConfiguracaoDnsInterface iface)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("aplicação de DNS 127.0.0.1 na placa de rede");
        if (iface.Ipv4Suportado)
        {
            var r4 = ExecutarNetsh($"interface ipv4 set dnsservers name={iface.Indice} source=static address=127.0.0.1 register=none validate=no");
            if (r4.Codigo != 0)
                throw new InvalidOperationException($"Falha ao apontar DNS IPv4 da interface {iface.Nome} ({iface.Indice}) para 127.0.0.1: {r4.Saida}");
        }
        if (iface.Ipv6Suportado)
        {
            // Melhor esforço para IPv6 (algumas placas virtuais têm IPv6 parcial)
            ExecutarNetsh($"interface ipv6 set dnsservers name={iface.Indice} source=static address=::1 validate=no");
        }
    }

    public void RestaurarDnsInterface(ConfiguracaoDnsInterface iface)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("restauração de DNS original da placa de rede");
        if (iface.Ipv4Suportado)
        {
            if (iface.Ipv4Dhcp || iface.ServidoresIpv4.Length == 0)
            {
                var r4 = ExecutarNetsh($"interface ipv4 set dnsservers name={iface.Indice} source=dhcp");
                if (r4.Codigo != 0)
                    throw new InvalidOperationException($"Falha ao restaurar DNS IPv4 DHCP da interface {iface.Nome} ({iface.Indice}): {r4.Saida}");
            }
            else
            {
                var primeiro = IPAddress.Parse(iface.ServidoresIpv4[0]).ToString();
                var r4 = ExecutarNetsh($"interface ipv4 set dnsservers name={iface.Indice} source=static address={primeiro} register=none validate=no");
                if (r4.Codigo != 0)
                    throw new InvalidOperationException($"Falha ao restaurar DNS IPv4 estático da interface {iface.Nome} ({iface.Indice}): {r4.Saida}");
                for (var i = 1; i < iface.ServidoresIpv4.Length; i++)
                {
                    var extra = IPAddress.Parse(iface.ServidoresIpv4[i]).ToString();
                    ExecutarNetsh($"interface ipv4 add dnsservers name={iface.Indice} address={extra} index={i + 1} validate=no");
                }
            }
        }

        if (iface.Ipv6Suportado)
        {
            if (iface.Ipv6Dhcp || iface.ServidoresIpv6.Length == 0)
            {
                ExecutarNetsh($"interface ipv6 set dnsservers name={iface.Indice} source=dhcp");
            }
            else
            {
                var primeiro = IPAddress.Parse(iface.ServidoresIpv6[0]).ToString();
                ExecutarNetsh($"interface ipv6 set dnsservers name={iface.Indice} source=static address={primeiro} validate=no");
                for (var i = 1; i < iface.ServidoresIpv6.Length; i++)
                {
                    var extra = IPAddress.Parse(iface.ServidoresIpv6[i]).ToString();
                    ExecutarNetsh($"interface ipv6 add dnsservers name={iface.Indice} address={extra} index={i + 1} validate=no");
                }
            }
        }
    }

    public void LimparCacheDns()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("limpeza do cache DNS");
        AplicadorHosts.LimparCacheDns();
    }

    private sealed record EspecificacaoRegraFw(
        string Sufixo,
        int Acao,
        int Protocolo,
        string PortaRemota,
        string EnderecosRemotos,
        string? Programa);

    private static IReadOnlyList<EspecificacaoRegraFw> EspecificarRegras(string nomeGrupo, string exeServico)
    {
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(nomeGrupo);
        var exe = Path.GetFullPath(exeServico);
        return
        [
            new($"{nomeGrupo}-Allow-Loopback-UDP53", NetFwActionAllow, ProtocolUdp, "53", "127.0.0.1,::1", null),
            new($"{nomeGrupo}-Allow-Loopback-TCP53", NetFwActionAllow, ProtocolTcp, "53", "127.0.0.1,::1", null),
            new($"{nomeGrupo}-Allow-Servico-DoH443", NetFwActionAllow, ProtocolTcp, "443", "1.1.1.3,1.0.0.3,1.1.1.1,1.0.0.1", exe),
            new($"{nomeGrupo}-Block-Ext-UDP53", NetFwActionBlock, ProtocolUdp, "53", EnderecosExternos, null),
            new($"{nomeGrupo}-Block-Ext-TCP53", NetFwActionBlock, ProtocolTcp, "53", EnderecosExternos, null),
            new($"{nomeGrupo}-Block-Ext-DoT853", NetFwActionBlock, ProtocolTcp, "853", EnderecosExternos, null),
        ];
    }

    public bool RegrasFirewallAtivas(string nomeGrupo, string exeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("verificação de regras de firewall");
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(nomeGrupo);
        var esperadas = EspecificarRegras(nomeGrupo, exeServico).Select(e => e.Sufixo).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var encontradas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
        foreach (dynamic regra in fw.Rules)
        {
            string? grupo = regra.Grouping;
            string? nome = regra.Name;
            bool habilitada = regra.Enabled;
            if (habilitada && string.Equals(grupo, nomeGrupo, StringComparison.OrdinalIgnoreCase) && nome is not null && esperadas.Contains(nome))
                encontradas.Add(nome);
        }
        return encontradas.Count == esperadas.Count;
    }

    public void GarantirRegrasFirewall(string nomeGrupo, string exeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("criação de regras de firewall");
        var especificacoes = EspecificarRegras(nomeGrupo, exeServico);
        dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
        var existentes = new Dictionary<string, dynamic>(StringComparer.OrdinalIgnoreCase);
        foreach (dynamic r in fw.Rules)
        {
            string? g = r.Grouping;
            string? n = r.Name;
            if (string.Equals(g, nomeGrupo, StringComparison.OrdinalIgnoreCase) && n is not null)
                existentes[n] = r;
        }

        var tipoRegra = Type.GetTypeFromProgID("HNetCfg.FWRule")!;
        foreach (var esp in especificacoes)
        {
            if (existentes.TryGetValue(esp.Sufixo, out var atual))
            {
                if (atual.Enabled && atual.Action == esp.Acao) continue;
                fw.Rules.Remove(esp.Sufixo);
            }
            dynamic nova = Activator.CreateInstance(tipoRegra)!;
            nova.Name = esp.Sufixo;
            nova.Description = "Filtro DNS do Foco Bloqueador durante sessão ou janela ativa.";
            nova.Grouping = nomeGrupo;
            nova.Direction = NetFwDirOut;
            nova.Action = esp.Acao;
            nova.Protocol = esp.Protocolo;
            nova.RemotePorts = esp.PortaRemota;
            nova.RemoteAddresses = esp.EnderecosRemotos;
            if (esp.Programa is not null) nova.ApplicationName = esp.Programa;
            nova.Profiles = NetFwProfileAll;
            nova.Enabled = true;
            fw.Rules.Add(nova);
        }
    }

    public void RemoverRegrasFirewall(string nomeGrupo)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("remoção de regras de firewall");
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(nomeGrupo);
        dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
        var nomesParaRemover = new List<string>();
        foreach (dynamic regra in fw.Rules)
        {
            string? grupo = regra.Grouping;
            string? nome = regra.Name;
            if (nome is not null && (string.Equals(grupo, nomeGrupo, StringComparison.OrdinalIgnoreCase)
                || nome.StartsWith(nomeGrupo + "-", StringComparison.OrdinalIgnoreCase)))
            {
                nomesParaRemover.Add(nome);
            }
        }
        foreach (var nome in nomesParaRemover)
            fw.Rules.Remove(nome);
    }

    public bool AlgumaRegraFirewallPresente(string nomeGrupo)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("detecção residual de regras de firewall");
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(nomeGrupo);
        dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
        foreach (dynamic regra in fw.Rules)
        {
            string? grupo = regra.Grouping;
            string? nome = regra.Name;
            if (string.Equals(grupo, nomeGrupo, StringComparison.OrdinalIgnoreCase)
                || (nome is not null && nome.StartsWith(nomeGrupo + "-", StringComparison.OrdinalIgnoreCase)))
            {
                return true;
            }
        }
        return false;
    }

    private static (int Codigo, string Saida) ExecutarNetsh(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("netsh.exe", args)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            UseShellExecute = false,
        })!;
        var o = p.StandardOutput.ReadToEndAsync();
        var e = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(15_000)) { try { p.Kill(true); } catch { } }
        return (p.ExitCode, o.Result + e.Result);
    }
}
