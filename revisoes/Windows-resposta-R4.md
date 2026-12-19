# Windows · resposta do executor ao parecer sobre caa124d

**Sem liberação.** Esta é uma resposta técnica para revisão independente. W04 e aplicação produtiva de W08 continuam suspensas. W03 continua em revisão por R4. W09 e W10 permanecem bloqueadas e W11 não foi iniciada. Nenhuma alteração no plano.

## Recuperação

| Achado | Implementação e alcance da prova |
|---|---|
| C01 | 05a8668 → 9a3e6bf. A coordenação registra as interfaces restantes após cada devolução e prevalece sobre manifesto e backup defasados. Em c9691e7, duas regressões adicionais reproduziram falso sucesso com coordenação truncada ou incompleta. Em 456d34e, as duas tentativas preservam o arquivo e a escolha posterior de A. Com a coordenação íntegra de volta, a recuperação devolve B. Ver [limites](../RECUPERACAO.md). |
| C02 | 9a3e6bf. Inventário de grupo com marca ausente, divergente ou nome inesperado indica pendência. Colisões não autorizam apagar regras de terceiros. Cobertura simulada não prova migração de toda instalação antiga. |
| C03 | 2db01f1 → 4fc8b9f. Diário com bytes anteriores e alvo antes da escrita, retomada sob exclusão antes de gerar backup, releitura antes de excluir o diário. Divergência incompatível preserva os dados para análise. Cortes simulados não equivalem a queda física de energia. |
| C04 e A06 | 4fc8b9f e 19cd6c3 → 51e254a. Erros de políticas e rede participam da limpeza. A falha de inicialização do DNS distingue reversão pendente. A tarefa existente é a última etapa de limpeza. |
| A01 e A02 | 4fc8b9f e 7690c61. Não substituir permissões por semelhança. A DACL do processo é capturada em memória, restaurada e relida pelo mesmo handle. Falta prova com DACL personalizada do processo real antes e depois. |
| A03 e A04 | Trava de até 30 s durante o ciclo de rede. Exclusividade em ambos os sentidos com adaptadores simulados. Não se presume entrega para outro resolvedor. Transição DEV/PROD real e morte abrupta continuam pendentes. |
| A07 e M01 | 71d0e3d → 4f7e6f0. A fixture verifica esperas e remoção. NoData e coleção vazia não provam endereço zerado. |

## Evidências e escopo

[Arquivos da rodada](../evidencias/Windows-R4/). Os logs 05a8668, 2db01f1, 71d0e3d e 19cd6c3 são vermelhos anteriores. unitarios.log e unitarios.png pertencem ao [Windows 50398812385](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50398812385) em 7690c61, com 548 + 24 + 17 unidades. O [instalador 50399192861](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50399192861) em 8243701 exercitou recuperação de hosts sujo. A captura do cadastro mostra Foco Bloqueador DEV. A conferência informa ausência de resíduos nos itens medidos.

O [diagnóstico 50398679773](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50398679773) registrou 24 sucessos locais, intervalo máximo de 5353 ms, TCP inconclusivo, DoH com resposta e Bing Moderate. O intervalo incluía espera pelo controle externo. Em 9a79b02 o teste Python esperava PermissionError10013 e recebeu OSError. Em 5b10618 a recusa 10061 veio como ConnectionRefusedError no Windows. b08ea2d uniformizou essa classificação. O teste isolado passou com cinco verificações. Recusa e erro genérico continuam insuficientes. Agora o controle externo corre em paralelo e a prova exige a sequência Moderate, Strict e Moderate além dos transportes.

Os logs c9691e7 e 456d34e registram respectivamente 2 falhas em 8 casos de recuperação e 58 aprovações da classe FiltroDnsTestes. O vermelho foi executado localmente, com interfaces falsas e arquivos temporários.

## Diagnóstico de conectividade e navegadores · A03, A05 e W04

| Run e código | Artefatos | Resultado observado |
|---|---|---|
| [50433299800](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433299800) · b08ea2d | 17287357985 | 39 sucessos locais, sem falhas, maior intervalo 926 ms. Capturas do Bing exibem aviso de Strict durante e depois, sem opção selecionada. Firefox e DoH responderam. |
| [50433673146](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433673146) · 456d34e | 17287666334 | Comunicação WebSocket cancelada em W04. A fixture reprovou a desinstalação com código -1. Serviço RUNNING e hash original do hosts na captura de estado. Erro 1073 ao iniciar W09. Sem medição de rede. A causa da demora não foi isolada. |
| [50434321265](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50434321265) · e9877fe | 17286894086 | 45 sucessos locais, sem falhas, maior intervalo 1919 ms. Bing Moderate nas três fases. Firefox e DoH responderam. |
| [50434584529](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50434584529) · a852df5 | 17287836243 e 17288040306 | Dois runners independentes. Ambos os casos falharam, respectivamente por Firefox e DoH. As três capturas do Bing confirmam Moderate → Strict imposto → Moderate. O resultado variou nos demais runners. |

Em cd089f2 falharam dois de cinco exemplos de leitura da página do Bing. Em e9877fe os cinco passaram. A prova exige documento HTTP válido do Bing e opção marcada ou mensagem explícita de imposição. Retestes posteriores não anulam a primeira falha. A separação dos runners em a852df5 impede que a falha de instalação de um teste contamine o outro. Não corrige a falha de remoção do serviço vista em 50433673146.

[Provas do ensaio separado](../evidencias/Windows-R4/50434584529/). Chrome, Edge e Brave receberam ERR_ADDRESS_INVALID ao revisitar o alvo e HTTP 200 após 467, 432 e 366 ms de tentativa de liberação. O Firefox recebeu HTTP 200 com texto durante o bloqueio. Não há prova de interrupção de reprodução já iniciada.

Todos os cinco controles externos responderam antes e depois. Durante a sessão, TCP 53 e 853 retornaram negação 10013, UDP 53 e 853 expiraram e o DoH externo respondeu sem o alias forçado observado no filtro local. Timeout isolado não identifica a causa. O teste usa www.google.com, sem prova de domínio exclusivo em todos os navegadores.

Na contenção de 14 s houve 38 sucessos de resolução do sistema na janela total de 32 s e zero falhas observadas. Maior intervalo de amostragem de 2023 ms. Três controles externos terminaram com -1 e o primeiro sucesso externo foi registrado em 16762 ms. Não se pode excluir falhas entre amostras. A prova mede resolução e não acesso HTTPS contínuo.

## Instalador experimental

[50433669941](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433669941) em 456d34e, artefato 17287371815. Cadastro e serviço confirmados. Recusa DEV nas três modalidades, recuperação do bloco reinserido com hash original, remoção e conferência externa sem resíduo medido. [Etapas](../evidencias/Windows-R4/50433669941.log). Esse ensaio parte de pastas novas. A injeção de sujeira se limita ao hosts e não valida migração, remoção em estado ambíguo ou recuperação produtiva. A corrida entre a leitura do estado e a parada permanece aberta.

Após 456d34e mudaram apenas testes, diagnóstico e documentação. Permanecem pendentes reprodução do Drive, Store/PWA, reboot, cenários de perda de rede e demais itens do [roteiro](../ROTEIRO-TESTE-NOTEBOOK.md). A próxima decisão cabe à revisão independente. Nenhuma instalação real está autorizada por este relatório.

## Suíte principal

[Windows 50433653843](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433653843) em 456d34ea9e120c63d418bf5089870be87b76aebc, artefatos 17286059819 e 17288466914. [Provas selecionadas](../evidencias/Windows-R4/50433653843/). Passaram 550 testes do Núcleo, 24 do App, 17 unidades da suíte de Sistema e 32 de sistema. Dois jobs experimentais ignorados. Conferência sem resíduos nos itens medidos e Google SafeSearch com cadeado. O log do serviço contém um cancelamento do cano às 03h00min33s UTC, sem timeout de coordenação registrado. Persistem avisos de nulabilidade em MontadorEndurecimento.cs nas linhas 186 e 187. Os cinco casos isolados de leitura do Bing são posteriores e não entram nesses 591. A suíte principal não inclui o diagnóstico R4.
