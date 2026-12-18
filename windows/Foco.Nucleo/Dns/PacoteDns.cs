using System.Buffers.Binary;
using System.Net;
using System.Text;

namespace Foco.Nucleo.Dns;

public enum TipoRegistroDns : ushort
{
    A = 1,
    NS = 2,
    CNAME = 5,
    SOA = 6,
    PTR = 12,
    MX = 15,
    TXT = 16,
    AAAA = 28,
    OPT = 41,
    SVCB = 64,
    HTTPS = 65,
    ANY = 255,
}

public sealed record PerguntaDns(string Nome, TipoRegistroDns Tipo, ushort Classe);

public sealed record RegistroDns(
    string Nome,
    TipoRegistroDns Tipo,
    ushort Classe,
    uint Ttl,
    byte[] Dados,
    string? AlvoDominio = null,
    IPAddress? Endereco = null);

/// <summary>
/// Parser e montador puro de pacotes DNS no formato binário RFC 1035/3596 (sem rede, 100% testável).
/// Suporta compressão de nomes com proteção contra ciclos, TCP (prefixo de 2 bytes), truncamento UDP (TC), A, AAAA, CNAME e NXDOMAIN.
/// </summary>
public sealed record PacoteDns(
    ushort Id,
    ushort Flags,
    IReadOnlyList<PerguntaDns> Perguntas,
    IReadOnlyList<RegistroDns> Respostas,
    IReadOnlyList<RegistroDns> Autoridades,
    IReadOnlyList<RegistroDns> Adicionais,
    ushort TamanhoUdpEdns)
{
    public bool EhResposta => (Flags & 0x8000) != 0;
    public bool Truncado => (Flags & 0x0200) != 0;
    public bool RecursaoDesejada => (Flags & 0x0100) != 0;
    public ushort CodigoResposta => (ushort)(Flags & 0x000F);

    public uint MenorTtlRespostas(uint padrao = 60)
    {
        if (Respostas.Count == 0) return padrao;
        uint menor = uint.MaxValue;
        foreach (var r in Respostas)
            if (r.Ttl < menor) menor = r.Ttl;
        return menor == uint.MaxValue ? padrao : menor;
    }

    public bool EhRespostaValidaPara(ushort idEsperado, string qnameEsperado, TipoRegistroDns qtypeEsperado) =>
        EhResposta
        && Id == idEsperado
        && Perguntas.Count == 1
        && Perguntas[0].Classe == 1
        && string.Equals(Perguntas[0].Nome, qnameEsperado.Trim().TrimEnd('.').ToLowerInvariant(), StringComparison.Ordinal)
        && Perguntas[0].Tipo == qtypeEsperado;

    public static PacoteDns Ler(ReadOnlySpan<byte> dados) =>
        TentarLer(dados, out var pacote) && pacote is not null
            ? pacote
            : throw new FormatException("Pacote DNS inválido ou malformado.");

    public static bool TentarLer(ReadOnlySpan<byte> dados, out PacoteDns? pacote)
    {
        pacote = null;
        if (dados.Length < 12) return false;

        var id = BinaryPrimitives.ReadUInt16BigEndian(dados[0..2]);
        var flags = BinaryPrimitives.ReadUInt16BigEndian(dados[2..4]);
        var qd = BinaryPrimitives.ReadUInt16BigEndian(dados[4..6]);
        var an = BinaryPrimitives.ReadUInt16BigEndian(dados[6..8]);
        var ns = BinaryPrimitives.ReadUInt16BigEndian(dados[8..10]);
        var ar = BinaryPrimitives.ReadUInt16BigEndian(dados[10..12]);

        var pos = 12;
        var perguntas = new List<PerguntaDns>(Math.Min((int)qd, 8));
        for (var i = 0; i < qd; i++)
        {
            if (!TentarLerNome(dados, ref pos, out var nome) || pos + 4 > dados.Length) return false;
            var tipo = (TipoRegistroDns)BinaryPrimitives.ReadUInt16BigEndian(dados.Slice(pos, 2));
            var classe = BinaryPrimitives.ReadUInt16BigEndian(dados.Slice(pos + 2, 2));
            pos += 4;
            perguntas.Add(new PerguntaDns(nome, tipo, classe));
        }

        if (!TentarLerSecao(dados, ref pos, an, out var respostas)) return false;
        if (!TentarLerSecao(dados, ref pos, ns, out var autoridades)) return false;
        if (!TentarLerSecao(dados, ref pos, ar, out var adicionais)) return false;

        ushort edns = 512;
        foreach (var add in adicionais)
        {
            if (add.Tipo == TipoRegistroDns.OPT)
                edns = Math.Clamp(add.Classe, (ushort)512, (ushort)4096);
        }

        pacote = new PacoteDns(id, flags, perguntas, respostas, autoridades, adicionais, edns);
        return true;
    }

    private static bool TentarLerSecao(ReadOnlySpan<byte> dados, ref int pos, ushort contagem, out List<RegistroDns> lista)
    {
        lista = new List<RegistroDns>(Math.Min((int)contagem, 16));
        for (var i = 0; i < contagem; i++)
        {
            if (!TentarLerNome(dados, ref pos, out var nome) || pos + 10 > dados.Length) return false;
            var tipo = (TipoRegistroDns)BinaryPrimitives.ReadUInt16BigEndian(dados.Slice(pos, 2));
            var classe = BinaryPrimitives.ReadUInt16BigEndian(dados.Slice(pos + 2, 2));
            var ttl = BinaryPrimitives.ReadUInt32BigEndian(dados.Slice(pos + 4, 4));
            var rdLen = BinaryPrimitives.ReadUInt16BigEndian(dados.Slice(pos + 8, 2));
            pos += 10;
            if (pos + rdLen > dados.Length) return false;

            var rdataOffset = pos;
            var rdata = dados.Slice(pos, rdLen).ToArray();
            pos += rdLen;

            string? alvo = null;
            IPAddress? ip = null;
            if (tipo == TipoRegistroDns.A && rdLen == 4)
                ip = new IPAddress(rdata);
            else if (tipo == TipoRegistroDns.AAAA && rdLen == 16)
                ip = new IPAddress(rdata);
            else if (tipo is TipoRegistroDns.CNAME or TipoRegistroDns.NS or TipoRegistroDns.PTR)
            {
                var pAlvo = rdataOffset;
                if (TentarLerNome(dados, ref pAlvo, out var nomeAlvo))
                    alvo = nomeAlvo;
            }

            lista.Add(new RegistroDns(nome, tipo, classe, ttl, rdata, alvo, ip));
        }
        return true;
    }

    private static bool TentarLerNome(ReadOnlySpan<byte> dados, ref int pos, out string nome)
    {
        nome = "";
        var sb = new StringBuilder();
        var atual = pos;
        var saltou = false;
        var saltos = 0;
        var total = 0;

        while (true)
        {
            if (atual >= dados.Length) return false;
            var len = dados[atual];

            if ((len & 0xC0) == 0xC0)
            {
                if (atual + 1 >= dados.Length) return false;
                var ptr = ((len & 0x3F) << 8) | dados[atual + 1];
                if (ptr >= dados.Length) return false;
                if (!saltou) { pos = atual + 2; saltou = true; }
                atual = ptr;
                if (++saltos > 64 || saltos > dados.Length) return false;
                continue;
            }

            if ((len & 0xC0) != 0) return false; // bits reservados inválidos

            atual++;
            if (len == 0)
            {
                if (!saltou) pos = atual;
                nome = sb.ToString();
                return true;
            }

            if (len > 63 || atual + len > dados.Length) return false;
            total += len + 1;
            if (total > 255) return false;

            if (sb.Length > 0) sb.Append('.');
            sb.Append(Encoding.ASCII.GetString(dados.Slice(atual, len)).ToLowerInvariant());
            atual += len;
        }
    }

    public static byte[] CriarConsulta(ushort id, string dominio, TipoRegistroDns tipo, bool recursaoDesejada = true)
    {
        using var ms = new MemoryStream(64);
        EscreverUInt16(ms, id);
        EscreverUInt16(ms, (ushort)(recursaoDesejada ? 0x0100 : 0x0000));
        EscreverUInt16(ms, 1);
        EscreverUInt16(ms, 0);
        EscreverUInt16(ms, 0);
        EscreverUInt16(ms, 0);
        EscreverNome(ms, dominio);
        EscreverUInt16(ms, (ushort)tipo);
        EscreverUInt16(ms, 1);
        return ms.ToArray();
    }

    public static byte[] CriarRespostaBloqueio(ReadOnlySpan<byte> consulta, uint ttl = 1)
    {
        if (!TentarLer(consulta, out var req) || req is null || req.Perguntas.Count == 0)
            return CriarRespostaErro(consulta, 1);

        var q = req.Perguntas[0];
        var retornaRegistro = q.Tipo is TipoRegistroDns.A or TipoRegistroDns.AAAA;

        using var ms = new MemoryStream(96);
        EscreverUInt16(ms, req.Id);
        EscreverUInt16(ms, MontarFlagsResposta(req.Flags, rcode: 0));
        EscreverUInt16(ms, 1);
        EscreverUInt16(ms, (ushort)(retornaRegistro ? 1 : 0));
        EscreverUInt16(ms, 0);
        EscreverUInt16(ms, 0);

        EscreverNome(ms, q.Nome);
        EscreverUInt16(ms, (ushort)q.Tipo);
        EscreverUInt16(ms, q.Classe);

        if (q.Tipo == TipoRegistroDns.A)
        {
            EscreverPonteiroPergunta(ms);
            EscreverUInt16(ms, (ushort)TipoRegistroDns.A);
            EscreverUInt16(ms, 1);
            EscreverUInt32(ms, ttl);
            EscreverUInt16(ms, 4);
            ms.Write([0, 0, 0, 0]);
        }
        else if (q.Tipo == TipoRegistroDns.AAAA)
        {
            EscreverPonteiroPergunta(ms);
            EscreverUInt16(ms, (ushort)TipoRegistroDns.AAAA);
            EscreverUInt16(ms, 1);
            EscreverUInt32(ms, ttl);
            EscreverUInt16(ms, 16);
            ms.Write(stackalloc byte[16]);
        }

        return ms.ToArray();
    }

    public static byte[] CriarRespostaRedirecionamento(
        ReadOnlySpan<byte> consulta,
        string destinoCname,
        IReadOnlyList<RegistroDns> respostasDestino,
        ushort rcodeDestino = 0,
        uint ttlCname = 1)
    {
        if (!TentarLer(consulta, out var req) || req is null || req.Perguntas.Count == 0)
            return CriarRespostaErro(consulta, 1);

        var q = req.Perguntas[0];
        // Para HTTPS/SVCB, devolve NODATA para que navegadores consultem A/AAAA via redirecionamento SafeSearch.
        if (q.Tipo is TipoRegistroDns.HTTPS or TipoRegistroDns.SVCB)
        {
            using var msNodata = new MemoryStream(64);
            EscreverUInt16(msNodata, req.Id);
            EscreverUInt16(msNodata, MontarFlagsResposta(req.Flags, rcode: 0));
            EscreverUInt16(msNodata, 1);
            EscreverUInt16(msNodata, 0);
            EscreverUInt16(msNodata, 0);
            EscreverUInt16(msNodata, 0);
            EscreverNome(msNodata, q.Nome);
            EscreverUInt16(msNodata, (ushort)q.Tipo);
            EscreverUInt16(msNodata, q.Classe);
            return msNodata.ToArray();
        }

        var extras = respostasDestino
            .Where(r => r.Tipo is TipoRegistroDns.A or TipoRegistroDns.AAAA or TipoRegistroDns.CNAME)
            .ToList();

        using var ms = new MemoryStream(256);
        EscreverUInt16(ms, req.Id);
        EscreverUInt16(ms, MontarFlagsResposta(req.Flags, rcodeDestino));
        EscreverUInt16(ms, 1);
        EscreverUInt16(ms, (ushort)(1 + extras.Count));
        EscreverUInt16(ms, 0);
        EscreverUInt16(ms, 0);

        EscreverNome(ms, q.Nome);
        EscreverUInt16(ms, (ushort)q.Tipo);
        EscreverUInt16(ms, q.Classe);

        // Resposta 1: q.Nome CNAME destinoCname
        EscreverPonteiroPergunta(ms);
        EscreverUInt16(ms, (ushort)TipoRegistroDns.CNAME);
        EscreverUInt16(ms, 1);
        EscreverUInt32(ms, ttlCname);
        var wireDestino = NomeParaBytes(destinoCname);
        EscreverUInt16(ms, (ushort)wireDestino.Length);
        ms.Write(wireDestino);

        // Respostas seguintes do destino (descomprimidas para não depender de offsets do pacote upstream)
        foreach (var r in extras)
        {
            EscreverNome(ms, r.Nome);
            EscreverUInt16(ms, (ushort)r.Tipo);
            EscreverUInt16(ms, r.Classe);
            EscreverUInt32(ms, Math.Min(r.Ttl, 300u));
            if (r.Tipo == TipoRegistroDns.CNAME && !string.IsNullOrWhiteSpace(r.AlvoDominio))
            {
                var alvoWire = NomeParaBytes(r.AlvoDominio);
                EscreverUInt16(ms, (ushort)alvoWire.Length);
                ms.Write(alvoWire);
            }
            else
            {
                EscreverUInt16(ms, (ushort)r.Dados.Length);
                ms.Write(r.Dados);
            }
        }

        return ms.ToArray();
    }

    public static byte[] CriarRespostaErro(ReadOnlySpan<byte> consulta, ushort rcode)
    {
        if (TentarLer(consulta, out var req) && req is not null && req.Perguntas.Count > 0)
        {
            var q = req.Perguntas[0];
            using var ms = new MemoryStream(64);
            EscreverUInt16(ms, req.Id);
            EscreverUInt16(ms, MontarFlagsResposta(req.Flags, rcode));
            EscreverUInt16(ms, 1);
            EscreverUInt16(ms, 0);
            EscreverUInt16(ms, 0);
            EscreverUInt16(ms, 0);
            EscreverNome(ms, q.Nome);
            EscreverUInt16(ms, (ushort)q.Tipo);
            EscreverUInt16(ms, q.Classe);
            return ms.ToArray();
        }

        var id = consulta.Length >= 2 ? BinaryPrimitives.ReadUInt16BigEndian(consulta[0..2]) : (ushort)0;
        var flagsIn = consulta.Length >= 4 ? BinaryPrimitives.ReadUInt16BigEndian(consulta[2..4]) : (ushort)0;
        var err = new byte[12];
        BinaryPrimitives.WriteUInt16BigEndian(err.AsSpan(0, 2), id);
        BinaryPrimitives.WriteUInt16BigEndian(err.AsSpan(2, 2), MontarFlagsResposta(flagsIn, rcode));
        return err;
    }

    public static byte[] AlterarIdETtl(ReadOnlySpan<byte> pacote, ushort novoId, uint? ttlSobrescrito = null)
    {
        var copia = pacote.ToArray();
        if (copia.Length < 2) return copia;
        BinaryPrimitives.WriteUInt16BigEndian(copia.AsSpan(0, 2), novoId);
        if (ttlSobrescrito is null || copia.Length < 12) return copia;

        var qd = BinaryPrimitives.ReadUInt16BigEndian(copia.AsSpan(4, 2));
        var an = BinaryPrimitives.ReadUInt16BigEndian(copia.AsSpan(6, 2));
        var pos = 12;
        for (var i = 0; i < qd; i++)
        {
            if (!TentarLerNome(copia, ref pos, out _) || pos + 4 > copia.Length) return copia;
            pos += 4;
        }
        for (var i = 0; i < an; i++)
        {
            if (!TentarLerNome(copia, ref pos, out _) || pos + 10 > copia.Length) return copia;
            BinaryPrimitives.WriteUInt32BigEndian(copia.AsSpan(pos + 4, 4), ttlSobrescrito.Value);
            var rdLen = BinaryPrimitives.ReadUInt16BigEndian(copia.AsSpan(pos + 8, 2));
            pos += 10 + rdLen;
            if (pos > copia.Length) return copia;
        }
        return copia;
    }

    public static byte[] TruncarParaUdpSeNecessario(byte[] pacote, int maxBytes = 512)
    {
        if (pacote.Length <= maxBytes) return pacote;
        if (pacote.Length < 12) return pacote;
        var qd = BinaryPrimitives.ReadUInt16BigEndian(pacote.AsSpan(4, 2));
        var pos = 12;
        for (var i = 0; i < qd; i++)
        {
            if (!TentarLerNome(pacote, ref pos, out _) || pos + 4 > pacote.Length)
                return pacote;
            pos += 4;
        }
        var truncado = pacote[..Math.Min(pos, maxBytes)];
        if (truncado.Length >= 12)
        {
            var flags = BinaryPrimitives.ReadUInt16BigEndian(truncado.AsSpan(2, 2));
            BinaryPrimitives.WriteUInt16BigEndian(truncado.AsSpan(2, 2), (ushort)(flags | 0x0200));
            BinaryPrimitives.WriteUInt16BigEndian(truncado.AsSpan(6, 2), 0);
            BinaryPrimitives.WriteUInt16BigEndian(truncado.AsSpan(8, 2), 0);
            BinaryPrimitives.WriteUInt16BigEndian(truncado.AsSpan(10, 2), 0);
        }
        return truncado;
    }

    public static byte[] EnquadrarTcp(ReadOnlySpan<byte> pacote)
    {
        var buf = new byte[pacote.Length + 2];
        BinaryPrimitives.WriteUInt16BigEndian(buf.AsSpan(0, 2), (ushort)pacote.Length);
        pacote.CopyTo(buf.AsSpan(2));
        return buf;
    }

    public static ushort LerTamanhoTcp(ReadOnlySpan<byte> prefixo2Bytes) =>
        prefixo2Bytes.Length >= 2
            ? BinaryPrimitives.ReadUInt16BigEndian(prefixo2Bytes[0..2])
            : throw new FormatException("Prefixo TCP DNS incompleto.");

    private static ushort MontarFlagsResposta(ushort flagsConsulta, ushort rcode)
    {
        var rd = (ushort)(flagsConsulta & 0x0100);
        return (ushort)(0x8000 | 0x0080 | rd | (rcode & 0x000F));
    }

    private static byte[] NomeParaBytes(string dominio)
    {
        using var ms = new MemoryStream(dominio.Length + 2);
        EscreverNome(ms, dominio);
        return ms.ToArray();
    }

    private static void EscreverNome(Stream s, string dominio)
    {
        var limpo = dominio.Trim().TrimEnd('.').ToLowerInvariant();
        if (limpo.Length > 0)
        {
            foreach (var rotulo in limpo.Split('.', StringSplitOptions.RemoveEmptyEntries))
            {
                var bytes = Encoding.ASCII.GetBytes(rotulo);
                if (bytes.Length > 63) throw new FormatException($"Rótulo DNS muito longo: {rotulo}");
                s.WriteByte((byte)bytes.Length);
                s.Write(bytes);
            }
        }
        s.WriteByte(0);
    }

    private static void EscreverPonteiroPergunta(Stream s)
    {
        s.WriteByte(0xC0);
        s.WriteByte(0x0C);
    }

    private static void EscreverUInt16(Stream s, ushort valor)
    {
        s.WriteByte((byte)(valor >> 8));
        s.WriteByte((byte)(valor & 0xFF));
    }

    private static void EscreverUInt32(Stream s, uint valor)
    {
        s.WriteByte((byte)(valor >> 24));
        s.WriteByte((byte)((valor >> 16) & 0xFF));
        s.WriteByte((byte)((valor >> 8) & 0xFF));
        s.WriteByte((byte)(valor & 0xFF));
    }
}
