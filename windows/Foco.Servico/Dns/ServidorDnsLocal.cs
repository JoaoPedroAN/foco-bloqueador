using System.Net;
using System.Net.Sockets;
using Foco.Nucleo.Dns;

namespace Foco.Servico.Dns;

public interface IServidorDnsLocal : IDisposable, IAsyncDisposable
{
    bool EstaAtivo { get; }
    bool FalhaEncaminhamento { get; }
    bool VerificarResolucao() => !FalhaEncaminhamento;
    void AtualizarRegras(RegrasFiltroDns regras);
    void GarantirIniciado();
    void Parar();
}

/// <summary>
/// Servidor DNS local em C# (UDP e TCP em 127.0.0.1:53 e, quando disponível, [::1]:53).
/// Guarda estrita via ContextoExecucao ao vincular na porta 53 real.
/// </summary>
public sealed class ServidorDnsLocal : IServidorDnsLocal
{
    private const int SioUdpConnReset = -1744830452;

    private readonly int _porta;
    private readonly IUpstreamDns _upstream;
    private readonly CacheDns _cache;
    private readonly Action<string> _log;
    private readonly bool _vincularIpv6;
    private readonly object _trava = new();

    private volatile RegrasFiltroDns _regras;
    private CancellationTokenSource? _cts;
    private UdpClient? _udp4;
    private UdpClient? _udp6;
    private TcpListener? _tcp4;
    private TcpListener? _tcp6;
    private Task? _loopUdp4;
    private Task? _loopUdp6;
    private Task? _loopTcp4;
    private Task? _loopTcp6;
    private volatile bool _ativo;
    private volatile bool _falhaEncaminhamento;
    public bool FalhaEncaminhamento => _falhaEncaminhamento;
    private int _seqId;

    public int PortaUdp { get; private set; }
    public int PortaTcp { get; private set; }
    public bool EstaAtivo => _ativo && _udp4 is not null && _tcp4 is not null;

    public ServidorDnsLocal(
        int porta,
        RegrasFiltroDns regrasIniciais,
        IUpstreamDns upstream,
        CacheDns cache,
        Action<string>? log = null,
        bool vincularIpv6 = false)
    {
        if (porta == 53)
            ContextoExecucao.ExigirAutorizacaoSistemaReal("criação de servidor DNS local na porta 53");
        _porta = porta;
        _regras = regrasIniciais;
        _upstream = upstream;
        _cache = cache;
        _log = log ?? (_ => { });
        _vincularIpv6 = vincularIpv6;
    }

    // Sem cache e sem depender da placa redirecionada. Um SERVFAIL, uma
    // resposta vazia ou o IP de bloqueio não comprovam conectividade.
    public bool VerificarResolucao()
    {
        const string nome = "drive.google.com";
        const TipoRegistroDns tipo = TipoRegistroDns.A;
        var id = (ushort)Interlocked.Increment(ref _seqId);
        var regras = _regras;
        var tempo = System.Diagnostics.Stopwatch.StartNew();
        var util = false;
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        try
        {
            var resposta = _upstream.ConsultarAsync(PacoteDns.CriarConsulta(id, nome, tipo),
                regras.Decidir(nome).ModoFamilia, limite.Token).WaitAsync(limite.Token).GetAwaiter().GetResult();
            util = resposta != null && PacoteDns.TentarLer(resposta, out var p) && p != null &&
                p.EhRespostaValidaPara(id, nome, tipo) && p.CodigoResposta == 0 && !p.Truncado &&
                TemEnderecoUtil(p, nome);
        }
        catch (Exception e) when (e is OperationCanceledException or IOException or SocketException or HttpRequestException)
        {
            util = false;
        }
        lock (_trava)
        {
            if (!ReferenceEquals(regras, _regras)) return false;
            _falhaEncaminhamento = !util;
        }
        if (!util || tempo.ElapsedMilliseconds >= 500)
            _log($"dns: sonda sem cache útil={util} em {tempo.ElapsedMilliseconds} ms.");
        return util;
    }

    private static bool TemEnderecoUtil(PacoteDns resposta, string nome)
    {
        // Um endereço de outro nome na seção de respostas não prova que o Drive resolveu.
        for (var i = 0; i <= 16; i++)
        {
            if (resposta.Respostas.Any(r => r.Classe == 1 && r.Nome == nome && r.Tipo == TipoRegistroDns.A
                && r.Endereco is { } ip && !IPAddress.IsLoopback(ip) && !ip.Equals(IPAddress.Any))) return true;
            var alias = resposta.Respostas.FirstOrDefault(r => r.Classe == 1 && r.Nome == nome && r.Tipo == TipoRegistroDns.CNAME);
            if (alias?.AlvoDominio is not { } destino) return false;
            nome = destino;
        }
        return false;
    }

    public void AtualizarRegras(RegrasFiltroDns regras)
    {
        lock (_trava)
        {
            if (ReferenceEquals(_regras, regras)) return;
            _cache.Limpar();
            _regras = regras;
            _falhaEncaminhamento = false;
        }
    }

    public void GarantirIniciado()
    {
        if (_porta == 53)
            ContextoExecucao.ExigirAutorizacaoSistemaReal("bind na porta 53 do servidor DNS local");

        lock (_trava)
        {
            if (EstaAtivo) return;
            PararInterno();

            var cts = _cts = new CancellationTokenSource();
            try
            {
                var udp4 = _udp4 = CriarUdp(IPAddress.Loopback, _porta);
                var portaReal = ((IPEndPoint)udp4.Client.LocalEndPoint!).Port;
                var tcp4 = _tcp4 = new TcpListener(IPAddress.Loopback, portaReal) { ExclusiveAddressUse = true };
                tcp4.Start();

                UdpClient? udp6 = null;
                TcpListener? tcp6 = null;
                if (_vincularIpv6 && Socket.OSSupportsIPv6)
                {
                    udp6 = _udp6 = CriarUdp(IPAddress.IPv6Loopback, portaReal);
                    tcp6 = _tcp6 = new TcpListener(IPAddress.IPv6Loopback, portaReal) { ExclusiveAddressUse = true };
                    tcp6.Start();
                }

                PortaUdp = portaReal;
                PortaTcp = portaReal;
                _ativo = true;

                _loopUdp4 = Task.Run(() => LoopUdpAsync(udp4, cts.Token));
                _loopTcp4 = Task.Run(() => LoopTcpAsync(tcp4, cts.Token));
                if (udp6 is not null) _loopUdp6 = Task.Run(() => LoopUdpAsync(udp6, cts.Token));
                if (tcp6 is not null) _loopTcp6 = Task.Run(() => LoopTcpAsync(tcp6, cts.Token));
                _log($"dns: servidor local iniciado em 127.0.0.1:{portaReal} (UDP/TCP).");
            }
            catch
            {
                cts.Cancel();
                PararInterno();
                throw;
            }
        }
    }

    public void Parar()
    {
        lock (_trava)
        {
            if (!_ativo && _udp4 is null && _tcp4 is null) return;
            PararInterno();
            _log("dns: servidor local parado.");
        }
    }

    private void PararInterno()
    {
        _ativo = false;
        try { _cts?.Cancel(); } catch { }
        try { _udp4?.Dispose(); } catch { }
        try { _udp6?.Dispose(); } catch { }
        try { _tcp4?.Stop(); } catch { }
        try { _tcp6?.Stop(); } catch { }
        try { _cts?.Dispose(); } catch { }
        _cts = null;
        _udp4 = null;
        _udp6 = null;
        _tcp4 = null;
        _tcp6 = null;
    }

    private static UdpClient CriarUdp(IPAddress ip, int porta)
    {
        var udp = new UdpClient(new IPEndPoint(ip, porta));
        if (OperatingSystem.IsWindows())
        {
            try { udp.Client.IOControl(SioUdpConnReset, [0, 0, 0, 0], null); }
            catch (SocketException) { }
        }
        return udp;
    }

    private async Task LoopUdpAsync(UdpClient udp, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                UdpReceiveResult rec;
                try
                {
                    rec = await udp.ReceiveAsync(ct);
                }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (SocketException e) when (e.SocketErrorCode == SocketError.ConnectionReset) { continue; }

                _ = Task.Run(async () =>
                {
                    try
                    {
                        var resp = await ProcessarConsultaAsync(rec.Buffer, viaTcp: false, ct);
                        if (resp.Length > 0 && !ct.IsCancellationRequested)
                            await udp.SendAsync(resp, rec.RemoteEndPoint, ct);
                    }
                    catch (Exception) when (ct.IsCancellationRequested) { }
                    catch (Exception e) { _log($"dns udp erro: {e.Message}"); }
                }, CancellationToken.None);
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            _ativo = false;
            _log($"dns udp loop interrompido: {e.Message}");
        }
    }

    private async Task LoopTcpAsync(TcpListener tcp, CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient cliente;
                try
                {
                    cliente = await tcp.AcceptTcpClientAsync(ct);
                }
                catch (OperationCanceledException) { break; }
                catch (ObjectDisposedException) { break; }
                catch (SocketException) when (ct.IsCancellationRequested) { break; }

                _ = Task.Run(() => AtenderTcpAsync(cliente, ct), CancellationToken.None);
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            _ativo = false;
            _log($"dns tcp loop interrompido: {e.Message}");
        }
    }

    private async Task AtenderTcpAsync(TcpClient cliente, CancellationToken ct)
    {
        using (cliente)
        using (var stream = cliente.GetStream())
        using (var ctsCliente = CancellationTokenSource.CreateLinkedTokenSource(ct))
        {
            ctsCliente.CancelAfter(TimeSpan.FromSeconds(5));
            var lenBuf = new byte[2];
            while (!ctsCliente.IsCancellationRequested)
            {
                try
                {
                    var lidos = await LerExatoOuFimAsync(stream, lenBuf, ctsCliente.Token);
                    if (lidos == 0) break;
                    var tam = PacoteDns.LerTamanhoTcp(lenBuf);
                    if (tam is < 12 or > 65535) break;
                    var req = new byte[tam];
                    await stream.ReadExactlyAsync(req, ctsCliente.Token);
                    var resp = await ProcessarConsultaAsync(req, viaTcp: true, ctsCliente.Token);
                    var enq = PacoteDns.EnquadrarTcp(resp);
                    await stream.WriteAsync(enq, ctsCliente.Token);
                    await stream.FlushAsync(ctsCliente.Token);
                }
                catch (Exception) { break; }
            }
        }
    }

    private static async Task<int> LerExatoOuFimAsync(NetworkStream stream, byte[] buf, CancellationToken ct)
    {
        var total = 0;
        while (total < buf.Length)
        {
            var n = await stream.ReadAsync(buf.AsMemory(total), ct);
            if (n == 0) return total == 0 ? 0 : throw new EndOfStreamException();
            total += n;
        }
        return total;
    }

    internal async Task<byte[]> ProcessarConsultaAsync(byte[] consulta, bool viaTcp, CancellationToken ct)
    {
        if (!PacoteDns.TentarLer(consulta, out var req) || req is null || req.Perguntas.Count == 0)
            return PacoteDns.CriarRespostaErro(consulta, 1);

        while (true)
        {
            ct.ThrowIfCancellationRequested();
            var regras = _regras;
            var resposta = await ResolverConsultaAsync(consulta, req, viaTcp, regras, ct);
            if (ReferenceEquals(regras, _regras))
                return resposta;
        }
    }

    private async Task<byte[]> ResolverConsultaAsync(
        byte[] consulta, PacoteDns req, bool viaTcp, RegrasFiltroDns regras, CancellationToken ct)
    {
        var q = req.Perguntas[0];
        var decisao = regras.Decidir(q.Nome);

        if (decisao.Acao == AcaoFiltroDns.Bloquear)
            return PacoteDns.CriarRespostaBloqueio(consulta, ttl: 1);

        if (decisao.Acao == AcaoFiltroDns.RedirecionarBuscaSegura && decisao.DestinoRedirecionamento is { } destino)
        {
            if (q.Tipo is TipoRegistroDns.HTTPS or TipoRegistroDns.SVCB)
                return PacoteDns.CriarRespostaRedirecionamento(consulta, destino, [], rcodeDestino: 0, ttlCname: 1);

            var tipoDestino = q.Tipo == TipoRegistroDns.CNAME ? TipoRegistroDns.A : q.Tipo;
            var respDestino = await ResolverUpstreamComCacheAsync(destino, tipoDestino, decisao.ModoFamilia, regras, ct);
            if (respDestino is null)
                return PacoteDns.CriarRespostaErro(consulta, 2);

            var pronta = PacoteDns.CriarRespostaRedirecionamento(consulta, destino, respDestino.Respostas, respDestino.CodigoResposta, ttlCname: 1);
            return viaTcp ? pronta : PacoteDns.TruncarParaUdpSeNecessario(pronta, req.TamanhoUdpEdns);
        }

        // Repasse upstream com cache
        if (_cache.TentarObter(q.Nome, q.Tipo, decisao.ModoFamilia, req.Id, out var emCache))
            return viaTcp ? emCache : PacoteDns.TruncarParaUdpSeNecessario(emCache, req.TamanhoUdpEdns);

        var respostaUp = await EncaminharAsync(consulta, decisao.ModoFamilia, regras, ct);
        if (respostaUp is null || !PacoteDns.TentarLer(respostaUp, out var pUp) || pUp is null)
            return PacoteDns.CriarRespostaErro(consulta, 2);

        if (pUp.CodigoResposta is 0 or 3)
        {
            var ttl = pUp.MenorTtlRespostas(0);
            if (ttl > 0)
                ArmazenarSeRegrasAtuais(regras, q.Nome, q.Tipo, decisao.ModoFamilia, respostaUp, ttl);
        }

        var final = PacoteDns.AlterarIdETtl(respostaUp, req.Id);
        return viaTcp ? final : PacoteDns.TruncarParaUdpSeNecessario(final, req.TamanhoUdpEdns);
    }

    private async Task<byte[]?> EncaminharAsync(byte[] consulta, bool familia, RegrasFiltroDns regras, CancellationToken ct)
    {
        var disponivel = false;
        try
        {
            var resposta = await _upstream.ConsultarAsync(consulta, familia, ct);
            disponivel = resposta is not null && PacoteDns.TentarLer(resposta, out var pacote)
                && pacote?.CodigoResposta is 0 or 3;
            return resposta;
        }
        finally
        {
            lock (_trava)
            {
                // Um NXDOMAIN legítimo ou uma resposta de outro site não confirma
                // que o Drive voltou. Apenas a sonda sem cache confirma a recuperação.
                if (!disponivel && !ct.IsCancellationRequested && ReferenceEquals(regras, _regras))
                    _falhaEncaminhamento = true;
            }
        }
    }

    private async Task<PacoteDns?> ResolverUpstreamComCacheAsync(string dominio, TipoRegistroDns tipo, bool modoFamilia, RegrasFiltroDns regras, CancellationToken ct)
    {
        var id = (ushort)((Interlocked.Increment(ref _seqId) & 0xFFFF) | 1);
        if (_cache.TentarObter(dominio, tipo, modoFamilia, id, out var cached)
            && PacoteDns.TentarLer(cached, out var pCached))
        {
            return pCached;
        }

        var consultaDestino = PacoteDns.CriarConsulta(id, dominio, tipo);
        var respBytes = await EncaminharAsync(consultaDestino, modoFamilia, regras, ct);
        if (respBytes is null || !PacoteDns.TentarLer(respBytes, out var pUp) || pUp is null)
            return null;

        if (pUp.CodigoResposta is 0 or 3)
        {
            var ttl = pUp.MenorTtlRespostas(0);
            if (ttl > 0)
                ArmazenarSeRegrasAtuais(regras, dominio, tipo, modoFamilia, respBytes, ttl);
        }
        return pUp;
    }

    private void ArmazenarSeRegrasAtuais(
        RegrasFiltroDns regras, string nome, TipoRegistroDns tipo, bool modoFamilia, byte[] resposta, uint ttl)
    {
        lock (_trava)
        {
            if (ReferenceEquals(regras, _regras))
                _cache.Armazenar(nome, tipo, modoFamilia, resposta, ttl);
        }
    }

    public void Dispose() => Parar();

    public ValueTask DisposeAsync()
    {
        Parar();
        return ValueTask.CompletedTask;
    }
}
