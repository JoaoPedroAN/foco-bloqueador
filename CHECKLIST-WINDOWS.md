# Checklist de continuidade · Foco Bloqueador Windows

**Leia primeiro o último registro no fim deste arquivo.** Vale o registro mais recente de cada item. Um ensaio concluído pode revelar uma falha. Só marque a meta quando houver prova suficiente. Sem liberação de produção.

## Como retomar após interrupção ou troca de conta

1. Use o repositório público JoaoPedroAN/foco-bloqueador, ramo master. Confira `git remote -v`, `git status -sb`, `git log -5 --oneline` e `git ls-remote origin refs/heads/master`. Se a pasta for antiga, use uma cópia independente. Preserve arquivos locais, inclusive revisoes/W09-resposta-rodada1.md se presente. Nunca publique dados pessoais, caminhos locais, segredos ou cópias de configurações reais.
2. Leia [plano](PLANO.md) §9.1, [parecer respondido](revisoes/Windows-resposta-R4.md), [recuperação](RECUPERACAO.md), [pendências](PENDENCIAS.md) e decisões. Mantenha o plano intacto. A publicação neste repositório público foi autorizada expressamente pelo usuário. Sem push forçado.
3. Confira `gh run list -b master -L 12` e `gh run view ID` antes de repetir trabalhos. Verifique SHA, logs, capturas e artefatos. Um job ignorado não prova aprovação. Se houver trabalho local posterior ao diário, inspecione antes de editar.
4. Antes da correção, escreva o caso ideal e registre o teste falhando. Depois corrija, valide e registre também o verde. **A cada etapa** acrescente data UTC, item, ação, evidência, resultado, limites e próximo passo. Faça commit junto com o carimbo e envie ao GitHub. Para achar o SHA do próprio carimbo use `git log --oneline -- CHECKLIST-WINDOWS.md`. Use [skip ci] em documentação e vermelhos, valide mudanças funcionais no Actions.
5. Localmente só testes isolados. Sistema, navegador, instalação, rede, serviço, Registro e permissões reais exclusivamente em Windows descartável do GitHub Actions. Não ampliar resistência à remoção, persistência ou controle administrativo. W04 e aplicação produtiva de W08 suspensas. W09/W10 sem liberação. Não acionar revisores nesta execução. W11 e A07 proibidas sem autorização específica posterior.
6. Ordem P1 → P2 → P3 → P4 → P5. Se um caso depender de conta, dispositivo ou decisão indisponível, registre o bloqueio e avance apenas no que for independente. Não declarar aprovação pelo próprio executor.

## P1 · Devolver o computador ao estado anterior
- [ ] 1.1 Investigar falha de remoção do serviço, identificar a etapa e provar ausência após remoção e sinalização de falha.
- [x] 1.2 Testar registros danificados ou ausentes, sem substituir escolhas posteriores.
- [ ] 1.3 Comparar originais de rede e arquivo de endereços antes/depois, inclusive edição legítima.
- [x] 1.4 Simular interrupções durante gravação e recuperação e repetir após reinício do aplicador.
- [ ] 1.5 Conferir permissões personalizadas, inclusive do processo, antes e depois.

## P2 · Preservar os estudos
- [ ] 2.1 Provar reprodução de vídeo autorizado do Drive com avanço real do tempo.
- [ ] 2.2 Verificar plataformas de estudo em uso sem publicar dados privados.
- [x] 2.3 Medir resolução e acesso seguro durante contenção e recuperação.
- [ ] 2.4 Confirmar abertura e conteúdo de páginas permitidas antes, durante e depois.

## P3 · Avaliar bloqueios
- [ ] 3.1 Investigar Firefox pré-aberto e reprodução já iniciada nos quatro navegadores.
- [x] 3.2 Medir limites de DNS externo e DoH com controles positivos e negativos.
- [x] 3.3 Repetir ciclo de busca segura Google/Bing e confirmar liberação.
- [ ] 3.4 Verificar aplicativos da loja e instalados pelo navegador quando disponíveis.

## P4 · Instalação e recuperação
- [x] 4.1 Consolidar pacote DEV e documentar diferenças de produção.
- [ ] 4.2 Validar remoção limpa, inclusive após falhas e estado sujo.
- [x] 4.3 Preparar orientação de recuperação em linguagem simples.
- [ ] 4.4 Entregar provas para revisão independente pela orquestração. Registrar parecer quando disponível.

## P5 · Notebook
- [ ] 5.1 Bloqueada até aprovação e autorização expressa. Seguir [roteiro](ROTEIRO-TESTE-NOTEBOOK.md).

## Diário de passagem de trabalho · UTC

- [x] 2026-12-19 07:12 · Preparação. Origem e master local/remoto conferidos em f68f1c6. [Suíte 456d34e](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433653843) com 591 unidades e 32 casos de sistema. [Diagnóstico separado](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50434584529) falhou em Firefox e DoH. Próximo passo 1.1, rastrear código -1 no [run 50433673146](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433673146) entre ServicoFixture, ProvasDoRunner.Executar e ferramentas/instalar-servico.ps1.
- [x] 2026-12-19 07:14 · 1.1 vermelho. Atraso de um processo descartável reproduziu resultado indistinguível de saída voluntária -1. [1 falha em 3](evidencias/P1/p1-red.log). Próximo passo distinguir prazo excedido e registrar a última fase da remoção sem expor dados.
- [x] 2026-12-19 07:16 · 1.1 [17 casos isolados verdes](evidencias/P1/p1-green.log). Prazo agora produz 124 e FOCO_PRAZO. O teste real guarda fases e códigos em remocao-dev.log e exige confirmação 1060 do Windows. A fase original de 50433673146 é desconhecida. Próximo passo 1.2–1.4, reproduzir perda de coordenação e interrupção antes de confirmar devolução. Conferir remocao-dev.log no próximo Windows completo.
- [x] 2026-12-19 07:18 · 1.2–1.4 [4 falhas em 4](evidencias/P1/dns-red.log). Simulações de coordenação ausente, devolução não confirmada, originais ilegíveis e lista vazia. Próximo passo preservar originais em conflito e impedir limpeza falsa em duas tentativas consecutivas.
- [x] 2026-12-19 07:19 · 1.2–1.4 [66 casos isolados aprovados](evidencias/P1/dns-green.log), incluindo cortes no diário do hosts e DNS divergente. Não regravar endereço externo inesperado, preservar pendência se réplicas ilegíveis sem coordenação ou placa omitida ainda no filtro. A simulação recompõe o registro confiável manualmente. Não há reconstrução de todos os dados perdidos. Próximo passo 1.5, demonstrar permissões personalizadas do processo em runner e conferir a suíte completa.
- [x] 2026-12-19 07:21 · 1.5 Preparado ensaio W08_PermissoesPersonalizadas, somente runner hospedado, com comparação byte a byte no mesmo processo e restauração da referência inicial. Próximo passo executar diagnostico-r4.yml com caso=W08_PermissoesPersonalizadas e conferir também os runs 50459186258 e 50459211078 em 889f036.
- [x] 2026-12-19 07:24 · 1.5 [50459344742](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50459344742) em 8da75e8, artefato 17297574920. Permissões personalizadas idênticas após expiração e referência reposta. Remoção confirmada em 1445 ms. [Instalador 50459211078](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50459211078) em 889f036, artefato 17297698779, sem resíduo medido depois de recuperar hosts sujo. [Provas](evidencias/P1/). P1.1 permanece sem causa histórica conclusiva. Conferir Windows 50459186258 ao terminar. Próximo trabalho independente P2, acesso público sem contas. Não há vídeo público de teste autorizado identificado.
- [x] 2026-12-19 07:26 · 2.2–2.4 Preparado W02_EstudoDuranteRecuperacao. Conferir páginas públicas em Chrome e sondas de DNS e HTTPS com novas conexões durante atraso de 14 s na coordenação. Login não comprova reprodução. Próximo passo rodar esse caso no workflow diagnostico-r4 e revisar estudo.log.
- [x] 2026-12-19 07:27 · P2 iniciado [50459714059](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50459714059). P3.1 preparado W04_FirefoxTresPerfis para comparar na mesma sessão perfis iniciados antes com e sem visita ao alvo, e iniciado durante. Sem modificar configurações do navegador. Próximo passo conferir estudo.log e rodar os diagnósticos de P3.
- [x] 2026-12-19 07:29 · 2.3 [15/15 sondas positivas](evidencias/P2/50459714059.log) em 9239b47, artefato 17298686855. 2.1/2.2/2.4 parciais. Drive chegou ao login, PubMed falhou inclusive no controle anterior. Repetir com códigos de resposta. P3 em 50459802707. P4.2 preparado teste adicional independente de segunda instalação limpa após recuperação do estado sujo e comparação intermediária. Próximo passo rodar instalador-dev e W02_EstudoDuranteRecuperacao.
- [x] 2026-12-19 07:32 · 4.3 Publicada [orientação em linguagem simples](RECUPERACAO.md) com interpretação de falhas e limites. README aponta para este checklist. Não existe reparador para notebook liberado. Próximo passo conferir 50459802707, 50460063544, 50460067226 e 50459186258, registrar resultados e preparar entrega à orquestração.
- [x] 2026-12-19 07:34 · P2.3 [45 sondas de DNS e HTTPS bem-sucedidas em três janelas](evidencias/P2/). [50460067226](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50460067226) em 5fbc487, artefato 17298294215. Drive chegou ao login, PubMed retornou 403 inclusive antes e depois. Sem prova de aula ou uso autenticado. Não tentar contornar a recusa.
- [x] 2026-12-19 07:34 · P3 [50459802707](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50459802707) em a7bcbe9. [Logs dos casos](evidencias/P3/50459802707/). Entre três perfis Firefox só aquele que visitou o alvo antes passou pelo bloqueio (HTTP 200, h3, 634 bytes, resolução e conexão em 0 ms). Reuso de conexão é hipótese. Brave não liberou em 15 s. Chrome 14,330 s e Edge 14,158 s. DoH respondeu. Bing fez o ciclo correto nesta execução. W08 passou novamente. Os cinco runners confirmaram remoção. Próximo passo registrar eventual atraso além de 15 s sem mudar o critério.
- [x] 2026-12-19 07:34 · 4.1 e parte de 4.2 [50460063544](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50460063544) em 5fbc487, artefato 17298277667. [Dois ciclos](evidencias/P4/) com comparação limpa intermediária e final. Exclusivo DEV. Não cobre interrupção simultânea de várias camadas ou corrida entre verificação e parada.
- [x] 2026-12-19 07:35 · P3.1 Instrumentação adicional em W04_AlvoVisitadoNosQuatro. Após reprovação no limite original, consultar o destino do sistema e acompanhar a mesma aba por mais 45 s. Próximo passo executar o caso em runner e conferir prazo e remoção.
- [x] 2026-12-19 07:37 · 1.2 e 1.4 fechados no escopo simulado dos 66 testes. 3.2 medição concluída com desvio de DoH confirmado, sem liberação. 3.3 preparado W09_GoogleNaMesmaAba, exigindo seleção editável antes, filtro obrigatório durante e mesma seleção depois. Aguardar 50460562280 do Brave e disparar o caso Google.
- [x] 2026-12-19 07:42 · 3.1 [50460562280](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50460562280) em 52db13b, artefato 17297934461. [Repetição](evidencias/P3/50460562280/). Brave 11,708 s, Chrome 11,525 s e Edge 11,581 s. Atraso do Brave não reproduzido agora, sem comprovação de correção. Firefox continuou acessível durante bloqueio. Remoção confirmada em 1060 ms.
- [x] 2026-12-19 07:42 · 3.3 [50460848818](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50460848818) em 464d8d2, artefato 17299225362. [Capturas e log](evidencias/P3/50460848818/) do Google na mesma aba confirmam Blur → filtragem obrigatória → Blur editável. Bing completou Moderate → Strict → Moderate em 50459802707 mas variou historicamente. Medição feita, estabilidade não comprovada. Próximo passo conferir Windows 50459186258, inclusive instalações disponíveis da loja e remocao-dev.log.
- [x] 2026-12-19 07:51 · P1 reaberta. [50459186258](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50459186258) em 889f036, 603 unidades, 30/32 sistema. [Falhas](evidencias/P1/50459186258-falhas.log) na leitura concorrente do hosts e DACL ainda diferente após sumirem os arquivos. Cinco remoções com ausência confirmada, conferência final limpa. Nenhum app alvo da loja disponível. Exigir que a leitura ocupada nunca valide o marcador e que a espera de limpeza só termine com permissões originais idênticas no mesmo processo. Próximo passo corrigir sincronização dos testes e repetir Windows integral.
- [x] 2026-12-19 07:52 · P1 Testes agora repetem somente erro de compartilhamento 32 na leitura e incluem DACL binária na mesma espera de 15 s. PID, permissões, marcador e resposta DNS continuam obrigatórios. Não houve mudança no serviço. Conferir fim-limpeza.log e repetir ensaio personalizado.
- [x] 2026-12-19 07:55 · 1.5 [Ensaio personalizado repetido em 6b7f75a](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50462060799), artefato 17299865513. [Permissões idênticas e serviço removido](evidencias/P1/50462060799.log). Aguardar [Windows 50462049475](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50462049475) antes de fechar o item.
