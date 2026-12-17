# Contexto do projeto — Foco Bloqueador

> Leia antes de qualquer tarefa. O plano completo está em `PLANO.md` (fonte de verdade).
> Última atualização: 16/12/2026 (sessão de planejamento, Opus 5.5).

## O que é
Bloqueador de distrações para o responsável: app Windows 11 (notebook) + app Android. Durante uma sessão de estudo de duração escolhida por ele, bloqueia Instagram, YouTube, pornografia e redes sociais. Sem botão de parar; fora da sessão, nada bloqueado.

## Decisões
| Data | Decisão | Motivo |
|---|---|---|
| 16/12/2026 | Windows: C#/.NET 10 — núcleo puro + serviço SYSTEM + app WPF, conversando por named pipe. | Nativo para serviço/ACL/firewall; testável. |
| 16/12/2026 | Sites no Windows em camadas: hosts (MVP) → políticas de navegador → filtro DNS local com Cloudflare for Families (1.1.1.3) + firewall. | Cada camada sozinha tem furos. |
| 16/12/2026 | Android: Kotlin/Compose, APK fora da Play; VpnService de DNS + AccessibilityService + Device Admin. Device Owner só como "modo forte" opcional. | Sem root e sem apagar o celular. |
| 16/12/2026 | Pornografia: categoria via Cloudflare for Families + lista StevenBlack/hosts (extensão porn, MIT) no filtro DNS, não no hosts. | Lista grande deixa o DNS do Windows lento. |
| 16/12/2026 | **Testes de sistema rodam só no GitHub Actions** (repositório privado, runner Windows descartável). Decisão do usuário. | Windows 11 Home não tem Sandbox; nada pode ficar bloqueado no notebook. |
| 16/12/2026 | Build dev separado (nomes, pastas, máx. 5 min, `destravar-dev`). | Desenvolver sem risco de se trancar. |
| 16/12/2026 | Fluxo: Sonnet 5.5 constrói (teste primeiro + 3 prints + commit), Opus 5.5 revisa em sessão separada, máx. 3 rodadas, depois vai ao usuário. | Decisão do usuário. |
| 16/12/2026 | Sessão de 5 min a 12 h (Q1). | Resposta do usuário. |
| 16/12/2026 | YouTube bloqueado por inteiro; aulas estão no Google Drive, que nunca é bloqueado (Q2). | Resposta do usuário. |
| 16/12/2026 | Telegram **na** lista padrão (site, app Android e Telegram Desktop); LinkedIn e WhatsApp fora (Q3, revista pelo usuário). | Resposta do usuário. |
| 16/12/2026 | Durante a sessão pode **adicionar** itens à lista; remover continua travado (Q4, R3 ajustada). | Resposta do usuário. |
| 16/12/2026 | Celular: Samsung One UI 9, Android 17 (Q6); emulador e targetSdk no Android 17. | Resposta do usuário. |
| 16/12/2026 | Windows: sem exigir conta padrão por enquanto (Q5); o usuário pode decidir depois. | Resposta do usuário. |
| 16/12/2026 | Android em **modo normal**, sem Device Owner (Q7); reavaliar se o modo de segurança virar rota de fuga. | Resposta do usuário. |

| 16/12/2026 | P2–P4 confirmadas (fim em horário fixo, relógio adiantado não encerra, aviso antes de iniciar). | Resposta do usuário. |
| 16/12/2026 | **Modo autônomo** (PLANO 9.1): ninguém pergunta ao usuário; modelo decide tudo, inclusive após a 3ª rodada; decisões em `DECISOES-AUTONOMAS.md`, pendências em `PENDENCIAS.md`; para só em W11/A07 (aparelhos reais). | Usuário vai deixar rodando à noite. |
| 16/12/2026 | Android: build, testes e emulador no GitHub Actions (Linux); nada instalado no notebook. | Rodar à noite sem aceitar licenças nem pedir administrador. |

| 16/12/2026 | **Horários agendados** (R6) pedidos pelo usuário: recursos W12 (Windows) e A08 (Android). Regras H1–H6 decididas pelo Opus: apertar vale na hora; afrouxar é recusado na janela ativa e só vale 24 h depois; sessão e agenda se somam. | Bloquear antes de dormir sem depender de lembrar de iniciar sessão. |

Todas as perguntas e padrões (Q1–Q7, P1–P4) estão decididos. H1–H6 confirmadas pelo usuário (espera de 24 h para afrouxar).

## Estado atual
- Só o plano existe. Nenhum código, nenhum teste.
- Próximo recurso: **F00** (fundação + GitHub Actions). Pré-requisitos conferidos em 16/12/2026: .NET SDK 10.0.405 e GitHub CLI 2.106.1 instalados, login feito no GitHub. Falta criar o repositório privado (F00 faz).

## Comandos de teste (a preencher em F00/A00)
- Unitários Windows (notebook ou Actions): `dotnet test windows/Foco.sln --filter "Categoria!=Sistema"` — *a confirmar*
- Sistema Windows (só Actions): job `sistema` em `.github/workflows/windows.yml` — *a criar*
- Baixar evidências do Actions: `gh run download <id> -n evidencias -D evidencias/<id-do-recurso>/`
- Android (só Actions, `.github/workflows/android.yml`): `./gradlew testDevDebugUnitTest` e `connectedDevDebugAndroidTest` — *a confirmar em A00*

## Pegadinhas conhecidas
- Testes de sistema **nunca** rodam no notebook (guarda pela variável `GITHUB_ACTIONS`).
- hosts não aceita curinga; navegador guarda DNS em cache (dar `ipconfig /flushdns` e contar com as políticas para abas abertas).
- Android: modo de segurança desativa o app (maior furo sem Device Owner).
- Windows Actions conta em dobro nos minutos grátis: rodar job de sistema só quando necessário.

## Próximos passos
1. Executar F00 em diante no modo autônomo (PLANO 9.1).
