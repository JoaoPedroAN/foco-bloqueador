# Revisão A01 — rodada 1

**Veredito: APROVADO** (tag `A01-aprovado` em `181ca34`)

- Revisor: Opus 5.5 (revisor fixo Android), 17/12/2026
- Commits revisados: `d47fd8e` (merge), `35cca59` (testes), `c9c2941` (código), `de48d21` e `181ca34` (evidências e registros)
- Execuções: vermelha `50051973639` (`35cca59`), verde de referência `50052580409` (`c9c2941`)

## 1. Aderência ao plano (PLANO A01)

| Item | Situação |
|---|---|
| Portar `Sessao`, `ListaBloqueio`, persistência e relógio (`elapsedRealtime`) | OK. Pacote `br.foco.bloqueador.nucleo`. A `Sessao.kt` é uma tradução linha a linha de `windows/Foco.Nucleo/Sessao.cs` (iniciar, restaurar, ressincronizar, reancorarFim, tempoRestante, gerarEstado), conferida lado a lado: mesma regra de provisória sem rede, a rede só encurta e nunca alonga, `iniciadaSemRede`. |
| Todos os casos compartilhados passam | OK. 26 roteiros de sessão; normalização 29, processos 7, pacotes 7 e edição 34. Cada sabor roda 122 testes; os dois somam 244 JVM, mais 1 instrumentado. |
| Teste que prova: `SessaoCasosCompartilhadosTeste`, `ListaCasosCompartilhadosTeste` | OK. A classe de sessão tem esse nome; o arquivo `ListaCasosCompartilhadosTeste.kt` traz 4 classes parametrizadas (normalização, processos, pacotes e edição). |
| 03 = tela de demonstração no emulador | OK (seção 4). |

## 2. Mesmos arquivos do Windows, sem cópia

- `build.gradle.kts` passa `foco.especificacao` = `<raiz>/especificacao` aos testes JVM. `Especificacao.kt` lê `casos-sessao.json` e `casos-lista.json` direto dessa pasta. Não há cópia de JSON em `android/` (`git ls-files android | grep json` não acha nenhum).
- A lista padrão entra no APK como recurso, direto de `listas/` (`resources.srcDir("../../listas")`).
- O merge `d47fd8e` não alterou nada do `master`: `git diff bf2f2bb d47fd8e` fora de `android/`, `evidencias/A00/`, `revisoes/android/` e `android.yml` está vazio. `especificacao/` e `listas/` são as versões do `master`, sem mudança neste ramo.
- O executor de roteiros cobre todos os passos e campos existentes no JSON. Conferi com um script: passos `iniciar`, `avancar`, `reiniciar`, `relogioSistema`, `rede`, `ressincronizar` e `verificar`; campos `restanteMinutos`, `ativa`, `provisoria`, `fimUtc` e `semSessao`. Na lista, `aceita`, `mensagem` e todos os `*Ativos`/`*Ativas`, inclusive `semNormalizar`. Um passo desconhecido derruba o teste (`error(...)`), então um caso novo do Windows não passa calado.

## 3. Sem operação de parar e relógio monotônico

- **Sem parar:** a `Sessao` não tem método público com parar, cancelar, encerrar, interromper, stop ou cancel. Isso é provado por reflexão em `SessaoSemPararTeste`, e `ServicoLista` também não tem esse caminho.
- **`SystemClock.elapsedRealtime`** (`RelogioMonotonicoAndroid`) conta também com a tela apagada e não muda quando o usuário mexe na hora. **Depois de reiniciar o celular ele volta a zero, e isso é tratado corretamente.** O valor monotônico **nunca é gravado**: o `EstadoSessao` guarda só instantes UTC (`inicio`, `fim`, `ultimoHorario`). Em `restaurar`, a sessão cria uma âncora nova com o contador atual, e o restante vem da hora da rede (ou, sem rede, do último horário salvo). O contador antigo nunca é comparado com o novo. Os 11 passos `reiniciar` dos roteiros simulam isso: trocam o contador por um novo que começa em 3 s, menor que antes, e todos passam. Se o contador voltar para trás dentro do mesmo processo, `tempoRestante` não aumenta (`decorrido < 0 ⇒ 0`).

## 4. Execuções e prints

| Item | Situação |
|---|---|
| Teste antes do código | OK. `35cca59` só tem testes, workflow e gradle. A execução `50051973639` falha na compilação com 186 `Unresolved reference` (o motor não existia), e o resumo novo também acusa "zero testes". O `c9c2941` só **acrescenta** `DemonstracaoTeste` e troca uma linha do gradle; nenhum teste foi enfraquecido (`git diff 35cca59 c9c2941 -- android/app/src/test`). |
| Execução verde | `50052580409`: `unitarios` ✓ e `emulador` ✓, JVM 244/244, instrumentados 1/1, Android 17. |
| HEAD × execução verde | `git diff c9c2941 181ca34` fora de `evidencias/` e `*.md` está vazio. Segue a regra combinada na revisão A00 r2. |
| `01-teste-falhando.png` | Mostra o que afirma; o `.log` é idêntico ao artefato. |
| `02-teste-passando.png` | Mostra o que afirma (244 + 1, com a contagem por arquivo de casos); o `.log` é idêntico ao artefato. |
| `03-recurso-funcionando.png` | Mostra o que afirma: no emulador, a sessão é iniciada com "restam 5:00", 2 itens na lista de teste, `bloqueio-teste.foco.local` aparece como bloqueado, a adição é aceita e a remoção é recusada com "Remoção travada até 12:44". 12:39 + 5 min bate com o relógio da barra de status. Usa o motor real e o `elapsedRealtime` real. |

## 5. Segurança

- Nenhuma permissão nova no manifesto; nada de segredo.
- A demonstração só existe no sabor dev, fica só em memória (não grava `sessao.json`) e não bloqueia nada. Não há risco para o celular.
- `ATOMIC_MOVE` + `fd.sync()` funciona no minSdk 29. O arquivo ilegível vira `SessaoCorrompidaException` e nunca é tratado como "sem sessão", com teste.

## 6. Decisões 11 a 17

| # | Avaliação |
|---|---|
| 11 merge do `master` | **Aceita.** Sem conflito e sem alteração no `master` (seção 2). |
| 12 arquivo JSON atômico em vez de DataStore | **Aceita.** O plano pede persistência que sobreviva a reinício; o arquivo atômico faz isso, repete a lógica já revisada no Windows e é testável na JVM. O DataStore só traria uma dependência a mais. |
| 13 `org.json` | **Aceita.** Já faz parte do Android; nos testes JVM entra só como `testImplementation`. |
| 14 fonte única de casos e lista | **Aceita.** É exatamente o que o PLANO 2.3 pede. |
| 15 `java.time` + `elapsedRealtime` | **Aceita** (seção 3). |
| 16 demonstração no build dev | **Aceita.** Remover na A06, como registrado. |
| 17 `.md` fora do filtro | **Aceita.** A ordem dos padrões está correta (o negativo vem depois de `android/**`). |

## Correções obrigatórias

Nenhuma.

## Requisitos levados para A02/A05 (registrados em `android/PENDENCIAS-ANDROID.md`)

1. **Gravar o estado periodicamente.** Quem usar a `Sessao` (serviço, A02/A05) precisa gravar `gerarEstado()` com frequência (sugestão: a cada 1 min e no `onDestroy`/`onTaskRemoved`). Hoje, se o estado for gravado só no início e o celular reiniciar sem internet, a sessão provisória volta com a duração quase inteira. É seguro (nunca encurta), mas prende o usuário mais do que ele escolheu. No pior caso, quase 12 h a mais até a rede voltar.
2. **`sessao.json` ilegível no Android.** Aplicar a mesma regra da W05: manter o bloqueio por no máximo 12 h depois da última gravação do arquivo, registrar no log e nunca travar para sempre.
3. **Hora da rede real.** Hoje só existe `RelogioRedeIndisponivel`. O serviço precisa de um `RelogioRede` de verdade (cabeçalho `Date` de 3 sites, como no Windows) e deve chamar `ressincronizar` quando a rede aparecer.

## Sugestões (não bloqueiam)

1. Conferir também a contagem da lista (`normalizacao` 29, `edicao` 34, etc.), como já é feito com os 26 de sessão. Assim, se uma chave do JSON for renomeada, uma classe parametrizada não fica com zero casos sem ninguém notar. Hoje o resumo só pega o caso em que o total geral é zero.
2. O `padrao-dev.json` também entra no APK de produção (o `srcDir` pega a pasta inteira). É inofensivo, mas dá para excluir no sabor `prod` quando houver tempo.
3. `Dominios.normalizar` usa `java.net.IDN`, que no Android é implementado pela ICU e na JVM dos testes pela biblioteca do Java. Vale ter um teste instrumentado com 2 ou 3 domínios acentuados quando a A06 tiver a tela de lista.
