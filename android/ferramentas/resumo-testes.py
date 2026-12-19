"""Resume os XMLs de resultado do JUnit e SAI COM ERRO se houver falha ou se nenhum teste rodou.

Uso: python3 resumo-testes.py <rotulo> <arquivo-de-saida> <glob-dos-xml> [<glob> ...]
Escreve o resumo no arquivo e na tela. Código de saída: 0 = tudo passou; 1 = falha ou zero testes.
"""
import glob
from pathlib import Path
import sys
import xml.etree.ElementTree as ET


def resumir(padroes):
    t = f = e = s = 0
    detalhes = []
    for padrao in padroes:
        for caminho in glob.glob(padrao, recursive=True):
            raiz = ET.parse(caminho).getroot()
            t += int(raiz.get("tests", 0))
            f += int(raiz.get("failures", 0))
            e += int(raiz.get("errors", 0))
            s += int(raiz.get("skipped", 0))
            for caso in raiz.iter("testcase"):
                for tag in ("failure", "error"):
                    for x in caso.findall(tag):
                        detalhes.append(f"FALHOU {caso.get('classname')}.{caso.get('name')}: {(x.get('message') or '')[:300]}\n{(x.text or '')[:1200]}")
    return t, f + e, s, detalhes


def main(argv):
    rotulo, saida, padroes = argv[1], argv[2], argv[3:]
    total, falhas, ignorados, detalhes = resumir(padroes)
    linha = f"{rotulo}: {total} testes, {total - falhas - ignorados} passaram, {falhas} falharam, {ignorados} ignorados"
    problemas = []
    if total <= ignorados:
        problemas.append("ERRO: nenhum teste rodou (zero testes não é sucesso)")
    if falhas > 0:
        problemas.append(f"ERRO: {falhas} teste(s) falharam")
    texto = "\n".join([linha] + problemas + detalhes) + "\n"
    Path(saida).parent.mkdir(parents=True, exist_ok=True)
    with open(saida, "w", encoding="utf-8") as arq:
        arq.write(texto)
    print(texto, end="")
    return 1 if problemas else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
