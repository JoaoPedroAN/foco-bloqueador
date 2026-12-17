# Decisões autônomas

> Decisões tomadas pelos modelos sem consultar o usuário (PLANO.md, seção 9.1). O usuário revisa ao acordar.

| Data/hora | Recurso | Decisão | Motivo | Alternativa descartada | Como desfazer |
|---|---|---|---|---|---|
| 16/12/2026 22:30 | F00 | Print 03 da execução do Actions = saída de `gh run view` renderizada por `print-teste.ps1` (+ `03b-tela-do-runner.png` do runner), em vez de página web. | Navegador do app não está logado no GitHub e o repositório é privado (404). | Pedir login ao usuário (proibido no modo autônomo). | Refazer o print com o navegador logado. |
| 16/12/2026 22:30 | F00 | Estrutura `windows/` com `Foco.App` e `Foco.Servico` como console vazio (net10.0); WPF/serviço entram nos recursos W05/W06. | F00 pede projetos vazios que compilem. | Já criar WPF/Worker agora. | Trocar o csproj quando o recurso exigir. |
| 16/12/2026 22:30 | F00 | Guarda via `[FatoSistema]` (xUnit `Skip` se `GITHUB_ACTIONS` != exatamente `"true"`) + testes da lógica pura. | Cumpre PLANO 4 regra 1: ignorado no notebook. | Falhar em vez de ignorar. | Trocar `Skip` por exceção. |
| 16/12/2026 22:30 | F00 | Workflow dispara em push na `master` e manualmente; job `sistema` depende de `unitarios` e roda sempre (filtro por pasta fica para quando houver testes de sistema pesados). | Poucos minutos gastos (~3 min Windows por execução). | Filtro `paths` agora. | Adicionar `paths:` ao job. |

