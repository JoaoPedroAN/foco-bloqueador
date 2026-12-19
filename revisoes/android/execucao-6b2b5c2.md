# Android DEV — registro do executor, 19/12/2026

Candidato para revisão: `6b2b5c24d5e3160a00923a33d55763787f336584`. Base `aa336115cfdf9ccd2cdd070d6c495615715c3390`, sem mudança de código desde 4339421. Horários UTC. Não é parecer nem aprovação. A05 suspensa (§9.1(c)), PROD, distribuição e A07 bloqueadas. Nenhuma instalação real.

## Evidências do Actions

| Commit e execução | JVM passou / falhou / ignorado | Instrumentados DEV | Resultado externo |
|---|---|---|---|
| [b89f361](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50472851491) | 487 / 0 / 1 | 21/21 | Rede e agenda passaram. Offline e prova A05 falharam. |
| [1751fb3](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50472979100) | DEV: 246 executados, 2 falhas | não executados | RED em PrazoOfflineTeste:29 e :39. Gradle parou antes de PROD e dos AVDs. |
| [bbeab69](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50473351219) | 491 / 0 / 1 | 21/21 | Rede, agenda e offline passaram. Prova externa A05 vermelha. |
| [6b2b5c2](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50473587268) | 491 / 0 / 1 | 21/21 | Rede, painel e agenda passaram. Offline e prova A05 vermelhos. |

Todos os runs tiveram resultado global `failure`. Instrumentados sem falhas ou ignorados nos três runs que chegaram ao emulador. Usar os artefatos `evidencias-<cenário>` de cada execução, não o APK debug como distribuição.

## A01/A02/A06 — separar prazo de entrega de boot

1. Os artefatos offline 50433372838 e 50434714770 terminavam no timeout de túnel e de agenda, respectivamente, com `eventos.txt` vazio. `AlarmeAgenda` registra o evento antes de avaliar regras. `FocoBootReceiver` só registra sucesso depois da solicitação do serviço; não é prova de túnel, nem a ausência da mensagem prova ausência de entrega. `cenario-avd.py` agora mede em paralelo lógico o primeiro estado desbloqueado observado, os dois sinais e o endereço do túnel. Registra o fim salvo, mede reconexão e verifica a liberação mesmo com falhas acumuladas.
2. b89f361: desbloqueio observado em +1,59 s. Sem sinais dos receptores em 100 s ou túnel em 45 s. O estado salvo e a permissão VPN continuaram presentes. LTE e Wi-Fi voltaram, mas sem filtragem nem ressincronização. DNS e alvo livres após o prazo não provam desligamento de VPN que não voltou.
3. Defeito distinto confirmado em JVM: ao voltar a rede, `Sessao.ressincronizar` recalculava o fim somando à hora atual o restante anterior ao reboot. Resultado 10:05 em vez de 10:04, inclusive sessão ativa após vencimento no segundo caso. Agora, após restauração, a rede só reduz o restante, respeitando o fim gravado. Sem reinício, mantém a duração monotônica e corrige a hora local. Rever o compromisso: relógio inicial muito atrasado pode antecipar o término após restauração com rede. Sem hora confiável o restante ainda é provisório. O teste de vencimento recarrega o estado gerado em memória; não simula morte entre leitura e gravação.
4. bbeab69: `evidencias-offline/eventos.txt` mostra agenda 10:05:17,393, sessão 10:05:17,431 e VPN 10:05:17,508. `prova.log`: primeira amostra conjunta +14,07 s. DNS seletivo em LTE e Wi-Fi, fim 10:08:38,973269 antes e depois da sincronização, desligamento registrado 10:08:38,706. DNS dos dois nomes e alvo livres; três amostras posteriores sem túnel em 15 s.
5. 6b2b5c2: mesmo motor, desbloqueio +0,43 s, sem sinais e sem túnel novamente. `apos-boot.png` mostra a tela inicial em modo avião. Falharam filtragem e sincronização. `rede-livre.png` e `prova.log` documentam a saída; o atalho não ativa a Acessibilidade, então o alvo livre isolado não comprova transição de bloqueado para livre. O prazo corrigido **não explica a intermitência**. Próxima prova: comparar estado do pacote e entrega dos broadcasts pelo sistema antes/depois do reboot imediato versus sessão já estabilizada, sem forçar receptor ou ampliar persistência. Repetir vencimento durante recuperação e revogação em AVD. Não substituir o cenário vermelho.

## A06 e A08 — novas observações no candidato

* `evidencias-painel/painel-confirmacao.png`: modo avião, 10:08, término 10:11, avisos de estimativa, administrador e bateria. Início pelo painel de três minutos, sem extras DEV; lista e permissões preparadas no AVD. Fim salvo 10:11:39,054985; após sincronização 10:11:38,736. Contagem após Home e retorno, LTE, Wi-Fi, DNS seletivo, liberação e alvo livre. Não houve morte do processo, troca de VPN nem concessão real pelo diálogo neste percurso.
* `evidencias-agenda/antes-boot.txt`, `eventos.txt` e `prova.log`: reboot antes da janela, alarmes 10:10:00,421 e 10:15:00,421, bloqueio e liberação. Segundo Worker OCIOSA 10:22:28,489, intervalo 900,167 s; atraso 0,167 s sobre o mínimo. Sem túnel nas amostras após a janela. Não demonstra recuperação com bateria restrita, erro transitório, limite de tentativas ou expiração durante retry.

## A05 e R4 — sem mudança de controle

Em 4339421, b89f361, bbeab69 e 6b2b5c2, `evidencias-emulador/a05-info-falha.xml` mostra Informações aberta, pai de Force stop desabilitado e pai de Uninstall habilitado. Não comprova execução de nenhuma operação. No candidato, `Trava_AbrirInfoDoApp_Fechada` falhou; reboot com rede e `Fim_TudoLiberado` passaram. Manter desligada a opção de bloquear conexões sem VPN para não cortar a internet no término. A divergência do §3.2 exige decisão de escopo e revisão independente. Não aumentar controle administrativo nem impedir revogação ou remoção.
