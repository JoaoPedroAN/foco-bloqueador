# Contexto — frente Android (Foco Bloqueador)

> Registro próprio do construtor Android; o `CONTEXTO-DO-PROJETO.md` da raiz é da frente Windows/orquestração. Ramo: `android`. Plano: `PLANO.md` seção 6, Fase 3.

## Estado atual
- **A00 aprovado** (tag `A00-aprovado`). Projeto Kotlin/Compose em `android/` (módulo `:app`), sabores `dev` (`br.foco.bloqueador.dev`, sessão 1–5 min) e `prod` (`br.foco.bloqueador`, 5 min–12 h). minSdk 29, targetSdk 37 (Android 17), compileSdk 37.2. Resumo dos testes sai com erro se houver falha ou zero testes (`android/ferramentas/resumo-testes.py`). Gradle fixo em 9.9.3. A imagem do emulador tem Chrome.
- **A01 aprovado** (tag `A01-aprovado`). Resumo:  Pacote `br.foco.bloqueador.nucleo`: `Sessao`/`EstadoSessao`/`Limites`/`Relogios` (porte fiel de `Foco.Nucleo`; relógio monotônico = `SystemClock.elapsedRealtime`), `Dominios`/`ItemLista`/`ListaBloqueio`/`ServicoLista`/`ListaPadrao`, `RepositorioSessao`/`RepositorioLista` (JSON, gravação atômica), `Demonstracao` (tela dev). Sem operação de parar na `Sessao` (há teste).
- Os testes JVM leem os MESMOS `especificacao/casos-sessao.json` (26 roteiros) e `casos-lista.json` (29 normalizações, 7 processos, 7 pacotes, 34 edições) do Windows, por propriedade de sistema; a lista padrão vem de `listas/padrao*.json` como recurso, sem cópia.
- Testes: 244 JVM (122 por sabor) + 1 instrumentado = 245 passando, 0 falhando. Execução verde de referência (A01 r1): https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50052580409 (commit `c9c2941`; depois dele só mudaram `.md`, `evidencias/` e registros). Vermelha de propósito do A01: 50051973639 (testes sem código).
- Merge de `origin/master` feito em `d47fd8e` (sem conflitos).
- Receita de prova do job vermelho (A00 r2): adicionar um teste instrumentado com `fail(...)` e conferir o job `emulador` vermelho; não precisa repetir a cada recurso.

- **A02 construído (rodada 1), aguardando revisão.** VPN local de DNS (`FocoVpnService`, `VpnService`): só o IP do DNS virtual (10.77.0.1) entra no túnel; domínio da lista recebe NXDOMAIN na hora, o resto vai ao Cloudflare for Families (1.1.1.3, reserva 1.0.0.3) por socket protegido (`protect`). Núcleo puro em `nucleo/`: `DnsPacote`, `PacoteIp`, `ResolvedorDns`, `RelogioRedeHttp` (mediana do cabeçalho `Date` de 3 sites, ≥2 concordando em 5 min, cache 1 h), `ControleSessao` (grava o estado a cada 1 min e em `gravarAgora`; `sessao.json` ilegível bloqueia no máximo 12 h após a última gravação do arquivo, com log; chama `ressincronizar` quando a hora da internet aparece; recarrega `lista.json` quando muda). Notificação fixa "Sessão até HH:MM"; a VPN desliga sozinha no fim. Extras de adb só no sabor dev: `--ei sessao_min N --es bloquear_extra dominio,...`.
- Testes A02: 304 JVM (152 por sabor, 1 ignorado: a lista dev só roda no sabor dev) + 2 instrumentados, 0 falhando. Execução verde: https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50070478866. Prova no Chrome do emulador (`evidencias/A02/03*.png` e `.txt`): com sessão, `instagram.com` dá `DNS_PROBE_FINISHED_NXDOMAIN`; `example.com` abre; depois do fim `www.instagram.com` abre.
- APK prod não leva `padrao-dev.json` (verificado no CI com `unzip -l`).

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
- `resources.srcDir` (AGP 9) aceita caminho fora do módulo (`../../listas`); `resources.directories` não existe.
- Emulador: o Chrome mostra o aviso "Chrome notifications make things easier" e janelas de ANR ("System UI isn't responding") por cima; `prova-chrome.sh` toca em "No thanks"/"Wait" e liga `hide_error_dialogs`.
- Para o Chrome do emulador não achar cache: abrir o host sem `www` durante a sessão e `www.…?x=1` depois.
- Um run do emulador (50067021510) teve 1 instrumentado vermelho que não se repetiu nos 2 seguintes; o resumo agora imprime a mensagem de cada falha para diagnosticar se voltar.
- `org.json` do Android é só stub nos testes JVM: por isso `testImplementation("org.json:json")`.

## Próximos passos
Revisão do A02; depois A03 só quando o orquestrador mandar.
