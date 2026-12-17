# Revisão A00 — rodada 2

**Veredito: APROVADO** (tag sugerida: `A00-aprovado` em `54338a2`)

- Revisor: Opus 5.5 (revisor fixo Android), 17/12/2026
- Commits revisados: `1fc617d`, `6ce12a3`, `54338a2` (diff `70e992b..54338a2`)
- Execuções: vermelha de propósito `50046092124` (`1fc617d`), verde `50048737569` (`6ce12a3`)

## Correção 1 da rodada 1: job do emulador fica vermelho com teste vermelho ou zero testes — **RESOLVIDA**

- **Código:** `android/ferramentas/resumo-testes.py` soma os XMLs do JUnit e sai com código 1 se `falhas > 0` **ou** `total == 0`. Os dois jobs o chamam em passos com `if: always()` e `shell: bash`. Se um XML estiver corrompido, o Python lança exceção e também sai com erro. Se o Gradle quebrar antes de gerar os XMLs (ex.: erro de compilação do teste instrumentado), o total é 0 e o passo falha. Os dois caminhos estão cobertos.
- **Prova real:** na execução `50046092124`, um teste temporário (`FalhaPropositalTeste`, que chama `fail(...)`) fez o passo do emulador ficar ✓, porque o `| tee` mascara o erro, exatamente como descrito na rodada 1. O passo de resumo ficou ✗ (`Instrumentados: 2 testes, 1 passaram, 1 falharam` / `ERRO: 1 teste(s) falharam`), e com ele o job e a execução. Conferido com `gh run view` e no artefato `runner-rodada2-vermelho/instrumentados-resumo.txt`.
- **Teste temporário removido:** `6ce12a3` apaga só esse arquivo. `git diff 70e992b..HEAD -- android/app` está vazio, e o código do app e os testes reais estão iguais aos da rodada 1.
- **Verde:** `50048737569` sobre `6ce12a3`, com `unitarios` ✓ e `emulador` ✓. JVM 8/8, instrumentados 1/1, `versao-android.txt` = 17.
- **Documentação:** `CONTEXTO-ANDROID.md` aponta a nova execução de referência.

## Sugestões da rodada 1 aplicadas

| Sugestão | Situação |
|---|---|
| Gradle fixo | Feito. `gradle-version: 9.9.3` nos dois jobs; o log mostra `Provision Gradle 9.9.3`. |
| Chrome na imagem | Confirmado. `pacotes-instalados.txt` (artefato do Actions) contém `package:com.android.chrome`. A02 e A04 podem contar com ele. |
| API `v2` do teste de tela | Segue em `PENDENCIAS-ANDROID.md` (não bloqueia). |

## Prints

| Arquivo | Mostra o que afirma? |
|---|---|
| `rodada2-01-job-vermelho.png` | Sim. Job `emulador` ✗ no passo de resumo, trecho `connectedDevDebugAndroidTest FAILED` e resumo com 1 falha. O `.log` ao lado é idêntico ao artefato. |
| `rodada2-02-job-verde.png` (= novo `02-teste-passando.png`) | Sim. Execução `50048737569` verde, 9/9, Android 17. O `rodada2-02-instrumentados.log` é idêntico ao artefato. |
| `03-recurso-funcionando.png` (novo) | Sim. Screencap do emulador às 12:18 com "Foco" e "Versão de desenvolvimento". |

## Segurança e escopo

- Sem mudança no app nem no manifesto; nada de segredo; `permissions: contents: read` mantido.
- Arquivos alterados só em `android/`, `evidencias/A00/` e `.github/workflows/android.yml`.

## Sugestão do construtor: tirar os `.md` do filtro de `paths` — **APROVADA, aplicar no A01**

Faz sentido: os `.md` em `android/` (`CONTEXTO-ANDROID.md`, `DECISOES-…`, `PENDENCIAS-…`) não entram no build. Hoje cada commit de registro dispara cerca de 13 min de runner à toa. Como aplicar no A01:

```yaml
paths:
  - 'android/**'
  - '!android/**/*.md'
  - '.github/workflows/android.yml'
  - 'especificacao/**'
```

Cuidados:
1. O padrão negativo `'!android/**/*.md'` precisa vir **depois** de `'android/**'`: no GitHub Actions, a ordem importa e o último padrão que casa vence.
2. Um commit que mistura `.md` com código continua disparando (basta um arquivo não excluído). Só commits com nada além de documentação ficam de fora.
3. Por isso, a execução verde de referência pode ser de um commit anterior ao último. Isso é aceito quando o diff entre o commit da execução verde e o HEAD tiver só `.md` e `evidencias/`. O construtor deve citar o SHA da execução no `CONTEXTO-ANDROID.md`, e o revisor confere esse diff.

## Correções obrigatórias

Nenhuma.

## Sugestões (não bloqueiam)

1. Atualizar `actions/upload-artifact` para a versão que roda em Node 24 nativamente, quando sair, para sumir o aviso. Sem impacto agora.
2. Manter o `FalhaPropositalTeste` como receita no `CONTEXTO-ANDROID.md` (já citado) caso o workflow mude de forma relevante no futuro. Não precisa rodar de novo a cada recurso.
