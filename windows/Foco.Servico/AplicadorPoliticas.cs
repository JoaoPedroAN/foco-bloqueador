using System.Text;
using System.Text.Json;
using Foco.Nucleo;
using Microsoft.Win32;

namespace Foco.Servico;

public sealed record ResultadoPoliticas(bool Alterou, int Erros);

public interface IRegistroPoliticas
{
    bool ChaveExiste(string caminho);
    IReadOnlyList<string> GarantirChave(string caminho);
    bool TentarRemoverChaveSeVazia(string caminho);
    IReadOnlyDictionary<string, ValorRegistroPolitica> LerValores(string caminho);
    void DefinirValor(string caminho, string nomeValor, ValorRegistroPolitica valor);
    void RemoverValor(string caminho, string nomeValor);
}

/// <summary>
/// Acesso ao Registro real do Windows (HKLM 64 bits), restrito às chaves oficiais de políticas dos 4 navegadores.
/// Recusa instanciar fora do serviço ou do GitHub Actions sem <paramref name="permitirSistemaReal"/>.
/// </summary>
public sealed class RegistroWindowsPoliticas : IRegistroPoliticas
{
    private static readonly string[] PrefixosPermitidos =
    [
        @"SOFTWARE\Policies\Google\Chrome",
        @"SOFTWARE\Policies\Microsoft\Edge",
        @"SOFTWARE\Policies\BraveSoftware\Brave",
        @"SOFTWARE\Policies\Mozilla\Firefox",
    ];

    private static readonly string[] ChavesPaiFornecedor =
    [
        @"SOFTWARE\Policies\Google",
        @"SOFTWARE\Policies\Microsoft",
        @"SOFTWARE\Policies\BraveSoftware",
        @"SOFTWARE\Policies\Mozilla",
    ];

    public RegistroWindowsPoliticas(bool permitirSistemaReal = false)
        : this(permitirSistemaReal, Environment.GetEnvironmentVariable("GITHUB_ACTIONS")) { }

    public RegistroWindowsPoliticas(bool permitirSistemaReal, string? valorGithubActions)
    {
        if (!permitirSistemaReal && valorGithubActions != "true")
            throw new InvalidOperationException("Recusado: alterar políticas no Registro real só é permitido no serviço ou no GitHub Actions.");
    }

    public static bool CaminhoPermitidoParaValor(string caminho)
    {
        var c = caminho.Trim().Trim('\\');
        return PrefixosPermitidos.Any(p =>
            string.Equals(c, p, StringComparison.OrdinalIgnoreCase)
            || c.StartsWith(p + @"\", StringComparison.OrdinalIgnoreCase));
    }

    public static bool CaminhoPermitidoParaChave(string caminho)
    {
        var c = caminho.Trim().Trim('\\');
        return CaminhoPermitidoParaValor(c)
            || ChavesPaiFornecedor.Any(p => string.Equals(c, p, StringComparison.OrdinalIgnoreCase));
    }

    private static string NormalizarEValidar(string caminho, bool permitirFornecedor)
    {
        var c = caminho.Trim().Trim('\\');
        var permitido = permitirFornecedor ? CaminhoPermitidoParaChave(c) : CaminhoPermitidoParaValor(c);
        if (!permitido)
            throw new InvalidOperationException($"Caminho de registro fora do escopo permitido pelo Foco: {caminho}");
        return c;
    }

    private static RegistryKey AbrirHklm() => RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);

    public bool ChaveExiste(string caminho)
    {
        var c = NormalizarEValidar(caminho, permitirFornecedor: true);
        using var hklm = AbrirHklm();
        using var k = hklm.OpenSubKey(c, writable: false);
        return k is not null;
    }

    public IReadOnlyList<string> GarantirChave(string caminho)
    {
        var c = NormalizarEValidar(caminho, permitirFornecedor: true);
        var partes = c.Split('\\');
        var criadas = new List<string>();
        using var hklm = AbrirHklm();

        // Nunca marca "SOFTWARE" nem "SOFTWARE\Policies" como criadas pelo Foco; rastreia a partir do fornecedor (índice >= 2).
        var acumulado = "";
        for (var i = 0; i < partes.Length; i++)
        {
            acumulado = i == 0 ? partes[i] : acumulado + "\\" + partes[i];
            if (i < 2) continue;

            using var existente = hklm.OpenSubKey(acumulado, writable: false);
            if (existente is null)
            {
                using var criada = hklm.CreateSubKey(acumulado, writable: true);
                criadas.Add(acumulado);
            }
        }
        return criadas;
    }

    public bool TentarRemoverChaveSeVazia(string caminho)
    {
        var c = NormalizarEValidar(caminho, permitirFornecedor: true);
        var partes = c.Split('\\');
        if (partes.Length <= 2) return false;

        using var hklm = AbrirHklm();
        using (var k = hklm.OpenSubKey(c, writable: false))
        {
            if (k is null) return false;
            if (k.ValueCount > 0 || k.SubKeyCount > 0) return false;
        }

        var paiPath = string.Join('\\', partes[..^1]);
        using var pai = hklm.OpenSubKey(paiPath, writable: true);
        if (pai is null) return false;
        pai.DeleteSubKey(partes[^1], throwOnMissingSubKey: false);
        return true;
    }

    public IReadOnlyDictionary<string, ValorRegistroPolitica> LerValores(string caminho)
    {
        var c = NormalizarEValidar(caminho, permitirFornecedor: false);
        var res = new Dictionary<string, ValorRegistroPolitica>(StringComparer.OrdinalIgnoreCase);
        using var hklm = AbrirHklm();
        using var k = hklm.OpenSubKey(c, writable: false);
        if (k is null) return res;

        foreach (var nome in k.GetValueNames())
        {
            var kind = k.GetValueKind(nome);
            var val = k.GetValue(nome, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            res[nome] = new ValorRegistroPolitica(ParaTipo(kind), val);
        }
        return res;
    }

    public void DefinirValor(string caminho, string nomeValor, ValorRegistroPolitica valor)
    {
        var c = NormalizarEValidar(caminho, permitirFornecedor: false);
        using var hklm = AbrirHklm();
        using var k = hklm.OpenSubKey(c, writable: true) ?? hklm.CreateSubKey(c, writable: true);
        k.SetValue(nomeValor, valor.Valor ?? "", ParaRegistryValueKind(valor.Tipo));
    }

    public void RemoverValor(string caminho, string nomeValor)
    {
        var c = NormalizarEValidar(caminho, permitirFornecedor: false);
        using var hklm = AbrirHklm();
        using var k = hklm.OpenSubKey(c, writable: true);
        k?.DeleteValue(nomeValor, throwOnMissingValue: false);
    }

    private static TipoValorRegistro ParaTipo(RegistryValueKind kind) => kind switch
    {
        RegistryValueKind.String => TipoValorRegistro.String,
        RegistryValueKind.ExpandString => TipoValorRegistro.ExpandString,
        RegistryValueKind.DWord => TipoValorRegistro.DWord,
        RegistryValueKind.QWord => TipoValorRegistro.QWord,
        RegistryValueKind.MultiString => TipoValorRegistro.MultiString,
        RegistryValueKind.Binary => TipoValorRegistro.Binary,
        _ => TipoValorRegistro.Outro
    };

    private static RegistryValueKind ParaRegistryValueKind(TipoValorRegistro tipo) => tipo switch
    {
        TipoValorRegistro.String => RegistryValueKind.String,
        TipoValorRegistro.ExpandString => RegistryValueKind.ExpandString,
        TipoValorRegistro.DWord => RegistryValueKind.DWord,
        TipoValorRegistro.QWord => RegistryValueKind.QWord,
        TipoValorRegistro.MultiString => RegistryValueKind.MultiString,
        TipoValorRegistro.Binary => RegistryValueKind.Binary,
        _ => RegistryValueKind.String
    };
}

/// <summary>
/// Aplica e reverte políticas de bloqueio e desativação de DoH nos 4 navegadores com manifesto persistente em disco.
/// Garante reversão exata de valores/tipos/arquivos, preservação de políticas de terceiros e recuperação em reinício ou falha parcial.
/// </summary>
public sealed class AplicadorPoliticas
{
    private readonly string _caminhoManifesto;
    private readonly IRegistroPoliticas _registro;
    private readonly Func<IReadOnlyList<string>> _localizarDiretoriosFirefox;
    private readonly Action<string> _log;
    private readonly bool _permitirSistemaReal;
    private readonly string? _valorGithubActions;

    private static readonly JsonSerializerOptions OpcoesJson = new() { WriteIndented = true };

    public AplicadorPoliticas(
        string caminhoManifesto,
        IRegistroPoliticas registro,
        Func<IReadOnlyList<string>>? localizarDiretoriosFirefox = null,
        Action<string>? log = null,
        bool permitirSistemaReal = false)
        : this(caminhoManifesto, registro, localizarDiretoriosFirefox, log, permitirSistemaReal, Environment.GetEnvironmentVariable("GITHUB_ACTIONS")) { }

    public AplicadorPoliticas(
        string caminhoManifesto,
        IRegistroPoliticas registro,
        Func<IReadOnlyList<string>>? localizarDiretoriosFirefox,
        Action<string>? log,
        bool permitirSistemaReal,
        string? valorGithubActions)
    {
        _caminhoManifesto = Path.GetFullPath(caminhoManifesto);
        _registro = registro;
        _localizarDiretoriosFirefox = localizarDiretoriosFirefox ?? LocalizarDiretoriosFirefoxInstalados;
        _log = log ?? (_ => { });
        _permitirSistemaReal = permitirSistemaReal;
        _valorGithubActions = valorGithubActions;
    }

    public bool TemManifesto => File.Exists(_caminhoManifesto);

    /// <summary>Diretórios reais de instalação do Firefox (somente onde firefox.exe existe).</summary>
    public static IReadOnlyList<string> LocalizarDiretoriosFirefoxInstalados()
    {
        var candidatos = new List<string>
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Mozilla Firefox"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Mozilla Firefox"),
        };

        try
        {
            using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
            using var mozilla = hklm.OpenSubKey(@"SOFTWARE\Mozilla\Mozilla Firefox", writable: false);
            if (mozilla is not null)
            {
                foreach (var sub in mozilla.GetSubKeyNames())
                {
                    using var main = mozilla.OpenSubKey(sub + @"\Main", writable: false);
                    if (main?.GetValue("Install Directory") is string dir && !string.IsNullOrWhiteSpace(dir))
                        candidatos.Add(dir);
                }
            }
        }
        catch (Exception) { /* leitura opcional do registro */ }

        return candidatos
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Select(Path.GetFullPath)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(d => File.Exists(Path.Combine(d, "firefox.exe")))
            .ToArray();
    }

    private void ValidarCaminhoFirefox(string dir)
    {
        var completo = Path.GetFullPath(dir);
        var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        var emTemp = completo.StartsWith(temp, StringComparison.OrdinalIgnoreCase);
        if (!emTemp && !_permitirSistemaReal && _valorGithubActions != "true")
            throw new InvalidOperationException($"Recusado: pasta real do Firefox fora de Temp ({completo}) não pode ser modificada fora do serviço ou Actions.");
    }

    public ResultadoPoliticas Aplicar(IEnumerable<string> dominios)
    {
        var dirsFirefox = _localizarDiretoriosFirefox();
        foreach (var d in dirsFirefox) ValidarCaminhoFirefox(d);

        var manifesto = CarregarManifesto() ?? new ManifestoPoliticasData();
        var regrasChromium = MontadorPoliticas.RegrasUrlChromium(dominios);
        var padroesFirefox = MontadorPoliticas.PadroesFirefox(dominios);
        var alterou = false;
        var erros = 0;

        foreach (var alvo in MontadorPoliticas.AlvosChromium)
        {
            try
            {
                if (AplicarChromium(alvo, regrasChromium, manifesto)) alterou = true;
            }
            catch (Exception e)
            {
                erros++;
                _log($"falha ao aplicar políticas em {alvo.Navegador}: {e.Message}");
            }
        }

        if (_registro.ChaveExiste(MontadorPoliticas.CaminhoRegistroFirefox)
            || manifesto.Registros.ContainsKey(MontadorPoliticas.CaminhoRegistroFirefox))
        {
            try
            {
                if (AplicarFirefoxRegistro(padroesFirefox, manifesto)) alterou = true;
            }
            catch (Exception e)
            {
                erros++;
                _log($"falha ao aplicar políticas no Registro do Firefox: {e.Message}");
            }
        }

        foreach (var dir in dirsFirefox)
        {
            try
            {
                if (AplicarFirefoxArquivo(dir, padroesFirefox, manifesto)) alterou = true;
            }
            catch (Exception e)
            {
                erros++;
                _log($"falha ao aplicar policies.json do Firefox em {dir}: {e.Message}");
            }
        }

        if (manifesto.Registros.Count > 0 || manifesto.ArquivosFirefox.Count > 0)
            SalvarManifesto(manifesto);

        return new(alterou, erros);
    }

    public ResultadoPoliticas Reverter()
    {
        if (!File.Exists(_caminhoManifesto)) return new(false, 0);

        var manifesto = CarregarManifesto();
        if (manifesto is null)
        {
            File.Delete(_caminhoManifesto);
            return new(false, 0);
        }

        var alterou = false;
        var erros = 0;

        foreach (var chave in manifesto.Registros.Keys.ToList())
        {
            try
            {
                if (ReverterRegistro(manifesto.Registros[chave])) alterou = true;
                manifesto.Registros.Remove(chave);
                SalvarManifestoOuApagarSeVazio(manifesto);
            }
            catch (Exception e)
            {
                erros++;
                _log($"falha ao reverter políticas no Registro ({chave}): {e.Message}");
            }
        }

        foreach (var caminho in manifesto.ArquivosFirefox.Keys.ToList())
        {
            try
            {
                if (ReverterFirefoxArquivo(caminho, manifesto.ArquivosFirefox[caminho])) alterou = true;
                manifesto.ArquivosFirefox.Remove(caminho);
                SalvarManifestoOuApagarSeVazio(manifesto);
            }
            catch (Exception e)
            {
                erros++;
                _log($"falha ao reverter policies.json do Firefox ({caminho}): {e.Message}");
            }
        }

        SalvarManifestoOuApagarSeVazio(manifesto);
        return new(alterou, erros);
    }

    private bool AplicarChromium(AlvoRegistroPolitica alvo, IReadOnlyList<string> regras, ManifestoPoliticasData manifesto)
    {
        if (!manifesto.Registros.TryGetValue(alvo.CaminhoChaveBase, out var regMan))
        {
            regMan = new ManifestoChaveRegistro { CaminhoBase = alvo.CaminhoChaveBase };
            manifesto.Registros[alvo.CaminhoChaveBase] = regMan;
        }

        var alterou = false;
        var subLista = alvo.CaminhoChaveBase + @"\" + alvo.SubchaveBloqueio;

        // 1. Garante chaves e registra quais foram criadas pelo Foco antes de escrever valores
        RegistrarNovasChaves(regMan, _registro.GarantirChave(alvo.CaminhoChaveBase));
        if (regras.Count > 0 || _registro.ChaveExiste(subLista))
            RegistrarNovasChaves(regMan, _registro.GarantirChave(subLista));

        // 2. DoH desligado
        var valoresBase = _registro.LerValores(alvo.CaminhoChaveBase);
        if (!regMan.ValoresOriginais.ContainsKey(alvo.NomeValorDoH))
        {
            regMan.ValoresOriginais[alvo.NomeValorDoH] = valoresBase.TryGetValue(alvo.NomeValorDoH, out var orig)
                ? SnapshotValor.De(orig)
                : null;
            SalvarManifesto(manifesto);
        }

        if (!valoresBase.TryGetValue(alvo.NomeValorDoH, out var atualDoH)
            || atualDoH.Tipo != TipoValorRegistro.String
            || !string.Equals(atualDoH.Valor as string, alvo.ValorDoH, StringComparison.Ordinal))
        {
            _registro.DefinirValor(alvo.CaminhoChaveBase, alvo.NomeValorDoH, new(TipoValorRegistro.String, alvo.ValorDoH));
            alterou = true;
        }

        // 3. URLBlocklist preservando preexistentes e slots externos
        if (regras.Count > 0 || regMan.SlotsLista.Count > 0)
        {
            var existentesLista = _registro.ChaveExiste(subLista)
                ? _registro.LerValores(subLista)
                : new Dictionary<string, ValorRegistroPolitica>();

            var plano = MontadorPoliticas.PlanejarAplicacaoLista(existentesLista, regMan.SlotsLista, regras);
            var mudouSlots = plano.DefinirValores.Count > 0 || plano.RemoverNomes.Count > 0 || plano.NovoMapaFoco.Count != regMan.SlotsLista.Count;

            if (mudouSlots)
            {
                regMan.SlotsLista = new Dictionary<string, string>(plano.NovoMapaFoco, StringComparer.OrdinalIgnoreCase);
                SalvarManifesto(manifesto); // persiste antes de gravar no registro para garantir reversão em queda
            }

            foreach (var rem in plano.RemoverNomes)
            {
                _registro.RemoverValor(subLista, rem);
                alterou = true;
            }
            foreach (var (nome, valor) in plano.DefinirValores)
            {
                _registro.DefinirValor(subLista, nome, new(TipoValorRegistro.String, valor));
                alterou = true;
            }
        }

        return alterou;
    }

    private bool AplicarFirefoxRegistro(IReadOnlyList<string> padroes, ManifestoPoliticasData manifesto)
    {
        var basePath = MontadorPoliticas.CaminhoRegistroFirefox;
        if (!manifesto.Registros.TryGetValue(basePath, out var regMan))
        {
            regMan = new ManifestoChaveRegistro { CaminhoBase = basePath };
            manifesto.Registros[basePath] = regMan;
        }

        var alterou = false;
        var dohPath = basePath + @"\DNSOverHTTPS";
        var wfPath = basePath + @"\WebsiteFilter";
        var blockPath = wfPath + @"\Block";

        RegistrarNovasChaves(regMan, _registro.GarantirChave(dohPath));
        if (padroes.Count > 0 || _registro.ChaveExiste(blockPath))
            RegistrarNovasChaves(regMan, _registro.GarantirChave(blockPath));

        var dohVals = _registro.LerValores(dohPath);
        if (!regMan.ValoresOriginais.ContainsKey(@"DNSOverHTTPS\Enabled"))
        {
            regMan.ValoresOriginais[@"DNSOverHTTPS\Enabled"] = dohVals.TryGetValue("Enabled", out var o1) ? SnapshotValor.De(o1) : null;
            regMan.ValoresOriginais[@"DNSOverHTTPS\Locked"] = dohVals.TryGetValue("Locked", out var o2) ? SnapshotValor.De(o2) : null;
            SalvarManifesto(manifesto);
        }

        if (!dohVals.TryGetValue("Enabled", out var en) || en.Tipo != TipoValorRegistro.DWord || !Equals(Convert.ToInt32(en.Valor), 0))
        {
            _registro.DefinirValor(dohPath, "Enabled", new(TipoValorRegistro.DWord, 0));
            alterou = true;
        }
        if (!dohVals.TryGetValue("Locked", out var lk) || lk.Tipo != TipoValorRegistro.DWord || !Equals(Convert.ToInt32(lk.Valor), 1))
        {
            _registro.DefinirValor(dohPath, "Locked", new(TipoValorRegistro.DWord, 1));
            alterou = true;
        }

        if (padroes.Count > 0 || regMan.SlotsLista.Count > 0)
        {
            var existentesBlock = _registro.LerValores(blockPath);
            var plano = MontadorPoliticas.PlanejarAplicacaoLista(existentesBlock, regMan.SlotsLista, padroes);
            if (plano.DefinirValores.Count > 0 || plano.RemoverNomes.Count > 0 || plano.NovoMapaFoco.Count != regMan.SlotsLista.Count)
            {
                regMan.SlotsLista = new Dictionary<string, string>(plano.NovoMapaFoco, StringComparer.OrdinalIgnoreCase);
                SalvarManifesto(manifesto);
            }
            foreach (var rem in plano.RemoverNomes) { _registro.RemoverValor(blockPath, rem); alterou = true; }
            foreach (var (nome, valor) in plano.DefinirValores) { _registro.DefinirValor(blockPath, nome, new(TipoValorRegistro.String, valor)); alterou = true; }
        }

        return alterou;
    }

    private bool ReverterRegistro(ManifestoChaveRegistro regMan)
    {
        var alterou = false;
        var ehFirefox = string.Equals(regMan.CaminhoBase, MontadorPoliticas.CaminhoRegistroFirefox, StringComparison.OrdinalIgnoreCase);
        var subLista = ehFirefox ? regMan.CaminhoBase + @"\WebsiteFilter\Block" : regMan.CaminhoBase + @"\URLBlocklist";

        if (regMan.SlotsLista.Count > 0 && _registro.ChaveExiste(subLista))
        {
            var atuais = _registro.LerValores(subLista);
            foreach (var nome in MontadorPoliticas.PlanejarReversaoLista(atuais, regMan.SlotsLista))
            {
                _registro.RemoverValor(subLista, nome);
                alterou = true;
            }
        }

        foreach (var (chaveValor, orig) in regMan.ValoresOriginais)
        {
            var idx = chaveValor.IndexOf('\\');
            var caminhoChave = idx >= 0 ? regMan.CaminhoBase + @"\" + chaveValor[..idx] : regMan.CaminhoBase;
            var nomeValor = idx >= 0 ? chaveValor[(idx + 1)..] : chaveValor;
            if (!_registro.ChaveExiste(caminhoChave)) continue;

            var atuais = _registro.LerValores(caminhoChave);
            if (!atuais.TryGetValue(nomeValor, out var atual)) continue;

            // Preserva alterações externas caso o valor atual não seja o que o Foco gravou.
            var ehDoFoco = chaveValor switch
            {
                "DnsOverHttpsMode" => atual.Tipo == TipoValorRegistro.String && string.Equals(atual.Valor as string, "off", StringComparison.Ordinal),
                @"DNSOverHTTPS\Enabled" => atual.Tipo == TipoValorRegistro.DWord && Equals(Convert.ToInt32(atual.Valor), 0),
                @"DNSOverHTTPS\Locked" => atual.Tipo == TipoValorRegistro.DWord && Equals(Convert.ToInt32(atual.Valor), 1),
                _ => false
            };
            if (!ehDoFoco) continue;

            if (orig is null)
            {
                _registro.RemoverValor(caminhoChave, nomeValor);
                alterou = true;
            }
            else
            {
                var restaurado = orig.ParaValor();
                if (atual.Tipo != restaurado.Tipo || !Equals(atual.Valor, restaurado.Valor))
                {
                    _registro.DefinirValor(caminhoChave, nomeValor, restaurado);
                    alterou = true;
                }
            }
        }

        // Remove em ordem inversa apenas chaves que o Foco criou e que estão completamente vazias
        for (var i = regMan.ChavesCriadas.Count - 1; i >= 0; i--)
        {
            if (_registro.TentarRemoverChaveSeVazia(regMan.ChavesCriadas[i]))
                alterou = true;
        }

        return alterou;
    }

    private bool AplicarFirefoxArquivo(string dirFirefox, IReadOnlyList<string> padroes, ManifestoPoliticasData manifesto)
    {
        var dirDist = Path.Combine(dirFirefox, "distribution");
        var caminhoArquivo = Path.Combine(dirDist, "policies.json");

        manifesto.ArquivosFirefox.TryGetValue(caminhoArquivo, out var manAnterior);
        var distExistiaAntes = Directory.Exists(dirDist);
        var atual = File.Exists(caminhoArquivo) ? File.ReadAllText(caminhoArquivo, Encoding.UTF8) : null;

        var res = MontadorPoliticas.AplicarEmPoliciesJson(atual, manAnterior, padroes);
        if (!res.Alterou && manAnterior is not null) return false;

        var distCriada = manAnterior?.DistributionCriadaPeloFoco ?? !distExistiaAntes;
        manifesto.ArquivosFirefox[caminhoArquivo] = res.Manifesto with { DistributionCriadaPeloFoco = distCriada };
        SalvarManifesto(manifesto);

        if (!Directory.Exists(dirDist)) Directory.CreateDirectory(dirDist);
        GravarTextoAtomico(caminhoArquivo, res.NovoJson);
        return true;
    }

    private static bool ReverterFirefoxArquivo(string caminhoArquivo, ManifestoFirefoxArquivo man)
    {
        var alterou = false;
        if (File.Exists(caminhoArquivo))
        {
            var atual = File.ReadAllText(caminhoArquivo, Encoding.UTF8);
            var res = MontadorPoliticas.ReverterDePoliciesJson(atual, man);
            if (res.RemoverArquivo)
            {
                File.Delete(caminhoArquivo);
                alterou = true;
            }
            else if (res.NovoJson is not null && !string.Equals(atual, res.NovoJson, StringComparison.Ordinal))
            {
                GravarTextoAtomico(caminhoArquivo, res.NovoJson);
                alterou = true;
            }
        }

        if (man.DistributionCriadaPeloFoco)
        {
            var dirDist = Path.GetDirectoryName(caminhoArquivo)!;
            if (Directory.Exists(dirDist) && Directory.GetFileSystemEntries(dirDist).Length == 0)
            {
                Directory.Delete(dirDist, recursive: false);
                alterou = true;
            }
        }

        return alterou;
    }

    private static void RegistrarNovasChaves(ManifestoChaveRegistro regMan, IReadOnlyList<string> criadas)
    {
        foreach (var c in criadas)
        {
            if (!regMan.ChavesCriadas.Contains(c, StringComparer.OrdinalIgnoreCase))
                regMan.ChavesCriadas.Add(c);
        }
    }

    private ManifestoPoliticasData? CarregarManifesto()
    {
        if (!File.Exists(_caminhoManifesto)) return null;
        try
        {
            var json = File.ReadAllText(_caminhoManifesto, Encoding.UTF8);
            return JsonSerializer.Deserialize<ManifestoPoliticasData>(json);
        }
        catch (JsonException e)
        {
            _log($"politicas-manifesto.json corrompido ({e.Message}); movendo para .corrompido.");
            try { File.Move(_caminhoManifesto, _caminhoManifesto + ".corrompido", overwrite: true); } catch (IOException) { }
            return null;
        }
    }

    private void SalvarManifesto(ManifestoPoliticasData manifesto)
    {
        var dir = Path.GetDirectoryName(_caminhoManifesto);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        GravarTextoAtomico(_caminhoManifesto, JsonSerializer.Serialize(manifesto, OpcoesJson));
    }

    private void SalvarManifestoOuApagarSeVazio(ManifestoPoliticasData manifesto)
    {
        if (manifesto.Registros.Count == 0 && manifesto.ArquivosFirefox.Count == 0)
        {
            if (File.Exists(_caminhoManifesto)) File.Delete(_caminhoManifesto);
        }
        else
        {
            SalvarManifesto(manifesto);
        }
    }

    private static void GravarTextoAtomico(string caminho, string texto)
    {
        var dir = Path.GetDirectoryName(caminho);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(texto);
        if (!File.Exists(caminho)) { File.WriteAllBytes(caminho, bytes); return; }
        var tmp = caminho + ".foco.tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Replace(tmp, caminho, null);
    }

    private sealed class ManifestoPoliticasData
    {
        public Dictionary<string, ManifestoChaveRegistro> Registros { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, ManifestoFirefoxArquivo> ArquivosFirefox { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class ManifestoChaveRegistro
    {
        public string CaminhoBase { get; set; } = "";
        public List<string> ChavesCriadas { get; set; } = [];
        public Dictionary<string, SnapshotValor?> ValoresOriginais { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> SlotsLista { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed class SnapshotValor
    {
        public TipoValorRegistro Tipo { get; set; }
        public string? Texto { get; set; }
        public long? Numero { get; set; }
        public string[]? ListaTextos { get; set; }
        public string? BinarioBase64 { get; set; }

        public static SnapshotValor De(ValorRegistroPolitica v) => new()
        {
            Tipo = v.Tipo,
            Texto = v.Tipo is TipoValorRegistro.String or TipoValorRegistro.ExpandString ? v.Valor as string : null,
            Numero = v.Tipo is TipoValorRegistro.DWord or TipoValorRegistro.QWord && v.Valor is not null ? Convert.ToInt64(v.Valor) : null,
            ListaTextos = v.Tipo == TipoValorRegistro.MultiString ? v.Valor as string[] : null,
            BinarioBase64 = v.Tipo == TipoValorRegistro.Binary && v.Valor is byte[] b ? Convert.ToBase64String(b) : null
        };

        public ValorRegistroPolitica ParaValor() => Tipo switch
        {
            TipoValorRegistro.String or TipoValorRegistro.ExpandString => new(Tipo, Texto ?? ""),
            TipoValorRegistro.DWord => new(Tipo, unchecked((int)(Numero ?? 0))),
            TipoValorRegistro.QWord => new(Tipo, Numero ?? 0L),
            TipoValorRegistro.MultiString => new(Tipo, ListaTextos ?? []),
            TipoValorRegistro.Binary => new(Tipo, BinarioBase64 is not null ? Convert.FromBase64String(BinarioBase64) : Array.Empty<byte>()),
            _ => new(TipoValorRegistro.String, Texto ?? "")
        };
    }
}
