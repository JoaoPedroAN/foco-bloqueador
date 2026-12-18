namespace Foco.Nucleo;

/// <summary>Nomes e pastas do serviço. Produção e dev ficam separados (outro cano, outra pasta, outras marcas no hosts).</summary>
public sealed record ConfigServico(string NomeServico, string NomePipe, string PastaDados, bool EhDev)
{
    private static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    public static readonly ConfigServico Producao = new("FocoServico", "foco-servico", Path.Combine(ProgramData, "Foco"), false);
    public static readonly ConfigServico Dev = new("FocoServicoDev", "foco-servico-dev", Path.Combine(ProgramData, "FocoDev"), true);

    public static ConfigServico Para(bool dev) => dev ? Dev : Producao;
    public static ConfigServico Atual => Para(Limites.EhBuildDev);

    public string ArquivoSessao => Path.Combine(PastaDados, "sessao.json");
    public string ArquivoLog => Path.Combine(PastaDados, "servico.log");
    public string NomeTarefaVigia => EhDev ? "FocoVigiaDev" : "FocoVigia";
    public string NomeGrupoFirewall => EhDev ? "FocoBloqueadorDev" : "FocoBloqueador";
    public string PastaListasExternas => Path.Combine(PastaDados, "listas-externas");
    public string ArquivoListaPorno => Path.Combine(PastaListasExternas, "stevenblack-porn.hosts");
}
