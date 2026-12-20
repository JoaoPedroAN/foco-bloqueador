using System.Security.Cryptography;
using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using Foco.Nucleo.Dns;

namespace Foco.Servico.Dns;

public interface IUpstreamDns
{
    Task<byte[]?> ConsultarAsync(byte[] consultaDns, bool modoFamilia, CancellationToken ct);
}

/// <summary>
/// Resolve consultas upstream no Cloudflare for Families (1.1.1.3 / 1.0.0.3 para categoria pornografia;
/// 1.1.1.1 / 1.0.0.1 se a categoria for desligada fora da sessão) usando DoH direto por IP.
/// UDP/TCP só com destinos explícitos de teste: a porta 53 externa é bloqueada durante a sessão.
/// </summary>
public sealed class UpstreamDnsCloudflare : IUpstreamDns, IDisposable
{
    private static readonly string[] EndpointsFamilia = ["https://1.1.1.3/dns-query", "https://1.0.0.3/dns-query"];
    private static readonly string[] EndpointsPadrao = ["https://1.1.1.1/dns-query", "https://1.0.0.1/dns-query"];

    private readonly HttpClient _http;
    private readonly bool _possuiHttp;
    private readonly IPEndPoint[]? _upstreamsUdpTcp;
    private readonly TimeSpan _timeout;

    public UpstreamDnsCloudflare(
        HttpClient? http = null,
        IPEndPoint[]? upstreamsUdpTcp = null,
        TimeSpan? timeout = null)
    {
        _possuiHttp = http is null;
        _http = http ?? new HttpClient(new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        })
        {
            MaxResponseContentBufferSize = ushort.MaxValue,
        };
        _upstreamsUdpTcp = upstreamsUdpTcp;
        _timeout = timeout ?? TimeSpan.FromSeconds(2);
    }

    public async Task<byte[]?> ConsultarAsync(byte[] consultaDns, bool modoFamilia, CancellationToken ct)
    {
        if (!PacoteDns.TentarLer(consultaDns, out var req) || req is null || req.EhResposta || req.Perguntas.Count != 1 || req.Perguntas[0].Classe != 1)
            return null;

        var idExterno = (ushort)RandomNumberGenerator.GetInt32(65536);
        while (idExterno == req.Id) idExterno = (ushort)RandomNumberGenerator.GetInt32(65536);
        var externa = consultaDns.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian(externa, idExterno);

        byte[] ParaCliente(byte[] resposta)
        {
            BinaryPrimitives.WriteUInt16BigEndian(resposta, req.Id);
            return resposta;
        }

        var q = req.Perguntas[0];

        if (_upstreamsUdpTcp is null)
        {
            var urls = modoFamilia ? EndpointsFamilia : EndpointsPadrao;
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(_timeout);
            try
            {
                // A segunda rota da mesma categoria divide o prazo com a primeira.
                // Evita duplicar as consultas que o primeiro IP resolve rapidamente.
                Task<byte[]?> Consultar(string url) =>
                    ConsultarDohAsync(url, externa, idExterno, q.Nome, q.Tipo, limite.Token);
                var primeira = Consultar(urls[0]);
                await Task.WhenAny(primeira, Task.Delay(150, limite.Token));
                if (primeira.IsCompletedSuccessfully && await primeira is { } pronta)
                    return ParaCliente(pronta);
                limite.Token.ThrowIfCancellationRequested();
                var segunda = Consultar(urls[1]);
                var concluida = await Task.WhenAny(primeira, segunda).WaitAsync(limite.Token);
                var resposta = await concluida ?? await (concluida == primeira ? segunda : primeira).WaitAsync(limite.Token);
                return resposta is null ? null : ParaCliente(resposta);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return null; }
            finally { limite.Cancel(); }
        }

        foreach (var ep in _upstreamsUdpTcp)
        {
            var resp = await ConsultarUdpOuTcpAsync(ep, externa, idExterno, q.Nome, q.Tipo, ct);
            if (resp is not null) return ParaCliente(resp);
        }

        return null;
    }

    private async Task<byte[]?> ConsultarDohAsync(
        string url,
        byte[] consultaDns,
        ushort idEsperado,
        string nomeEsperado,
        TipoRegistroDns tipoEsperado,
        CancellationToken ct)
    {
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new ByteArrayContent(consultaDns)
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/dns-message");
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/dns-message"));

            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseContentRead, ct);
            if (!resp.IsSuccessStatusCode) return null;
            var bytes = await resp.Content.ReadAsByteArrayAsync(ct);
            if (!PacoteDns.TentarLer(bytes, out var p) || p is null) return null;
            if (!p.EhRespostaValidaPara(idEsperado, nomeEsperado, tipoEsperado)
                || p.Truncado || p.CodigoResposta is not (0 or 3)) return null;
            return bytes;
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or SocketException)
        {
            return null;
        }
    }

    private async Task<byte[]?> ConsultarUdpOuTcpAsync(
        IPEndPoint ep,
        byte[] consultaDns,
        ushort idEsperado,
        string nomeEsperado,
        TipoRegistroDns tipoEsperado,
        CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(_timeout);
            using var udp = new UdpClient(ep.AddressFamily);
            udp.Connect(ep);
            await udp.SendAsync(consultaDns, cts.Token);
            while (true)
            {
                cts.Token.ThrowIfCancellationRequested();
                var rec = await udp.ReceiveAsync(cts.Token);
                if (!rec.RemoteEndPoint.Equals(ep) || !PacoteDns.TentarLer(rec.Buffer, out var p)
                    || p is null || !p.EhRespostaValidaPara(idEsperado, nomeEsperado, tipoEsperado))
                    continue;
                if (!p.Truncado) return rec.Buffer;
                return await ConsultarTcpAsync(ep, consultaDns, idEsperado, nomeEsperado, tipoEsperado, cts.Token);
            }
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Fallback TCP se UDP falhar
            try
            {
                using var ctsTcp = CancellationTokenSource.CreateLinkedTokenSource(ct);
                ctsTcp.CancelAfter(_timeout);
                return await ConsultarTcpAsync(ep, consultaDns, idEsperado, nomeEsperado, tipoEsperado, ctsTcp.Token);
            }
            catch (Exception) when (!ct.IsCancellationRequested) { }
            return null;
        }
    }

    private static async Task<byte[]?> ConsultarTcpAsync(
        IPEndPoint ep,
        byte[] consultaDns,
        ushort idEsperado,
        string nomeEsperado,
        TipoRegistroDns tipoEsperado,
        CancellationToken ct)
    {
        using var tcp = new TcpClient(ep.AddressFamily);
        await tcp.ConnectAsync(ep.Address, ep.Port, ct);
        using var stream = tcp.GetStream();
        var enq = PacoteDns.EnquadrarTcp(consultaDns);
        await stream.WriteAsync(enq, ct);
        await stream.FlushAsync(ct);

        var prefixo = new byte[2];
        await stream.ReadExactlyAsync(prefixo, ct);
        var tam = BinaryPrimitives.ReadUInt16BigEndian(prefixo);
        if (tam < 12) return null;
        var buf = new byte[tam];
        await stream.ReadExactlyAsync(buf, ct);

        return PacoteDns.TentarLer(buf, out var p) && p is not null
            && p.EhRespostaValidaPara(idEsperado, nomeEsperado, tipoEsperado)
            ? buf
            : null;
    }

    public void Dispose()
    {
        if (_possuiHttp) _http.Dispose();
    }
}
