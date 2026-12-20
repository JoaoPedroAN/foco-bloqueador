using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;
using Foco.Servico;

namespace Foco.Nucleo.Testes;

/// <summary>W06: notas do revisor do W05 — conferir quem é o servidor do pipe e provar a ACL do pipe.</summary>
public class PipeClienteSegurancaTestes : IDisposable
{
    private readonly string _pasta = Path.Combine(Path.GetTempPath(), "foco-w06-" + Guid.NewGuid().ToString("N"));
    public PipeClienteSegurancaTestes() => Directory.CreateDirectory(_pasta);
    public void Dispose() { try { Directory.Delete(_pasta, true); } catch { } }

    private ServidorPipe NovoServidor(string nome)
    {
        var hosts = Path.Combine(_pasta, "hosts"); File.WriteAllText(hosts, "");
        var motor = new MotorServico(_pasta, new AplicadorHosts(hosts, Path.Combine(_pasta, "bk"), new MontadorHosts(MarcadoresHosts.Producao), () => { }),
            new Relogios(new MonotonicoFalso(TimeSpan.FromHours(1)), new SistemaFalso { AgoraUtc = DateTimeOffset.UtcNow }, new RedeFalsa { Hora = DateTimeOffset.UtcNow }),
            Limites.Producao, () => ListaPadrao.Carregar(false), _ => { });
        return new ServidorPipe(nome, new ProcessadorComandos(motor));
    }

    [Fact]
    public async Task ClienteServico_FalaComOServidorQuandoOPidConfere()
    {
        var nome = "foco-teste-" + Guid.NewGuid().ToString("N");
        using var cts = new CancellationTokenSource();
        var tarefa = Task.Run(() => NovoServidor(nome).ExecutarAsync(cts.Token));
        try
        {
            var cliente = new ClienteServico(nome, pid => pid == Environment.ProcessId);
            var st = await cliente.StatusAsync();
            Assert.False(st.Ativa);
            var r = await cliente.IniciarSessaoAsync(1800);
            Assert.True(r.Ok);
            Assert.True((await cliente.StatusAsync()).Ativa);
            var lista = await cliente.LerListaAsync();
            Assert.True(lista.Bloqueia("instagram.com"));
            Assert.True((await cliente.AdicionarAsync(TipoItem.Dominio, "outro-site.com")).Ok);
            var recusa = await cliente.SalvarListaAsync(lista.SemDominio("instagram.com")); // sessão ativa
            Assert.False(recusa.Ok);
            Assert.Contains("travada", recusa.Erro);
        }
        finally { cts.Cancel(); try { await tarefa; } catch (OperationCanceledException) { } }
    }

    [Fact]
    public async Task ClienteServico_RecusaServidorQueNaoEOServico_ENaoEnviaNada()
    {
        var nome = "foco-teste-" + Guid.NewGuid().ToString("N");
        using var cts = new CancellationTokenSource();
        var recebeu = false;
        // "impostor": cano com o mesmo nome que registra se recebeu alguma coisa
        // o cano nasce AQUI (antes do cliente), para não depender de thread do pool em runner lento
        var cano = new NamedPipeServerStream(nome, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var impostor = Task.Run(async () =>
        {
            await using (cano)
            {
                try
                {
                    await cano.WaitForConnectionAsync(cts.Token);
                    using var leitor = new StreamReader(cano);
                    var t = leitor.ReadLineAsync();
                    if (await Task.WhenAny(t, Task.Delay(1500)) == t && await t is not null) recebeu = true;
                }
                catch (Exception) { }
            }
        });
        var cliente = new ClienteServico(nome, pid => pid == -12345, TimeSpan.FromSeconds(15)); // PID do "serviço de verdade" que não é o deste processo
        await Assert.ThrowsAsync<ServidorDoPipeInvalidoException>(() => cliente.IniciarSessaoAsync(1800));
        await Task.Delay(1800);
        Assert.False(recebeu, "nada pode ser enviado a um servidor que não é o serviço");
        cts.Cancel(); try { await impostor; } catch { }
    }

    [Fact]
    public async Task ClienteServico_SemServidor_DaServicoIndisponivel()
    {
        var cliente = new ClienteServico("foco-teste-inexistente-" + Guid.NewGuid().ToString("N"), null, TimeSpan.FromMilliseconds(600));
        await Assert.ThrowsAsync<ServicoIndisponivelException>(() => cliente.StatusAsync());
    }

    [Fact]
    public void PidDoServico_ServicoQueNaoExiste_DevolveNull()
    {
        Assert.Null(ServicoWindows.PidDoServico("FocoServicoQueNaoExiste" + Guid.NewGuid().ToString("N")));
    }

    // ---- ACL do pipe (nota do revisor W05) ----
    [Fact]
    public void ServidorPipe_Seguranca_NegaRede_NaoDaCriarInstanciaAUsuarios_PermiteSystemEAdmins()
    {
        var seg = ServidorPipe.CriarSeguranca();
        var regras = seg.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
        var rede = new SecurityIdentifier(WellKnownSidType.NetworkSid, null);
        var autenticados = new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null);
        var sistema = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);

        var negaRede = regras.Where(r => r.IdentityReference.Equals(rede)).ToList();
        Assert.Single(negaRede);
        Assert.Equal(AccessControlType.Deny, negaRede[0].AccessControlType);
        Assert.Equal(regras[0].IdentityReference, rede); // a negação vem primeiro (ordem canônica)

        var auth = regras.Single(r => r.IdentityReference.Equals(autenticados));
        Assert.Equal(AccessControlType.Allow, auth.AccessControlType);
        Assert.True(auth.PipeAccessRights.HasFlag(PipeAccessRights.ReadWrite));
        Assert.False(auth.PipeAccessRights.HasFlag(PipeAccessRights.CreateNewInstance), "usuário comum não pode criar instâncias do cano");
        Assert.False(auth.PipeAccessRights.HasFlag(PipeAccessRights.ChangePermissions));
        Assert.False(auth.PipeAccessRights.HasFlag(PipeAccessRights.TakeOwnership));

        foreach (var sid in new[] { sistema, admins })
        {
            var r = regras.Single(x => x.IdentityReference.Equals(sid));
            Assert.Equal(AccessControlType.Allow, r.AccessControlType);
            Assert.True(r.PipeAccessRights.HasFlag(PipeAccessRights.FullControl));
        }
    }

    [Fact]
    public void DistribuicaoPessoalLimitaCanoAoDonoESystem()
    {
        var dono = new SecurityIdentifier("S-1-5-21-101-202-303-1001");
        var seg = ServidorPipe.CriarSeguranca(dono);
        var regras = seg.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
        Assert.Equal(AccessControlType.Deny, regras[0].AccessControlType);
        Assert.True(((SecurityIdentifier)regras[0].IdentityReference).IsWellKnown(WellKnownSidType.NetworkSid));
        var acesso = Assert.Single(regras.Where(r => r.IdentityReference.Equals(dono)));
        Assert.True(acesso.PipeAccessRights.HasFlag(PipeAccessRights.ReadWrite));
        Assert.False(acesso.PipeAccessRights.HasFlag(PipeAccessRights.CreateNewInstance));
        Assert.DoesNotContain(regras, r => ((SecurityIdentifier)r.IdentityReference).IsWellKnown(WellKnownSidType.AuthenticatedUserSid)
            || ((SecurityIdentifier)r.IdentityReference).IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid));
    }
}
