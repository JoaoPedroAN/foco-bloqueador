using System.Reflection;

namespace Foco.Nucleo;

/// <summary>Carrega a lista padrão embutida (fonte: listas/padrao.json; dev: listas/padrao-dev.json, seção 3.3).</summary>
public static class ListaPadrao
{
    public static ListaBloqueio Carregar(bool dev)
    {
        var nome = dev ? "Foco.Nucleo.listas.padrao-dev.json" : "Foco.Nucleo.listas.padrao.json";
        using var fluxo = Assembly.GetExecutingAssembly().GetManifestResourceStream(nome)
                          ?? throw new InvalidOperationException($"Recurso embutido não encontrado: {nome}");
        using var leitor = new StreamReader(fluxo);
        return ListaBloqueio.DeJson(leitor.ReadToEnd());
    }

    /// <summary>A lista padrão do build atual (dev ou produção).</summary>
    public static ListaBloqueio Atual => Carregar(Limites.EhBuildDev);
}
