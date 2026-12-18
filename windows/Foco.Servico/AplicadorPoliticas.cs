using System.Runtime.InteropServices;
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
                AplicarChromium(alvo, regrasChromium, manifesto, ref alterou);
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
                AplicarFirefoxRegistro(padroesFirefox, manifesto, ref alterou);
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

        if (alterou) NotificarMudancaDePoliticas();
        return new(alterou, erros);
    }

    internal bool RecuperacaoPendente => File.Exists(_caminhoManifesto) || File.Exists(_caminhoManifesto + ".corrompido");

    public ResultadoPoliticas Reverter()
    {
        if (!File.Exists(_caminhoManifesto)) return new(false, 0);

        var manifesto = CarregarManifesto();
        if (manifesto is null) return new(false, 0);

        var alterou = false;
        var erros = 0;

        foreach (var chave in manifesto.Registros.Keys.ToList())
        {
            try
            {
                ReverterRegistro(manifesto.Registros[chave], ref alterou);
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

        if (alterou) NotificarMudancaDePoliticas();
        SalvarManifestoOuApagarSeVazio(manifesto);
        return new(alterou, erros);
    }

    private void NotificarMudancaDePoliticas()
    {
        // Somente o adaptador real, já protegido pela guarda do serviço/runner, chama a API.
        if (_registro is not RegistroWindowsPoliticas) return;

        const uint rpForce = 1;
        var atualizou = RefreshPolicyEx(true, rpForce);
        var erroRefresh = atualizou ? 0 : Marshal.GetLastWin32Error();

        // Complementa a notificação de Diretiva de Grupo na sessão da chamada.
        // WM_SETTINGCHANGE com "Policy" carrega ponteiro e requer envio síncrono.
        const uint wmSettingChange = 0x001A;
        const uint smtoAbortIfHung = 0x0002;
        var notificou = SendMessageTimeoutW(0xFFFF, wmSettingChange, 1, "Policy", smtoAbortIfHung, 100, out _);
        var erroMensagem = notificou != 0 ? 0 : Marshal.GetLastWin32Error();
        _log($"recarga de políticas: RefreshPolicyEx(máquina, RP_FORCE)={atualizou} (erro={erroRefresh}); "
            + $"WM_SETTINGCHANGE(Policy)={notificou != 0} (erro={erroMensagem}).");
    }

    [DllImport("userenv.dll", SetLastError = true, ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool RefreshPolicyEx([MarshalAs(UnmanagedType.Bool)] bool maquina, uint flags);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true, ExactSpelling = true)]
    private static extern nint SendMessageTimeoutW(nint janela, uint msg, nuint wParam, string lParam,
        uint flags, uint tempoMs, out nuint resultado);

    private void AplicarChromium(AlvoRegistroPolitica alvo, IReadOnlyList<string> regras,
        ManifestoPoliticasData manifesto, ref bool alterou)
    {
        var basePath = alvo.CaminhoChaveBase;
        var regMan = manifesto.Registros.GetValueOrDefault(basePath) ?? new ManifestoChaveRegistro { CaminhoBase = basePath };
        var subLista = basePath + @"\" + alvo.SubchaveBloqueio;

        GarantirChaveRastreada(basePath, regMan, manifesto, ref alterou);

        var valoresBase = _registro.LerValores(basePath);
        if (!valoresBase.TryGetValue(alvo.NomeValorDoH, out var atualDoH)
            || atualDoH.Tipo != TipoValorRegistro.String
            || !string.Equals(atualDoH.Valor as string, alvo.ValorDoH, StringComparison.Ordinal))
        {
            if (!regMan.ValoresOriginais.ContainsKey(alvo.NomeValorDoH))
            {
                regMan.ValoresOriginais[alvo.NomeValorDoH] = atualDoH is null ? null : SnapshotValor.De(atualDoH);
                PersistirRegistro(manifesto, regMan);
            }

            _registro.DefinirValor(basePath, alvo.NomeValorDoH, new(TipoValorRegistro.String, alvo.ValorDoH));
            alterou = true;
        }

        if (regras.Count > 0)
            GarantirChaveRastreada(subLista, regMan, manifesto, ref alterou);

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
                PersistirRegistro(manifesto, regMan);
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
    }

    private void AplicarFirefoxRegistro(IReadOnlyList<string> padroes, ManifestoPoliticasData manifesto, ref bool alterou)
    {
        var basePath = MontadorPoliticas.CaminhoRegistroFirefox;
        var regMan = manifesto.Registros.GetValueOrDefault(basePath) ?? new ManifestoChaveRegistro { CaminhoBase = basePath };
        var dohPath = basePath + @"\DNSOverHTTPS";
        var blockPath = basePath + @"\WebsiteFilter\Block";

        GarantirChaveRastreada(dohPath, regMan, manifesto, ref alterou);
        var dohVals = _registro.LerValores(dohPath);
        var mudancasDoH = new[] { (Nome: "Enabled", Desejado: 0), (Nome: "Locked", Desejado: 1) }
            .Where(v => !dohVals.TryGetValue(v.Nome, out var atual)
                || atual.Tipo != TipoValorRegistro.DWord || !Equals(atual.Valor, v.Desejado))
            .ToArray();

        // Valida os valores da política em conjunto antes de alterar qualquer parte dela.
        foreach (var (nome, _) in mudancasDoH)
        {
            var caminho = @"DNSOverHTTPS\" + nome;
            if (!regMan.ValoresOriginais.ContainsKey(caminho))
            {
                var atual = dohVals.GetValueOrDefault(nome);
                regMan.ValoresOriginais[caminho] = atual is null ? null : SnapshotValor.De(atual);
            }
        }
        if (mudancasDoH.Length > 0)
            PersistirRegistro(manifesto, regMan);
        foreach (var (nome, desejado) in mudancasDoH)
        {
            _registro.DefinirValor(dohPath, nome, new(TipoValorRegistro.DWord, desejado));
            alterou = true;
        }

        if (padroes.Count > 0)
            GarantirChaveRastreada(blockPath, regMan, manifesto, ref alterou);

        if (padroes.Count > 0 || regMan.SlotsLista.Count > 0)
        {
            var existentesBlock = _registro.LerValores(blockPath);
            var plano = MontadorPoliticas.PlanejarAplicacaoLista(existentesBlock, regMan.SlotsLista, padroes);
            if (plano.DefinirValores.Count > 0 || plano.RemoverNomes.Count > 0 || plano.NovoMapaFoco.Count != regMan.SlotsLista.Count)
            {
                regMan.SlotsLista = new Dictionary<string, string>(plano.NovoMapaFoco, StringComparer.OrdinalIgnoreCase);
                PersistirRegistro(manifesto, regMan);
            }
            foreach (var rem in plano.RemoverNomes)
            {
                _registro.RemoverValor(blockPath, rem);
                alterou = true;
            }
            foreach (var (nome, valor) in plano.DefinirValores)
            {
                _registro.DefinirValor(blockPath, nome, new(TipoValorRegistro.String, valor));
                alterou = true;
            }
        }
    }

    private void ReverterRegistro(ManifestoChaveRegistro regMan, ref bool alterou)
    {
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

    private void GarantirChaveRastreada(string caminho, ManifestoChaveRegistro regMan,
        ManifestoPoliticasData manifesto, ref bool alterou)
    {
        var criadas = _registro.GarantirChave(caminho);
        if (criadas.Count == 0) return;
        alterou = true;
        var entradaExistia = manifesto.Registros.ContainsKey(regMan.CaminhoBase);
        RegistrarNovasChaves(regMan, criadas);
        try
        {
            PersistirRegistro(manifesto, regMan);
        }
        catch
        {
            // Ainda não gravamos valores nesta chave. Desfaz apenas as chaves novas vazias
            // se a gravação do manifesto falhar, preservando chaves ocupadas por terceiros.
            for (var i = criadas.Count - 1; i >= 0; i--)
            {
                var criada = criadas[i];
                try
                {
                    if (_registro.TentarRemoverChaveSeVazia(criada))
                        regMan.ChavesCriadas.RemoveAll(c => string.Equals(c, criada, StringComparison.OrdinalIgnoreCase));
                }
                catch (Exception e)
                {
                    _log($"falha ao desfazer a criação de {criada}: {e.Message}");
                }
            }

            if (!entradaExistia && regMan.ChavesCriadas.Count == 0)
                manifesto.Registros.Remove(regMan.CaminhoBase);
            throw;
        }
    }

    private void PersistirRegistro(ManifestoPoliticasData manifesto, ManifestoChaveRegistro regMan)
    {
        manifesto.Registros[regMan.CaminhoBase] = regMan;
        SalvarManifesto(manifesto);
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
            return JsonSerializer.Deserialize<ManifestoPoliticasData>(json)
                ?? throw new JsonException("manifesto nulo");
        }
        catch (JsonException e)
        {
            _log($"politicas-manifesto.json corrompido ({e.Message}); movendo para .corrompido.");
            File.Move(_caminhoManifesto, _caminhoManifesto + ".corrompido", overwrite: true);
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
        var tmp = caminho + ".foco.tmp";
        var temporarioAberto = false;
        try
        {
            using (var arquivo = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                temporarioAberto = true;
                arquivo.Write(bytes);
                arquivo.Flush(flushToDisk: true);
            }
            if (File.Exists(caminho))
                File.Replace(tmp, caminho, null);
            else
                File.Move(tmp, caminho);
        }
        finally
        {
            if (temporarioAberto) File.Delete(tmp);
        }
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

        public static SnapshotValor De(ValorRegistroPolitica valor)
        {
            if (valor.Tipo == TipoValorRegistro.Outro)
                throw new PoliticaExternaInvalidaException("Tipo de valor preexistente no Registro sem suporte a restauração.");

            return new()
            {
                Tipo = valor.Tipo,
                Texto = valor.Tipo is TipoValorRegistro.String or TipoValorRegistro.ExpandString ? valor.Valor as string : null,
                Numero = valor.Tipo is TipoValorRegistro.DWord or TipoValorRegistro.QWord && valor.Valor is not null ? Convert.ToInt64(valor.Valor) : null,
                ListaTextos = valor.Tipo == TipoValorRegistro.MultiString ? valor.Valor as string[] : null,
                BinarioBase64 = valor.Tipo == TipoValorRegistro.Binary && valor.Valor is byte[] b ? Convert.ToBase64String(b) : null
            };
        }

        public ValorRegistroPolitica ParaValor() => Tipo switch
        {
            TipoValorRegistro.String or TipoValorRegistro.ExpandString => new(Tipo, Texto ?? ""),
            TipoValorRegistro.DWord => new(Tipo, unchecked((int)(Numero ?? 0))),
            TipoValorRegistro.QWord => new(Tipo, Numero ?? 0L),
            TipoValorRegistro.MultiString => new(Tipo, ListaTextos ?? []),
            TipoValorRegistro.Binary => new(Tipo, BinarioBase64 is not null ? Convert.FromBase64String(BinarioBase64) : Array.Empty<byte>()),
            _ => throw new PoliticaExternaInvalidaException("Tipo do manifesto sem suporte a restauração.")
        };
    }
}
