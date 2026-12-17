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
