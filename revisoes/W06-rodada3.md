# W06: revisão, rodada 3 (última)

**APROVADO.** O vazamento de ícone da bandeja foi corrigido e está provado. Repeti a minha reprodução contra o código novo e a contagem de objetos não cresce. **O MVP (F00 a W06) pode receber a tag `mvp-windows`.**

- Commit revisado: `4590b9f`.
- Actions: execução 50075422694.
- Revisor: Opus 5.5. Data: 17/12/2026.
- Não foi preciso aplicar o PLANO 9.1.

## Correção da rodada 2: vazamento de ícone (RESOLVIDA)

### O código (`windows/Foco.App/Bandeja.cs`)
- `Desenhar` cria o HICON com `GetHicon()`, faz `Icon.FromHandle(h)` e devolve um `Clone()`, que é dono dos próprios dados. O `DestroyIcon(h)` fica num `finally`. É o padrão correto.
- `Atualizar` só redesenha quando o texto do ícone ou a cor mudam, ou seja, no máximo uma vez por minuto. A dica, com os segundos, continua sendo atualizada a cada chamada.
- `Trocar` continua liberando o ícone anterior.
- `Dispose` pode ser chamado mais de uma vez (`_liberado`): `Sair()` e `OnExit()` chamam os dois. Ele libera o menu, o ícone e o `NotifyIcon`.

### O tratador de erros (`App.xaml.cs`)
- Trata três fontes de erro sem captura: `DispatcherUnhandledException` (marca `Handled = true`), `AppDomain.UnhandledException` e `TaskScheduler.UnobservedTaskException`.
- Todos gravam em `%LocalAppData%\Foco[Dev]\app.log`. O log é girado em 1 MB e não guarda dados pessoais. Gravar o log nunca lança erro.
- Uma falha de desenho não derruba mais a janela.

### Minha reprodução, refeita contra o código novo
`scratchpad/w06r2/vaza3.cs` faz o mesmo caminho do app (`Bandeja.Desenhar` mais o descarte do ícone anterior) com **12.000 trocas**. O código antigo quebrava na troca 3.329.
```
USER antes: 4  GDI antes: 8
depois de 1000: USER 5  GDI 12
no fim (12000): USER 5  GDI 12
```
Antes da correção eram +1 USER e +3 GDI por troca, com falha na troca 3.329. Agora a contagem fica estável, e com o redesenho só quando o texto muda o app faz cerca de 60 trocas por hora, não 3.600.

### Testes (`BandejaVazamentoTestes`, 5 testes)
- `Bandeja_RedesenharMuitasVezes_NaoVazaObjetosGdi`: 1.000 chamadas de `Desenhar`, com margem de 20 objetos GDI e USER.
- `Bandeja_AtualizarMilVezesComTextoDiferente_NaoVazaObjetosGdi`: usa a `Bandeja` real, com `NotifyIcon`, que é o caminho do app.
- `Bandeja_IconeDesenhado_ContinuaValidoDepoisDeLiberarOHandle`: garante que o `Clone` não ficou apontando para um handle destruído.
- `Bandeja_SoRedesenhaQuandoOTextoMuda`: 50 dicas diferentes geram 0 redesenhos; texto novo gera 1.
- `App_RegistrarErro_GravaNoLogENaoLancaMesmoComPastaInvalida`.

**Ordem teste → correção:** `rodada3-01` mostra 3 testes vermelhos no código antigo (os dois de vazamento e o do redesenho). `rodada3-02` mostra tudo verde.

## Testes e Actions
- **Locais (sem Sistema):** **297 aprovados, 0 falhas** (276 Nucleo, 14 App e 7 Sistema não-sistema).
- **Actions 50075422694:** verde (`unitarios` e `sistema`), no `headSha` `4590b9f`.
- **Artefato `evidencias`:** o `sistema.log` mostra `Total tests: 11 / Passed: 11`.

## Prints
Abri `rodada3-01` e `rodada3-02`. Os demais (03 a 03e e os `app-1` a `app-6`) já foram revisados e aprovados nas rodadas 1 e 2. Os PNGs regerados (`03b`, `03d` e o novo `03-janela-servico-indisponivel`) mudaram só alguns bytes.

## Segurança e notebook
- O notebook está limpo:
  - 0 linhas FOCO no hosts;
  - nenhum serviço Foco;
  - nenhuma pasta `FocoDev`;
  - nenhum `Foco.App` aberto.
- Sem stash pendente e com a árvore de trabalho limpa.
- Os testes de bandeja criam um `NotifyIcon` por alguns milissegundos no notebook e o descartam. Isso não mexe no sistema.
- Nada de segredo no diff.

## Tag `mvp-windows`
**Pode ser criada em `4590b9f`.** Como avaliei na rodada 1, de F00 a W06 o MVP cumpre o objetivo da Fase 1 no ambiente de prova do plano:
- a sessão começa pela janela, com o aviso P4;
- Instagram, YouTube e redes ficam bloqueados (DNS e Chrome);
- não existe comando nem botão de parar, e a remoção fica travada;
- o bloqueio solta sozinho no fim, com o hosts idêntico ao original;
- o bloqueio sobrevive a taskkill e ao reinício simulado do serviço.

Ficam para recursos futuros, já registrados:
- reinício real e proteção contra administrador (W08);
- outros navegadores, DNS seguro (DoH) e `googlevideo.com` (W04/W09);
- instalação no notebook (W10/W11).

## Sugestões (não bloqueiam)
1. Avisos CA1416 em `PipeClienteSegurancaTestes.cs`. Para tirá-los: `[SupportedOSPlatform("windows")]`.
2. Os acentos quebrados antigos (`hosts-3`) e o hosts em UTF-16 continuam pendentes. Podem ficar para a W11.
