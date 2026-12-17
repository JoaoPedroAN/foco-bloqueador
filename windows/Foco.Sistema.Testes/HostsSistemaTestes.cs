using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using Foco.Nucleo;
using Foco.Servico;

namespace Foco.Sistema.Testes;

/// <summary>
/// W03 no sistema de verdade: mexe no hosts REAL. Só roda no GitHub Actions (runner descartável).
/// As duas provas ficam na mesma classe, então o xUnit as executa em sequência (o hosts é um só).
/// </summary>
[Collection("Sistema")]
public class HostsSistemaTestes
{
    private static readonly string CaminhoHosts = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");
    private static readonly string[] Dominios = ListaPadrao.Carregar(dev: false).ItensAtivos().Where(i => i.Tipo == TipoItem.Dominio).Select(i => i.Valor).ToArray();

    private static string Hash() => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(CaminhoHosts)));

    private static AplicadorHosts Aplicador(string pastaBackup) =>
        new(CaminhoHosts, Path.Combine(pastaBackup, "hosts.foco-original"), new MontadorHosts(MarcadoresHosts.Producao),
            AplicadorHosts.LimparCacheDns); // sem permitirSistemaReal: só GITHUB_ACTIONS=true libera (2ª camada além do [FatoSistema])

    /// <summary>
    /// Bloqueado = o Windows não entrega um endereço de verdade. Descoberto no runner (evidencias/W03/diagnostico-hosts-runner.log):
    /// com "0.0.0.0" no hosts, o getaddrinfo (navegadores, .NET) falha com "sem dados" (SocketError.NoData) e o
    /// Resolve-DnsName devolve 0.0.0.0. As duas formas impedem a conexão.
    /// </summary>
    private static bool EstaBloqueado(string host)
    {
        try { return Dns.GetHostAddresses(host).All(a => a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any)); }
        catch (System.Net.Sockets.SocketException e) when (e.SocketErrorCode == System.Net.Sockets.SocketError.NoData) { return true; }
    }

    private static string? PastaEvidencias => Environment.GetEnvironmentVariable("FOCO_EVIDENCIAS");

    private static string RaizDoRepositorio()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "ferramentas"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("pasta ferramentas");
    }

    /// <summary>Roda um comando PowerShell pelo print-teste.ps1 (log + PNG em FOCO_EVIDENCIAS); devolve o texto.</summary>
    private static string Registrar(string nomePng, string comando)
    {
        if (PastaEvidencias is null) return "";
        Directory.CreateDirectory(PastaEvidencias);
        var psi = new ProcessStartInfo("powershell.exe",
            $"-NoProfile -ExecutionPolicy Bypass -File \"{Path.Combine(RaizDoRepositorio(), "ferramentas", "print-teste.ps1")}\" -Comando \"{comando.Replace("\"", "\\\"")}\" -Saida \"{Path.Combine(PastaEvidencias, nomePng)}\"")
        { RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        p.StandardOutput.ReadToEnd(); p.StandardError.ReadToEnd();
        p.WaitForExit(120_000);
        return File.Exists(Path.ChangeExtension(Path.Combine(PastaEvidencias, nomePng), ".log")) ? File.ReadAllText(Path.ChangeExtension(Path.Combine(PastaEvidencias, nomePng), ".log")) : "";
    }

    private static void ChromeHeadless(string nomePng, string url)
    {
        if (PastaEvidencias is null) return;
        var exe = new[] { @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Google\Chrome\Application\chrome.exe", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe" }
            .FirstOrDefault(File.Exists);
        if (exe is null) { File.WriteAllText(Path.Combine(PastaEvidencias, nomePng + ".log"), "Chrome/Edge não encontrado no runner"); return; }
        var perfil = Path.Combine(Path.GetTempPath(), "foco-chrome-" + Guid.NewGuid().ToString("N"));
        var psi = new ProcessStartInfo(exe, $"--headless=new --disable-gpu --no-sandbox --user-data-dir=\"{perfil}\" --window-size=1100,700 --virtual-time-budget=15000 --screenshot=\"{Path.Combine(PastaEvidencias, nomePng)}\" {url}")
        { RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi)!;
        var saida = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit(60_000);
        File.WriteAllText(Path.Combine(PastaEvidencias, nomePng + ".log"), $"exe={exe} código={p.ExitCode}\n{saida}");
    }

    [FatoSistema]
    [Trait("Categoria", "Sistema")]
    public void Hosts_InstagramResolveParaZero_EnquantoAtivo()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-bk-" + Guid.NewGuid().ToString("N"));
        var hashOriginal = Hash();
        var aplicador = Aplicador(pasta);
        try
        {
            aplicador.Aplicar(Dominios);
            Assert.True(aplicador.EstaAplicado());
            Assert.NotEqual(hashOriginal, Hash());

            // getaddrinfo (o que os navegadores usam) obedece ao hosts:
            foreach (var h in new[] { "instagram.com", "www.instagram.com", "m.instagram.com", "youtube.com", "www.youtube.com", "t.me" })
                Assert.True(EstaBloqueado(h), $"{h} deveria estar bloqueado");
            Assert.False(EstaBloqueado("example.com"), "example.com não está na lista e tem de resolver");

            // evidências (só quando FOCO_EVIDENCIAS está definida: no workflow)
            Registrar("hosts-1-bloco-no-arquivo.png", "Get-Content $env:SystemRoot\\System32\\drivers\\etc\\hosts | Select-String -Pattern 'FOCO|instagram.com|youtube.com|t.me' | Select-Object -First 24; (Get-Content $env:SystemRoot\\System32\\drivers\\etc\\hosts).Count");
            var resolve = Registrar("hosts-2-resolve-ativo.png", "Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,TTL,IPAddress; Resolve-DnsName www.instagram.com -Type A | Format-Table Name,Type,TTL,IPAddress");
            if (PastaEvidencias is not null) Assert.Contains("0.0.0.0", resolve);
            ChromeHeadless("hosts-3-chrome-instagram-ativo.png", "https://www.instagram.com");
            if (PastaEvidencias is not null)
            {
                // com o hosts apontando para 0.0.0.0 o Chrome recusa a página (ERR_ADDRESS_INVALID) e não grava captura: o texto da recusa vira o print
                var logChrome = Path.Combine(PastaEvidencias, "hosts-3-chrome-instagram-ativo.png.log");
                var saidaChrome = Registrar("hosts-3-chrome-instagram-ativo.png", $"Write-Output 'Chrome headless abrindo https://www.instagram.com com o bloqueio ativo:'; Get-Content -LiteralPath '{logChrome}'");
                Assert.Contains("ERR_", saidaChrome);
            }
        }
        finally
        {
            aplicador.Remover();
        }
        Assert.Equal(hashOriginal, Hash()); // o teste nunca deixa o hosts alterado
    }

    [FatoSistema]
    [Trait("Categoria", "Sistema")]
    public void Hosts_DepoisDoFim_ResolveNormal()
    {
        var pasta = Path.Combine(Path.GetTempPath(), "foco-bk-" + Guid.NewGuid().ToString("N"));
        var hashOriginal = Hash();
        var aplicador = Aplicador(pasta);
        aplicador.Aplicar(Dominios);
        aplicador.Remover(); // "fim da sessão"

        Assert.False(aplicador.EstaAplicado());
        Assert.Equal(hashOriginal, Hash()); // idêntico ao original (mesmo hash)
        Assert.DoesNotContain("FOCO-INICIO", File.ReadAllText(CaminhoHosts));
        Assert.Equal(hashOriginal, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(pasta, "hosts.foco-original")))));

        // instagram.com resolve de verdade de novo: endereços reais, nada de 0.0.0.0 nem "sem dados"
        var enderecos = Dns.GetHostAddresses("instagram.com");
        Assert.NotEmpty(enderecos);
        Assert.DoesNotContain(IPAddress.Any, enderecos);
        Assert.False(EstaBloqueado("www.instagram.com"));

        var resolve = Registrar("hosts-4-resolve-depois-do-fim.png", "Resolve-DnsName instagram.com -Type A | Format-Table Name,Type,TTL,IPAddress");
        if (PastaEvidencias is not null && resolve.Contains("IPAddress")) Assert.DoesNotContain("0.0.0.0", resolve);
        Registrar("hosts-5-hash-igual-ao-original.png",
            $"$h = (Get-FileHash $env:SystemRoot\\System32\\drivers\\etc\\hosts -Algorithm SHA256).Hash; $b = (Get-FileHash '{Path.Combine(pasta, "hosts.foco-original")}' -Algorithm SHA256).Hash; 'hosts agora : ' + $h; 'original    : ' + $b; 'identicos   : ' + ($h -eq $b); (Select-String -Path $env:SystemRoot\\System32\\drivers\\etc\\hosts -Pattern 'FOCO' -SimpleMatch).Count.ToString() + ' linhas com FOCO no hosts'");
    }
}
