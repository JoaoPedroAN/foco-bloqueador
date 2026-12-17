# Pendências — Android

- (A00) Sem wrapper do Gradle versionado; avaliar gerar `gradlew` se o revisor preferir (decisão 1).
- (A00) `createAndroidComposeRule` aparece como depreciado (aviso); migrar para `androidx.compose.ui.test.junit4.v2` quando os testes de interface crescerem (A06).
- (A00) Aviso do Actions: `actions/upload-artifact@v5` roda forçado em Node 24; sem impacto.
- ✅ FEITO NO A02 (A01 → A02/A05, revisor) O serviço deve gravar `sessao.gerarEstado()` periodicamente (sugestão: a cada 1 min e em `onDestroy`/`onTaskRemoved`); senão, reiniciar sem internet traz a sessão provisória quase inteira de volta (seguro, mas prende além do escolhido).
- ✅ FEITO NO A02 na parte de arquivo; falta no A05 só o que é do aparelho (A01 → A05, revisor) `sessao.json` ilegível: mesma regra da W05 — manter o bloqueio no máximo 12 h depois da última gravação do arquivo, registrar no log, nunca travar para sempre.
- ✅ FEITO NO A02 (A01 → A02/A05, revisor) `RelogioRede` real (cabeçalho `Date` de 3 sites, como no Windows) e chamar `ressincronizar` quando a rede aparecer; hoje só existe `RelogioRedeIndisponivel`.
- (A02 → A05) `onRevoke`: hoje só grava o estado; bloquear a tela de VPN das Configurações e religar a VPN sozinho é do A05. Receptor de boot (religar a sessão após reiniciar) também.
- (A02 → A03/A04) Navegadores com "DNS seguro/privado" ou DoH ignoram o DNS da VPN: o A03/A04 (bloqueio por app e por Acessibilidade) cobre esse buraco.
- (A02) Respostas AAAA/HTTPS de domínio livre passam inalteradas; consultas por TCP (raras) e pacotes IPv6 não são tratados (o túnel só tem IPv4).
- (A02) Um run do emulador (50067021510) teve 1 instrumentado vermelho não reproduzido; se voltar, ler a mensagem agora impressa no resumo.
- (A02 → A03, revisor) P1: nos testes instrumentados, esperar o comando de shell terminar (`ParcelFileDescriptor.AutoCloseInputStream(ua.executeShellCommand(cmd)).use { it.readBytes() }`) em vez de `executeShellCommand(...).close()`. Provável causa da falha intermitente do run 50067021510 (o teste caiu em < 14 s, antes de qualquer espera). Vale também para ativar a Acessibilidade no A03.
- (A02 → A05, revisor) P2: testar no emulador com `private_dns_mode=hostname` (`dns.google`) ligado ANTES da sessão; se `instagram.com` resolver, levar "desligar DNS particular" ao passo a passo do A06.
- (A02 → A06, revisor) P3: pedido de iniciar com o serviço já rodando deve ser respondido na hora ("ja_ativa"), fora do executor preso no laço da sessão; nunca gravar sessão nova depois do fim sem religar a VPN.
- (A02 → A03, revisor) P4: o próximo print de notificação precisa mostrar a notificação na imagem (o `03b-notificacao.png` do A02 mostra a cortina vazia; a prova veio do `dumpsys`).
