# Decisões autônomas

> Decisões tomadas pelos modelos sem consultar o usuário (PLANO.md, seção 9.1). O usuário revisa ao acordar.

| Data/hora | Recurso | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|---|
| 16/12/2026 22:30 | F00 | Print 03 da execução do Actions = saída de `gh run view` renderizada por `print-teste.ps1` (+ `runner/tela-runner.png`, a tela do runner), em vez de página web. | Navegador do app não está logado no GitHub e o repositório é privado (404). | Pedir login ao usuário (proibido no modo autônomo). | Refazer o print com o navegador logado. |
| 16/12/2026 22:30 | F00 | Estrutura `windows/` com `Foco.App` e `Foco.Servico` como console vazio (net10.0); WPF/serviço entram nos recursos W05/W06. | F00 pede projetos vazios que compilem. | Já criar WPF/Worker agora. | Trocar o csproj quando o recurso exigir. |
| 16/12/2026 22:30 | F00 | Guarda via `[FatoSistema]` (xUnit `Skip` se `GITHUB_ACTIONS` != exatamente `"true"`) + testes da lógica pura. | Cumpre PLANO 4 regra 1: ignorado no notebook. | Falhar em vez de ignorar. | Trocar `Skip` por exceção. |
| 16/12/2026 22:30 | F00 | Workflow dispara em push na `master` e manualmente; job `sistema` depende de `unitarios` e roda sempre (filtro por pasta fica para quando houver testes de sistema pesados). | Poucos minutos gastos (~3 min Windows por execução). | Filtro `paths` agora. | Adicionar `paths:` ao job. |
| 17/12/2026 | F00 (rodada 2) | Largura do PNG = linha mais larga medida com `MeasureString` (GenericTypographic); lógica de desenho movida para `ferramentas/print-teste.lib.ps1`; regressão em `ferramentas/testes/print-teste.Tests.ps1` chamada por xUnit. Aplicadas as 4 sugestões do revisor (actions v5, `permissions: contents: read`, job `sistema` falha se nenhum teste passou, PNG duplicado removido). | Correção 1 do revisor + sugestões triviais. | Pester (dependência extra). | Reverter o commit da rodada 2. |
| 16/12/2026 22:50 | W01 | Print 03 = saída do programa `ferramentas/DemoSessao` (como o plano pede) + `03b-testes-de-comportamento.png` (saída detalhada dos 34 testes do W01). | O plano pede a demo; os testes detalhados dão a prova completa. | Só um dos dois. | — |
| 16/12/2026 22:50 | W01 | Acrescentei `IRelogioSistema` (o plano só cita monotônico e rede) e o tipo `Relogios` que agrupa os três. | O motor precisa do relógio do sistema para a regra de reinício. | Ler `DateTime.UtcNow` direto (não testável). | Remover a interface. |
| 16/12/2026 22:50 | W01 | "Último horário salvo" é estimado pelo monotônico (`FimUtc − restante`), nunca pelo relógio do sistema. | Se usasse o relógio do sistema, adiantá-lo antes de uma gravação encerraria a sessão no próximo reinício offline. | Gravar `sistema.AgoraUtc`. | Trocar em `Sessao.GerarEstado`. |
| 16/12/2026 22:50 | W01 | Reinício sem internet e relógio adiantado encerra a sessão (fórmula `max` da seção 3.4). Registrado como caso de teste "limite conhecido". | É o que o plano diz e é limite honesto (offline não abre site). | Cobrar o tempo mínimo do monotônico (impossível após reiniciar). | Mudar o caso no JSON e em `Restaurar`. |
| 16/12/2026 22:50 | W01 | `sessao.json` ilegível lança `SessaoCorrompidaException` em vez de virar "sem sessão". | Tratar como sem sessão soltaria o bloqueio. O serviço (W05) decide o que fazer. | Devolver null. | — |
| 16/12/2026 22:50 | W01 | Dev vs produção: `-p:Dev=true` define `DEV`; `Limites.Atual` escolhe o perfil; o workflow roda o teste de limites também com `-p:Dev=true`. | Seção 3.3 pede o máximo de 5 min no build DEV com teste. | `#if` só nos testes. | — |
| 16/12/2026 22:50 | W01 | O núcleo não impede iniciar uma sessão se já houver outra (regra H4/soma é do W12 e da fiação do W05). | Fora do escopo do W01. | — | — |

