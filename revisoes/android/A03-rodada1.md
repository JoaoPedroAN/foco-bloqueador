# A03 — Bloqueio de aplicativos — revisão, rodada 1

**Veredito: REPROVADO**

Revisão independente por Codex no ramo `android`. Comparei `A02-aprovado..d9db436` e separei as mudanças trazidas pela integração de master em `8e602c6` do trabalho de A03. O código do run verde é `bec158a`. Até `d9db436` só entraram documentação e evidências. Nenhum teste local de sistema, instalação, disparo de workflow ou alteração em Windows.

## 1. Objetivo do PLANO e achados por gravidade

**Alta — o requisito de até 1 s falhou com o mesmo código de produção.** A seção 6 exige o bloqueio de um app da lista em até 1 s com sessão ativa. Comparei os registros do Actions, usando a mesma origem de tempo nos dois processos, da entrada em `AlvoActivity.onResume` à submissão do quadro com o título correto.

| Execução | Preparação | Quadro | Confirmação pelo UI Automator |
|---|---|---:|---:|
| [50181491183](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50181491183) · `340bedc` | Sem abrir MainActivity antes | 1.004,84 ms | 1.156,64 ms |
| [50189689180](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50189689180) · `bec158a` | MainActivity aberta antes | 796,13 ms | 942,07 ms |

O primeiro log traz a falha da asserção em 1004,836968 ms. O segundo registra abertura em 436099735134 ns, quadro em 436895861113 ns e confirmação em 437041801892 ns. A diferença até o quadro é 796,125979 ms, sem quadros descartados. O callback confirma submissão ao renderizador. O UI Automator verifica o título separadamente e seu tempo inclui a consulta. Só o intervalo até o quadro tem a asserção de 1 s (linha 156).

`git diff 340bedc..bec158a` altera somente `AcessibilidadeBloqueiaAppTeste.kt` e `prova-app.sh`. Entraram a preparação com MainActivity e o tratamento de diálogos de aplicativo sem resposta. Duas amostras em runners distintos não isolam o efeito dessa preparação. A falha fria segue sem regressão coberta. Ela importa já no A03 porque `ControleGlobal.obter` restaura uma sessão persistida ao conectar a Acessibilidade após morte do processo, sem depender de abrir MainActivity ou do futuro receptor de boot.

O contexto e a pendência A05/A07 registram honestamente o excesso de 4,84 ms e a renderização por software. O §9.1, item 3, trata da decisão após três rodadas e só admite aceitar com pendência se o objetivo continuar atendido. O teto é parte explícita do objetivo nesta primeira rodada. A validação no aparelho real pode ficar para A07.

**Média — o relato de início consentido pela MainActivity excede a prova.** Em `AcessibilidadeBloqueiaAppTeste.kt:82-85`, o teste abre a atividade sem extras, espera “Foco” e chama diretamente `controle.iniciar`. A atividade não solicita VPN nesse fluxo. No log, o alvo já voltou a abrir às 00:26:18 quando a VPN inicia outra sessão às 00:26:24. A decisão 26 e o contexto confundem a abertura da interface com o caminho que iniciou a sessão. A medição aquecida é válida para a preparação executada.

**Baixa — alcance das provas.** A captura 03c mostra a tela inicial do Chrome com indicador de carregamento. O pacote está em primeiro plano com sessão ativa, mas navegar ou interagir ainda não foi demonstrado. A proteção do launcher e do discador padrão usa uma consulta única na criação do decisor. Uma troca de padrão durante a vida do serviço merece teste posterior. O script de prova verifica se `GITHUB_ACTIONS` tem conteúdo, de modo que até o valor `false` passa pela guarda. Recomendo exigir igualdade com `true` antes do primeiro adb.

## 2. Testes primeiro, CI e evidências

- `c030b95` introduziu testes JVM, instrumentação e o auxiliar de shell antes da implementação `8a384fc`. O log e a imagem 01 mostram a falha de compilação por ausência de `DecisorDeApps` e `AcaoApp` (50078382853). A regressão de essenciais e resumo sem pasta veio em `7adb2a3` antes de `2afed54`.
- Conferi por `gh run view` o SHA `bec158a202676fc6888e497cbc8a49072b8e130a` e o sucesso dos dois jobs. Li os artefatos 17180096422 e 17178919949 em memória e comparei seus arquivos com as cópias locais, normalizando fins de linha. Conferem logs, resumos, versão Android 17, espaço e cinco capturas. As imagens 01 e 02 resumem os resultados.
- JVM dev e prod somaram **326 testes, 325 passaram, nenhum falhou e um foi ignorado**. `PersistenciaTeste.kt:130` restringe `listaDevUsaDominiosDeTesteFocoLocal` ao dev por `Assume`. No emulador, **3 de 3 passaram**. O workflow mantém a prova adicional de navegador da A02 apenas no disparo manual.
- 03a e 03d mostram o alvo aberto antes e após a sessão de um minuto. A imagem 03 mostra “Bloqueado até 00:26” e “Voltar ao início”. Em 03b lê-se “Sessão até 00:27” na notificação Foco Dev do teste de VPN. P4 atendida. P1 também atendida por leitura até o fim da saída em `Shell.executar`.

## 3. Código, segurança e regras R1–R6

- O APK separado `br.foco.alvo` registra a retomada. O teste adiciona o pacote à lista dev e habilita o serviço via configuração segura no emulador. O serviço exige `BIND_ACCESSIBILITY_SERVICE`, recebe mudanças de estado de janela e usa apenas o pacote para decidir, com `canRetrieveWindowContent="false"`.
- O decisor ignora o próprio pacote, HOME resolvido, discador padrão e nomes explícitos de Configurações, System UI, telefonia, emergência e permissões. Há testes JVM com essenciais incluídos deliberadamente na lista. Não há prova de todos os fabricantes.
- A atividade interna usa tarefa separada e instância única. O decisor suprime eventos repetidos por 300 ms, inclusive com evento próprio intermediário. No log verde houve uma decisão, uma criação e uma retomada do bloqueio. Sem ciclo observado. A tela verifica a expiração a cada segundo quando visível. O teste de fim reabre o alvo após sair da tela, sem provar o fechamento automático quando ela permanece em primeiro plano.
- R1 e R2 mantêm duração e ausência de comando de parada. R3 tem releitura da lista e teste de adição em sessão. R4 tem prova antes e depois, além do pacote livre durante a sessão. R5 mantém as listas e a separação dev/prod. R6 permanece para A08. VPN e Acessibilidade usam o mesmo controle sincronizado por processo. P2 e P3 da A02 permanecem abertas.
- Confirmei `JoaoPedroAN/foco-bloqueador` como **PRIVATE** pelo GitHub. Não identifiquei marca proibida na identidade do Foco. Há referências nominais a serviços da lista e ao navegador usado no teste. O plano consultado não enumera marcas vedadas.

## 4. Correções para a rodada 2

1. Reintroduzir primeiro a regressão fria com sessão ativa, sem abrir MainActivity antes da medição. Manter o caso aquecido separado. Corrigir o caminho de produção para cumprir até 1.000 ms também no caso frio, preservando o início em onResume do alvo, o título correto e a confirmação independente por UI Automator. Registrar ambos os resultados no emulador do Actions.
2. Corrigir o contexto e a decisão 26 para descrever a chamada direta ao controle e a sessão distinta de P4. Se mantiver a alegação de integração pela MainActivity, exercitar o pedido dev pela atividade e comprovar o início pela VPN na mesma sessão medida. A interface definitiva continua no A06.

Sem tag de aprovação nesta rodada.
