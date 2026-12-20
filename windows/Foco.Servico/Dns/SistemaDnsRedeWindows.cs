using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Foco.Nucleo;
using Foco.Nucleo.Dns;
using Microsoft.Win32;

namespace Foco.Servico.Dns;

public interface ISistemaDnsRede
{
    IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesAtivas();
    IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesDisponiveis() => ObterInterfacesAtivas();
    void AplicarDnsLoopback(ConfiguracaoDnsInterface iface);
    void RestaurarDnsInterface(ConfiguracaoDnsInterface iface);
    void RestaurarAlteradas(ConfiguracaoDnsInterface atual, ConfiguracaoDnsInterface destino) =>
        RestaurarDnsInterface(destino);
    void LimparCacheDns();
    bool RegrasFirewallAtivas(string nomeGrupo, string exeServico);
    void GarantirRegrasFirewall(string nomeGrupo, string exeServico);
    void RemoverRegrasFirewall(string nomeGrupo);
    bool AlgumaRegraFirewallPresente(string nomeGrupo);
}

/// <summary>
/// Adaptador real de placas de rede (DNSClient + registro Tcpip/Tcpip6) e firewall do Windows (COM HNetCfg.FwPolicy2).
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
    private const string EnderecosExternos = "1.0.0.0-126.255.255.255,128.0.0.0-255.255.255.254,::2-ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff";

    public SistemaDnsRedeWindows()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("operações reais de DNS de rede e firewall");
    }

    public IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesAtivas() => ObterInterfaces(somenteAtivas: true);

    public IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfacesDisponiveis() => ObterInterfaces(somenteAtivas: false);

    private static IReadOnlyList<ConfiguracaoDnsInterface> ObterInterfaces(bool somenteAtivas)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("consulta de interfaces de rede");
        var resultado = new List<ConfiguracaoDnsInterface>();
        using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (somenteAtivas && ni.OperationalStatus != OperationalStatus.Up) continue;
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
        ContextoExecucao.ExigirAutorizacaoSistemaReal("aplicação de DNS local na placa de rede");
        ConfigurarDnsInterface(iface with
        {
            Ipv4Dhcp = false,
            ServidoresIpv4 = ["127.0.0.1"],
            Ipv6Dhcp = false,
            ServidoresIpv6 = ["::1"],
        });
    }

    public void RestaurarDnsInterface(ConfiguracaoDnsInterface iface)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("restauração de DNS original da placa de rede");
        ConfigurarDnsInterface(iface);
    }

    public void RestaurarAlteradas(ConfiguracaoDnsInterface atual, ConfiguracaoDnsInterface destino) =>
        RestaurarDnsInterface(destino with
        {
            Ipv4Suportado = destino.Ipv4Suportado && (atual.Ipv4Dhcp != destino.Ipv4Dhcp ||
                !PlanejadorRedeDns.MesmosServidores(atual.ServidoresIpv4, destino.ServidoresIpv4)),
            Ipv6Suportado = destino.Ipv6Suportado && (atual.Ipv6Dhcp != destino.Ipv6Dhcp ||
                !PlanejadorRedeDns.MesmosServidores(atual.ServidoresIpv6, destino.ServidoresIpv6))
        });

    private static void ConfigurarDnsInterface(ConfiguracaoDnsInterface iface)
    {
        var guid = Guid.Parse(iface.IdInterface);
        var comandos = new List<string>
        {
            "$ErrorActionPreference = 'Stop'",
            $"$placa = Get-NetAdapter -IncludeHidden | Where-Object {{ [guid]$_.InterfaceGuid -eq [guid]'{guid:D}' }}",
            $"if (@($placa).Count -ne 1 -or $placa.ifIndex -ne {iface.Indice}) {{ throw 'A interface DNS mudou antes da configuração.' }}",
        };
        if (iface.Ipv4Suportado)
            comandos.Add(ConfigurarFamilia("IPv4", iface.Ipv4Dhcp, iface.ServidoresIpv4, iface.Indice));
        if (iface.Ipv6Suportado)
            comandos.Add(ConfigurarFamilia("IPv6", iface.Ipv6Dhcp, iface.ServidoresIpv6, iface.Indice));
        ExecutarConfiguracao(string.Join(Environment.NewLine, comandos));
    }

    private static string ConfigurarFamilia(string familia, bool dhcp, string[] servidores, int indice)
    {
        var opcoes = dhcp
            ? "-ResetServerAddresses"
            : "-ServerAddresses @(" + string.Join(",", servidores.Select(ip => $"'{IPAddress.Parse(ip)}'")) + ")";
        return $"$dns = Get-DnsClientServerAddress -InterfaceIndex {indice} -AddressFamily {familia}\n" +
            $"if (@($dns).Count -ne 1) {{ throw 'Configuração DNS {familia} indisponível.' }}\n" +
            $"Set-DnsClientServerAddress -InputObject $dns {opcoes}";
    }

    public void LimparCacheDns()
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("limpeza do cache DNS");
        AplicadorHosts.LimparCacheDns();
    }

    internal sealed record EspecificacaoRegraFw(
        string Nome,
        int Acao,
        int Protocolo,
        string PortaRemota,
        string EnderecosRemotos,
        string? Programa);

    internal static IReadOnlyList<EspecificacaoRegraFw> EspecificarRegras(string nomeGrupo, string? exeServico = null)
    {
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(nomeGrupo);
        const string googleDns = "8.8.8.8,8.8.4.4,2001:4860:4860::8888/128,2001:4860:4860::8844/128";
        var exe = exeServico is null ? null : Path.GetFullPath(exeServico);
        return
        [
            // Os intervalos externos excluem loopback. O Windows rejeita ::1 na regra explícita.
            new($"{nomeGrupo}-Allow-Servico-DoH443", NetFwActionAllow, ProtocolTcp, "443", "1.1.1.3,1.0.0.3,1.1.1.1,1.0.0.1", exe),
            // https://developers.google.com/speed/public-dns/docs/using
            // Somente IPs do resolvedor. Não incluir o upstream do serviço nem faixas de sites.
            new($"{nomeGrupo}-Block-GoogleDns-TCP443", NetFwActionBlock, ProtocolTcp, "443", googleDns, null),
            new($"{nomeGrupo}-Block-GoogleDns-UDP443", NetFwActionBlock, ProtocolUdp, "443", googleDns, null),
            new($"{nomeGrupo}-Block-Ext-UDP53", NetFwActionBlock, ProtocolUdp, "53", EnderecosExternos, null),
            new($"{nomeGrupo}-Block-Ext-TCP53", NetFwActionBlock, ProtocolTcp, "53", EnderecosExternos, null),
            new($"{nomeGrupo}-Block-Ext-DoT853", NetFwActionBlock, ProtocolTcp, "853", EnderecosExternos, null),
            new($"{nomeGrupo}-Block-Ext-UDP853", NetFwActionBlock, ProtocolUdp, "853", EnderecosExternos, null),
        ];
    }

    // Identificador por instalação. Nunca tomar posse de uma regra pelo nome.
    private static string? MarcaFirewall(string grupo, bool criar)
    {
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(grupo);
        var config = ConfigServico.Para(grupo == ConfigServico.Dev.NomeGrupoFirewall);
        var arquivo = Path.Combine(config.PastaDados, "firewall-id.txt");
        if (!File.Exists(arquivo))
        {
            if (!criar) return null;
            Directory.CreateDirectory(config.PastaDados);
            using var stream = new FileStream(arquivo, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var writer = new StreamWriter(stream);
            writer.Write(Guid.NewGuid().ToString("N"));
        }
        if (!Guid.TryParseExact(File.ReadAllText(arquivo), "N", out var id) || id == Guid.Empty)
            throw new InvalidDataException("Identificação de firewall inválida.");
        return $"Foco DNS {grupo} {id:N}";
    }

    public bool RegrasFirewallAtivas(string nomeGrupo, string exeServico) =>
        VerificarRegras(nomeGrupo, exeServico, out _);

    public bool VerificarRegras(string nomeGrupo, string exeServico, out string motivo)
    {
        motivo = "identificação ausente";
        ContextoExecucao.ExigirAutorizacaoSistemaReal("verificação de regras de firewall");
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(nomeGrupo);
        var esperadas = EspecificarRegras(nomeGrupo, exeServico).ToDictionary(e => e.Nome, StringComparer.OrdinalIgnoreCase);
        var marca = MarcaFirewall(nomeGrupo, criar: false);
        if (marca is null) return false;
        var encontradas = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
        foreach (dynamic regra in fw.Rules)
        {
            string? grupo = regra.Grouping;
            string? nome = regra.Name;
            if (nome is null || !esperadas.TryGetValue(nome, out var esp)) continue;
            if (!string.Equals(grupo, nomeGrupo, StringComparison.OrdinalIgnoreCase)
                || !string.Equals((string?)regra.Description, marca, StringComparison.Ordinal)
                || !encontradas.Add(nome))
            {
                motivo = $"colisão em {nome}";
                return false;
            }
            motivo = Divergencia((object)regra, esp);
            if (motivo.Length != 0)
            {
                if (motivo == "RemoteAddresses" && nome.Contains("-GoogleDns-") &&
                    Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") == "github-hosted")
                    motivo += $" ({regra.RemoteAddresses})";
                motivo = $"{nome}: {motivo}";
                return false;
            }
        }
        motivo = string.Join(", ", esperadas.Keys.Except(encontradas, StringComparer.OrdinalIgnoreCase));
        return encontradas.Count == esperadas.Count;
    }

    public void GarantirRegrasFirewall(string nomeGrupo, string exeServico)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("criação de regras de firewall");
        var especificacoes = EspecificarRegras(nomeGrupo, exeServico);
        dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
        var existentes = new Dictionary<string, dynamic>(StringComparer.OrdinalIgnoreCase);
        var marca = MarcaFirewall(nomeGrupo, criar: true)!;
        var nomes = especificacoes.Select(e => e.Nome).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (dynamic r in fw.Rules)
        {
            string? n = r.Name;
            if (n is null || !nomes.Contains(n)) continue;
            if (!string.Equals((string?)r.Grouping, nomeGrupo, StringComparison.OrdinalIgnoreCase)
                || !string.Equals((string?)r.Description, marca, StringComparison.Ordinal)
                || !existentes.TryAdd(n, (object)r))
                throw new InvalidOperationException($"Regra de firewall ambígua ou de terceiros: {n}.");
        }

        var tipoRegra = Type.GetTypeFromProgID("HNetCfg.FWRule")!;
        foreach (var esp in especificacoes)
        {
            if (existentes.TryGetValue(esp.Nome, out var atual))
            {
                if (Corresponde((object)atual, esp)) continue;
                fw.Rules.Remove(esp.Nome);
            }
            dynamic nova = Activator.CreateInstance(tipoRegra)!;
            nova.Name = esp.Nome;
            nova.Description = marca;
            nova.Grouping = nomeGrupo;
            nova.Direction = NetFwDirOut;
            nova.Action = esp.Acao;
            nova.Protocol = esp.Protocolo;
            nova.RemotePorts = esp.PortaRemota;
            try { nova.RemoteAddresses = esp.EnderecosRemotos; }
            catch (Exception e)
            {
                throw new InvalidOperationException($"O firewall recusou os endereços da regra {esp.Nome}: {e.Message}", e);
            }
            if (esp.Programa is not null) nova.ApplicationName = esp.Programa;
            nova.Profiles = NetFwProfileAll;
            nova.Enabled = true;
            try { fw.Rules.Add(nova); }
            catch (Exception e)
            {
                throw new InvalidOperationException($"O firewall recusou a inclusão da regra {esp.Nome}: {e.Message}", e);
            }
        }
        if (!VerificarRegras(nomeGrupo, exeServico, out var motivo))
            throw new InvalidOperationException($"O Windows não confirmou as regras de firewall ({motivo}).");
    }

    internal static bool Corresponde(object regra, EspecificacaoRegraFw esp) =>
        Divergencia(regra, esp).Length == 0;

    private static string Divergencia(dynamic regra, EspecificacaoRegraFw esp)
    {
        if (!(bool)regra.Enabled) return "Enabled";
        if ((int)regra.Action != esp.Acao) return "Action";
        if ((int)regra.Protocol != esp.Protocolo) return "Protocol";
        if ((int)regra.Direction != NetFwDirOut) return "Direction";
        if ((int)regra.Profiles != NetFwProfileAll) return "Profiles";
        if (!string.Equals((string?)regra.ApplicationName ?? "", esp.Programa ?? "", StringComparison.OrdinalIgnoreCase)) return "ApplicationName";
        if (!string.Equals((string?)regra.RemotePorts, esp.PortaRemota, StringComparison.Ordinal)) return "RemotePorts";
        if (!EnderecosEquivalentes((string?)regra.RemoteAddresses, esp.EnderecosRemotos)) return "RemoteAddresses";
        if ((string?)regra.LocalAddresses != "*") return "LocalAddresses";
        if ((string?)regra.LocalPorts != "*") return "LocalPorts";
        if (!string.Equals((string?)regra.InterfaceTypes, "All", StringComparison.OrdinalIgnoreCase)) return "InterfaceTypes";
        if (regra.Interfaces is not (null or Array { Length: 0 })) return "Interfaces";
        if (!string.IsNullOrWhiteSpace((string?)regra.serviceName)) return "ServiceName";
        return "";
    }

    private static bool EnderecosEquivalentes(string? atuais, string esperados)
    {
        if (atuais is null) return false;
        static string Normalizar(string endereco)
        {
            if (endereco.EndsWith("/128", StringComparison.Ordinal)) endereco = endereco[..^4];
            const string mascaraHost = "/255.255.255.255";
            if (endereco.EndsWith(mascaraHost, StringComparison.Ordinal)) endereco = endereco[..^mascaraHost.Length];
            if (endereco.EndsWith("/32", StringComparison.Ordinal)) endereco = endereco[..^3];
            return string.Join("-", endereco.Split('-').Select(p => IPAddress.TryParse(p, out var ip) ? ip.ToString() : p));
        }

        return atuais.Split(',', StringSplitOptions.TrimEntries).Select(Normalizar)
            .ToHashSet(StringComparer.OrdinalIgnoreCase)
            .SetEquals(esperados.Split(',').Select(Normalizar));
    }

    public void RemoverRegrasFirewall(string nomeGrupo)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("remoção de regras de firewall");
        PlanejadorRedeDns.ValidarGrupoFirewallPermitido(nomeGrupo);
        dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
        foreach (var nome in SelecionarParaRemocao(nomeGrupo, (object)fw.Rules, MarcaFirewall(nomeGrupo, false)))
            fw.Rules.Remove(nome);
    }

    internal static HashSet<string> SelecionarParaRemocao(string nomeGrupo, dynamic regras, string? marca)
    {
        var nomesParaRemover = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var nomesDeTerceiros = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var nomesEsperados = EspecificarRegras(nomeGrupo).Select(r => r.Nome).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (dynamic regra in regras)
        {
            string? nome = regra.Name;
            if (string.Equals((string?)regra.Grouping, nomeGrupo, StringComparison.OrdinalIgnoreCase)
                && (string.IsNullOrEmpty(marca) || !string.Equals((string?)regra.Description, marca, StringComparison.Ordinal)
                    || nome is null || !nomesEsperados.Contains(nome)))
                throw new InvalidOperationException("Regra do grupo DNS sem propriedade comprovada. Recuperação pendente.");
            if (nome is null || !nomesEsperados.Contains(nome)) continue;
            if (!string.Equals((string?)regra.Grouping, nomeGrupo, StringComparison.OrdinalIgnoreCase)
                || !string.Equals((string?)regra.Description, marca, StringComparison.Ordinal)
                || !nomesParaRemover.Add(nome))
                nomesDeTerceiros.Add(nome);
        }
        if (nomesParaRemover.Overlaps(nomesDeTerceiros))
            throw new InvalidOperationException("Existem nomes de regras de firewall do Foco duplicados.");
        return nomesParaRemover;
    }

    public bool AlgumaRegraFirewallPresente(string nomeGrupo)
    {
        ContextoExecucao.ExigirAutorizacaoSistemaReal("detecção residual de regras de firewall");
        var marca = MarcaFirewall(nomeGrupo, false);
        dynamic fw = Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
        return SelecionarParaRemocao(nomeGrupo, (object)fw.Rules, marca).Count > 0;
    }

    private static void ExecutarConfiguracao(string comandos)
    {
        var inicio = new ProcessStartInfo("powershell.exe")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            UseShellExecute = false,
        };
        inicio.ArgumentList.Add("-NoProfile");
        inicio.ArgumentList.Add("-NonInteractive");
        inicio.ArgumentList.Add("-EncodedCommand");
        inicio.ArgumentList.Add(Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(comandos)));
        using var p = Process.Start(inicio) ?? throw new InvalidOperationException("Não foi possível iniciar a configuração DNS.");
        var saida = p.StandardOutput.ReadToEndAsync();
        var erro = p.StandardError.ReadToEndAsync();
        if (!p.WaitForExit(15_000))
        {
            p.Kill(true);
            throw new TimeoutException("O Windows excedeu o prazo para configurar o DNS.");
        }
        if (p.ExitCode != 0)
            throw new InvalidOperationException($"O Windows recusou a configuração DNS: {erro.GetAwaiter().GetResult()} {saida.GetAwaiter().GetResult()}");
    }
}
