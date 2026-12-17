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
