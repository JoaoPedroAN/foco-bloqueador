# Foco Bloqueador — contexto para a próxima IA

**Etapa 06 — `android-manutencao-06`**: [entrega 5c2734f](revisoes/android/etapa-06-5c2734f.md), [APKs](revisoes/android/complemento-05-9d37876.md). Retomar pelo checklist desta branch. Resumo JUnit corrigido, 3/3 controles, JVM 533 passaram e 1 ignorado, 21/21 instrumentados. CI vermelha em A05, offline e quatro navegadores. Revisão independente pendente; sem merge. A05, PROD e A07 suspensas.

**Etapa 5 em `android-navegadores-05` — [entrega 4367583](revisoes/android/etapa-05-4367583.md) e [checklist](CHECKLIST-ANDROID.md).** Retorno rápido após host livre corrigido. Chrome 145 passou nos percursos descritos, outros quatro navegadores ausentes no AVD. CI vermelha por A05; offline intermitente. Revisão independente pendente. Sem merge. A05, PROD e A07 suspensas. Histórico abaixo.

**Etapa 4 em `android-painel-04` — [entrega 7f22e3d](revisoes/android/etapa-04-7f22e3d.md) e [checklist](CHECKLIST-ANDROID.md).** Sem confirmação com agenda ilegível nem inferência de autorização restrita. Avisos, prazo e reabertura passaram. A05 e reboot offline falharam. Revisão independente pendente. Não integrar. A05, PROD e A07 suspensas. Histórico abaixo.

**Etapa 3 em `android-agenda-03` — [entrega 64bdb5e](revisoes/android/etapa-03-64bdb5e.md) e [checklist](CHECKLIST-ANDROID.md).** Agenda, economia plena e releitura pelo Worker após expiração passaram separadamente. A05 e reboot offline falharam. Não integrar. Revisão independente pendente. A05, PROD e A07 suspensas. Histórico abaixo.

**Etapa 2 em `android-vpn-02` — [entrega beb42d6](revisoes/android/etapa-02-beb42d6.md) e [checklist](CHECKLIST-ANDROID.md).** Leitura tardia e perda de consentimento corrigidas nos testes. Troca consentida passou no AVD. Reboot offline falhou duas vezes com `stopped=true notLaunched=true` após reiniciar. A05 continua suspensa. CI vermelha. Revisão independente pendente. Não integrar. Abaixo, histórico.

**Etapa 1 em `android-estabilidade-01` — leia primeiro a [entrega de c1cdc49](revisoes/android/etapa-01-c1cdc49.md) e o topo do [checklist](CHECKLIST-ANDROID.md).** Correção de expiração salva passou nas regressões. Reboot offline passou duas vezes neste SHA, sem causa comprovada da intermitência. A05 continua vermelha. Revisão independente pendente. Não integrar sem autorização. O restante é histórico da base `android`.

**Atualização de 19/12/2026 — prevalece sobre a base histórica abaixo.** Consulte o [registro de 6b2b5c2](revisoes/android/execucao-6b2b5c2.md) e o checklist. Prazo restaurado corrigido em JVM. Reboot offline passou uma vez e voltou a falhar. Priorizar a identificação da causa sem ampliar persistência. Painel offline e segundo ciclo periódico ocioso passaram. CI global vermelha; suspensões mantidas. Revisão independente pendente.

**Entrega de 19/12/2026. Escopo exclusivo do Android.** Este arquivo pode ser enviado sozinho a uma IA sem acesso à conversa anterior.

## Missão

Continue a frente Android do Foco Bloqueador a partir da [branch pública android](https://github.com/JoaoPedroAN/foco-bloqueador/tree/android). Use o [checklist de execução e revisão](https://github.com/JoaoPedroAN/foco-bloqueador/blob/android/CHECKLIST-ANDROID.md). O projeto também tem uma frente Windows, fora desta tarefa.

O aplicativo ajuda a manter o foco nos estudos. O usuário escolhe a duração ou programa horários. Durante a sessão, a VPN local filtra DNS e a Acessibilidade identifica apps e URLs da lista. A lista permite adições imediatas durante a sessão. Remoções ficam para depois. A confirmação deve informar o fim efetivo da união de horários manuais e agendados. **R4 exige que a internet e os aplicativos voltem a funcionar ao terminar a sessão, inclusive após falhas.**

O projeto usa Kotlin, Jetpack Compose, VpnService, AlarmManager e WorkManager. O módulo principal está em `android/app` e o alvo de teste em `android/app-alvo-teste`. O emulador é Android 17. DEV permite sessões curtas de 1 a 5 minutos. PROD tem início manual e agenda desabilitados intencionalmente. O aparelho previsto é Samsung com One UI 9, ainda sem validação física.

## Primeiro passo

Confira origin, branch, alterações locais, HEAD remoto e últimos runs antes de editar. A referência inicial desta entrega era `b54a775`, apenas documentação, sobre a implementação `43394213ab5809b1357878a46bb6427a73b877c2`. Estes arquivos de passagem de trabalho também são documentação. Se houver código mais recente, compare as mudanças antes de assumir que as falhas continuam.

Leia o [plano](https://github.com/JoaoPedroAN/foco-bloqueador/blob/android/PLANO.md), especialmente §§ 3.2, 4, 6 e 9.1, a [resposta ao parecer](https://github.com/JoaoPedroAN/foco-bloqueador/blob/android/revisoes/android/retorno-4339421.md) e o [workflow Android](https://github.com/JoaoPedroAN/foco-bloqueador/blob/android/.github/workflows/android.yml).

## Estado verificado

A [execução 50434714770](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50434714770) terminou **vermelha**. Houve 487 testes JVM aprovados, um ignorado e 21/21 instrumentados DEV. Os testes externos acrescentam verificações que esses números não incluem.

| Percurso | Resultado observado |
|---|---|
| Rede sem reboot | Passou. Início offline por atalho DEV, LTE, Wi-Fi, DNS seletivo, hora ressincronizada e liberação. |
| Agenda real | Passou. Reboot antes da janela, alarmes de início e fim, bloqueio e alvo livre. O Worker executou em estado ocioso. |
| Reboot durante sessão offline | Falhou. O teste não observou a mensagem de boot da agenda em 100 s. A recuperação e R4 desse percurso ficaram sem prova. |
| Instrumentação e prova externa A05 | Instrumentação passou. Informações do Foco permaneceu acessível. O restante do fluxo demonstrou reboot com rede, liberação e desinstalação após desativar o administrador. |

O [vermelho inicial 50395366046](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50395366046) reproduziu seis falhas no leitor DNS, na confirmação de horários e no Worker. As correções posteriores recuperaram EOF e IOException com término preservado, corrigiram a previsão da união e distinguiram falha recuperável do Worker. A recusa real da VPN passou após corrigir uma referência obsoleta do teste. Esses avanços aguardam revisão independente.

## Escolha a tarefa conforme o papel recebido

**Se você for executor**, comece pelo reboot offline. Em [cenario-avd.py](https://github.com/JoaoPedroAN/foco-bloqueador/blob/4339421/android/ferramentas/cenario-avd.py#L100), o teste aguarda uma mensagem de AlarmeAgenda. FocoBootReceiver, que trata a sessão, tem outro registro. Na [execução anterior](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433372838) também faltou túnel em 45 s. A causa segue aberta. Separe as observações e preserve a reprovação se qualquer requisito falhar. Prove o término, a reconexão e a liberação mesmo quando faltar um evento. Em seguida, avance no ciclo periódico do Worker e no início offline pela interface completa. Use TDD com evidências de vermelho e verde.

**Se você for revisor independente**, não edite o projeto. Confira primeiro o SHA e os artefatos. Escolha o bloco atribuído no checklist, registre defeitos com arquivo, linha, gravidade e evidência, separe hipóteses de fatos e dê um veredito por etapa. Se os artefatos tiverem expirado, declare o limite. A aprovação deve ser independente de quem implementou.

## Limites e preservação

- A05 está suspensa pelo §9.1(c). PROD e A07 seguem bloqueadas. Não instalar no Samsung ou notebook, criar tags de aprovação, liberar APK ou alterar o plano. Não ampliar persistência, restrições de remoção, revogação de permissões ou controle administrativo.
- Builds, testes e comandos Android somente em runners descartáveis do GitHub Actions. Não modificar serviços, DNS, Registro, navegadores ou dispositivos pessoais.
- Use a cópia pública da branch android. Se receber a cópia local, preserve fora dos commits CicloVpnTeste.kt, ControleSessaoTeste.kt, recuperacao.py, revisoes/android/resposta-pos-05ab12a.md, .a05-r3-artifacts/ e evidencias/android-50434714770/. Um clone limpo pode não conter as edições locais. O workflow ativo usa cenario-avd.py.
- Só publique mudanças autorizadas, anonimizadas e sem force push. Nunca publique segredos, dados pessoais ou evidências brutas. Não considere este documento autorização para instalar, publicar uma versão ou acionar terceiros.
- Ao terminar, informe SHA, links dos runs, testes aprovados, falhas e ignorados, evidências, limitações e o próximo passo. Atualize o checklist conforme o que tiver sido comprovado.
