# Revisão A00 — rodada 1

**Veredito: REPROVADO** (1 correção obrigatória, pequena; o resto está aprovado)

- Revisor: Opus 5.5 (revisor fixo Android), 17/12/2026
- Commits revisados: `916b000..a2ffa0d` no ramo `android`
- Execuções: vermelha `50037712873` (commit `74544c7`), verde `50041842627` (commit `2ce40fe`)

## 1. Aderência ao plano (PLANO A00)

| Item | Situação |
|---|---|
| Projeto Kotlin/Compose em `android/`, sabores `dev` e `prod` | OK. `dev` = `br.foco.bloqueador.dev`, 1–5 min; `prod` = `br.foco.bloqueador`, 5 min–12 h (tabela 3.3). |
| minSdk 29, targetSdk = Android 17 | OK (minSdk 29, targetSdk 37, compileSdk 37.2). |
| Workflow `android.yml` em `ubuntu-latest`: build, JVM e emulador Android 17 Google APIs | OK, com a falha da seção 3 abaixo. |
| Screencap no runner, artefato, `gh run download` | OK (`evidencias/A00/runner/evidencias-emulador/03-recurso-funcionando.png` igual ao 03). |
| Teste que prova: `FundacaoTeste` (JVM) + `AppAbreTeste` (instrumentado, tela mostra "Foco") | OK. Os dois existem com esses nomes; `FundacaoTeste` roda nos dois sabores (4 × 2 = 8). |
| Só `android/`, `evidencias/A00/` e `android.yml` alterados | **OK.** `git diff --name-only origin/master...HEAD` (desde o ponto de divergência `28e2020`) não lista nada fora disso. Diferenças que aparecem no diff de dois pontos (`CONTEXTO-DO-PROJETO.md`, `DECISOES-AUTONOMAS.md`, `evidencias/W05/`, `ServicoSistemaTestes.cs`) vêm de commits novos do `master` (frente Windows), não do ramo `android`. |

Regras R1–R6, P1–P4, H1–H6, Q1–Q7: o A00 não tem sessão nem bloqueio. Única regra tocada é a 3.3 (dev × prod), que está certa. Nenhuma regra contrariada.

## 2. Teste antes do código

- Ordem dos commits: testes e workflow em `916b000`; ajustes de configuração em `1c3cb62` e `74544c7`; `Fundacao` e `MainActivity` só em `91aa682`. O teste veio antes.
- A execução vermelha `50037712873` roda sobre `74544c7`, que ainda não tem `Fundacao`. Ela falha com `Unresolved reference 'Fundacao'` nos dois sabores. Falha certa: falta o código do recurso, não a configuração.
- O `01-teste-falhando.log` é idêntico ao log do artefato (`runner-01/unitarios.log`), conferido com `diff`. O `02-teste-passando.log` também é igual a `runner/evidencias-unitarios/unitarios.log`.
- O teste prova o objetivo: `AppAbreTeste` abre a `MainActivity` no emulador e exige que "Foco" esteja visível; `FundacaoTeste` prova os limites e o pacote de cada sabor a partir do `BuildConfig` real.
- Observação: na execução vermelha só o job JVM rodou (o emulador depende dele), então a falha do `AppAbreTeste` não aparece. Aceito, porque o teste foi commitado junto, em `916b000`, quando `MainActivity` não existia.

## 3. Execuções do Actions

- `50041842627`: verde, jobs `unitarios` (5 min) e `emulador` (10 min 44 s). O `instrumentados.log` mostra `Running tests on devices: test(AVD) - 17` e `BUILD SUCCESSFUL`. O resumo dá 1 de 1 passando, e `versao-android.txt` = `17`.
- **Falha encontrada (bloqueia):** no job `emulador`, o `reactivecircus/android-emulator-runner` roda **cada linha** do `script` num `sh -c` separado. O log da execução mostra `[command]/usr/bin/sh -c mkdir -p ../evidencias-runner`. Por isso, em `gradle ... connectedDevDebugAndroidTest 2>&1 | tee ...`, o código de saída é o do `tee` (sempre 0), sem `pipefail`. O passo "Resumo dos testes instrumentados" só imprime a contagem e não falha. **Resultado: se o teste instrumentado falhar, ou se nenhum teste rodar, a execução continua verde.** O job `unitarios` não tem esse problema (`set -o pipefail` no mesmo bloco). Nesta execução específica o teste passou de verdade (log e XML), mas a esteira de A01 a A08 depende desse job para provar "tudo passando" à noite sem ninguém olhar.

## 4. Prints

| Arquivo | Mostra o que afirma? |
|---|---|
| `01-teste-falhando.png` | Sim. Saída real da execução `50037712873`: `Unresolved reference 'Fundacao'`, `BUILD FAILED`, código 1. |
| `02-teste-passando.png` | Sim. JVM 8/8, instrumentados 1/1, total 9/9, execução `50041842627`. É um resumo montado a partir dos logs (`runner/02-resumo.txt`), mas os logs brutos estão ao lado e conferem. |
| `03-recurso-funcionando.png` | Sim. Screencap do emulador com "Foco" e "Versão de desenvolvimento" (build dev), barra de status do Android. |

## 5. Segurança

- Manifesto sem nenhuma permissão; `allowBackup=false`; só a Activity de abertura é exportada (obrigatório para o ícone).
- Nada de segredo, chave ou token. Workflow com `permissions: contents: read`.
- Nada que possa travar o celular: não há VPN, Acessibilidade nem Device Admin ainda. A aceitação de licenças do SDK é feita pela action dentro do runner descartável, não no notebook nem em nome do usuário.

## 6. Decisões autônomas avaliadas

| # | Decisão | Avaliação |
|---|---|---|
| 1 | Sem `gradlew`, usando o Gradle do runner | **Aceita.** Gerar o wrapper exigiria Gradle no notebook. Risco: a versão do Gradle muda quando a imagem do runner é atualizada (ver sugestão 1). |
| 3 | `compileSdk` 37.2 / `targetSdk` 37 | **Aceita.** O targetSdk segue o celular do usuário (Q6), e o compileSdk maior é exigido pelo Compose, sem efeito no comportamento em execução. |
| 4 | Imagem `android-37.0;google_apis;x86_64`, `pixel_6` | **Aceita.** É Android 17 (`versao-android.txt` = 17), e a 37.2 só existe com página de 16 KB. Ainda não foi conferido se essa imagem tem o Chrome, que o plano pressupõe para A02 e A04 (ver sugestão 2). |
| 6 | Print 01 renderizado no notebook a partir do log do Actions | **Aceita.** O log é idêntico ao artefato; o `texto-para-png.ps1` reaproveita a biblioteca do Windows sem alterá-la. |
| 7 | Filtros de disparo (`android` + `android/**`, workflow, `especificacao/**` + manual) | **Aceita.** Economiza minutos e isola a frente Windows. |

## Correções obrigatórias

1. **O job `emulador` deve ficar vermelho quando um teste instrumentado falha ou quando nenhum roda.** Sugestão de como fazer: no passo "Resumo dos testes instrumentados", terminar com `sys.exit(1)` se `f + e > 0` ou `t == 0`. Outra forma: rodar o Gradle numa linha só, com `bash -c 'set -o pipefail; gradle ... | tee ...'`. Aplicar a mesma checagem de `t == 0` ao resumo JVM. **Como verificar:** (a) o workflow mostra a checagem; (b) uma nova execução verde no ramo `android`; (c) `02-teste-passando.log`/`.png` e o `CONTEXTO-ANDROID.md` atualizados para o número da nova execução.

## Sugestões (não bloqueiam)

1. Fixar a versão do Gradle no workflow (`gradle/actions/setup-gradle@v5` com `gradle-version: 9.9.3`, ou o equivalente). Assim uma atualização da imagem `ubuntu-latest` não quebra o build no meio da noite. Também deixa a decisão 1 reproduzível.
2. Adicionar no job `emulador` uma linha de diagnóstico, `adb shell pm list packages | grep -E 'chrome|webview' | tee ../evidencias-runner/navegadores.txt`, para saber já se a imagem `google_apis` tem o Chrome (A02 e A04 dependem disso). Se não tiver, decidir antes do A02 entre `google_apis_playstore` e outro caminho.
3. Migrar `createAndroidComposeRule` para a API `v2` quando os testes de interface crescerem (já está em `PENDENCIAS-ANDROID.md`).
4. Mais adiante, quando o ramo `android` for juntado ao `master`, incluir `master` (ou `pull_request`) no gatilho do `android.yml`.
