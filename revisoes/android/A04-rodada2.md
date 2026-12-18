# A04 — Revisão independente da rodada 2

**APROVADO** em 18/12/2026. Os dois achados da rodada 1 foram corrigidos. Não encontrei regressão impeditiva no intervalo `7c416be..bf22a9c`. A tag anotada `A04-aprovado` identifica o código verificado em `e030cb5cd9a415777683ad75899d1087fe5b46dd`.

## Reentrada rápida e supressão

**Alta, resolvida.** Em `FocoAcessibilidade.kt`, ao receber mudança de estado para outro pacote, o serviço confirma pelo ID que a janela de aplicação está ativa. No caminho do Foco ou de outro app permitido, cancela a leitura, limpa a referência pendente, remove o callback do Handler e comunica a troca ao decisor. O caminho prioritário de bloqueio de app cancela a leitura e abre a tela diretamente. Nesse caminho, o encerramento da visita depende do evento posterior da tela do Foco.

Em `DecisorDeUrl.kt`, trocar de pacote limpa o último bloqueio. Assim, após bloquear em t=0 e observar a saída, a volta em t=400 ms permite bloquear em t=550 ms. O serviço confirma janela ativa, pacote e ID da raiz antes de registrar a visita e consultar os IDs da barra. Exclui nós invisíveis, senhas e campos editáveis com foco. Revalida a sessão antes da consulta e antes de abrir a tela. O teste de R4 avança de 59.500 para 60.050 ms em uma sessão de um minuto e libera o domínio. Outra saída em t=500 invalida a leitura simulada em t=750.

Na mesma visita, repetir o pacote preserva o relógio do último bloqueio. O teste cobre t=100, 400, 550 e 749 ms para o mesmo host. O agrupamento agenda uma tarefa e não há reagendamento automático ao completar 750 ms. O log do Chrome registra duas decisões separadas por 913 ms, fora do intervalo de supressão, sem sequência contínua de relançamentos. A atividade usa `singleTask`. O log não identifica a causa da segunda decisão.

**Limite da prova.** A JVM simula as trocas diretamente no decisor. O cancelamento no Handler foi conferido por inspeção. A sequência cronometrada depende de o Android entregar a mudança enquanto a janela de destino ainda está ativa. Recomendo exercitar essa transição no aparelho em A07, inclusive com troca muito rápida e após uso do Chrome.

## Extração do domínio

**Média, resolvida.** Em `UrlDaBarra.kt`, o primeiro delimitador entre `/`, `?` e `#` encerra a autoridade. A barra invertida continua proibida nela. Os testes exercitam `/?q=a\b` e `/#a\b` com HTTPS e sem esquema, conferindo o host e a decisão para cada combinação. Instagram bloqueia e Example permanece livre. A matriz negativa mantém buscas textuais e rejeita `instagram.com\@example.com` com e sem HTTPS. O filtro de caracteres de controle permanece global.

## Histórico e validação independente

- Li o parecer anterior, a resposta, o contexto, as decisões e as pendências Android. Conferi o objetivo A04 no plano. O commit `2af8c76` acrescentou apenas testes. No [run vermelho](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50210923009), 170 de 174 passaram e falharam reentrada, leitura antiga, consulta e fragmento. O emulador foi pulado. `d01f1f9` arquivou a prova. Em `e030cb5`, o auxiliar de troca passou da chamada antiga com texto nulo para a nova API de visita, preservando as asserções das regressões. `bf22a9c` registrou documentação e evidências.
- Confirmei por `gh run view` o SHA e os dois jobs verdes do [run 50211463752](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50211463752). Comparei em memória os arquivos dos artefatos de evidência 17190650207 e 17190175270 e do vermelho 17188812963 com os versionados. Todos coincidem. O APK é um artefato separado.
- JVM dev/prod com 348 testes, 347 aprovados, zero falhas e um ignorado. A única condição encontrada em `PersistenciaTeste.kt:130` exige EH_DEV, consistente com a exclusão intencional em prod. O resumo agregado não nomeia o teste ignorado.
- Android 17 com 4/4 instrumentados aprovados. O log confirma site livre no Chrome sem VPN durante a sessão, decisão pela barra, tela confirmada e Instagram em primeiro plano após a expiração. Os demais navegadores seguem para A07.
- Recalculei a latência A03 pela diferença entre quadroNs e aberturaNs. O primeiro quadro levou 847,38 ms a frio e 522,25 ms a quente, ambos dentro de 1.000 ms. A confirmação do título levou 1.068,85 e 635,65 ms, respectivamente. Uma amostra por condição não demonstra estabilidade.
- Confirmei que `JoaoPedroAN/foco-bloqueador` é privado. Nenhum commit do intervalo alterou `windows/` ou `PLANO.md`. Não instalei nem executei bloqueios e não solicitei novos runs.
