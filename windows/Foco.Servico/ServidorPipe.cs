using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace Foco.Servico;

/// <summary>
/// No pacote pessoal, apenas SYSTEM e a conta instaladora. Nos demais ambientes: SYSTEM e administradores controlam; qualquer usuário local autenticado só LÊ e ESCREVE no cano
/// (não cria instâncias nem muda a ACL); acesso pela rede é negado. O estado só é gravado pelo serviço.
/// </summary>
public sealed class ServidorPipe
{
    private const int MaxLinha = 2_000_000;
    private readonly SecurityIdentifier? _dono;
    private readonly SemaphoreSlim _vagas = new(12, 12);
    private readonly string _nome;
    private readonly ProcessadorComandos _proc;
    private readonly Action<string> _log;

    public ServidorPipe(string nome, ProcessadorComandos proc, Action<string>? log = null, SecurityIdentifier? dono = null)
    {
        _dono = dono;
        (_nome, _proc, _log) = (nome, proc, log ?? (_ => { }));
    }

    /// <summary>A ACL do cano (pública para ser conferida em teste).</summary>
    public static PipeSecurity CriarSeguranca(SecurityIdentifier? dono = null)
    {
        var seg = new PipeSecurity();
        void Regra(WellKnownSidType t, PipeAccessRights d, AccessControlType tipo) =>
            seg.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(t, null), d, tipo));
        // negação primeiro (ordem canônica das ACLs): nada vindo pela rede
        Regra(WellKnownSidType.NetworkSid, PipeAccessRights.FullControl, AccessControlType.Deny);
        Regra(WellKnownSidType.LocalSystemSid, PipeAccessRights.FullControl, AccessControlType.Allow);
        if (dono != null)
        {
            seg.AddAccessRule(new PipeAccessRule(dono, PipeAccessRights.ReadWrite, AccessControlType.Allow));
            return seg;
        }
        Regra(WellKnownSidType.BuiltinAdministratorsSid, PipeAccessRights.FullControl, AccessControlType.Allow);
        Regra(WellKnownSidType.AuthenticatedUserSid, PipeAccessRights.ReadWrite, AccessControlType.Allow);
        // quem cria o cano (o SYSTEM no serviço; o usuário de teste nos testes) precisa poder criar as próximas instâncias
        seg.AddAccessRule(new PipeAccessRule(WindowsIdentity.GetCurrent().User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        return seg;
    }

    private NamedPipeServerStream Criar() =>
        NamedPipeServerStreamAcl.Create(_nome, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 0, 0, CriarSeguranca(_dono));

    public async Task ExecutarAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            await _vagas.WaitAsync(ct);
            try
            {
                var cano = Criar();
                try { await cano.WaitForConnectionAsync(ct); }
                catch { cano.Dispose(); throw; }
                _ = Task.Run(async () =>
                {
                    try { await AtenderAsync(cano, ct); }
                    finally { _vagas.Release(); }
                }, CancellationToken.None);
            }
            catch { _vagas.Release(); throw; }
        }
    }

    private async Task AtenderAsync(NamedPipeServerStream cano, CancellationToken ct)
    {
        await using (cano)
        {
            try
            {
                using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limite.CancelAfter(TimeSpan.FromSeconds(25));
                var linha = await LerLinhaAsync(cano, limite.Token);
                var resposta = linha is null ? "{\"ok\":false,\"erro\":\"entrada_invalida\"}" : _proc.Executar(linha);
                var bytes = Encoding.UTF8.GetBytes(resposta + "\n");
                await cano.WriteAsync(bytes, limite.Token);
                await cano.FlushAsync(limite.Token);

            }
            catch (OperationCanceledException) { return; }
            catch (Exception e)
            {
                // qualquer falha numa conexão é registrada; o serviço segue de pé e tenta avisar o cliente
                _log($"conexão do cano falhou: {e.GetType().Name}: {e.Message}");
                try
                {
                    var bytes = Encoding.UTF8.GetBytes("{\"ok\":false,\"erro\":\"falha_interna\"}\n");
                    using var prazo = new CancellationTokenSource(TimeSpan.FromSeconds(1));
                    await cano.WriteAsync(bytes, prazo.Token);
                    await cano.FlushAsync(prazo.Token);
                }
                catch (Exception) { /* cliente já saiu */ }
            }
        }
    }

    private static async Task<string?> LerLinhaAsync(Stream s, CancellationToken ct)
    {
        var buf = new List<byte>();
        var bloco = new byte[4096];
        while (buf.Count < MaxLinha)
        {
            var n = await s.ReadAsync(bloco.AsMemory(0, Math.Min(bloco.Length, MaxLinha - buf.Count)), ct);
            if (n == 0) break;
            var fim = Array.IndexOf(bloco, (byte)'\n', 0, n);
            buf.AddRange(bloco.AsSpan(0, fim < 0 ? n : fim));
            if (fim >= 0) return Encoding.UTF8.GetString(buf.ToArray()).TrimEnd('\r');
        }
        return buf.Count == 0 || buf.Count >= MaxLinha ? null : Encoding.UTF8.GetString(buf.ToArray());
    }
}
