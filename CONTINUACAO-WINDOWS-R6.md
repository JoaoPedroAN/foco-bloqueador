# Continuação Windows R6 · 20/12/2026

Branch pública `codex/windows-recuperacao-r5`, base confirmada `066217bc25700dd0ccbb52e033b90bc76eaf8ebe`. Trabalho em clone separado. Não alterar o privado, Android ou master. Sem instalação pessoal, revisão automática ou release. W11 bloqueada.

Objetivo: manter sessão de 5–720 min e união com agenda, proteger estudos e documentos, recuperar rede após falha e liberar ao expirar. `PLANO.md`, parecer de 19/12 e decisões posteriores do responsável. Foco em R4 e preservação dos originais.

## Marco inicial

- Última execução anterior na branch: 50573666736. Logs e artefatos baixados: 50571969778 (579+24+27, DEV 1, sistema 32, dois experimentais ignorados, IOException da agenda às 03:10:31 UTC); 50571965727 e 50573666736 (rede na terceira queda em 4.001/5.316 ms; o teste religou o serviço); 50572072284, 50572065414 e 50572788280 (Chrome e Edge de laboratório, remoção 10 depois 0); 50571153545 e 50571973590 (Store reprovada); 50572077295 (controle do YouTube pediu login, zero quadros); 50572049946 e 50572055223 (transportes e permissões DEV).
- Nenhum workflow R6 iniciado neste marco. Próxima prova: queda com serviço parado até o fim, contagem independente do relógio ajustável e segunda recuperação sem mudança. Distinguir devolução da rede, restauração após o prazo e desinstalação. W04 e W08 continuam suspensas em produção.
- Frentes paralelas: persistência e agenda, proteção de documentos, DNS e estudo, pacote pessoal, ponte local e Store. Somente simulação, compilação e testes isolados localmente. Sistema exclusivamente no Actions hospedado.

|Estado inicial|Achados|
|---|---|
|REPRODUZIDO|A08|
|EM INVESTIGAÇÃO|C01, C02, C03, C04, A01, A02, A03, A04, A05, A06, A07, A09, A10, M01, M02, M03, M04, B01|
## Marco de integração local (após a4c7691)

- Recuperado o clone público com edições em andamento. 33 falhas comportamentais em 37 casos R6 antes das correções, após recompor as assinaturas. Corrigidos saldo monotônico, espera de limpeza, intervalo de verão, escrita/retentativas de lista, agenda e sessão, recusa de prazos extremos e devolução offline simulada. O log R5 não contém o HResult que permitiria atribuir a IOException a uma causa específica; R6 registra o código.
- Build Release limpo em série: 687 núcleo + 28 isolados de sistema + 24 interface = 739 aprovados, zero ignorados nesse filtro. Antes houve falha de tempo da inicialização PowerShell em paralelo e resultado divergente da lista em build concorrente; não removidos os testes. Artefatos fora da árvore não servem para testes que procuram ferramentas pela raiz.
- Aguardam runner: alterações DNS, processos, extensão e Store. Pacote pessoal em integração separada. Próximo: prova após terceira queda até expiração sem reiniciar e integração do ponto de entrada do administrador. Não instalar no notebook.
