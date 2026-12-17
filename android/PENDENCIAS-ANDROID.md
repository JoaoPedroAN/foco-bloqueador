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
