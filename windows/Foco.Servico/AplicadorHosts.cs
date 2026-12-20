using System.Text.Json;
using System.Diagnostics;
using System.Text;
using Foco.Nucleo;

namespace Foco.Servico;

public sealed record ResultadoHosts(bool Alterou);

/// <summary>
/// Aplica e remove o bloco do Foco no arquivo hosts de verdade: guarda backup do original, grava e limpa o cache de DNS.
/// Lê e grava como Latin-1 (preserva cada byte, inclusive BOM). Só o serviço (W05) e os testes de sistema do Actions
/// podem apontar para o hosts real; qualquer outro uso aponta para um arquivo temporário.
/// </summary>
public sealed class AplicadorHosts
{
    private static readonly Encoding Bytes = Encoding.Latin1;
    private readonly string _hosts;
    private readonly string _backup;
    private readonly MontadorHosts _montador;
    private readonly Action _limparDns;

    public static string CaminhoHostsDoWindows =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "drivers", "etc", "hosts");

    public AplicadorHosts(string caminhoHosts, string caminhoBackup, MontadorHosts montador, Action limparDns, bool permitirSistemaReal = false)
        : this(caminhoHosts, caminhoBackup, montador, limparDns, permitirSistemaReal, Environment.GetEnvironmentVariable("GITHUB_ACTIONS")) { }

    public AplicadorHosts(string caminhoHosts, string caminhoBackup, MontadorHosts montador, Action limparDns,
        bool permitirSistemaReal, string? valorGithubActions)
    {
        var completo = Path.GetFullPath(caminhoHosts);
        var ehReal = string.Equals(completo, Path.GetFullPath(CaminhoHostsDoWindows), StringComparison.OrdinalIgnoreCase);
        if (ehReal && !permitirSistemaReal && valorGithubActions != "true")
            throw new InvalidOperationException("Recusado: este é o arquivo hosts de verdade e isto não é o serviço nem o GitHub Actions.");
        (_hosts, _backup, _montador, _limparDns) = (completo, Path.GetFullPath(caminhoBackup), montador, limparDns);
    }

    internal bool EhHostsReal => string.Equals(_hosts, Path.GetFullPath(CaminhoHostsDoWindows), StringComparison.OrdinalIgnoreCase);

    private string Ler() => File.Exists(_hosts) ? Bytes.GetString(File.ReadAllBytes(_hosts)) : "";

    private static void GravarAtomico(string caminho, string conteudo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(caminho)!);
        var dados = Bytes.GetBytes(conteudo);
        if (!File.Exists(caminho)) { File.WriteAllBytes(caminho, dados); return; }
        var temporario = caminho + ".foco.tmp";
        File.WriteAllBytes(temporario, dados);
        File.Replace(temporario, caminho, null);
    }

    // File.Replace troca o objeto do arquivo. No hosts, conservar o objeto e
    // seus metadados, alterando só o trecho depois do prefixo comum.
    private void GravarHosts(string esperado, string novo)
    {
        var anterior = Bytes.GetBytes(esperado);
        var dados = Bytes.GetBytes(novo);
        using var arquivo = new FileStream(_hosts, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        if (arquivo.Length != anterior.Length)
            throw new IOException("O hosts mudou durante a operação.");
        var lido = new byte[anterior.Length];
        arquivo.ReadExactly(lido);
        if (!lido.AsSpan().SequenceEqual(anterior))
            throw new IOException("O hosts mudou durante a operação.");

        var inicio = 0;
        while (inicio < anterior.Length && inicio < dados.Length && anterior[inicio] == dados[inicio]) inicio++;

        // Uma edição de terceiros após o bloco precisa estar no backup antes de compactar.
        if (inicio < anterior.Length && inicio < dados.Length)
        {
            var limpo = _montador.Remover(esperado);
            if (!File.Exists(_backup) || Bytes.GetString(File.ReadAllBytes(_backup)) != limpo)
                GravarAtomico(_backup, limpo);
        }

        var tmp = Diario + ".tmp";
        using (var destino = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            JsonSerializer.Serialize(destino, new Operacao(anterior, dados));
            destino.Flush(true);
        }
        File.Move(tmp, Diario);
        Concluir(arquivo, dados, inicio);
    }

    private sealed record Operacao(byte[] Antes, byte[] Depois);
    private string Diario => _backup + ".operacao";

    private void Concluir(FileStream arquivo, byte[] alvo, int inicio)
    {
        arquivo.Position = inicio;
        arquivo.Write(alvo.AsSpan(inicio));
        arquivo.SetLength(alvo.Length);
        arquivo.Flush(true);
        arquivo.Position = 0;
        var lido = new byte[alvo.Length];
        arquivo.ReadExactly(lido);
        if (!lido.AsSpan().SequenceEqual(alvo)) throw new IOException("Gravação do hosts não confirmada.");
        File.Delete(Diario);
    }

    private FileStream Exclusao()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_backup)!);
        return new FileStream(Diario + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None,
            1, FileOptions.DeleteOnClose);
    }

    private void Retomar()
    {
        if (!File.Exists(Diario)) return;
        var op = JsonSerializer.Deserialize<Operacao>(File.ReadAllBytes(Diario))
            ?? throw new InvalidDataException("Diário do hosts vazio.");
        using var arquivo = new FileStream(_hosts, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        var atual = new byte[checked((int)arquivo.Length)];
        arquivo.ReadExactly(atual);
        // Um corte produz prefixo novo seguido do sufixo antigo, ou o alvo completo após truncar.
        var corte = 0;
        while (corte < atual.Length && corte < op.Depois.Length && atual[corte] == op.Depois[corte]) corte++;
        if (!atual.AsSpan().SequenceEqual(op.Depois)
            && !atual.AsSpan(corte).SequenceEqual(op.Antes.AsSpan(Math.Min(corte, op.Antes.Length))))
            throw new IOException("Hosts divergente do diário. Preservados arquivo e operação pendente.");
        Concluir(arquivo, op.Depois, corte);
        _limparDns();
    }

    public bool EstaAplicado() => File.Exists(Diario) || _montador.TemBloco(Ler());

    /// <summary>Bloqueia os domínios (substitui o bloco existente). Guarda o original em backup antes de gravar.</summary>
    public ResultadoHosts Aplicar(IEnumerable<string> dominios)
    {
        using var trava = Exclusao();
        Retomar();
        var atual = Ler();
        if (atual.Contains('\0') || atual.StartsWith("ÿþ", StringComparison.Ordinal) ||
            atual.StartsWith("þÿ", StringComparison.Ordinal))
            throw new InvalidDataException("Codificação do hosts incompatível. Arquivo preservado.");
        var original = _montador.Remover(atual); // o que o usuário tem, sem o nosso bloco
        if (!File.Exists(_backup) || Bytes.GetString(File.ReadAllBytes(_backup)) != original)
            GravarAtomico(_backup, original);
        var novo = _montador.Aplicar(atual, dominios);
        if (novo == atual) return new(false);
        GravarHosts(atual, novo);
        _limparDns();
        return new(true);
    }

    /// <summary>Tira o bloco: o hosts volta ao que era, byte a byte.</summary>
    public ResultadoHosts Remover()
    {
        using var trava = Exclusao();
        Retomar();
        var atual = Ler();
        var novo = _montador.Remover(atual);
        if (novo == atual) return new(false);
        GravarHosts(atual, novo);
        _limparDns();
        return new(true);
    }

    /// <summary><c>ipconfig /flushdns</c>: faz o Windows esquecer respostas antigas.</summary>
    public static void LimparCacheDns()
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "ipconfig.exe"), "/flushdns") { CreateNoWindow = true, RedirectStandardOutput = true, UseShellExecute = false });
            p?.StandardOutput.ReadToEnd();
            p?.WaitForExit(10_000);
        }
        catch (Exception) { /* sem ipconfig (ex.: teste): o bloqueio já está gravado, só o cache demora mais */ }
    }
}
