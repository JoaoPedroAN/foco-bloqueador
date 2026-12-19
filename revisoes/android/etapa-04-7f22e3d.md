# Etapa 4 — painel e consentimento (A06)

Entrega do executor, não parecer. Branch `android-painel-04`, base `6a11e85`, candidato `7f22e3d4a888255872c73448f5eee9f639aaf2f8`. Horários UTC. Somente GitHub Actions, AVD Android 17. CI global vermelha; sem merge. A05, PROD e A07 suspensas.

## Evidências antes da correção

- [Base b06be47](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50529404080): apenas checklist e filtro. JVM 521 passaram, 0 falhas, 1 ignorado; instrumentados 21/21. Falharam Informações do Foco e reinício offline. Critérios em `84e3f01`.
- [RED de interface a8f53b1](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50529679971): mesma contagem. `evidencias-avisos/avisos-1.png`, XML e prova.log demonstram “Configurações restritas: concluído” sem consulta específica: MainActivity inferia o status da Acessibilidade. Reabertura já passou antes da mudança. Também falharam A05 e offline.
- [RED JVM 1843e2e](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50529774771): DEV 263 passaram, 1 falhou, 0 ignorados; PROD e AVD não executados. `painel-Dev.png` e XML: o controlador aceitou uma confirmação manual baseada apenas na duração quando o JSON da agenda era ilegível. A leitura de apresentação usava agenda vazia. Controles passaram: remoção persistida só após o prazo, e sessão de cinco minutos às 23:58 passando de 00:03 para 00:15 por duas janelas contíguas, com recusa do primeiro aceite e novo aceite persistido. `a6c93ee` adiciona prova no AVD para o arquivo ilegível.

## Mudanças e repetição

`git diff --name-status a6c93ee b49a981` contém apenas MainActivity, PainelFoco e ControleSessao. Em Android 13+ o status restrito permanece por verificar. O painel suprime o prazo parcial e desabilita o aceite quando não lê a agenda. O controlador exige leitura confiável para início com minuto confirmado, mesmo se a interface falhar. Nenhuma nova permissão ou mudança de persistência. O caminho DEV sem confirmação não é o fluxo do painel.

[Primeira correção](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50530860121): 527 JVM passaram, 0 falhas e 1 ignorado, instrumentados 21/21. Prazo, reabertura e offline passaram. A05 falhou. Painel e rede não executaram os roteiros: Compose 2.4.21 não resolvido nos jobs 155917925833 e 155917925854. `avisos-1.xml` já mostrava o status correto, mas a rolagem parou no aviso de administrador, antes do texto da bateria. `7f22e3d` só altera checklist e roteiro: exige também a orientação restrita, mantendo cinco tentativas e todas as asserções.

## [Suíte final](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50532920925)

- [JVM](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50532920925/artifacts/17328066493): 527 passaram, 0 falhas, 1 ignorado. `painel-Dev` e `painel-Prod` PNG e XML 3/3 cada em Debug. [Instrumentados](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50532920925/artifacts/17328592128) 21/21 sem ignorados, incluindo `a06-uniao.png` (Compose com relógio controlado, 01:15 → 01:30), recusa do diálogo oficial, lista e toque com teclado. A remoção persistida foi provada na JVM, não por um ciclo completo de toque e reabertura.
- [Avisos](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50532920925/artifacts/17327812652): `avisos-1.png`, XML e `avisos-confirmacao.png`, administrador e bateria pendentes, restritas por verificar; cancelar não abriu túnel. VPN e Acessibilidade preparadas no AVD, não concedidas por esse diálogo.
- [Prazo](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50532920925/artifacts/17327677866): `prazo.xml` mostra o pai clicável de Confirmar desabilitado, não o texto filho. Toque não gravou sessão nem abriu túnel. JSON inválido preservado. `prazo-indisponivel.png` mostra o aviso.
- [Reabertura](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50532920925/artifacts/17328022655): sessão de três minutos iniciada no painel. PID 4836 encerrado por force-stop, sem processo ou túnel por cinco segundos, abertura explícita, PID 5164. Contagem amostrada 175 → 163 s; capturas feitas depois podem diferir. Fim salvo 20:11:07,526 preservado, painel e DNS livres ao fim. A Acessibilidade apareceu pendente na reabertura: não há prova de continuidade do bloqueio de apps. Não confundir com Home, encerramento espontâneo pelo sistema ou recuperação autônoma. Não contornar a parada do usuário.
- Painel offline sem reinício, rede, troca, agenda, economia e releitura passaram. A prova externa A05 `Trava_AbrirInfoDoApp_Fechada` falhou. [Offline com reboot](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50532920925/artifacts/17327713882) voltou a falhar com `stopped=true notLaunched=true`, sem PID nem túnel. Causa não demonstrada, R4 não provada nesse percurso.

## Próxima IA

Revisar independentemente o SHA completo, a validade da confirmação se a agenda se recuperar com diálogo aberto, o tratamento de cache e os limites da reabertura. Registrar gravidade e provas. Para grave/maior confirmado, reproduzir RED, corrigir em separado, repetir suíte e revisão até resolver ou documentar impedimento. Não integrar ou distribuir.
