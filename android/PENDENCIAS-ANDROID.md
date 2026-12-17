# Pendências — Android

- (A00) Sem wrapper do Gradle versionado; avaliar gerar `gradlew` se o revisor preferir (decisão 1).
- (A00) `createAndroidComposeRule` aparece como depreciado (aviso); migrar para `androidx.compose.ui.test.junit4.v2` quando os testes de interface crescerem (A06).
- (A00) Aviso do Actions: `actions/upload-artifact@v5` roda forçado em Node 24; sem impacto.
- (A01 → A02/A05, revisor) O serviço deve gravar `sessao.gerarEstado()` periodicamente (sugestão: a cada 1 min e em `onDestroy`/`onTaskRemoved`); senão, reiniciar sem internet traz a sessão provisória quase inteira de volta (seguro, mas prende além do escolhido).
- (A01 → A05, revisor) `sessao.json` ilegível: mesma regra da W05 — manter o bloqueio no máximo 12 h depois da última gravação do arquivo, registrar no log, nunca travar para sempre.
- (A01 → A02/A05, revisor) `RelogioRede` real (cabeçalho `Date` de 3 sites, como no Windows) e chamar `ressincronizar` quando a rede aparecer; hoje só existe `RelogioRedeIndisponivel`.
