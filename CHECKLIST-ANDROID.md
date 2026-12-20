# Checklist de conclusão do Foco Bloqueador para Android

## Continuação 07–10 — sem integração

- [x] 07 [RED 0a46d0f](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50644179162): 2/4 falharam por aceitar domínio parecido e menção na consulta; tag correta e isolamento por pacote passaram. AVDs não iniciaram. Correção restrita ao diagnóstico da raiz HTTPS do Instagram, sem alterar o app ou as asserções. Conferir `regressao-firefox.png` no candidato e distinguir destino de carregamento.

- [x] Conferência cruzada de execuções anteriores (não são uma única árvore). Cada suíte abaixo registrou 537 JVM aprovados, 1 ignorado e 21/21 instrumentados. Todas vermelhas, inclusive na prova externa A05 suspensa. Não integrar nem publicar versão. A07 e PROD suspensas.
- [ ] 07 `b6562a3` [50580083822](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50580083822): `barra.log` confirma decisão e `03-durante` mostra Foco. `04-retorno` mostra erro mesmo com destino na tag e VPN desligada; `05-repetir` mostra Instagram só após Try Again. O teste genérico de retorno exige texto e ID XML qualificado, não a descrição Compose. Economia e offline também falharam. Não extrapolar para as tentativas sem bloqueio. Regressão preparada, ainda sem RED observado: diagnóstico deve rejeitar domínio parecido ou citado na consulta. Não confundir destino com carregamento. Preservar teste original e repetir em AVD independente.
- [ ] 08 `1f6e2d2` [50576542657](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50576542657): imediato falhou, controle após 30 s recuperou túnel em +19,90 s. Nas duas suítes seguintes, imediato/controle recuperaram em +20,40/+20,04 e +19,22/+12,79 s. Não estabelecer causalidade nem inserir espera no caso original. Comparar eventos e flags antes/depois no mesmo SHA, sem forçar abertura.
- [ ] 09 `02936f2` [50578212326](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50578212326): agenda também falhou. Na repetição em ef825ec, Samsung recusou três APKs por multiArch nas APIs 35/37; sem prova funcional. Edge: dois APKs sem split, terceiro instalado nas duas imagens. API 35 chegou a MicrosoftFirstRunActivity, dump UI expirou em 30 s; API 37 ficou no logotipo. Obter distribuição completa verificada e AVD de ABI compatível. Não alterar assinaturas nem prazos.
- [x] 10 [RED 3340667](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50579378761) 2 falhas em 4; [ef825ec](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50579916110) 4/4. `evidencias-brave-corpo` confirmou página externa antes/durante, tela Foco e Instagram após expiração. Controle local passou; teste original por título continua vermelho. Parecer independente pendente. 08–10 derivam de ba9cb09, sem a instrumentação posterior b6562a3.

- [ ] 07 Reteste: 50576436167, 50576542657 e 50578212326 sem tela Foco. Try Again carregou Instagram após o prazo em 50576436167. Instrumentar apenas DEV com contagens e marcadores sem endereços, para separar falha de caminho e de formato.

- [x] 07 41bea94 (50574160793): 537 passaram, 1 ignorado, 21/21 instrumentados. Firefox 162: bloqueio confirmado, DNS do sistema livre no fim, porém aba com Address Not Found e teste XML vermelho. Tentar recarga explícita depois da falha sem apagá-la.

- [x] 07 RED c579045 (50573705470): 268 aprovados, falha única ao bloquear domínio com instrução. Remover apenas o sufixo medido em inglês; demais idiomas não comprovados. Manter a prova genérica de retorno e separar o resultado por tag.

- [x] 07 57498cd (50572521520): teste de tag passou, tela Foco ausente. A descrição medida traz domínio seguido de `. Search or enter address`. Segunda regressão com busca e domínio livre na consulta; preservar parser geral.

- [x] 07 e047932 (50571202586) JVM 535 aprovados, 1 ignorado. AVD Firefox confirmou `org.mozilla.firefox:id/composable_toolbar` → 0/0/0/0/1 → `ADDRESSBAR_URL_BOX`. Restringir busca ao caminho medido e ler apenas a descrição final. Verificar no AVD.

- [x] 07 RED edea733 (50570750132): 267 passaram, 1 falhou na tag correta. PROD/AVDs não iniciaram. Ver visita-Dev.png/xml. Confirmar ancestral nativo antes de ligar o leitor; reconhecimento isolado não prova funcionamento.

- [x] 07 Base 962d8cb (50568120908) JVM 533/534, 1 ignorado, instrumentados 21/21. Falhas A05, offline, quatro APKs, rede e reabrir (sem prova.log). Firefox: tag não qualificada via descrição. RED: contrato separado dos IDs XML, inicialmente sem suporte.

- [ ] 07 Firefox: base e80e72a, suíte sem mudanças salvo filtro. Ideal: Example Domain livre antes e durante, tela Foco só ao abrir Instagram na sessão, retorno após o fim. Só barra identificada, nunca varredura de conteúdo. Manter asserções originais e capturar provas adicionais.
- [ ] 08 Offline: observar recuperação e prazo no boot real, sem ampliar persistência ou contornar decisões do sistema.
- [ ] 09 Samsung e Edge: buscar ambiente e pacotes completos compatíveis, verificar assinatura e registrar limites.
- [ ] 10 Brave: isolar título externo do funcionamento real. Manter controle e falhas. Revisão independente pendente em cada ramo. A05, PROD e A07 suspensas. Somente Actions, sem dispositivos pessoais.

## Etapa 06 — manutenção e confiabilidade das evidências

- [x] `android-manutencao-06` sobre c64eb25, apenas documentação após [base integral 9d37876](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50548975698). 533 JVM passaram, 1 ignorado, 21/21 instrumentados. A05, offline e quatro APKs vermelhos. Sem alterar o app ou as suspensões.
- [x] Ideal: se nenhum teste executou, a ferramenta deve reprovar a coleta. Exemplo: 1 aprovado + 1 ignorado retorna 0 e informa ambos; 2 ignorados retornam 1. Falha e erro continuam reprovando. Testar CLI, arquivo e stdout no Actions e capturar relatório.
- [x] [RED 9e89d0a](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50551732897): 2 controles passaram, todos ignorados retornou 0 indevidamente (1 falha). JVM 533 aprovados, 1 ignorado, AVDs não iniciaram. `evidencias-unitarios/regressao-resumo.png`. Corrigir somente a condição sobre o total executado.
- [x] [5c2734f](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50552188514): 3/3 controles, mesmas contagens e seis jobs vermelhos da base. [Entrega P2](revisoes/android/etapa-06-5c2734f.md).
- [ ] Parecer independente no SHA testado e novas rodadas para graves/maiores autorizados.

## Complemento 05 — APKs antes de 06

- [x] 2471548 (50547817165): Samsung 31/30/28 rejeitados por ABI, Edge 159/157 sem split e 144 instalado mas parado na abertura. Firefox expõe `ADDRESSBAR_URL_BOX` sem prefixo, via descrição. Não ampliar leitura. Brave abriu example.com sem o título exigido; acrescentar controle local sem suprimir a falha externa. Fixar SHA das alternativas observadas.

- [x] 3161d08 (50546506090): Edge 159 sem split, Samsung 31 ABI incompatível. Firefox 162.0.1: Example Domain antes/durante, erro de DNS em vez da tela Foco e barra não confirmada após expirar. Brave 1.101.67: diálogo de padrão impede navegação. Tentar versões alternativas assinadas, cancelar diálogo, capturar retorno antes da asserção. Sem alterar os critérios.

- [x] 50545216008: quatro downloads verificados por apksigner, nenhuma instalação. Saída real `V2 Signer:` / `V3.0 Signer:`; diferenciar Source Stamp da loja, fixar os quatro arquivos por SHA-256. Base 50543452548: 21/21 instrumentados, offline passou, única falha externa `Trava_AbrirInfoDoApp_Fechada` (suspensa).

- [x] Base 874c101 (50543452548) e primeira matriz fa7772e (50543710632): JVM 533 passaram e 1 ignorado em ambas. APKPure 403 em APK e XAPK para Edge/Samsung; tentar arquivos ARM64 identificados no catálogo Aptoide com os mesmos certificados exigidos. Mozilla: apksigner terminou com sucesso mas sem correspondência no parser; registrar saída de diagnóstico, exigir digest do arquivo oficial e certificado.

- [x] Base `9170ea0`, branches isoladas autorizadas para push. Somente runners Actions descartáveis, sem contas, sem publicar navegadores. Manter suspensões e sem merge.
- [x] Tentativas em quatro AVDs e [resultado por navegador](revisoes/android/complemento-05-9d37876.md). Compatibilidade completa pendente.

## Execução 05 — compatibilidade com navegadores (A04)

- [x] `android-navegadores-05` sobre `c6d2e24`, só filtro da CI e checklist. A05, PROD e A07 suspensas. Sem merge. Testes só em Actions.
- [x] [Base integral 756eebd](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50536098684): JVM 527 aprovados e 1 ignorado, instrumentados 21/21; A05 e offline falharam, painel não iniciou por plugin Compose 2.4.21 não resolvido.
- [x] Ideal: em sessão, destino permitido com domínio da lista só na consulta permanece livre. Ao redirecionar para domínio da lista, mostrar bloqueio. Se o navegador voltar a um endereço livre e redirecionar de novo em menos de 750 ms, reconhecer nova visita, sem repetir em rajada na mesma página. Não decidir por barra ausente nem após o fim. Provar separadamente por navegador, sem extrapolar para modo privado ou DNS próprio.
- [x] [RED caa98ba](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50536432357): DEV 266 aprovados, 1 falha, 0 ignorados. Retorno após host livre indevidamente suprimido nos cinco identificadores. Controles de barra ausente, rajada e fim passaram. PROD e AVD não rodaram. Base JVM 527 aprovados, 0 falhas e 1 ignorado.
- [x] [2b259b4](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50536931620) só DecisorDeUrl.kt sobre 155f9be. JVM 533 aprovados, 1 ignorado, 0 falhas. Novos 3/3 em cada variante. AVD só com Chrome 145.0.7632.218; prova 302 parou na tela inicial “Stay signed out”, antes de navegar. Não é prova de bloqueio.
- [x] [104bddf](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50538411622): Chrome sem conta, origem livre, barra não identificada após rolar, 302 bloqueado e depois liberado. Settings não visível; só acionou opção privada, sem prova de navegação privada.
- [x] [Final 4367583](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50539725084): 533 JVM aprovados, 0 falhas, 1 ignorado; 21/21 instrumentados. 302 e bloqueio após selecionar guia privada, DNS seguro com provedor atual. Offline passou, sem encerrar intermitência. CI vermelha só por A05. [Evidências e limites](revisoes/android/etapa-05-4367583.md).
- [ ] Revisão independente, rodadas de graves/maiores e compatibilidade restante abaixo. Sem integração. Etapa 6 não iniciada.

## Execução 04 — painel e consentimento (A06)

- [x] `android-painel-04` sobre `6a11e85`, apenas filtro e checklist. A05, PROD e A07 suspensas; sem merge. Testes só em Actions.
- [x] [Base integral b06be47](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50529404080): 521 JVM aprovados, 0 falhas e 1 ignorado. Instrumentados 21/21. Informações A05 e offline falharam; demais cenários passaram.
- [x] Ideal: às 23:58, cinco minutos terminam às 00:03. Acrescentar janelas contíguas até 00:15 entre revisão e aceite deve invalidar o aceite anterior. Agenda ilegível não autoriza início confirmado. Sem prova direta, configurações restritas ficam por verificar mesmo com Acessibilidade ativa. Mostrar avisos reais de administrador e bateria. Em DEV, reabrir manualmente após término do processo com prazo preservado, conferir edição com teclado, remoção só após expirar e DNS livre.
- [x] [RED 1843e2e](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50529774771): agenda ilegível aceitou confirmação parcial. 263 passaram, 1 falhou, 0 ignorados em DEV; PROD e AVD não executados. Virada, novo aceite e remoção após expiração passaram. Base JVM 521 passaram e 1 ignorado.
- [x] [RED AVD a8f53b1](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50529679971): permissão restrita marcada concluída sem prova; reabertura passou. [Correção b49a981](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50530860121): 527 JVM aprovados, 0 falhas e 1 ignorado. Reabertura e prazo passaram. Avisos parou de rolar antes do texto da bateria (avisos-1.xml); painel e rede sem prova.log. Repetir sem remover asserções, exigir também orientação restrita.
- [x] [Final 7f22e3d](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50532920925): 527 JVM aprovados, 0 falhas, 1 ignorado. Instrumentados 21/21. Avisos, prazo e reabertura passaram. CI vermelha: A05 e reboot offline. [Evidências e limites](revisoes/android/etapa-04-7f22e3d.md).
- [ ] Revisão independente, rodadas de graves/maiores. Não integrar. Etapa 5 não iniciada.

## Execução 03 — agenda (base ee288e9)

- [x] Branch `android-agenda-03` isolada; só filtro da CI e checklist. Preservar A05, PROD e A07 suspensas, sem merge, somente Actions.
- [x] [Base integral 31d6203](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50511464979) JVM 513 passaram, 0 falharam, 1 ignorado. Instrumentados 21/21. Agenda (900,162 s), painel, troca, rede passaram. A05 Informações e reboot offline (pacote parado, sem PID) falharam.
- [x] Caso ideal: agenda de domingo 23:58 a segunda 00:05. Se a leitura falhar às 23:59, não apagar horários, cancelar verificações nem pedir VPN com dados incertos. Recuperar a leitura no mesmo processo; se a nova tentativa chegar às 00:05, ficar ocioso mesmo com hora local atrasada e rede correta. Após duas repetições, a terceira falha encerra a tentativa. Redução pendente e sessão manual não devem alterar o fim uma da outra. No AVD, provar separadamente a janela real de cinco minutos após Home e reboot, DNS, alvo livre e ciclo ocioso; comparar com economia de bateria.
- [x] [RED 7c34735](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50511940957) JVM DEV 259 passaram, 2 falharam, 0 ignorados. Controle não relê arquivo recuperado e permite sobrescrever JSON inválido. Virada com redução e repetição na expiração passaram, compartilhados 31/31. PNG e XML `agenda-Dev`. PROD e AVD não executados. Base JVM 513 passaram, 0 falharam, 1 ignorado.
- [x] `c6f2766` acrescenta economia e releitura em AVDs separados, com arquivo DEV de teste antes do reboot. `a6597ad` altera somente ControleSessao, AgendaAndroid e CicloVpn. [Tentativa 1](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50512574489/attempts/1): plugin Compose 2.4.21 não resolvido, zero testes, não é RED funcional.
- [x] [Tentativa 2](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50512574489/attempts/2): JVM 521 passaram, 0 falharam e 1 ignorado; 4/4 novos e 31/31 compartilhados em cada variante. Economia falhou antes da janela: `energia.txt` indica OFF, full=false e bateria a 100%. Roteiro também não reconhecia o formato do Android 17.
- [x] [Suíte 64bdb5e](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50515161217): JVM 521 passaram, 0 falharam, 1 ignorado; instrumentados 21/21. Agenda, economia plena, releitura, rede, painel e troca passaram. A05 e reboot offline falharam, CI vermelha. [Capturas, logs e entrega para revisão](revisoes/android/etapa-03-64bdb5e.md).
- [ ] Revisão independente e rodadas de graves/maiores. Não integrar. Etapa 4 (painel) não iniciada.

## Execução 02 — VPN e internet (base f6f23bf)

- [x] `android-vpn-02` deriva da etapa 1 sem integrar à principal. Só Actions, sem instalações reais, sem alteração de A05, PROD ou A07.
- [x] [Suíte de base dcdaa18](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50487587861): JVM 503 passaram, zero falhas, um ignorado. Instrumentados 21/21. Rede, offline, agenda e painel passaram. CI vermelha em Informações do Foco (A05).
- [x] Exemplo ideal: em sessão DEV consentida de dois minutos, permitir example.com e filtrar instagram.com em LTE e Wi-Fi. EOF e IOException consecutivos não mudam o fim. Descartar leitura que termina após fechamento. Se o sistema retirar consentimento, fechar mesmo sem callback ou com reconexão pendente. Não disputar outra VPN. Recusar a troca mantém a VPN anterior; aceitar no diálogo oficial permite a troca. Expirada a sessão, ambos os nomes resolvem e não há reabertura tardia. Qualquer falha reprova a respectiva prova.
- [x] [RED 5512a27](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50487855699): DEV 255 passaram, duas falhas, zero ignorados. `ConsentimentoVpnTeste`: sem callback não pediu fechamento e entregou pacote de 48 bytes após fechar. Três controles verdes, incluindo quatro falhas alternadas e expiração. `evidencias-unitarios/vpn-Dev.png` e XML. PROD e AVDs não executados nesse RED.
- [x] [RED repetido 1d8056b](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50488271987): mesmas duas falhas antes dos AVDs. Incluído cenário `troca`, com uma VPN apenas no alvo debug, sem rotas, DNS ou leitura de tráfego.
- [x] [Candidato 770fa88](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50489929459): apenas CicloVpn.kt e EstadoReconexaoVpn.kt alterados após o RED. JVM 513 aprovados, 0 falhas, 1 ignorado. Troca: recusa e autorização observadas, mas o atalho DEV não produziu log nem túnel. Reboot offline: estado do pacote passou de `stopped=false notLaunched=false` a `stopped=true notLaunched=true`, sem PID após o boot. Não forçar abertura. Causa da mudança ainda não comprovada.
- [x] [Suíte beb42d6](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50491349650/attempts/1): 513 JVM aprovados, 0 falhas, 1 ignorado. Novos 5/5 em cada variante. 21/21 instrumentados. Troca com SINGLE_TOP, recusa, aceite, DNS seletivo, liberação e três amostras em 15 s passaram. Rede, painel e agenda passaram. A05 e reboot offline falharam. CI vermelha.
- [x] [Provas e entrega à revisão](revisoes/android/etapa-02-beb42d6.md). Repetição isolada do reboot no mesmo SHA também falhou, com pacote marcado parado e sem processo. Não confundir ausência de túnel com liberação demonstrada.
- [ ] Isolar o motivo da mudança de estado no boot sem forçar reativação. Revisão independente e rodadas para graves/maiores. Não integrar. Próxima frente após reporte: 3 — agenda.

## Execução 01 — estabilidade e liberação (base 455aadb)

**Regra atual:** pushes de trabalho anonimizados autorizados nas branches de desenvolvimento, sem force push. Mudanças grandes em branch própria. Não atualizar a principal sem nova autorização após validação e revisão. Somente Actions descartável. A05, PROD e A07 continuam suspensas.

- [x] Criar `android-estabilidade-01` com código e suíte idênticos aos de 6b2b5c2. Apenas incluir a branch no filtro da CI para obter a linha de base.
- [x] [Suíte inicial 315c80a](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50479408668): JVM 491 passaram, 0 falhas, 1 ignorado. DEV 21/21 instrumentados. Rede, painel e agenda passaram. Offline sem sinais de boot e túnel; A05 falhou em Informações. Resultado global vermelho antes da correção.
- [x] Cenário ideal R4: às 10:00 confirmar quatro minutos sem internet. Voltar à rede às 10:02: o fim continua 10:04. Se às 10:04 a expiração for constatada pelo contador ou pela rede, nem relógio local atrasado, perda de internet ou nova leitura do arquivo podem devolver minutos. Sem agenda ativa, DNS e alvo livres; falha se surgir novo bloqueio ou se o prazo for estendido. Não inferir desligamento de túnel que nunca voltou. Separar telemetria de boot do cálculo de prazo.
- [x] Capturas reais do Gradle vermelho e verde, painel de confirmação, contagem e alvo livre. [Índice de evidências e limites](revisoes/android/etapa-01-c1cdc49.md). Artefatos no Actions, fora do Git.
- [x] [RED 6effd2a](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50479693704): 247 passaram, três falhas DEV no arquivo real (expiração ao carregar, expiração no tick e devolução de dois minutos). Captura `evidencias-unitarios/liberacao-Dev.png`. PROD e AVDs não executados nesse vermelho.
- [x] [RED adbe0fc](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50480226479): 247 passaram, 5 falharam, nenhum ignorado (DEV). As duas regressões adicionais reproduziram reativação pelo arquivo após guarda anterior ao tick e falha transitória de disco. O controle de reconexão no limite passou. `evidencias-unitarios/liberacao-Dev.png` e XML confirmam os seis casos.
- [x] [Suíte pós-correção c1cdc49](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50481775529/attempts/1): 503 JVM passaram, 0 falhas, 1 ignorado. 21/21 instrumentados. Painel, rede, agenda e reboot offline passaram. Repetição isolada offline também passou. A05 falhou em Informações, CI vermelha. Apenas ControleSessao.kt mudou desde o segundo RED.
- [x] [Entrega à próxima IA](revisoes/android/etapa-01-c1cdc49.md) com SHA, runs, riscos e instruções para a revisão.
- [ ] Obter prova da causa do boot intermitente; capturar estado do pacote em execução falha, sem forçar reativação. Validar relógio inicial incorreto após reboot, ausência de rede e morte do processo no limite em AVD.
- [ ] Parecer independente e rodadas de correção de graves/maiores. Não integrar à principal.
- [x] Etapa 1 reportada. Continuação: 2 VPN, 3 agenda, 4 painel, 5 navegadores, 6 manutenção.

Atualizado em 19/12/2026 · [Resumo para a próxima IA](RESUMO-IA-ANDROID.md) · [Plano](PLANO.md) · [Parecer e resposta](revisoes/android/retorno-4339421.md)

**Estado de entrega — DEV em validação. A05 suspensa pelo §9.1(c). PROD e instalação A07 bloqueadas.** Uma caixa marcada registra uma observação na versão indicada. A aprovação independente é registrada separadamente.

## 1. Antes de editar

- [x] Conferência inicial: clone público independente, `android` limpa em aa33611, igual ao remoto. Cinco runs anteriores consultados. Apenas documentação desde 4339421. Repetir a conferência a cada entrega.
- [x] Consultados [PLANO.md](PLANO.md) §§ 3.2, 4, 6 (Android) e 9.1, [critérios prévios](android/VALIDACAO-POS-PARECER.md), [pendências](PENDENCIAS.md), pareceres e [workflow](.github/workflows/android.yml).
- [x] Trabalho isolado; nenhum arquivo local privado incorporado. Plano, Windows e dispositivos pessoais fora do escopo.
- [x] Execução separada de aprovação independente. Builds, testes, ADB e emuladores Android somente no GitHub Actions descartável. Pareceres novos continuam pendentes (§4).

## 2. Base comprovada na implementação 4339421

[Run 50434714770](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50434714770) — resultado global **failure**. O commit b54a775 acrescentou apenas documentação. Preservar estas regressões nas próximas execuções.

- [x] JVM com 487 aprovados, zero falhas e um ignorado. Instrumentados DEV com 21/21.
- [x] A02 recuperou EOF e IOException injetados no leitor DNS, com filtragem seletiva e término preservado.
- [x] A03 apresentou o primeiro quadro em 273 ms a frio e 214 ms aquecido, dentro de 1.000 ms. A04 foi demonstrada no Chrome.
- [x] A06 demonstrou recusa da VPN, confirmação com sobreposição e edição por toque com teclado. Início offline por atalho DEV, retorno LTE, Wi-Fi, ressincronização e liberação passaram sem reboot.
- [x] A08 recebeu os dois alarmes reais após reiniciar antes da janela. O alvo foi bloqueado e depois abriu normalmente. Worker inicial com resultado OCIOSA.
- [x] No roteiro A05 com rede, houve reboot, reaplicação, liberação de internet e telas, desativação do administrador e desinstalação. A etapa de Informações falhou e continua reprovando o roteiro.

## 3. Ordem de execução e critérios de saída

### P0 · A01/A02/A06 — reboot durante sessão offline

- [x] Reproduzidos em b89f361 e 6b2b5c2 os sintomas de [7e778ed](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433372838) e [4339421](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50434714770): sem túnel em 45 s e sem sinal da agenda em 100 s.
- [x] [Roteiro](android/ferramentas/cenario-avd.py) separa sistema, primeiro desbloqueio observado, sinais de agenda e sessão, fim persistido e túnel. [Registro do executor](revisoes/android/execucao-6b2b5c2.md) explica o alcance dos sinais.
- [x] A prova continuou até reconexão e expiração, preservando a reprovação por evento ausente.
- [ ] Isolar a causa da entrega intermitente de boot. Não confundir com o defeito de prazo corrigido em bbeab69.
- [ ] Criar regressão antes de corrigir a causa confirmada. Provar restauração dentro da sessão consentida, respeito à revogação, duração preservada, resolução seletiva e hora ressincronizada.
- [ ] Provar R4 também quando o prazo vencer durante a recuperação. Túnel encerrado, rede e app-alvo livres, nenhuma reativação tardia. Registrar tempos, captura e logs em novo run.

### P0 · A05 — decisão de escopo e revisão de segurança

- [x] 4339421, artefato `evidencias-emulador` do run 50434714770: `a05-info-falha.xml` mostra Informações de Foco Dev, portanto falhou o critério de página. O pai clicável de “Force stop” estava desabilitado, o de “Uninstall” habilitado. Nenhuma ação concluída é demonstrada por esses nós. `a05-falha-ui.xml` mostra a lista de administradores, não uma confirmação. Manter a reprovação externa e a suspensão.
- [ ] Verificar que configurações legítimas, outros apps e recuperação normal continuam disponíveis. Rever a divergência do §3.2 sobre bloqueio de conexões sem VPN e o impacto em R4.
- [ ] Obter parecer independente sobre a compatibilidade do requisito com o controle legítimo do aparelho. Não ampliar persistência, impedir remoção ou revogação de permissões, nem aumentar controle administrativo. Se houver conflito, manter a suspensão e registrar a decisão de escopo necessária.
- [ ] Exigir critérios aprovados e prova externa completa antes de reconsiderar A05. Não remover asserções para deixar a CI verde. Não criar tag de aprovação enquanto bloqueada.

### P1 · A08 — agenda e WorkManager

- [x] 6b2b5c2: segundo ciclo real OCIOSA após 900,167 s, sem falha nessa execução. Não comprova recuperação sob restrição de bateria.
- [x] 64bdb5e: limite e expiração entre tentativas em JVM. Em AVD, duas repetições reais após falha de leitura, restauração após o fim e Worker ocioso sem reabertura observada. Economia plena em prova separada.
- [x] 64bdb5e: 31/31 em cada variante, alarme real após Home e reboot, DNS, bloqueio e liberação. Fuso, virada, hora de rede, redução e previsão manual na JVM.
- [ ] Em AVD, distinguir três falhas consecutivas de recuperação na terceira tentativa e testar recuperação dentro da janela com economia ativa.

### P1 · A06 — consentimento e painel

- [x] 6b2b5c2: início offline pela interface, sem atalho de sessão. Avisos, fim confirmado persistido, contagem após Home, ressincronização e liberação. Permissões pré-configuradas no AVD.
- [x] 7f22e3d: force-stop, ausência de PID, reabertura explícita em novo processo com contagem e prazo preservados. Acessibilidade pendente, sem prova de bloqueio contínuo.
- [x] Recusa e substituição consentida de outra VPN de teste em AVD via diálogos reais em beb42d6. Não extrapolar para VPN comercial.
- [x] 7f22e3d: avisos de bateria e administrador e estado restrito não inferido. Sem aceite com agenda ilegível.
- [x] 7f22e3d: virada, união contígua, novo aceite, persistência da remoção após expirar na JVM. Toque com teclado, recusa e reconfirmação no AVD.
- [ ] Complementar prova de remoção por toque e releitura após expiração, sem confundir com teste JVM.

### P2 · Compatibilidade e manutenção

- [x] A04 — Chrome 145 no AVD: acesso direto sem VPN, 302 com VPN, rolagem, liberação, opção privada e tela de DNS seguro. Retorno rápido provado na JVM.
- [ ] A04 — Samsung sem ABI adequada, Edge não saiu da abertura, Firefox sem tela Foco, Brave com controle local aprovado mas título externo ausente. Pendentes DNS personalizado, modo privado independente e barra recolhida.
- [x] Cobertura comportamental de falhas repetidas, revogação durante leitura e redução na virada conferida em DEV/PROD. Originais avulsos não localizados para comparação literal; nada importado.
- [x] Comparação de recuperacao.py e cenario-avd.py registrada na entrega 06. Sem consolidação: prazos e isolamento distintos.
- [x] Wrapper avaliado e adiado; JSON atômico por arquivo documentado (divergência A01). Contexto, decisões e pendências atualizados.

## 4. Revisões independentes que já podem começar

Cada linha pede um parecer com SHA, evidências, achados por severidade, critérios não exercitados e decisão por etapa. Usar o mesmo SHA para comparar pareceres. Reavaliar mudanças posteriores antes da liberação.

- [ ] **A01/A02** — conferir ciclo do leitor, geração antiga, concorrência, revogação, fim preservado e DNS livre. Delimitar o impacto do reboot offline.
- [ ] **A06** — conferir união de horários, persistência, recusa, checklist, testes físicos de toque e separação DEV/PROD.
- [ ] **A08** — confrontar os casos de agenda, alarmes reais e logs do Worker. Distinguir o ciclo ocioso da recuperação periódica.
- [ ] **A05/R4** — avaliar as falhas externas, os limites administrativos e a liberação em cada cenário. Registrar o que mantém a suspensão.
- [ ] **Integração final** — revisar novamente os bloqueadores após correções e executar a suíte completa no mesmo SHA candidato.

## 5. Condições para liberar uma versão

- [ ] CI integral verde, com testes JVM, instrumentados e doze cenários do workflow (incluindo navegadores). Conferir contagens, ignorados, capturas e logs. Não usar apenas o resumo instrumentado.
- [ ] A05 resolvida conforme decisão autorizada, R4 comprovada nos cenários de erro, pendências críticas encerradas e revisão independente favorável.
- [ ] Somente após desbloqueio, integrar e validar PROD sem atalhos DEV. Identificar APK de distribuição, assinatura e SHA-256. Não publicar chaves ou usar APK Debug para distribuição.
- [ ] Atualizar [roteiro do celular](android/ROTEIRO-TESTE-CELULAR.md) e procedimento de recuperação. A07 exige autorização específica e supervisão do usuário. Não instalar nesta etapa.

## 6. Registro para cada entrega

| Item | SHA | Run vermelho | Run após correção | Evidência | Parecer e pendência |
|---|---|---|---|---|---|
| Observação offline | b89f361 | [50472851491](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50472851491) | — | Falhas acumuladas até R4 | Boot intermitente |
| Prazo restaurado | 1751fb3 → bbeab69 | [50472979100](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50472979100) | [50473351219](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50473351219) | Duas regressões corrigidas, offline passou nesse run | A05 vermelha; revisar relógio inicial incorreto |
| Painel e Worker | 6b2b5c2 | [50473587268](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50473587268) | — | [Painel e agenda passaram](revisoes/android/execucao-6b2b5c2.md) | Offline e A05 vermelhos; revisão independente pendente |

Usar commits anonimizados por escopo, somente em `android` quando autorizado, sem force push. Conferir os arquivos preparados antes de publicar. Não incluir dados pessoais, segredos, APKs, capturas ou logs brutos na documentação pública.
