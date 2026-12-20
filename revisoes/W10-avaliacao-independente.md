# Parecer Independente — Windows W10 / R6 (Pronto para W11)

- **Data:** 20/12/2026
- **Avaliador:** IA independente (sessão separada da que implementou R5/R6; correções pontuais aplicadas por subagente executor e auditadas em `git diff` antes da execução no CI)
- **Commit de código avaliado:** `f6056fc707b7a7bf93a02941de4b2f89493e8d76` (`codex/windows-recuperacao-r5`)
- **Artefato aprovado (instalador pessoal x64):** `FocoPessoal.exe` — versão `1.0.0.6`, SHA-256 `D41EE8F2B74FE993222549222A8AAA45EB91FDF071F581BA10D973B6E17BFBE0`
- **Veredito:** **APROVADO PARA W11 (validação manual supervisionada no notebook)**

## 1. Alterações auditadas nesta avaliação (`be17b61..f6056fc`)

1. `windows/Foco.Servico/MotorServico.cs:207` — substituição de `_sessao.IniciadaSemRede` por `r.Sessao!.IniciadaSemRede`, eliminando warning CS8602.
2. `windows/Foco.Nucleo/MontadorEndurecimento.cs:186-187` — uso de `Equals(esperado.Owner, atual.Owner)` e `Equals(esperado.Group, atual.Group)`, eliminando warnings CS8604.
3. `ferramentas/testes/perfil.runner.ps1` — remoção do hash congelado hardcoded (`7d776f9`) em favor de leitura e conferência de `sha256` e `commit` contra `provas-pessoal\pacote.json` e `GITHUB_SHA`; fechamento determinístico do diálogo nativo `Select Folder` (`IFileOpenDialog`) mantendo a checagem de identidade de janela (`$dono` e `$seletor`).
4. `.github/workflows/instalador-candidato.yml` — job `perfil` passa a depender de `needs: pessoal` e baixar `pessoal-${{ github.sha }}` do próprio run atual (sem `run-id` fixo nem download redundante), garantindo que `pacote`, `pessoal`, `perfil (chrome)` e `perfil (edge)` validem o mesmo commit e binário.

Revisão do diff confirmou ausência de bypasses, ausência de afrouxamento de asserções e preservação integral dos critérios de segurança e R4.

## 2. Evidências do GitHub Actions no mesmo SHA (`f6056fc`)

| Workflow / Job | Run | Resultado | Detalhes verificados nos logs |
|---|---|---|---|
| `windows` / `unitarios` | [50662446872](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50662446872) | **Passou** (1m59s) | `Foco.Nucleo.Testes`: **692/692**; `Foco.App.Testes`: **24/24**; `Foco.Sistema.Testes` (isolados): **28/28**; `Limites_BuildDev_ProvaMaximoDe5Min`: **1/1**; 0 falhas, 0 ignorados. |
| `windows` / `sistema` | [50662446872](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50662446872) | **Passou** (27m0s) | **33/33** testes de sistema aprovados, 0 falhas, 0 ignorados. Conferência DEV antes da limpeza de emergência: `Nenhum resíduo nos itens medidos.` |
| `instalador-candidato` / `pacote` | [50662450152](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50662450152) | **Passou** (7m54s) | Binários autocontidos de produção, instalação, expiração, remoção e comparação pós-remoção limpos; 0 warnings de compilação C# em produção. |
| `instalador-candidato` / `pessoal` | [50662450152](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50662450152) | **Passou** (10m1s) | `pessoal.Tests.ps1` OK; `FocoPessoal.exe` v`1.0.0.6` (`D41EE8F2...BFBE0`); todas as etapas de reversão, sessão, reinstalação e conferência final: `Nenhum resíduo nos itens medidos.` |
| `instalador-candidato` / `perfil (chrome)` | [50662450152](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50662450152) | **Passou** (2m21s) | Carregamento pela interface (com `Select Folder` + `Enter` validados), `Persistencia confirmada` após fechar e reabrir, retirada, `Reconexao confirmada` e `Nenhum resíduo nos itens medidos.` |
| `instalador-candidato` / `perfil (edge)` | [50662450152](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50662450152) | **Passou** (2m14s) | Carregamento pela interface, `Persistencia confirmada` após fechar e reabrir, retirada, `Reconexao confirmada` e `Nenhum resíduo nos itens medidos.` |

### Validações locais executadas pelo executor (sem testes de sistema)
- `dotnet build windows/Foco.sln -c Release`: **0 erros** e **0 warnings** nos projetos de produção (`Foco.Nucleo`, `Foco.Servico`, `Foco.App`). Há 116 avisos não bloqueantes exclusivamente em arquivos de teste (`PipeClienteSegurancaTestes.cs` e `EndurecimentoTestes.cs`).
- `dotnet test` (filtro não-sistema): **743 aprovados, 0 falhas, 27 ignorados** (categoria Sistema).
- `node --test ferramentas/testes/*.test.cjs`: **25/25** aprovados.
- `ferramentas/testes/pessoal.Tests.ps1`: OK.

## 3. Limitações conhecidas e aceitas para entrada em W11

- **W04 (políticas de navegador) e W08 (endurecimento forte da trava)** permanecem **desativadas em produção** em razão da regra **R4** (garantir liberação automática em até 15 s e retorno limpo do sistema). O serviço utiliza filtro DNS local, firewall, arquivo `hosts` e extensão local opcional (`Foco pessoal`) para Chrome e Edge.
- **Jobs experimentais** (`politicas_experimentais` e `hosts_firefox_experimental`) permanecem fora da esteira obrigatória.
- **Apps da Microsoft Store com janelas sobrepostas (`msedge.exe` compartilhado):** a geometria lado a lado e a retomada maximizada passaram em ensaios anteriores; janelas parcialmente sobrepostas sem maximizar continuam com ressalva registrada.
- **Validação específica do notebook real (W11):** Windows 11 Home físico, reprodução de vídeos reais autenticados do Google Drive com `googlevideo.com` bloqueado, Brave (ausente no runner), Firefox pré-aberto, YouTube real e reinício completo do Windows durante sessão só podem ser confirmados no equipamento real (sessão supervisionada de 10 min em `ROTEIRO-TESTE-NOTEBOOK.md`).
- **Repositório privado (`foco-bloqueador-privado`):** não compartilha ancestral comum com o repositório público (`foco-bloqueador`), portanto a consolidação automática foi realizada no remoto público (`master` + tag `W10-aprovado`) sem `push --force` no privado.

## 4. Recomendação

Aprovar inicialmente `FocoPessoal.exe` v`1.0.0.6` (`f6056fc`, SHA-256 `D41EE8F2B74FE993222549222A8AAA45EB91FDF071F581BA10D973B6E17BFBE0`) para o roteiro manual **W11** no notebook. *(Atualizado na seção 5 abaixo para v`1.0.0.7` após teste real PT-BR.)*

## 5. Atualização pós-ensaio W11 — correção CP850 em Windows PT-BR (`9e3c614`)

No primeiro teste real em Windows 11 PT-BR, o pacote `1.0.0.6` (`f6056fc`) instalou `FocoServico` (`Running`, `Automatic`, `ativa: false`), mas `ExecutarSchtasks` em `windows/Foco.Servico/AplicadorEndurecimento.cs` lia `stdout`/`stderr` do `schtasks.exe` sem decodificação OEM. Em PT-BR (`CP850`), `"não"` (`0xC6`) era corrompido para `"n\uFFFDo"`, fazendo `EhSaidaTarefaInexistente` retornar `false` e marcando `pendencias: "permissões"`.

- **Commit corretivo:** `9e3c6140b050240360396d748437e4ea9f43caea` (branch `master` e `codex/windows-recuperacao-r5`)
- **Mudanças:** leitura de bytes brutos em paralelo em `ExecutarSchtasks`, decodificação OEM via `MultiByteToWideChar` (sem dependências NuGet novas), defesa extra em `EhSaidaTarefaInexistente` sem mascarar erros operacionais, 5 testes determinísticos de regressão (`EndurecimentoTestes.cs`) e incremento para `1.0.0.7` (`1.0.0-rc7`).
- **Novo artefato aprovado:** `FocoPessoal.exe` v`1.0.0.7`, SHA-256 `4EBD2E1125542E4F6468BC01C967FE54ED8DF9B1552A91AA32564604DA7DF047`.
- **Actions verdes no mesmo SHA (`9e3c614`):**
  - `windows` [50669083980](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50669083980): `unitarios` **697 + 24 + 28 + 1 DEV**, `sistema` **33/33** (`Nenhum resíduo nos itens medidos.`).
  - `instalador-candidato` [50669083458](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50669083458): `pacote`, `pessoal`, `perfil (chrome)` e `perfil (edge)` todos verdes e sem resíduos.
- **Veredito atualizado:** usar **`FocoPessoal.exe` v`1.0.0.7`** para prosseguir com W11 após remover a instalação incompleta `1.0.0.6`. (A tag `W10-aprovado` original em `f6056fc` é mantida intacta conforme convenção.)
