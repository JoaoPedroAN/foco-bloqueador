# Revisão W01, rodada 1 (Opus 5.5, revisor)

**Veredito: REPROVADO** (2 correções)

## O que conferi
- Diff `c914b7a..bb2f26f`: `Sessao` sem método de parar; 3 relógios como interfaces com versões falsas; gravação atômica; limites dev/produção; demo; especificação com 22 casos (o plano pede pelo menos 12).
- Teste veio antes: o print 01 e o log mostram que os testes não compilavam porque os tipos ainda não existiam.
- Testes no notebook (`dotnet test windows/Foco.sln --filter "Categoria!=Sistema"`): 43 passaram (36 + 7), nenhum falhou. Actions 49953912356 (commit `d39aaf7`): verde nos dois jobs.
- Prints 01, 02, 03 (demo) e 04 (Actions) mostram o que afirmam.
- Segurança: nada toca o sistema; a demo usa relógios falsos; nenhum segredo no código.

## Correções

### 1. Reiniciar sem internet com o relógio adiantado encerra a sessão (fere a P3); não aceito como limite conhecido
- **Arquivos:** `windows/Foco.Nucleo/Sessao.cs` (`Restaurar`) e `especificacao/casos-sessao.json`.
- **Por que reprovo:** a P3 foi confirmada pelo usuário ("adiantar o relógio não encerra a sessão") e a seção 3.1 do plano diz "sem rede, nunca encerra antes do previsto". A fórmula com `max` da seção 3.4 contradiz as duas regras, e a regra confirmada vale mais que a fórmula técnica. Do jeito que está, burlar leva poucos cliques: desligar o Wi-Fi, adiantar o relógio, reiniciar e religar o Wi-Fi com tudo liberado.
- **Fórmula melhor, sem custo alto (decisão do Opus revisor pelo PLANO 9.1):**
  - Sem rede ao restaurar, ignorar o relógio do sistema e usar `agora = UltimoHorarioUtc`. A sessão fica "provisória": dura no máximo o que faltava quando o computador desligou.
  - Quando a hora da rede ficar disponível, a sessão provisória se ressincroniza: restante = `FimUtc − horaDaRede`, limitado entre 0 e a duração. O nome do método fica a critério do construtor (ex.: `Ressincronizar(Relogios)`).
  - Sessões que não vieram de uma restauração sem rede continuam contadas só pelo monotônico, como hoje.
- **Custo:** sem internet, o bloqueio pode durar mais que o previsto até a rede voltar. Sem rede não há site para abrir, então o custo prático é quase nenhum.
- **Casos no JSON:**
  - `reinicio_sem_rede_relogio_adiantado_limite_conhecido` passa a se chamar `reinicio_sem_rede_relogio_adiantado_nao_encerra` e espera `restanteMinutos: 40, ativa: true`.
  - Caso novo: sem rede e relógio adiantado, reiniciar, depois `rede: true` e ressincronizar, esperando `restanteMinutos: 25`.
  - `reinicio_sem_rede_relogio_certo` passa a esperar 40 (provisório); acrescentar a ele a ressincronização, que leva a 25.
- **Registro:** o construtor anota em `DECISOES-AUTONOMAS.md` que a fórmula da seção 3.4 foi trocada por decisão do Opus revisor e por quê.

### 2. O teste do build DEV não prova o máximo de 5 min no build DEV (tarefa 4)
- **Arquivos:** `windows/Foco.Nucleo.Testes/SessaoTestes.cs` e `.github/workflows/windows.yml`.
- **Por que reprovo:** `Limites_Atual_SegueOBuild` passa nos dois builds. Se o `-p:Dev=true` não chegasse ao `Foco.Nucleo`, o passo DEV do Actions continuaria verde. O aviso "Unreachable code" (linhas 61 e 62) mostra que cada build só testa um dos lados.
- **O que mudar:**
  - O teste lê uma variável de ambiente (ex.: `FOCO_ESPERA_DEV`). Quando ela for `true`, exige `Limites.EhBuildDev == true` e `Limites.Atual.Maxima == 5 min`.
  - O passo DEV do workflow define `FOCO_ESPERA_DEV: true` e roda pelo `print-teste.ps1`, para salvar log e PNG no artefato. Baixar para `evidencias/W01/runner-unitarios/`.
- **Como verificar:** tirar o `-p:Dev=true` desse passo tem de deixá-lo vermelho.

## Os pontos pedidos pelo orquestrador
- **Limite conhecido do relógio adiantado sem rede:** não é aceitável (correção 1).
- **`SessaoCorrompidaException`:** aceita. Não soltar o bloqueio com arquivo ilegível é a escolha segura. Requisito para o W05: decidir o que fazer nesse caso, mantendo o bloqueio até no máximo 12 h depois da última gravação do arquivo e registrando no log; nunca travar para sempre.
- **Passo `-p:Dev=true` sem log nas evidências:** coberto pela correção 2.
- **Decisões autônomas:** aceitas a interface `IRelogioSistema`, o último horário estimado pelo monotônico e deixar para o W12 a regra de sessão já iniciada. A decisão do "limite conhecido" é substituída pela correção 1.

## Sugestões (não bloqueiam)
- **Validar o conteúdo em `RepositorioSessao.Carregar`:** um JSON válido sem campos, como `{}`, vira estado com datas padrão, a sessão aparece encerrada e o bloqueio é solto. Lançar `SessaoCorrompidaException` se `DuracaoSegundos <= 0` ou `FimUtc <= InicioUtc`.
- **Sessão iniciada sem rede com o relógio atrasado:** o `FimUtc` nasce adiantado e um reinício com rede encerra cedo. Guardar "início não verificado" e, quando a rede aparecer pela primeira vez com a sessão ligada, refazer `FimUtc = horaDaRede + TempoRestante`.
- **Aviso do Node.js 20:** `actions/upload-artifact@v5` ainda o dispara; ver se há versão mais nova.
