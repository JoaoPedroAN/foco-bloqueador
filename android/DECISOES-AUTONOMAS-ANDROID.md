# Decisões autônomas — Android

> Registro do construtor Android (modo autônomo, PLANO 9.1). O usuário revisa ao acordar.

## A00 — 17/12/2026
| # | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|
| 1 | Sem `gradlew`/wrapper no repositório; o workflow usa o Gradle 9.9.3 já instalado no runner `ubuntu-latest`. | Nada instalado no notebook; o wrapper exigiria gerar o `.jar` num Gradle local. | Gerar wrapper no Actions e versioná-lo. | Rodar `gradle wrapper` e commitar. |
| 2 | Versões: AGP 9.5.3, Kotlin (plugin compose) 2.4.21, Compose BOM 2026.12.00, JDK 21. | Últimas estáveis no Maven em 17/12/2026. | AGP 8.x (não suporta bem a API 37). | Trocar em `android/build.gradle.kts`. |
| 3 | `compileSdk` = 37.2 (minor release); `targetSdk` = 37 (Android 17); `minSdk` = 29. | O Compose atual exige compilar contra 37.1+; targetSdk continua sendo o do celular do usuário. | compileSdk 37.0 (falhou na checagem de metadados do AAR). | Ajustar em `android/app/build.gradle.kts`. |
| 4 | Emulador: imagem `system-images;android-37.0;google_apis;x86_64`, perfil `pixel_6`. | Existe imagem Google APIs do 37.0 (a do 37.2 só vem em versão "ps16k" de página de 16 KB). | Usar imagem 36.x. | Mudar `api-level` no workflow. |
| 5 | Sabores `dev`/`prod` com `resValues` e `buildConfig` ligados; limites 1–5 min (dev) e 5 min–12 h (prod) vêm de `BuildConfig`. | Segue a tabela 3.3 do plano. | Constantes soltas em código. | — |
| 6 | O print "01 teste falhando" é renderizado no notebook a partir do log baixado do Actions (`android/ferramentas/texto-para-png.ps1`), reutilizando a biblioteca de desenho do Windows sem alterá-la. | Não há JDK/Gradle/emulador no notebook; o log é a prova. | Escrever `print-teste.ps1` próprio. | — |
| 7 | O workflow só dispara em push do ramo `android` que mexa em `android/**`, no próprio workflow ou em `especificacao/**`; também por disparo manual. | Economizar minutos e não colidir com a frente Windows. | Disparar em todo push. | Editar `paths`. |

## A00 rodada 2 — 17/12/2026
| # | Decisão | Motivo | Como desfazer |
|---|---|---|---|
| 8 | O resumo de testes virou `android/ferramentas/resumo-testes.py`, que sai com erro se houver teste vermelho **ou zero testes**; os dois jobs o usam com `shell: bash`. | Correção 1 do revisor: o `| tee` do emulador escondia a falha. | Voltar ao resumo antigo (não recomendado). |
| 9 | Gradle fixado em 9.9.3 no `setup-gradle` (`gradle-version`). | Sugestão do revisor: a versão do runner pode mudar. | Remover a linha `gradle-version`. |
| 10 | Chrome: a imagem `android-37.0;google_apis;x86_64` TEM `com.android.chrome` (conferido em `pacotes-instalados.txt` do Actions). A02/A04 podem contar com ele. | Sugestão do revisor. | — |

## A01 — 17/12/2026
| # | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|
| 11 | `git merge origin/master` no ramo `android` (commit `d47fd8e`) antes do A01, sem conflitos; `especificacao/*.json` e `listas/*.json` vieram idênticos aos de `28e2020`. | Pedido do orquestrador. | — | — |
| 12 | Persistência em arquivo JSON com gravação atômica (temporário + `ATOMIC_MOVE`), na pasta privada do app, em vez de DataStore. | Mesma lógica do Windows (`RepositorioSessao`), testável no JVM sem Android, sem dependências novas; DataStore não ganha nada aqui. | DataStore (Preferences) | Trocar a implementação de `RepositorioSessao/RepositorioLista`. |
| 13 | JSON com `org.json` (já faz parte do Android; nos testes JVM vem de `org.json:json`). | Zero dependência extra no app. | kotlinx.serialization / Moshi | — |
| 14 | A lista padrão entra como recurso do app direto de `listas/padrao*.json` (`resources.srcDir("../../listas")`), e os testes leem `especificacao/` por propriedade de sistema; nada é copiado. | Fonte única compartilhada com o Windows. | Copiar os JSON para `android/` | Remover o `srcDir`. |
| 15 | `Sessao` usa `java.time` (`Instant`/`Duration`) e relógio monotônico `SystemClock.elapsedRealtime`. | Disponível desde a API 26 (minSdk 29); segue o plano. | — | — |
| 16 | Tela de demonstração do motor só no sabor dev (`Demonstracao.executar`), para o print 03. | Evidência pedida pelo PLANO (03 = tela de demonstração). Sai quando a interface real (A06) existir. | Botões de interação (frágeis com `adb input`). | Apagar o bloco `if (BuildConfig.EH_DEV)` da `MainActivity`. |
| 17 | Filtro de `paths` do workflow agora exclui `android/**/*.md` (padrão `!android/**/*.md` depois de `android/**`). | Aprovado pelo revisor na rodada 2 do A00. | — | Remover a linha. |

## A02 — 17/12/2026
| # | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|
| 18 | Só o DNS virtual (10.77.0.1/32) é roteado para o túnel; o resto do tráfego não passa pela VPN. | Bloqueio por DNS não precisa de IP de terceiros; o túnel não vira ponto de falha da internet inteira. | Rotear 0.0.0.0/0 e repassar pacotes (muito mais código e risco). | Mudar `addRoute`. |
| 19 | Domínio bloqueado recebe NXDOMAIN imediato; livre vai ao Cloudflare for Families (1.1.1.3, reserva 1.0.0.3) via UDP com `protect()`. | Mesma ideia do Windows (DNS que já filtra pornografia). | DNS-over-HTTPS (mais pesado). | Trocar `UPSTREAMS`. |
| 20 | Serviço em primeiro plano `specialUse` com notificação fixa; `START_STICKY` restaura da gravação. | Android 14+ exige tipo; não há tipo próprio para VPN de bloqueio. | `systemExempted` (exige permissão especial). | — |
| 21 | Pendência 1 (gravar estado a cada 1 min e ao destruir) e 3 (hora da internet + `ressincronizar`) feitas no A02 em `ControleSessao`/`RelogioRedeHttp`. | Fazem parte do ciclo de vida da sessão que o serviço roda. | Deixar para o A05. | — |
| 22 | Pendência 2 (`sessao.json` ilegível, teto 12 h) implementada em `ControleSessao.carregar` e testada na JVM; o que fica para o A05 é só o que depende do aparelho (receptor de boot, `onRevoke` bloqueando a tela de VPN). | O arquivo é lido pelo serviço; boot e acessibilidade são do A05. | Tudo no A05. | — |
| 23 | `padrao-dev.json` fora do APK prod (`androidComponents.onVariants`), com verificação por `unzip -l` no CI; o teste da lista dev só roda no sabor dev (`Assume`). | Sugestão do revisor (A01). | Deixar a lista de teste no prod. | Remover o bloco. |
| 24 | Extras de adb (`sessao_min`, `bloquear_extra`) só quando `BuildConfig.EH_DEV`. | Prova no emulador sem a tela real (A06); o prod ignora. | Receptor de broadcast exportado. | — |
| 25 | `ContagemDeCasosTeste` confere 29/7/7/34/26 casos das especificações. | Sugestão do revisor (A01). | — | — |


## A03 — 17/12/2026, 17h57 (Bahia)
| # | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|
| 26 | Medir de `AlvoActivity.onResume` até o primeiro quadro submetido de `BloqueioActivity` com o título esperado (`registerFrameCommitCallback`, `elapsedRealtimeNanos`); confirmar o título separadamente pelo UI Automator. O teste inicia uma sessão de 1 minuto com `controle.iniciar`. Mede primeiro a abertura fria, sem `MainActivity`, e depois mede a abertura aquecida na mesma sessão, já com a primeira tela de bloqueio renderizada e após abrir a `MainActivity` sem extras. A VPN inicia outra sessão no teste da notificação (P4 da revisão do A02). | Cobrir os dois cenários sob o teto de 1 s e registrar separadamente a latência da consulta do UI Automator. A interface de início definitivo fica no A06. | Usar a retomada da tela de bloqueio ou a consulta do UI Automator como fim da medição. | Ajustar a instrumentação preservando o título, os dois cenários e o teto de 1 s. |
| 27 | Abrir a atividade de bloqueio diretamente e usar Home só por ação do usuário. Excluir Configurações, discador, emergência, permissões e tela inicial. | Evitar uma transição extra e manter acesso aos controles essenciais. | Mandar o usuário ao início antes do bloqueio. | Rever as flags e a seleção de pacotes em FocoAcessibilidade e DecisorDeApps. |
| 28 | Guardar PNGs durante os próprios testes e logcat filtrado. Repetir a demonstração externa do Chrome só no disparo manual. | Evitar uma segunda sessão divergente, gastar menos minutos e manter os testes de VPN em todo push de código. | Reinstalar e tentar reproduzir a sessão depois dos testes. | Ajustar o workflow android.yml. |
| 29 | Criar o diretório de resumo quando faltar e testar zero XML. Emulador com resolução reduzida, sem animação de boot e partição de 4 GiB e espera máxima de 480 s. | Separar falha de inicialização de falha do produto. | Aceitar zero testes. | Ajustar o perfil e os parâmetros do emulador no workflow. |

### Rodada 2 — 17/12/2026, 22h03 (Bahia)

| # | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|
| 30 | Preparar fonte e recursos nativos de `BloqueioActivity` na conexão da Acessibilidade, ler a lista se houver sessão ativa restaurada e renderizar apenas título e botão. Usar `singleTask` do manifesto para manter a instância única. | Retirar trabalho da primeira abertura e reduzir a montagem da primeira janela. | Manter a preparação no caminho da primeira abertura. | Retirar a preparação em `onServiceConnected` e restaurar as Views e opções de abertura anteriores. |
| 31 | Inicializar a RenderThread com um quadro fora da tela durante a conexão da Acessibilidade, em segundo plano e uma vez por processo. O teste observa o quadro da janela real. | O run 50197623491 registrou 684,48 ms da retomada da janela fria ao primeiro quadro. A preparação tira a inicialização da RenderThread desse caminho. | Adiar a inicialização do renderizador até a primeira janela. | Remover a preparação fora da tela em `BloqueioActivity.prepararRecursos`. |

## A04 — 17/12/2026, 22h49 (Bahia)

| # | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|
| 32 | Manter pacote e IDs exatos em `Navegadores.kt`. Consultar metadados da janela ativa antes de pedir a raiz e consultar somente IDs conhecidos. Usar o texto visível da barra após confirmar a navegação. | Evita ler a árvore de outros apps, campos de senha e texto de páginas. Evita confundir uma busca em edição com um endereço visitado. | Procurar endereços pelo texto visível ou percorrer a árvore de toda a janela. | Atualizar a tabela quando o fabricante trocar o ID. Rever os filtros apenas com um teste do navegador afetado. |
| 33 | Agrupar eventos do navegador em 150 ms e suprimir relançamentos para o mesmo host e pacote por 750 ms. A decisão de bloqueio de app vem primeiro e continua síncrona. | Limita consultas quando a página emite muitos eventos e mantém o caminho de latência do A03. | Aguardar a janela ficar ociosa antes de verificar o endereço. | Ajustar os intervalos em `FocoAcessibilidade` e `DecisorDeUrl`, medindo a regressão de latência do A03. |
| 34 | No extrator, aceitar HTTP(S) explícito ou endereço sem esquema. Reusar a normalização do domínio e a correspondência de subdomínios da lista. Tratar espaços internos sem esquema como busca ambígua. | Mantém a mesma lista em vigor usada pela VPN, inclusive para adições na sessão. | Entregar qualquer texto da barra diretamente à normalização da lista. | Alterar o extrator e as amostras JVM que representam textos ambíguos. |
| 35 | Usar a barra real do Chrome na instrumentação, iniciar a sessão pelo controle compartilhado e verificar a ausência de transporte VPN. A configuração inicial do Chrome é dispensada apenas no emulador do CI. No commit vermelho, executar o emulador em paralelo com a JVM. | Confirma o bloqueio pela Acessibilidade mesmo quando o DNS não é filtrado. O job de emulador pode demonstrar a falha inicial mesmo com a JVM vermelha. | Abrir somente uma intenção de navegação com VPN ativa ou simular o navegador. | Rever `prova-app.sh` e a instrumentação se o Chrome do runner mudar. |
| 36 | Selecionar a sugestão de navegação que corresponde ao endereço digitado e aguardar a perda de foco da barra. Usar quatro núcleos no AVD do Actions. | No run `50204380035`, o Enter manteve a barra em edição e o emulador de dois núcleos mediu 1.014,74 ms a frio no A03. O AVD recomendou quatro núcleos. | Aceitar apenas o retorno da injeção de Enter ou aumentar o limite de 1.000 ms. | Se a interface do Chrome mudar, conferir a árvore de Acessibilidade da sugestão. Medir novamente o primeiro quadro se mudar o perfil do AVD. |

As decisões foram exercitadas no [run 50207229120](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50207229120), commit `31c9481`: 335 testes JVM aprovados, 1 ignorado, 4 instrumentados aprovados e zero falhas. O primeiro quadro do A03 levou 991,65 ms a frio e 595,48 ms a quente.

### Rodada 2 — 17/12/2026 (Bahia)

| # | Decisão | Motivo | Como desfazer |
|---|---|---|---|
| 37 | Manter os 150 ms de agrupamento e os 750 ms de supressão durante uma visita. Confirmar a saída pelos metadados da janela ativa e descartar a leitura pendente. Na reentrada, o primeiro endereço bloqueado pode acionar a tela na leitura normal. | Corrige a lacuna entre a volta em 400 ms e a leitura em 550 ms sem adicionar uma tarefa ao fim da supressão. | Se a troca de pacote deixar de ser confiável, cobrir o caso com testes de janela e sessão antes de mudar a estratégia. |
| 38 | Rejeitar barra invertida na autoridade e continuar rejeitando caracteres de controle e buscas textuais ambíguas. | Preserva a extração do domínio quando a barra invertida aparece na consulta ou no fragmento. | Rever os delimitadores do extrator junto com os testes de autoridades ambíguas. |

O [run 50210923009](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50210923009) registrou quatro regressões na JVM dev antes das correções, com o job de emulador ignorado. Depois da correção, o [run 50211463752](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50211463752) passou nos dois jobs com o mesmo perfil de emulador da rodada 1.

## A05 — Rodada 1, 18/12/2026 (Bahia)

| # | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|
| 39 | Decidir pela classe conhecida ou pelo título da página. Para Informações do app, exigir o nome ou pacote do Foco no cabeçalho. | Preserva as configurações de outros apps e reduz falsos positivos em listas com nomes de atalhos. | Bloquear o pacote inteiro ou buscar palavras na página. | Atualizar a tabela e os testes quando o fabricante mudar classes, cabeçalhos ou títulos. |
| 40 | Consultar a árvore de Configurações somente durante a sessão e quando a janela do evento está ativa. A leitura é agrupada em 100 ms, com limite de 180 nós, e sem registrar os textos lidos. | Limita custo e exposição de texto. O bloqueio por pacote do A03 continua no caminho síncrono. | Ler toda árvore a cada evento ou fazer a leitura antes do A03. | Ajustar os limites do leitor e repetir a medição do A03. |
| 41 | Restaurar em BOOT_COMPLETED após o desbloqueio, quando o armazenamento privado está disponível. O receiver aceita também as ações QUICKBOOT mapeadas. | Reusa a sessão persistida e o teto de 12 h sem criar uma segunda cópia. | Migrar estado para armazenamento acessível antes do desbloqueio. | Se houver uma exigência de Direct Boot, revisar a localização e o modelo de persistência. |
| 42 | Se a VPN for revogada, preservar sessão e serviço e tentar religar se o Android conceder acesso. Exibir um atalho de reconexão enquanto faltar consentimento. | A revogação do túnel não encerra o bloqueio de apps. Uma nova autorização pode exigir interação no diálogo oficial. | Encerrar o serviço ou tentar contornar o diálogo do sistema. | Concentrar no serviço e na orientação as mudanças no fluxo de autorização. |
| 43 | Device Admin é concedido explicitamente pelo usuário e removível fora da sessão. O receiver não solicita políticas de gerenciamento. | O próprio Android exige desativar um administrador antes da desinstalação. | Device Owner ou um receiver com políticas adicionais. | Desativar a proteção contra desinstalação na tela do Foco ou nas Configurações fora da sessão. |
| 44 | Orientar sobre as duas opções de VPN e indicar o efeito de Bloquear conexões sem VPN com o túnel que encaminha somente DNS. | O sistema bloqueia tráfego fora do túnel quando essa opção está ativa, inclusive fora da sessão se a VPN estiver parada. | Recomendar a ativação indiscriminada ou implementar outro tipo de túnel nesta rodada. | Atualizar a orientação quando houver suporte e prova de conectividade em lockdown. |
| 45 | Rodar os cenários que desinstalam ou reiniciam o emulador depois de connectedDevDebugAndroidTest, com o APK dev reinstalado. | Reiniciar dentro do Gradle derrubaria a instrumentação. | Usar um reboot simulado em código. | Manter o script externo e as asserções quando a esteira mudar. |

Referências de plataforma: [BOOT_COMPLETED](https://developer.android.com/reference/android/content/Intent#ACTION_BOOT_COMPLETED) e [consentimento, revogação e VPN sempre ativa](https://developer.android.com/develop/connectivity/vpn).

| 46 | Em `LeitorConfiguracoes`, capturar também os primeiros textos sem `viewIdResourceName` e o título de Informações do app (`ehTituloInfo`) ao identificar páginas da `SpaActivity` (Compose) do Android 17. | No emulador Android 17, `App info` abriu em `com.android.settings/.spa.SpaActivity` sem `entity_header_title`. | Depender apenas de IDs XML de `InstalledAppDetails`. | Remover o ramo `id.isEmpty()` em `LeitorConfiguracoes`. |
| 47 | Aquecer o layout completo de `BloqueioActivity` (`LinearLayout`, título, botão e `DateTimeFormatter`) em superfície fora da tela `400x160` durante `onServiceConnected`, e disparar `startActivity` antes do `Log.i`. | Reduzir a variação do primeiro quadro a frio/aquecido para abaixo de 1.000 ms no emulador do CI (após falhas pontuais em `50223058016` e `50228690318`). | Manter superfície `720x1280` ou apenas `drawText` cru. | Reverter `BloqueioActivity.prepararRecursos` para `drawText`. |

Validação da rodada 1 concluída no [run 50234299693](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50234299693) (`58308b8`): 361/362 JVM aprovados (1 ignorado no prod), 5/5 instrumentados aprovados, A03 em 897,07 ms a frio e 628,12 ms a quente, e todas as provas de `prova-a05.sh` verdes.

## A05 — Rodada 2, 18/12/2026 (Bahia)

| Hora | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|
| 12h25 | Usar a branch android do repositório público para a validação, com identidade Git noreply e apenas material anonimizado, por autorização explícita do usuário para esta execução apesar do limite geral do §9.1. | Manter a execução de testes de sistema no GitHub Actions descartável. O disparo manual retornou 404 porque o workflow Android está na branch android e o gatilho manual depende da branch padrão. | Disparo manual após o 404 ou teste no notebook. | Nos trabalhos seguintes, seguir o limite geral do plano, salvo nova autorização explícita. |

O commit `12bd886` adicionou um comentário ao workflow e acionou o [run 50326355919](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50326355919) pelo gatilho de push.

| Decisão de implementação | Motivo | Como desfazer |
|---|---|---|
| Orientar a ativação de VPN sempre ativa com Bloquear conexões sem VPN desligado. | O túnel filtra DNS e termina com a sessão. A opção de bloquear conexões sem VPN impediria a conectividade fora do túnel. | Revisar a orientação quando houver túnel compatível com a opção e prova de liberação após a sessão. |
| Alertar sobre DNS particular estrito e orientar o modo Automático antes de iniciar a sessão. No emulador, verificar a falha geral de DNS em modo estrito e testar o filtro com domínio livre de controle no modo Automático. | O Android 17 sinaliza PrivateDnsBroken no túnel DNS-only com DNS estrito. O domínio livre distingue filtragem de falha geral. | Retirar o aviso e ampliar os modos suportados quando houver prova de filtragem e resolução livre em modo estrito. |
| Extrair títulos e identidade na ordem da árvore de Configurações, usando IDs XML conhecidos e o começo do cabeçalho Compose. Restringir o contexto de Forçar parada a Informações do Foco. | Reconhecer App info da SpaActivity e excluir textos de controles, conteúdo secundário e páginas de outros apps. | Ajustar a extração com regressão baseada na árvore da versão Android afetada. |
| Tratar revogação, autorização e reconexão com estado explícito e manter a sessão até o horário de fim. | Permitir a retomada pelo diálogo oficial e evitar que a revogação encerre a proteção de apps. | Rever o fluxo de consentimento e os testes JVM e instrumentados juntos. |

## A05 — Rodada 3 final, 18/12/2026 (Bahia)

| Decisão | Motivo | Como desfazer |
|---|---|---|
| Recusar nova sessão com DNS particular estrito. Em sessão já iniciada, pausar o túnel e manter apps e URLs conhecidas sob a Acessibilidade, com aviso e retomada automática. | Preserva resolução e tráfego permitido se uma mudança externa tornar o túnel incompatível. Durante a pausa, o filtro DNS fica indisponível, inclusive para navegadores não reconhecidos pela Acessibilidade. | Rever a política quando o túnel conseguir filtrar seletivamente em modo estrito e houver prova no runner. |
| Bloquear A05 após a terceira revisão e adiar a ativação em produção e a instalação real. | O [parecer final](../revisoes/android/A05-rodada3.md) encontrou lacunas na proteção contra parada e na recuperação do leitor DNS. A06 pode exercitar o painel e a sessão apenas no build DEV descartável. | Resolver os achados altos, validar e obter novo parecer antes de liberar a integração. |

As provas do [run 50327664246](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50327664246) correspondem a `ff08fd1`. O [vermelho 50326990407](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50326990407) registrou a falta do parâmetro `dnsEstrito` em dev e prod antes da implementação.

## A06 — Rodada 1, 18/12/2026 (Bahia)

| Decisão | Motivo | Como desfazer |
|---|---|---|
| Integrar o painel e os atalhos de permissões sem liberar início no build de produção. Demonstrar início e expiração de sessão real de 1 min apenas em DEV no runner. | A05 bloqueia a integração final e A07, mas não impede testar painel, checklist, confirmação e lista no emulador. | Liberar o comando real de produção após resolver a proteção A05 e validar o conjunto. |
| Mostrar Configurações restritas como verificação quando a Acessibilidade não estiver ativa, com atalho para Informações do app. | O caminho depende da versão do sistema e da origem da instalação. O Foco consegue conferir a Acessibilidade efetiva e o usuário pode consultar a opção no menu do Android. | Revisar a orientação após a validação na One UI 9 no A07. |
| Gravar adições e edições pelo ControleSessao. A regra de só adicionar é aplicada com o mesmo bloqueio de concorrência do início da sessão. | Impede que estado desatualizado na interface ou sessão restaurada/corrompida deixe remover itens que deveriam permanecer ativos. | Manter a regra atômica em qualquer fluxo que substitua a edição atual. |

O [run vermelho 50328213460](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50328213460), commit `5f9c993`, falhou na compilação da instrumentação por tipos e tela A06 ausentes. A implementação `0b8985d` está no [run 50328816280](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50328816280).
