# Contexto — frente Android (Foco Bloqueador)

> Registro próprio do construtor Android; o `CONTEXTO-DO-PROJETO.md` da raiz é da frente Windows/orquestração. Ramo: `android`. Plano: `PLANO.md` seção 6, Fase 3.

## Estado atual
- **A00 corrigido (rodada 2), aguardando nova revisão.** Projeto Kotlin/Compose em `android/` (módulo `:app`), sabores `dev` (`br.foco.bloqueador.dev`, sessão 1–5 min) e `prod` (`br.foco.bloqueador`, 5 min–12 h). minSdk 29, targetSdk 37 (Android 17), compileSdk 37.2.
- Tela inicial mostra "Foco" (`MainActivity`/`TelaInicial`); `Fundacao` guarda título, pacotes e limites (via `BuildConfig`).
- Testes: 8 JVM (`FundacaoTeste` nos dois sabores) + 1 instrumentado (`AppAbreTeste`, emulador Android 17) = 9 passando, 0 falhando. **Execução verde de referência (rodada 2): https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50048737569** (a da rodada 1, 50041842627, ficou superada).
- Rodada 2: o job vermelho com teste instrumentado falhando de propósito foi provado na execução 50046092124 (`evidencias/A00/rodada2-01-job-vermelho.png`); o verde em `rodada2-02-job-verde.png`. O resumo (`android/ferramentas/resumo-testes.py`) sai com erro se houver falha ou zero testes. Gradle fixo em 9.9.3. A imagem do emulador tem Chrome (`com.android.chrome`).
- Evidências: `evidencias/A00/` (01 falhando = erro de compilação "Unresolved reference 'Fundacao'", run 50037712873; 02 passando; 03 screencap do emulador).

## Comandos (só no Actions, `.github/workflows/android.yml`; nada instalado no notebook)
- JVM: `gradle testDevDebugUnitTest testProdDebugUnitTest` (dentro de `android/`)
- APK dev: `gradle assembleDevDebug`
- Emulador: `gradle connectedDevDebugAndroidTest`; screencap com `adb exec-out screencap -p`
- Baixar evidências: `gh run download <id> -D evidencias/A00/runner`
- PNG de log: `powershell -File android/ferramentas/texto-para-png.ps1 -Texto <arquivo> -Saida <png>`

## Pegadinhas
- O Compose atual exige `compileSdk` ≥ 37.1; com 37.0 o `checkAarMetadata` falha. Sintaxe AGP 9: `compileSdk { version = release(37) { minorApiLevel = 2 } }`.
- `resValue` exige `buildFeatures { resValues = true }` no AGP 9.
- Imagem de emulador do Android 37: usar `api-level: "37.0"` + `target: google_apis` (a 37.1/37.2 só existe como `ps16k`).
- `connected...AndroidTest` desinstala o app no fim; reinstalar (`installDevDebug`) antes do screencap.
- O emulador leva ~7 min no Actions; rodar só quando mudar código Android.

## Próximos passos
Revisão do A00; depois A01 (motor de sessão e lista, lendo `especificacao/casos-*.json`) quando o orquestrador mandar.
