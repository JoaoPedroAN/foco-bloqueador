# W06: revisão, rodada 2

**REPROVADO.** As 3 correções da rodada 1 estão cumpridas. Mas achei um bug novo e real no ícone da bandeja: o app vaza ícones a cada segundo e **para de funcionar depois de uns 55 minutos aberto**, com ou sem sessão. Reproduzi. A correção é de poucas linhas.

**Ainda não dá a tag `mvp-windows`.** Ela vem depois desta correção. A próxima é a 3ª rodada; se ela também não passar, decido pelo PLANO 9.1.

- Commit revisado: `7a6052f`.
- Actions: execução 50057748757.
- Revisor: Opus 5.5. Data: 17/12/2026.

## Correção obrigatória

### 1. Vazamento de ícone na bandeja derruba o app em cerca de 55 minutos

**Onde:** `windows/Foco.App/Bandeja.cs`, método `Desenhar`, que faz `Icon.FromHandle(bmp.GetHicon())`. Ele é chamado por `Atualizar` **a cada segundo** (`App.xaml.cs`, timer `umSegundo`).

**O problema:**
- `Bitmap.GetHicon()` cria um HICON novo, que precisa ser liberado com `DestroyIcon`.
- `Icon.FromHandle` não assume a posse do handle, então o `Icon.Dispose()` do `Trocar` **não** libera esse HICON. A documentação da Microsoft sobre `Icon.FromHandle` manda chamar `DestroyIcon`.
- A cada segundo sobram 1 objeto USER e 3 objetos GDI. O Windows limita cada processo a cerca de 10.000 objetos GDI.

**Reproduzi** com `scratchpad/w06r2/vaza.cs`, que roda o mesmo caminho do app: `Bandeja.DesenharBitmap`, depois `Icon.FromHandle(GetHicon())` e o `Dispose` do ícone anterior, medindo com `GetGuiResources`.
```
USER antes: 1  GDI antes: 0
USER depois de 1000 trocas: 1004  GDI: 3009
...
falhou na troca 3329: ExternalException: A generic error occurred in GDI+.
USER no fim: 3333  GDI: 9996
```
- São 3.329 trocas, uma por segundo: cerca de **55 minutos**.
- `App.xaml.cs` não trata exceção sem captura (`DispatcherUnhandledException`). A exceção no timer **derruba o app**: a contagem regressiva e o ícone somem.
- Isso também acontece **sem sessão**, porque o ícone "F" é redesenhado a cada segundo. Como o app fica na bandeja o dia todo, ele cairia sempre na primeira hora.
- O bloqueio em si **não** cai, porque é do serviço. Mas o objetivo da W06 ("vê a contagem regressiva na janela e no ícone da bandeja") falha em qualquer sessão de 90 min ou 2 h, que são dois dos quatro atalhos.

**O que mudar (o desenho fica com o construtor):**
- Liberar o HICON logo depois de criar um `Icon` que seja dono dos próprios dados. Por exemplo:
  ```csharp
  [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
  var h = bmp.GetHicon();
  try { using var tmp = Icon.FromHandle(h); return (Icon)tmp.Clone(); }
  finally { DestroyIcon(h); }
  ```
- Também vale só redesenhar quando o texto do ícone mudar, já que ele muda no máximo uma vez por minuto. Mas isso **não** substitui o `DestroyIcon`.
- Recomendo também um `DispatcherUnhandledException` que registre o erro e mantenha o app vivo, para que nenhum erro futuro de desenho derrube a janela.

**Teste de regressão (vermelho antes, verde depois), em `Foco.App.Testes`:**
- `Bandeja_RedesenharMuitasVezes_NaoVazaObjetosGdi`: deixar `Desenhar` acessível ao teste (público ou `internal` com `InternalsVisibleTo`), chamar mil vezes descartando o anterior como o `Trocar` faz, e conferir que `GetGuiResources(processo, 0)` (GDI) e `GetGuiResources(processo, 1)` (USER) não crescem mais que uma margem pequena, por exemplo 20.
- Hoje esse teste dá cerca de +3.000 GDI e falha.

Não precisa rodar de novo os testes de sistema por causa disso. Basta o push com o Actions verde e os prints `rodada3-01` (vermelho) e `rodada3-02` (verde).

## As 3 correções da rodada 1: CUMPRIDAS
1. **Bandeja.**
   - `TextoBandeja` é puro, no núcleo, com **9 testes** em `BandejaTextoTestes.cs`: 45 min → "45", ≥ 100 min → "Nh", indisponível → "!", sem sessão e conectando → "F", dica com no máximo 63 caracteres e menu sem opção de parar (`Bandeja_MenuNaoTemOpcaoDeParar`, que é a minha sugestão 3 aplicada).
   - O PNG `03c-icone-bandeja.png` mostra os 4 ícones ampliados: "45" e "1h" em azul, "!" e "F" em cinza. Estão legíveis.
2. **Aba Lista.**
   - `03d-lista-durante-sessao.png`: os checkboxes dos grupos e todos os "Remover" aparecem acinzentados, "Adicionar" fica habilitado, aparecem a explicação "Durante uma sessão só dá para adicionar." e a mensagem vermelha "Remoção travada até 10:44".
   - `03e-lista-fora-da-sessao.png`: tudo habilitado e sem a mensagem.
   - O teste `Tela_ListaGeraPngs_DuranteEForaDaSessao` confere a mensagem por automação de interface.
   - O visual está aprovado.
   - Detalhe sem importância: na 03e também aparece "Durante uma sessão só dá para adicionar.". É um texto fixo e não confunde.
3. **capturar-tela.**
   - `Ferramentas_CapturarTela_RespeitaCaminhoAbsolutoEmSaida` roda o script com outra pasta atual e confere que o PNG fica exatamente no caminho absoluto e que nada é criado colado à pasta atual.
   - `rodada2-01b` mostra o teste falhando no código antigo (`GetFullPath`: "Não há suporte para o formato do caminho dado").
   - Prova completa.

**Ordem teste → código:** `rodada2-01` mostra a falha de compilação (`TextoBandeja` e `DesenharBitmap` não existiam), e `rodada2-02` mostra tudo verde.

## O `git stash` / `git stash pop` do construtor: NADA SE PERDEU
- O reflog mostra `b8a2bd8 → reset: moving to HEAD` (o stash) e depois o commit `7a6052f`. Não há stash pendente (`git stash list` vazio) e a árvore de trabalho está limpa.
- O stash ficou como commit solto `e68c6d2` ("WIP on master: b8a2bd8", 09:52). Ele continha **uma única mudança**: `FerramentasTestes.cs` (+27 linhas), sem arquivos não rastreados. `git diff e68c6d2 7a6052f -- FerramentasTestes.cs` não mostra diferença, ou seja, o conteúdo do stash está inteiro no commit.
- Achei também outro stash solto, mais antigo: `89da50b` ("WIP on android: 4ee02e5", 09:21), de outra sessão, no ramo `android`. Ele muda só os `paths` do `.github/workflows/android.yml`, e **essa mudança já está no ramo `android`**. Também não houve perda. Fica só o registro.

## Testes
- **Locais (sem Sistema):** **292 aprovados, 0 falhas** (276 Nucleo, 9 App e 7 Sistema não-sistema).
- **Actions 50057748757:** verde, no `headSha` `7a6052f`.
- **Artefato `evidencias`:** o `sistema.log` mostra `Total tests: 11 / Passed: 11`.

## Prints abertos
`03c`, `03d`, `03e`, `rodada2-01`, `rodada2-01b` e `rodada2-02`. Os prints do runner não mudaram de comportamento desde a rodada 1, e o artefato novo continua com 11 de 11.

## Segurança e notebook
- O notebook está limpo:
  - 0 linhas FOCO no hosts;
  - nenhum serviço Foco;
  - nenhuma pasta `FocoDev`;
  - nenhum `Foco.App` aberto.
- O teste do `capturar-tela` só lê a tela e grava num arquivo temporário, que é apagado no fim.
- Nada de segredo no diff.

## Tag `mvp-windows`
**Ainda não.** Pode ser criada assim que a correção acima for aprovada. O resto do MVP (F00 a W06) já foi avaliado na rodada 1 e cumpre a Fase 1 no ambiente de prova do plano.

## Sugestões (não bloqueiam)
1. Os avisos CA1416 continuam no build (`PipeClienteSegurancaTestes.cs`). Para tirá-los: `[SupportedOSPlatform("windows")]` na classe.
2. `Tela_ListaGeraPngs_*` usa `.Wait()` dentro de um lambda `async`. Funciona, mas `await` é mais limpo.
