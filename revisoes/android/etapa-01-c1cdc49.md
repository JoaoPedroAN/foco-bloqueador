# Etapa 1 — entrega do executor à revisão independente

Branch `android-estabilidade-01`, base `455aadb`, candidato `c1cdc491a95e6ac804ab06ec7574491615b3deea`. Não é aprovação. Manter A05, PROD, distribuição e A07 suspensas. Sem merge. Somente runners descartáveis do GitHub Actions. Horários UTC.

## Critério e reprodução

Caso definido antes da implementação em `9c05a73`: iniciar às 10:00 offline por quatro minutos. Após restaurar às 10:02 com rede e perder a conexão, uma nova leitura não pode devolver os dois minutos consumidos. Uma vez observado o fim às 10:04, recarregar com relógio atrasado e sem rede não pode reativar a sessão. Usar a pasta temporária real da JVM, relógios controlados e controles novos, sem simular gravação no encerramento. A agenda não está ativa nesse exemplo.

| Evidência | Resultado |
|---|---|
| [Base 315c80a](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50479408668) | JVM 491/492, um ignorado, zero falhas. Instrumentados 21/21. Rede, painel e agenda passaram. Offline sem eventos/túnel e A05 em Informações falharam. |
| [RED 6effd2a](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50479693704) | DEV 247 aprovados, 3 falhas: duas reativações, PT4M em vez de PT2M. |
| [RED ampliado adbe0fc](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50480226479) | DEV 247 aprovados, 5 falhas. Guarda anterior ao tick e erro de escrita recuperável também reproduziram o defeito. O controle de reconexão exatamente no fim passou. Sem ignorados nos dois REDs; PROD e AVDs não executados nesses runs. |
| [Candidato c1cdc49, tentativa 1](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50481775529/attempts/1) | JVM 503 aprovados, zero falhas, um ignorado. Novos casos 6/6 em DEV e 6/6 em PROD Debug, sem habilitar produção. Instrumentados DEV 21/21. Rede, painel, agenda e offline passaram; `Trava_AbrirInfoDoApp_Fechada` falhou. CI global vermelha. |
| [Repetição apenas offline](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50481775529/job/155772172587) | Passou no mesmo SHA. Primeira observação conjunta +20,56 s. Não contar como segunda suíte completa. |

## Causa e alteração

O estado restaurado descontava o tempo em memória, mas uma leitura posterior ainda podia usar o instante antigo do JSON. O laço de `FocoVpnService.kt:132` também pode sair antes do último `tick()`. Em `ControleSessao.kt`, registrar o progresso restaurado com rede e a expiração observada pela guarda ou pelo tick. Só considerar o fim durável depois da escrita atômica. Uma IOException ao salvar o progresso não impede a liberação em memória; nova consulta de uma sessão vencida pode repetir a escrita. Não alterar consentimento, receptores, permissões, políticas de boot ou administração. `git diff --name-only adbe0fc c1cdc49` contém somente `ControleSessao.kt`. Os testes preexistentes foram preservados; a coleta no cenário externo é passiva.

## Provas visuais e limites

- Comparar `evidencias-unitarios/liberacao-Dev.png` e `.xml` no segundo RED e no candidato. O candidato também inclui `liberacao-Prod.png` e `.xml`. São capturas do relatório Gradle, não uma simulação de tela.
- [Painel](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50481775529/artifacts/17306899226): `painel-confirmacao.png` em modo avião às 11:36, fim 11:39, `painel-contagem.png` em 00:02:57 e `rede-livre.png`. Este exemplo real é de três minutos, distinto da regressão de quatro minutos. Permissões pré-configuradas no AVD.
- [Offline 1](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50481775529/artifacts/17307378284) e [offline 2](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50481775529/artifacts/17307994332): `apos-boot.png`, `rede-livre.png`, `prova.log`, `eventos.txt`, `pacote-*.txt`. Primeira tentativa: agenda, sessão e túnel observados em +19,89 s; estado não parado; DNS seletivo LTE/Wi-Fi; fim 11:41:53,069792 antes e após sincronização. Serviço registrou desligamento às 11:41:54,306. Dois nomes resolvidos e alvo aberto. Três amostras posteriores sem túnel não garantem ausência indefinida. Não houve Acessibilidade ativa nesse atalho. Para bloqueio seguido de liberação real do alvo, comparar `agenda-bloqueio.png` e `agenda-livre.png` em `evidencias-agenda` (ciclo ocioso 900,084 s).
- As capturas do AVD provam os fluxos externos, não a falha de disco. A morte entre observação e gravação, disco permanentemente indisponível, expiração durante recuperação em dispositivo e relógio inicial incorreto após reboot exigem provas adicionais. Dois sucessos não identificam a causa da intermitência histórica. Colher `pacote-*.txt` numa falha sem alterar os prazos, forçar receptores ou ampliar persistência.

## Próxima IA

Confrontar o SHA e os artefatos acima. Avaliar especialmente escrita síncrona na consulta `manualAtiva`, custo na thread principal, repetição em caso de erro, relógio inicialmente errado, estado após morte real do processo e sobreposição com agenda. Distinguir achados novos dos preexistentes. Emitir parecer por gravidade com arquivo, linha e prova. Para cada grave/maior confirmado: registrar caso, adicionar teste, observar RED e capturar, corrigir em commit separado, rodar a suíte integral e devolver o novo SHA para nova revisão independente. Não considerar falha histórica aprovada nem modificar testes para contorná-la. Manter o checklist atualizado e pedir consentimento antes de integrar à principal.
