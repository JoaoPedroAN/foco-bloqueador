# Pendências — Android

- (A00) Sem wrapper do Gradle versionado; avaliar gerar `gradlew` se o revisor preferir (decisão 1).
- (A00) `createAndroidComposeRule` aparece como depreciado (aviso); migrar para `androidx.compose.ui.test.junit4.v2` quando os testes de interface crescerem (A06).
- (A00) Aviso do Actions: `actions/upload-artifact@v5` roda forçado em Node 24; sem impacto.
