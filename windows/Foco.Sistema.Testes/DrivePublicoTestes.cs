using static Foco.Sistema.Testes.ProvasDoRunner;

namespace Foco.Sistema.Testes;

public partial class ServicoSistemaTestes
{
    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task W02_DrivePublico() => MedirDriveAsync(false);

    [FatoSistema, Trait("Categoria", "DiagnosticoR4")]
    public Task P3_DriveEdge() => MedirDriveAsync(true);

    private async Task MedirDriveAsync(bool extensao)
    {
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        var log = Path.Combine(PastaEvidencias!, "drive.log");
        bool Medir(string fase)
        {
            var script = Path.Combine(RaizDoRepositorio(), "ferramentas", "testes", "drive-publico.py");
            var modo = extensao ? " --edge" : "";
            var r = Executar("python", $"\"{script}\" {fase}{modo}", 45000);
            var resumo = r.Saida.Split(['\n','\r']).FirstOrDefault(l => l.StartsWith("{") && l.EndsWith("}"));
            File.AppendAllText(log, $"{fase} codigo={r.Codigo} {resumo}\n");
            return r.Codigo == 0 && resumo != null;
        }
        await _s.UsarListaDeProducao();
        var antes = Medir("antes");
        await _s.GarantirSessao();
        Assert.True(EsperarAte(() => EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(10)));
        var rede = new Foco.Servico.Dns.SistemaDnsRedeWindows();
        var grupo = Foco.Nucleo.ConfigServico.Dev.NomeGrupoFirewall;
        Assert.True(EsperarAte(() => rede.RegrasFirewallAtivas(grupo, _s.Exe!), TimeSpan.FromSeconds(15)),
            "Não foi possível confirmar o firewall antes da reprodução.");
        var durante = Medir("durante");
        Assert.True(rede.RegrasFirewallAtivas(grupo, _s.Exe!));
        Assert.True((await _s.Status()).GetProperty("ativa").GetBoolean());
        await _s.EsperarSemBloqueioAsync();
        Assert.True(EsperarAte(() => HashHosts() == _s.HashOriginal && !EstaBloqueado("instagram.com"), TimeSpan.FromSeconds(15)));
        Assert.True(EsperarAte(() => !rede.AlgumaRegraFirewallPresente(grupo), TimeSpan.FromSeconds(15)));
        var depois = Medir("depois");
        Assert.True(antes && durante && depois, "Conferir PDF e avanço de vídeo em drive.log");
    }
}
