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

## Provas remotas R6 em curso

- `ad060e7`: 50580374756 integrado (unitários verdes, sistema em curso); 50580392369 candidato aprovado, 3.391/3.221 ms e terceira devolução em 5.335 ms, segunda remoção sem resíduos; 50580394868 Store original **reprovada** (Instagram sem modal, TikTok sem novo documento). Ambas as janelas no mesmo processo e retângulo. Sem inferir ausência de interação pela ausência de controles.
- `9563231`: 50581047224 lado a lado aprovado com modais nas duas janelas antes e depois do foco. 50580907970 falhou: pré-verificação pessoal retorno 1 e diretório de dados do candidato residual. O novo servico.lock não constava da remoção do candidato. Mantida a recusa de apagar quaisquer arquivos desconhecidos. Incluída trava na inicialização de produção, remoção do arquivo próprio e prova de primeiro plano com a geometria original.
- `dd643dc`: 50581322188 investiga a etapa de recusa, não serve para validar a correção de servico.lock. Próximo: ler o diagnóstico do auxiliar, corrigir e repetir a distribuição e os testes de sistema no mesmo SHA. W11 impedida.

## Retomada após interrupção em cff4884

- R6 no clone público. `50580374756` terminou com quatro falhas em 33 testes: o editor não foi encontrado como Edit na árvore UIA; dois inícios ocorreram antes da confirmação de limpeza e a alteração da agenda também foi recusada. Sem resíduos no inventário final DEV. Não suprimir a pendência no produto. `d03e31d`: fixture exige fim **e** limpeza, editor descartável verificado pelo identificador e texto real, grade exige os 33 incluindo C04. A ACL pessoal falhou no teste antes da implementação e os 41 casos de pipe passaram após restringir à conta instaladora e SYSTEM e limitar o atendimento simultâneo.
- `50582222413` e `50582394620`: candidato separado passou, auxiliar pessoal recusou na rede (linha 55, porta 53). `0dd577c`: dois ouvintes em outros endereços, zero conflitos, quatro binds exclusivos comprovados no runner. 741 .NET isolados, 24 JS, simulação PS aprovados. `50644057476`: candidato devolveu a rede em 4.294 ms e reinstalou; no pessoal o Inno devolveu 11 apesar do comparador sem resíduos. `147a93d`: esperar saída do desinstalador, exigir 10 no rollback e 0 no auxiliar de remoção.
- `50581816376`: Instagram antes do foco sem modal e depois com modal, TikTok sem primeiro plano confirmado. `ab0ae2e`: aviso de contingência não conta como modal na validação, retentativa de foco limitada e amostra original preservada. 24 JS e medição isolada verdes. Não há aprovação da Store nem da extensão persistente.
- Execuções por conferir ao retomar (consultar status, logs e artefatos, não inferir pelo nome): integrado 50643853944, instalador 147a93d 50644541575, Store original 50645004530, Store retomada 50645009225, Chrome 50645137064, Edge 50645140081, Brave 50645142945, YouTube Edge 50645145809, transportes 50645149097, estudo 50645152111, permissões DEV 50645154594. Acompanhar a reversão e o ensaio após terceira queda. Sem release nem autorização W11.

## Recuperação comprovada no runner e nova bateria

- `3b56dbb554109e3003e853acdae8fee4397e0986`: prazo de agenda inválido não substitui a agenda vigente. Primeiro ensaio local teve um reset UDP 10054 em W09_SaudeDoEncaminhamento(www.google.com); a mesma compilação passou depois (692 + 28 + 24 = 744 isolados, JS 24, PS OK). Sem atribuir causa não demonstrada. Comparar integrado 50646400777 com 50643853944 (32/33, falha na localização do diálogo de C04 na linha 148, sem IOException de agenda no log).
- 50644541575 e 50646404070 passaram nos dois instaladores. No segundo, pacote pessoal 1.0.0.6, artefato 17374512350, SHA-256 DCC683DD84DC2BD79181C80C519FDF5146C7CDD26C01622721B9137B4C17ED5E. Sete reversões, atualização recusada, 168522 domínios, remoção recusada com ponte e sessão, reinícios em 2591/2635 ms, manifesto devolvido em 1653 ms e DNS útil em 1705 ms na terceira queda. Parado até expirar, saldo zero e repetição sem regravar. Reinstalação, segunda remoção e comparação limpas. Candidato separado: terceira queda 4990 ms. Não é prova em Windows Home.
- `272a72d`: integrado 50647497355 verifica também o diálogo filho. Store 50647522633 e 50647525716 falharam por falta de proteção confirmada antes do foco; primeiro plano deixou de falhar ao separar medição e reabertura. 50647528955 lado a lado aprovado. Manter a geometria reprovada. 50647647223 app web e 50647653643 Firefox sem ponte passaram. 50647650576 sem extensão falhou em mídia já carregada. 50647643919 (Edge incorporado) avançou um quadro segmentado, 195→196. `9ce7880` congela a velocidade de blob temporariamente, regressão vermelha depois 25 JS verdes; conferir 50648566839.
- Chrome/Edge/Brave de laboratório passaram em 50645137064 / 50645140081 / 50645142945. 50645145809 YouTube sem controle (login, zero quadros). 50645149097 transportes e 50645154594 permissões DEV aprovados; 50645152111 PubMed HTTP 403 antes, durante e depois.
- Responsável autorizou explicitamente UIA em perfis descartáveis, sem edição de preferências ou carga por parâmetro. 50648125974 e 50648420760: ainda sem localizar o modo desenvolvedor; nos jobs perfil, pacote congelado de 50646404070. Não confundir com os outros dois jobs, que geram novos binários. Próximo: conferir navegação interna pela barra no perfil e finalizar as comparações dos jobs. W11 impedida.
