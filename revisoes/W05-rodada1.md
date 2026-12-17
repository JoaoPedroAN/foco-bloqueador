# W05: revisão, rodada 1

**REPROVADO.** Falta 1 correção, que é pequena. Todo o resto da W05 está aprovado: código, testes, Actions, prints e decisões.

- Commits revisados: `ae6a890..3814f55`, ou seja, d22da02, 1416fab, c94f05d, 9e7da6c, 2046897, 28e2020, e9067db e 3814f55.
- Revisor: Opus 5.5 (revisor fixo). Data: 17/12/2026.

## Correção obrigatória

### 1. Um erro de leitura do `sessao.json` que não seja "arquivo corrompido" apaga a sessão e solta o bloqueio (fail-open)

**Onde:** `windows/Foco.Servico/MotorServico.cs`, método `Carregar()`.

**O que acontece:** o método faz `_carregada = true` **antes** do `try`, e o `try` só captura `SessaoCorrompidaException`. O `RepositorioSessao.Carregar` converte `JsonException`, mas deixa passar `IOException` e `UnauthorizedAccessException`. Quando uma delas acontece:

1. O `Tick` lança a exceção. O `Trabalhador` só registra "erro no ciclo".
2. No `Tick` seguinte, `Carregar()` volta na hora, porque `_carregada` já é `true`. Com isso `_sessao` fica `null` e `BloqueioAtivo()` dá `false`.
3. O `_hosts.Remover()` roda: o bloqueio sai no meio da sessão, sem aviso.
4. Por fim, `IniciarSessao` aceita uma sessão nova e sobrescreve o `sessao.json` verdadeiro.

Isso contraria a regra que o próprio código escreve ("Nunca tratar como sem sessão: isso soltaria o bloqueio") e a P1/P3 do plano: depois de iniciada, a sessão só acaba com o tempo.

**Reproduzi.** O arquivo é `scratchpad/w05/prova.cs` (fora do repositório). Ele usa o `MotorServico` real, um hosts temporário e nenhuma rede. Passos:

1. Inicia uma sessão de 30 min.
2. Cria um motor novo, simulando o serviço reiniciando.
3. Um processo segura o `sessao.json` com `FileShare.None`.
4. Roda o `Tick`, solta a trava e roda o `Tick` outra vez.

```
iniciar: True
hosts tem FOCO: True
Tick 1 lançou: IOException
depois de soltar a trava -> ativa=False, hosts tem FOCO: False
```

**Quando isso acontece de verdade:** o serviço reinicia (boot, taskkill ou queda) enquanto o antivírus, o backup ou o indexador segura o arquivo. Também acontece quando um processo do usuário abre o arquivo para leitura exclusiva, o que a ACL `RX` da pasta permite, e o serviço reinicia nesse intervalo.

**O que mudar (sugestão; o desenho fica com o construtor):**

- Em `Carregar()`, só marcar `_carregada = true` depois de um carregamento bem-sucedido ou de uma `SessaoCorrompidaException`.
- Qualquer outra exceção deve propagar com `_carregada` ainda `false`. Assim, o `Tick` seguinte tenta de novo e **nunca** chega ao `Remover()` sem ter lido o estado. O bloco que já está no hosts fica lá, porque o serviço não remove nada ao parar.
- `IniciarSessao`, `Status`, `AdicionarALista` e `SalvarLista` também chamam `Carregar()`, então passam a falhar com `falha_interna` em vez de sobrescrever o arquivo. É o comportamento certo.

**Teste de regressão (escrever primeiro, ver falhar, depois corrigir), em `ServicoMotorTestes.cs`:**

- `Servico_SessaoJsonTravadoAoReiniciar_NaoSoltaOBloqueio`: inicia a sessão; cria um motor novo; segura o arquivo com `FileShare.None`; o `Tick` lança (ou não remove nada); solta a trava; o `Tick` seguinte mostra `Status().Ativa == true` e o hosts ainda com o bloco.
- No mesmo teste ou em outro: com o arquivo travado, `IniciarSessao` **não** sobrescreve o `sessao.json` (o conteúdo continua igual).

Não precisa de nova execução de sistema no Actions só por causa desta correção. Basta o teste unitário, com o print 01 vermelho e o 02 verde. Mesmo assim, o push vai rodar o workflow, e ele precisa terminar verde.

## O que conferi

### Testes que o plano pede (W05, "Teste que prova")
| Teste do plano | Existe | Passou no Actions 49970510485 |
|---|---|---|
| `Servico_IniciaSessaoPeloPipe_BloqueiaInstagram` | sim | sim (59 s) |
| `Servico_MortoComTaskkill_VoltaEm5s` | sim; exige PID novo e RUNNING em ≤ 5 s | sim (volta em 1,5 s) |
| `Servico_ReiniciadoComSessaoAtiva_ReaplicaBloqueio` | sim; `sc stop`, apaga o bloco do hosts, `flushdns`, `sc start` | sim |
| `Servico_SessaoTermina_RemoveBloqueio` | sim; hash do hosts idêntico ao original | sim |
| Tarefa 5: `Servico_AdicaoDuranteSessao_BloqueiaNaHora` (≤ 10 s) | sim | sim |
| Tarefa 4: `parar` recusado | sim, pelo pipe de verdade (`comando_desconhecido`, sessão continua) | sim |
| Tarefa 2: `sc qfailure` | sim (`Servico_Instalado_RodaComoLocalSystem_EReiniciaSozinho`: LocalSystem, Auto, 3× RESTART 1000, reset 0) | sim |

- No total, o job `sistema` exige `Passed: 10` e o log mostra `Total tests: 10 / Passed: 10`.
- Os testes unitários do motor cobrem o mesmo comportamento sem o Windows: início, recusas, fim, reinício, bloco apagado à mão, adição durante a sessão, salvar lista com remoção, lista padrão, arquivo corrompido, sessão provisória e reancoragem do fim.

### Ordem teste → código
- `1416fab` contém só os testes, e o print `01-teste-falhando.png` mostra a falha de compilação: `MotorServico`, `ProcessadorComandos`, `ConfigServico` e `ClientePipe` não existiam.
- A execução vermelha 49965346235 falhou no Build (o job `sistema` foi pulado). O print `01b-actions-vermelho.png` confere com isso.
- Vale o mesmo padrão aceito na W03: o vermelho por falta de tipos é legítimo para recurso novo.

### Testes locais (sem Sistema)
`dotnet test windows/Foco.sln --filter "Categoria!=Sistema"`: **234 aprovados, 0 falhas** (227 em Nucleo.Testes e 7 em Sistema.Testes não-sistema).

### Actions
- **49970510485:** verde. `unitarios` levou 1m41s e `sistema` 7m7s. Os artefatos `evidencias` e `evidencias-unitarios` foram gerados.
- **49965346235:** vermelho no Build. É o esperado para testes que vêm primeiro.

### Prints: abri todos os 18
- **01, 01b, 02, 04:** conferem com o descrito acima.
- **03 = servico-2:** `FocoServico Running Automatic`, `LocalSystem`, `instagram.com A 0.0.0.0`, `example.com` com IP real. Atende à "Evidência 03" do plano.
- **servico-1:** PathName `servico-dev\Foco.Servico.exe`; `qfailure` com reset 0 e 3× RESTART de 1000 ms.
- **servico-3:** `example.org A 0.0.0.0`, adicionado durante a sessão.
- **servico-4:** PID 2100 → 3048, "voltou em 1.5 s", LocalSystem, instagram ainda 0.0.0.0.
- **servico-5:** Running, e instagram 0.0.0.0 de novo depois do `sc start`.
- **servico-6:** instagram com IP real (57.144.200.34) e o hash do hosts igual ao de antes da sessão. O log mostra "sessão ressincronizada com a hora da rede".
- **hosts-1 a hosts-5:** o bloco aparece com instagram, youtube e t.me, inclusive `api.`, `i.`, `m.` e as linhas `::`. A sugestão 3 da W03 foi aplicada.
  - hosts-2: TTL 604198 e 0.0.0.0.
  - hosts-3: Chrome com `ERR_ADDRESS_INVALID`.
  - hosts-4: IP real depois do fim.
  - hosts-5: hashes idênticos e 0 linhas FOCO.
- **sistema.png:** os 10 testes aprovados.
- **tela-runner.png:** Windows Server 2025, job `sistema`.

### As 4 pendências da W05 (vindas da W01 e da W03)
1. **Ressincronizar com a hora da rede: CUMPRIDA.**
   - `RelogioRedeHttp` usa a mediana do cabeçalho `Date` de 3 sites, aceita só com ≥ 2 fontes que concordem dentro de 5 min, guarda em cache que anda com o contador monotônico e vale por 1 h.
   - O `Tick` chama `Ressincronizar` e `ReancorarFim`.
   - Provado em unitário (`Servico_ReiniciaSemRede_FicaProvisoria_EResincronizaQuandoARedeAparece`) e **no runner, com HTTP real**: o `servico.log` mostra "restaurado … (provisória)" e, 1 s depois, "ressincronizada com a hora da rede".
2. **sessao.json corrompido, com limite de 12 h: CUMPRIDA.**
   - O bloqueio dura até 12 h depois da última gravação. Dentro do prazo, não se pode iniciar outra sessão nem remover itens. O arquivo ruim é renomeado para `.corrompido`, e nunca apagado.
   - Testes: `Servico_SessaoJsonCorrompido_*`.
   - Observação: a correção 1 acima é o caso irmão ("ilegível por outro motivo"), que ficou de fora.
3. **Reancorar FimUtc de sessão iniciada sem rede: CUMPRIDA.**
   - `IniciadaSemRede` é gravado no JSON. Arquivos antigos sem o campo continuam legíveis, e há teste disso.
   - Ao restaurar com rede, a sessão continua provisória, e `ReancorarFim` faz `FimUtc = rede + restante`.
   - Testes cobrem relógio atrasado e reinício com rede.
4. **Sugestões da W03: APLICADAS EM PARTE (d22da02).** Foram aplicadas a 1 (`EstaBloqueado` só NoData), a 2 (testes de sistema do hosts sem `permitirSistemaReal`) e a 3 (print com instagram, youtube e t.me). A 4 (mojibake), a 5 (hosts UTF-16) e a 6 (`Assert.Single`) não foram. Como eram sugestões, não bloqueiam (ver abaixo).

### Decisão "parar o serviço não tira o bloqueio": **ACEITA**
- Está correta e coerente com a regra "não existe parar". O `Trabalhador` só registra a parada e deixa o hosts como está. O teste de reinício prova que o bloqueio volta ao religar o serviço.
- Consequência conhecida: com o serviço parado, ninguém reaplica o bloqueio se o hosts for editado, e ninguém o remove quando a sessão acaba, até o serviço voltar. Isso é aceitável porque o início é automático e há recuperação de falhas.
- Atenção: `sc stop` é uma parada limpa e **não** dispara as ações de falha. Quem cuida disso é o vigia da W08.

### ACL do pipe: **ACEITA**
- A ordem está certa: negar `NetworkSid` primeiro, depois SYSTEM e Administradores com controle total, e `AuthenticatedUserSid` só com `ReadWrite`.
- Conferi que `PipeAccessRights.ReadWrite` **não** inclui `CreateNewInstance`. Assim, um usuário comum não cria instâncias concorrentes enquanto o serviço está de pé.
- O protocolo só aceita os 5 comandos, com linha de até 2 MB, tempo-limite de 10 s e erro genérico `falha_interna`.
- Os comandos não permitem enfraquecer nada: as regras de lista e de sessão do núcleo valem pelo pipe.
- A ACL da pasta de dados no `instalar-servico.ps1` dá escrita só a SYSTEM e Administradores, e `RX` aos usuários.

### Bug do `TimeSpan.MinValue`: **ACEITO, com ressalva**
- `mono.Agora - TimeSpan.MinValue` estourava (`OverflowException`) na primeira consulta. A lógica, que estava solta no `Program.cs`, foi para `LimitadorDeTentativas`, coberta por 2 testes. Um deles é o caminho completo `MotorServico.IniciarSessao` com o limitador.
- Ressalva: o teste não chegou a ficar vermelho contra o código antigo, porque o código antigo, embutido no `Program.cs`, não era testável. Mesmo assim, ele protege o comportamento: se `_ultima` voltar a usar `MinValue`, a primeira chamada estoura e o teste falha. A execução no runner prova que a correção funciona. Aceito.

### Recusa de instalar fora do Actions: **ACEITA**
São três travas independentes:
1. `instalar-servico.ps1` sai com código 2 sem `GITHUB_ACTIONS=true` (a não ser com `-InstalarDeVerdade`). Há teste unitário em `FerramentasTestes.cs`.
2. `Program.cs` sai com código 2 fora de serviço ou do Actions.
3. Os testes de sistema usam `[FatoSistema]`.

O serviço roda autocontido no runner.

### O que ficou sem provar: **ACEITÁVEL para a W05**
- **Reinício real da máquina:** o plano diz "reaplica ao religar o serviço (simulando reinício)", e o teste faz isso, apagando o hosts com o serviço parado. Reiniciar o runner no meio do job é inviável. O caminho de dados é o mesmo: o processo novo lê o `sessao.json`, restaura (fica provisória sem a rede) e reaplica. Aceito.
- **Administrador parando o serviço:** fica para a W08 (vigia e proteção contra administrador). Aceito.

### Segurança e notebook
- O notebook está limpo:
  - `grep -c FOCO` no hosts dá **0**;
  - `sc query FocoServico` responde 1060 (não existe);
  - `Get-Service *Foco*` não encontra nenhum;
  - não existe `C:\ProgramData\FocoDev` nem `C:\ProgramData\Foco`.
- Não achei segredos no código: o `git grep` por senha, token, secret e apikey não encontrou nada.
- O repositório continua privado.

## Sugestões (não bloqueiam)
1. O print `servico-6` mostra o `servico.log` com mojibake ("serviÃ§o"), porque o PowerShell 5.1 lê o arquivo como ANSI. Usar `Get-Content -Encoding UTF8` no comando do print. Em `hosts-3`, o "cÃ³digo" (sugestão 4 da W03) continua.
2. `Assert.Single` em `MontadorHostsTestes.cs:102` (aviso xUnit2013 no Actions), que é a sugestão 6 da W03.
3. Quando uma sessão acaba e outra começa antes do `Tick` seguinte, a linha "sessão terminou" não aparece no log (03:50:53 → 03:51:54 no `servico.log`). Isso não muda o bloqueio, mas atrapalha a auditoria. Registrar o fim no próprio `IniciarSessao` quando houver sessão anterior encerrada e ainda não registrada.
4. Teste unitário que crie o pipe e leia `GetAccessControl()`. Deve conferir: Deny para Network, ausência de `CreateNewInstance` para Authenticated Users e Allow para SYSTEM e Admins. Hoje a ACL só é provada indiretamente.
5. Para a W06: com o serviço parado, um usuário comum pode criar um pipe com o mesmo nome e se passar pelo serviço (pipe squatting). O app deve conferir se o servidor do pipe é o processo do serviço (`GetNamedPipeServerProcessId` ou `ProcessId` do `Win32_Service`).
6. A sugestão 5 da W03 (hosts em UTF-16) continua em aberto. Pode ficar para a W11.
