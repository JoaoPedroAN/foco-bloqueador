using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Foco.Nucleo;

namespace Foco.App;

/// <summary>Gerenciador de temas dinâmicos (Escuro B padrão e Claro D Papel Quente) aplicados via DynamicResource em TabControl.Resources.</summary>
public static class Temas
{
    public const string Escuro = "escuro";
    public const string Claro = "claro";

    private static readonly Dictionary<string, string> PaletaEscuro = new()
    {
        ["CorFundo"] = "#15171A",
        ["CorCard"] = "#202327",
        ["CorCard2"] = "#292D32",
        ["CorBorda"] = "#383C40",
        ["CorTexto"] = "#E9EAEE",
        ["CorTextoSecundario"] = "#ACB3BF",
        ["CorTextoFraco"] = "#717684",
        ["CorDestaque"] = "#D4EE5E",
        ["CorTextoDestaque"] = "#1C1E24",
        ["CorAcento"] = "#D4EE5E",
        ["CorOk"] = "#5BCF9C",
        ["CorOkFundo"] = "#1A332A",
        ["CorAviso"] = "#F59A5E",
        ["CorAvisoFundo"] = "#33261C",
        ["CorAlerta"] = "#EE6672",
        ["CorAlertaFundo"] = "#381E22",
        ["CorInfo"] = "#62C9EC",
        ["CorRoxo"] = "#AE9BF5",
        ["CorPillAtiva"] = "#292D32",
        ["CorPillTextoAtiva"] = "#E9EAEE",
        ["CorBotaoDesabilitado"] = "#32363C",
        ["CorTextoDesabilitado"] = "#6B7280",
        ["CorTrilho"] = "#363A44",
        ["CorChipFundo"] = "#292D32",
        ["CorBordaAviso"] = "#66472E",
    };

    private static readonly Dictionary<string, string> PaletaClaro = new()
    {
        ["CorFundo"] = "#F3F4EF",
        ["CorCard"] = "#FFFFFF",
        ["CorCard2"] = "#F2F4EE",
        ["CorBorda"] = "#DFE3D9",
        ["CorTexto"] = "#25262C",
        ["CorTextoSecundario"] = "#59645D",
        ["CorTextoFraco"] = "#8E9590",
        ["CorDestaque"] = "#25262C",
        ["CorTextoDestaque"] = "#FBFAF8",
        ["CorAcento"] = "#A9C93A",
        ["CorOk"] = "#2FA572",
        ["CorOkFundo"] = "#E5F5EE",
        ["CorAviso"] = "#B85A1B",
        ["CorAvisoFundo"] = "#FCEEE2",
        ["CorAlerta"] = "#DD5160",
        ["CorAlertaFundo"] = "#FDECEE",
        ["CorInfo"] = "#2EA6CF",
        ["CorRoxo"] = "#7F68E0",
        ["CorPillAtiva"] = "#FFFFFF",
        ["CorPillTextoAtiva"] = "#25262C",
        ["CorBotaoDesabilitado"] = "#E2E5DC",
        ["CorTextoDesabilitado"] = "#949B92",
        ["CorTrilho"] = "#E5E2DB",
        ["CorChipFundo"] = "#F2F4EE",
        ["CorBordaAviso"] = "#EBC4A3",
    };

    public static IReadOnlyDictionary<string, string> ChavesObrigatorias => PaletaEscuro;

    public static string Normalizar(string? tema) =>
        string.Equals(tema?.Trim(), Claro, StringComparison.OrdinalIgnoreCase) ? Claro : Escuro;

    private static string PastaConfig(string? pasta) =>
        pasta ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            ConfigServico.Atual.EhDev ? "FocoDev" : "Foco");

    public static string CarregarPreferencia(string? pasta = null)
    {
        try
        {
            var arquivo = Path.Combine(PastaConfig(pasta), "tema.txt");
            if (!File.Exists(arquivo)) return Escuro;
            return Normalizar(File.ReadAllText(arquivo));
        }
        catch (Exception)
        {
            return Escuro;
        }
    }

    public static void SalvarPreferencia(string tema, string? pasta = null)
    {
        try
        {
            var dir = PastaConfig(pasta);
            Directory.CreateDirectory(dir);
            File.WriteAllText(Path.Combine(dir, "tema.txt"), Normalizar(tema));
        }
        catch (Exception)
        {
            // preferência visual nunca pode quebrar a interface
        }
    }

    public static void Aplicar(TabControl abas, Window? janela, string tema)
    {
        var paleta = Normalizar(tema) == Claro ? PaletaClaro : PaletaEscuro;
        // Atualiza chaves individualmente para preservar os Style e Converter declarados no XAML.
        foreach (var (chave, hex) in paleta)
        {
            abas.Resources[chave] = CriarBrush(hex);
        }
        if (janela is not null)
        {
            janela.Background = (SolidColorBrush)abas.Resources["CorFundo"];
        }
    }

    private static SolidColorBrush CriarBrush(string hex)
    {
        var cor = (Color)ColorConverter.ConvertFromString(hex);
        var brush = new SolidColorBrush(cor);
        brush.Freeze();
        return brush;
    }
}
