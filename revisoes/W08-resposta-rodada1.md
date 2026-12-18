# W08 — Resposta da implementação ao parecer da rodada 1

Rodada 2, 18/12/2026. Aguardando revisão independente. O parecer original (`revisoes/W08-rodada1.md`) permanece intacto.

## Reprodução e sequência de commits

- **Base da rodada 2:** `3655708` (`Revisão W08 rodada 1: REPROVADO [skip ci]`).
- **Testes vermelhos antes das correções (`7bd8958`, `[skip ci]`):** adicionadas as regressões da rodada 2 em `windows/Foco.Nucleo.Testes/EndurecimentoTestes.cs` e registradas as 18 falhas em `evidencias/W08/rodada2-01-teste-falhando.{log,png}` (total de 451 testes em `Foco.Nucleo.Testes`, 433 aprovados e 18 falhas).
- **Implementação das correções (`5f6f476`):** correções nos 7 itens em `Foco.Nucleo` e `Foco.Servico`, novos testes unitários e de sistema e atualização do workflow para exigir **27** testes de sistema.
- **Ajustes após primeiras execuções do runner (`aba575d`, `ca01191`):** uso de `CreateProcessAsUserW` sob `LocalSystem` com token restrito (`DISABLE_MAX_PRIVILEGE`, sem `SeDebugPrivilege`) compatível com C# 5 do `Add-Type` (evitando dependência do serviço `seclogon`), registro de código Win32 em falha de `SetServiceObjectSecurity`, e transição determinística no teste do vigia após `fimUtc` sem corrida com `ERROR_SERVICE_MARKED_FOR_DELETE`.

## Resposta ponto a ponto aos 7 achados

1. **Perda, corrupção ou incompletude do manifesto com descritores já endurecidos (Crítico).**
   - `CarregarManifesto` passou a exigir schema versionado (`Versao == 2`), vínculo estrito de `Ambiente`, `NomeServico`, `NomeSafeBoot`, `NomeTarefaVigia`, validade básica dos SDDLs (`D:`) e ao menos uma camada registrada, rejeitando e quarentenando para `.corrompido` JSONs vazios (`{}`) ou incompletos (`windows/Foco.Servico/AplicadorEndurecimento.cs`).
   - Foi adicionado um backup atômico imutável dos descritores originais (`endurecimento-manifesto.backup.json`) gravado antes das mutações, nunca sobrescrito por descritores endurecidos e removido apenas após reversão confirmada sem erros.
   - Se tanto o manifesto quanto o backup forem perdidos ou corrompidos enquanto serviço ou `hosts` ainda estiverem endurecidos, `Reverter()` consulta o estado real e restaura para os descritores seguros padrão conhecidos do Windows (`MontadorEndurecimento.SddlServicoPadraoSeguro` e `EndurecimentoHosts.SddlPadraoSeguro`), validando após a escrita que os objetos não permanecem endurecidos antes de marcar `_limpezaConfirmadaSemManifesto`.
   - **Provas:** `W08_R2_Item1_ManifestoPerdidoVazioOuCorrompidoComDescritoresEndurecidos_ReverterRestauraComprovadamente` (casos `null`, `"{}"` e JSON quebrado com manifesto, backup e coordenação apagados), `W08_R2_Item1_BackupImutavel_RestauraOriginaisExatosMesmoSeManifestoForPerdidoOuVazio` e `W08_R2_Item1_ReiniciaAplicarSemManifestoComBackup_PreservaOriginaisParaReversao`.

2. **Executor de limpeza no vigia quando o bloqueio expira com o serviço parado ou ausente (Crítico).**
   - `VigiaServico` passou a distinguir `Ativo`, `Inativo` e `Inconclusivo` (`ConsultarEstadoBloqueioComRetentativa` com 3 tentativas curtas antes de tratar `IOException`/`UnauthorizedAccessException` em `sessao.json` ou `agenda.json` como `Inconclusivo`), nunca agindo cegamente nem reinstalando/limpando sem leitura confirmada (`windows/Foco.Servico/VigiaServico.cs`).
   - Tanto no ramo ativo (antes de `InstalarServico` e de `IniciarServico`) quanto no ramo inativo (antes de `hosts.Remover()` e de `endurecimento.Reverter()`), o estado efetivo é revalidado para evitar corrida com início/fim de bloqueio.
   - No ramo inativo confirmado, quando o serviço está parado/ausente ou há bloco no `hosts` ou pendências de endurecimento (`TemPendenciasDeLimpeza`), o próprio vigia (`SYSTEM`) remove o bloco do `hosts`, reverte a ACL do `hosts`, restaura o SDDL do serviço (se existir), apaga a chave `SafeBoot` e remove a própria tarefa agendada.
   - **Provas:** unitárias `W08_R2_Item2_VigiaComBloqueioExpiradoEServicoParadoOuAusente_LimpaTodasCamadasERemoveTarefa` (`true`/`false`), `W08_R2_Item2_VigiaComErroTransitorioDeLeitura_NaoAgeCegamente` e `W08_R2_Item2_Vigia_CorridaComFimDoBloqueioDuranteReinstalacao_RevalidaENaoReligaServicoExpirado`; prova real no runner `Vigia_QuandoBloqueioExpiraComServicoParado_LimpaTodasCamadasERemoveTarefa` (`evidencias/W08/rodada2-runner/sistema/w08-vigia-limpou-expirado.{log,png}`).

3. **Coordenação da ACL do `hosts` entre DEV e PROD e vinculação de ambiente no manifesto (Alto).**
   - A posse da ACL compartilhada do `hosts` agora é coordenada entre `Producao` e `Dev` via `hosts-acl-coordenacao.json` protegido por `Mutex` nomeado (`ComTravaCoordenacao`): o segundo ambiente adota o `SddlHostsOriginal` preservado sem sobrescrevê-lo pela ACL já endurecida, e `Reverter()` só restaura a ACL original quando o último ambiente ativo sai de `AmbientesAtivos`.
   - `AplicadorEndurecimento` vincula todas as operações de serviço, `SafeBoot` e tarefa vigia estritamente a `_config` do ambiente atual, rejeitando e quarentenando manifestos que contenham `Ambiente` ou nomes de outro ambiente.
   - **Provas:** `W08_R2_Item3_SobreposicaoProdEDevNoHosts_MantemAclEndurecidaAteOUltimoTerminar` (`prodPrimeiro: true` e `false`) e `W08_R2_Item3_ManifestoComAmbienteOuNomesDoOutroAmbiente_RejeitadoSemTocarOutroAmbiente`.

4. **Guardas reais nas entradas efetivas de todas as ações Windows (Alto).**
   - Removidos todos os parâmetros públicos `permitirSistemaReal`, `valorGithubActions` e `ehSystem` de `SistemaEndurecimentoWindows`, `AcoesVigiaWindows`, `AplicadorEndurecimento` e `VigiaServico.Executar`.
   - Criado `ContextoExecucao.ExigirAutorizacaoSistemaReal` (`WindowsServiceHelpers.IsWindowsService()`, `WindowsIdentity.IsSystem` ou `GITHUB_ACTIONS == "true"`), imposto na construção e em cada entrada pública efetiva de `SistemaEndurecimentoWindows` e `AcoesVigiaWindows`, na entrada de produção de `VigiaServico.Executar` e em `AplicadorEndurecimento` sempre que associado ao adaptador real (mantendo testes unitários puros sobre `ISistemaEndurecimento` e `IAcoesVigia` falsos).
   - **Provas:** `W08_Guardas_RecusamOperacoesReaisForaDoServicoOuActions` (limpando `GITHUB_ACTIONS` em runtime sob trava) e `W08_R2_Item4_ClassesReaisDeProducao_NaoExpoemBypassPublicoERecusamForaDoContexto` (inspeção por reflexão).

5. **Provas reais no runner de `WRITE_DAC` negado e `taskkill` (Alto).**
   - `MontadorEndurecimento.SddlServicoEndurecido` e `SistemaEndurecimentoWindows` agora também definem `O:SY` (`OwnerSecurityInformation | DaclSecurityInformation`) quando o descritor possui seção `O:`, evitando que `BUILTIN\Administrators` mantenha `WRITE_DAC` implícito como proprietário do objeto de serviço.
   - `Trava_AdminNaoParaServico` no runner agora prova **4** recusas durante a sessão ativa: `sc.exe stop`, `sc.exe delete`, `sc.exe sdset` (`WRITE_DAC`, código `5: Access is denied` registrado em `evidencias/W08/rodada2-runner/sistema/03-recurso-funcionando.{log,png}`) e `taskkill.exe /F /PID` executado sob token administrativo restrito sem `SeDebugPrivilege` (`DISABLE_MAX_PRIVILEGE`), mantendo serviço `RUNNING` e mesmo PID.
   - `SistemaEndurecimentoWindows` também restringe a DACL do próprio processo do serviço enquanto rodando como Serviço do Windows durante o bloqueio (removendo `PROCESS_TERMINATE`/`WRITE_DAC` de `BA`/`AU`, restaurando ao final). O comportamento de kernel do Windows em que um token elevado com `SeDebugPrivilege` consegue matar processos `LocalSystem` — caso em que o SCM reinicia o serviço em ~1,4 s via `sc failure` (`Servico_MortoComTaskkill_VoltaEm5s`) — foi documentado de forma transparente em `DECISOES-AUTONOMAS.md` conforme `PLANO.md` §9.1.

6. **Isolamento de falhas entre camadas e retentativas observáveis (Médio).**
   - Em `MotorServico.cs`, `_hosts.Aplicar` e `_hosts.Remover` foram isolados com `try/catch` próprios de modo que exceção no `hosts` nunca impeça endurecimento ou reversão de `SafeBoot`, tarefa vigia, SDDL ou políticas.
   - Em `AplicadorEndurecimento`, o manifesto virou `record` imutável e os campos em memória só são atualizados após êxito de gravação em disco (`SalvarManifesto` / `SalvarManifestoOuApagar`).
   - Em `SistemaEndurecimentoWindows`, `RemoverTarefaVigia`, `TarefaVigiaExiste` e `TarefaVigiaPresenteOuParcial` inspecionam código de saída e texto real do `schtasks.exe` (`EhSaidaTarefaInexistente`), distinguindo ausência real de erro operacional (`Access is denied`, `RPC`, etc.); além disso, `SafeBootPresenteOuParcial` e `TarefaVigiaPresenteOuParcial` detectam e limpam artefatos parciais ou alterados mesmo sem manifesto.
   - `Trava_HostsEditadoEhRevertido` passou a registrar o instante exato da adulteração dentro da execução `SYSTEM` e validar a reversão efetiva em `<= 10,0 s` desde a adulteração.
   - **Provas:** `W08_R2_Item6_MotorServico_ExcecaoNoHosts_NaoPulaEndurecimentoNemReversao`, `W08_R2_Item6_FalhaDePersistenciaNoManifesto_NaoSujaMemoriaNemMutaCamada`, `W08_R2_Item6_ClassificacaoSchtasks_DistingueNaoExisteDeErroOperacional` e `W08_R2_Item6_SemManifesto_DetectaERemoveArtefatoParcialDeSafeBootETarefa`.

7. **Equivalência de descritores representativos, herança da ACL e serviço recriado (Médio).**
   - `MontadorEndurecimento.EhSddlServicoEndurecido` passou a decodificar semanticamente máscaras SDDL (duas letras, genéricas `GA`/`GR`/`GW`/`GX` e numéricas hex/decimais) em bitmasks Win32, exigir `O:SY` (quando presente), exigir direitos completos para `SY`, leitura/início para `BA`, leitura para `AU`/`BU`/`IU`/`SU` e zero bits restritos (`DC|WP|DT|SD|WD|WO`) fora de `SY`.
   - `EndurecimentoHosts.EhSegurancaEndurecida` passou a exigir `ReadAndExecute` explícito para todos os `SidsLeitura` (incluindo `NetworkService` e `LocalService`) e rejeitar qualquer bit de escrita/exclusão/permissão (`Write | Delete | DeleteSubdirectoriesAndFiles | ChangePermissions | TakeOwnership`).
   - **Provas:** unitárias `W08_R2_Item7_EhSddlServicoEndurecido_RejeitaOwnerNaoSystemMascarasGenericasNumericasEFaltaDeLeitura`, `W08_R2_Item7_EndurecimentoHosts_ValidadorExigeLeituraETambemRejeitaEscritaParcial`, `W08_R2_Item7_ServicoRecriadoComSddlPersonalizadoOriginal_RestauraSddlPersonalizado` e `W08_R2_Item7_HostsAclHerancaProtegidaENaoProtegida_RoundTripEmArquivoTemporario`; prova real no runner `Fim_RestauraSddlPersonalizadoAposServicoRecriado` (`evidencias/W08/rodada2-runner/sistema/w08-sddl-personalizado-restaurado.{log,png}`).
   - **Pendência explícita de boot real (W11):** permanece registrado em `PENDENCIAS.md` que inicialização real no Modo de Segurança com rede (`SafeBoot\Network\FocoServico`), disparo pós-reboot real dos gatilhos `BootTrigger`/`LogonTrigger` e resistência física ao reboot dependem do roteiro no notebook real em W11.

## Verificação final (local e GitHub Actions)

- **Local Release (`evidencias/W08/rodada2-02-teste-passando.log`):** **491 aprovados, 0 falhas, 0 ignorados** (`460` Núcleo, `23` App, `8` Sistema não-sistema), excluindo `Sistema`, `PoliticasExperimental`, `HostsFirefoxExperimental` e `Ferramentas_CapturarTela`.
- **Local DEV (`evidencias/W08/rodada2-02b-dev.log`):** `Limites_BuildDev_ProvaMaximoDe5Min` aprovado (**1/1**).
- **GitHub Actions [`50256910017`](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50256910017) (SHA `ca01191`):** 100% verde:
  - `unitarios` (`1m37s`): **492 aprovados, 0 falhas, 0 ignorados** (`461` Núcleo com `Ferramentas_CapturarTela` + `23` App + `8` Sistema não-sistema) + **1** DEV (`Limites_BuildDev_ProvaMaximoDe5Min`).
  - `sistema` (`21m11s`): **27/27 aprovados, 0 falhas, 0 ignorados** (incluindo os 2 novos testes obrigatórios `Vigia_QuandoBloqueioExpiraComServicoParado_LimpaTodasCamadasERemoveTarefa` e `Fim_RestauraSddlPersonalizadoAposServicoRecriado`).
  - Artefatos baixados integralmente para `evidencias/W08/rodada2-runner/` (`unitarios/` e `sistema/`) e resumo em `evidencias/W08/rodada2-runner/run-50256910017.log`.
