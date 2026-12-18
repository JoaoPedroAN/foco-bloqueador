"""Consultas de controle apenas no runner hospedado."""
import concurrent.futures
import os
import sys
import dns.message
import dns.query
import dns.rdatatype

if os.getenv("RUNNER_ENVIRONMENT") != "github-hosted":
    raise SystemExit("runner obrigatório")
fase = sys.argv[1]
consulta = dns.message.make_query("www.google.com", "A")
alvos = {
    "UDP53": lambda: dns.query.udp(consulta, "8.8.8.8", timeout=4),
    "TCP53": lambda: dns.query.tcp(consulta, "8.8.8.8", timeout=4),
    "TCP853": lambda: dns.query.tls(consulta, "8.8.8.8", server_hostname="dns.google", timeout=4),
    "UDP853": lambda: dns.query.quic(consulta, "94.140.14.14", server_hostname="dns.adguard-dns.com", timeout=4),
    "DoH": lambda: dns.query.https(consulta, "https://dns.google/dns-query", bootstrap_address="8.8.8.8", timeout=4),
}
if fase == "durante":
    alvos["Local"] = lambda: dns.query.udp(consulta, "127.0.0.1", timeout=4)

def executar(nome):
    try:
        resp = alvos[nome]()
        if not consulta.is_response(resp) or resp.rcode() or not any(r.rdtype == dns.rdatatype.A for r in resp.answer):
            return nome + "=inconclusivo"
        alias = any("forcesafesearch.google.com." in r.to_text() for r in resp.answer)
        return nome + ("=forcado" if alias else "=resposta")
    except Exception as exc:
        return nome + "=" + type(exc).__name__

with concurrent.futures.ThreadPoolExecutor(max_workers=6) as pool:
    print(fase, *pool.map(executar, alvos))
