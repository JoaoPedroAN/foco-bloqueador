# Checklist de conclusão do Foco Bloqueador para Android

Atualizado em 19/12/2026 · [Resumo para a próxima IA](RESUMO-IA-ANDROID.md) · [Plano](PLANO.md) · [Parecer e resposta](revisoes/android/retorno-4339421.md)

**Estado de entrega — DEV em validação. A05 suspensa pelo §9.1(c). PROD e instalação A07 bloqueadas.** Uma caixa marcada registra uma observação na versão indicada. A aprovação independente é registrada separadamente.

## 1. Antes de editar

- [ ] Confirmar que o origin é https://github.com/JoaoPedroAN/foco-bloqueador.git e a branch é `android`. Comparar `git status -sb`, `git rev-parse HEAD`, `git ls-remote origin refs/heads/android` e `gh run list -b android -L 5`. Identificar mudanças posteriores a esta entrega.
- [ ] Ler [PLANO.md](PLANO.md) §§ 3.2, 4, 6 e 9.1, [critérios prévios](android/VALIDACAO-POS-PARECER.md), [pendências](PENDENCIAS.md) e [workflow](.github/workflows/android.yml). O histórico em [CONTEXTO-ANDROID](android/CONTEXTO-ANDROID.md) pode estar defasado.
- [ ] Trabalhar em cópia independente do repositório público. Preservar arquivos modificados e não rastreados. Não usar as cópias privadas antigas. Não alterar o plano, o Windows ou o aparelho pessoal.
- [ ] Separar implementação e revisão. Definir o SHA de cada parecer. Builds, testes, ADB e emuladores Android somente no GitHub Actions descartável. Não executar roteiros do AVD no computador do usuário.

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

- [ ] Reproduzir o vermelho de [7e778ed](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50433372838) e [4339421](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50434714770). No primeiro faltou túnel em 45 s. No segundo faltou o log da agenda em 100 s, mesmo com autorização VPN. Não concluir a causa só pelo timeout.
- [ ] Separar em [cenario-avd.py](android/ferramentas/cenario-avd.py) a observação do receptor da agenda, do receptor de sessão, da sessão persistida e do túnel. Conferir [AgendaAndroid.kt](android/app/src/main/kotlin/br/foco/bloqueador/AgendaAndroid.kt) e [FocoBootReceiver.kt](android/app/src/main/kotlin/br/foco/bloqueador/FocoBootReceiver.kt). Registrar início do sistema, primeiro desbloqueio, eventos, horário salvo e estado efetivo. Distinguir falha do teste de falha do app.
- [ ] Continuar coletando evidências de retorno da rede e expiração mesmo se um evento faltar. Preservar o resultado vermelho de cada asserção perdida. Não aumentar apenas o timeout.
- [ ] Criar regressão antes de corrigir a causa confirmada. Provar restauração dentro da sessão consentida, respeito à revogação, duração preservada, resolução seletiva e hora ressincronizada.
- [ ] Provar R4 também quando o prazo vencer durante a recuperação. Túnel encerrado, rede e app-alvo livres, nenhuma reativação tardia. Registrar tempos, captura e logs em novo run.

### P0 · A05 — decisão de escopo e revisão de segurança

- [ ] Comparar as evidências de Informações do Foco com o critério definido. Separar página acessível, estado do controle pai e operação de fato concluída. Não inferir parada forçada bem-sucedida pela captura.
- [ ] Verificar que configurações legítimas, outros apps e recuperação normal continuam disponíveis. Rever a divergência do §3.2 sobre bloqueio de conexões sem VPN e o impacto em R4.
- [ ] Obter parecer independente sobre a compatibilidade do requisito com o controle legítimo do aparelho. Não ampliar persistência, impedir remoção ou revogação de permissões, nem aumentar controle administrativo. Se houver conflito, manter a suspensão e registrar a decisão de escopo necessária.
- [ ] Exigir critérios aprovados e prova externa completa antes de reconsiderar A05. Não remover asserções para deixar a CI verde. Não criar tag de aprovação enquanto bloqueada.

### P1 · A08 — agenda e WorkManager

- [ ] Observar um segundo ciclo periódico real após o intervalo de 15 minutos. Medir horário efetivo e distinguir atraso do sistema de falha do Worker.
- [ ] Testar falha recuperável, limite de tentativas, economia de bateria e expiração durante tentativa pendente. Confirmar que o Worker não reabre túnel fora da janela.
- [ ] Preservar os 31 casos compartilhados e repetir alarme real com app em segundo plano, reboot antes da janela, bloqueio e liberação. Conferir fuso, transição de dia, hora de rede, redução pendente e sobreposição manual.

### P1 · A06 — consentimento e painel

- [ ] Iniciar offline pela interface completa, sem atalho DEV. Conferir aviso, horário efetivo confirmado, persistência, reabertura após morte do processo, contagem e ressincronização.
- [ ] Testar recusa e substituição consentida de outra VPN no AVD. Conferir avisos de bateria, administrador e configurações restritas. Não declarar autorização apenas por inferência.
- [ ] Repetir alteração de agenda entre abertura e confirmação, janelas contíguas e meia-noite. Mudança de término deve exigir nova confirmação. Validar edição com teclado e retirada de itens somente fora da sessão.

### P2 · Compatibilidade e manutenção

- [ ] A04 — priorizar Samsung Internet, depois Firefox, Edge e Brave quando disponíveis no ambiente autorizado. Cobrir modo privado, redirecionamentos, barra recolhida e DNS próprio. Registrar indisponibilidade sem declarar compatibilidade.
- [ ] Avaliar as três regressões locais em CicloVpnTeste.kt e ControleSessaoTeste.kt sobre falhas repetidas, revogação concorrente e meia-noite com redução pendente. Estão fora do SHA testado. Preservar os originais fora dos commits e verificar cobertura equivalente na branch.
- [ ] Comparar o legado recuperacao.py com cenario-avd.py, ativo na CI. Registrar cobertura antes de qualquer consolidação. Preservar o trabalho local.
- [ ] Avaliar Gradle Wrapper e documentar a persistência JSON atômica, divergência do plano. Atualizar [contexto Android](android/CONTEXTO-ANDROID.md), [decisões](DECISOES-AUTONOMAS.md) e [pendências](PENDENCIAS.md).

## 4. Revisões independentes que já podem começar

Cada linha pede um parecer com SHA, evidências, achados por severidade, critérios não exercitados e decisão por etapa. Usar o mesmo SHA para comparar pareceres. Reavaliar mudanças posteriores antes da liberação.

- [ ] **A01/A02** — conferir ciclo do leitor, geração antiga, concorrência, revogação, fim preservado e DNS livre. Delimitar o impacto do reboot offline.
- [ ] **A06** — conferir união de horários, persistência, recusa, checklist, testes físicos de toque e separação DEV/PROD.
- [ ] **A08** — confrontar os casos de agenda, alarmes reais e logs do Worker. Distinguir o ciclo ocioso da recuperação periódica.
- [ ] **A05/R4** — avaliar as falhas externas, os limites administrativos e a liberação em cada cenário. Registrar o que mantém a suspensão.
- [ ] **Integração final** — revisar novamente os bloqueadores após correções e executar a suíte completa no mesmo SHA candidato.

## 5. Condições para liberar uma versão

- [ ] CI integral verde, com testes JVM, instrumentados e quatro cenários do workflow. Conferir contagens, ignorados, capturas e logs. Não usar apenas o resumo instrumentado.
- [ ] A05 resolvida conforme decisão autorizada, R4 comprovada nos cenários de erro, pendências críticas encerradas e revisão independente favorável.
- [ ] Somente após desbloqueio, integrar e validar PROD sem atalhos DEV. Identificar APK de distribuição, assinatura e SHA-256. Não publicar chaves ou usar APK Debug para distribuição.
- [ ] Atualizar [roteiro do celular](android/ROTEIRO-TESTE-CELULAR.md) e procedimento de recuperação. A07 exige autorização específica e supervisão do usuário. Não instalar nesta etapa.

## 6. Registro para cada entrega

| Item | SHA | Run vermelho | Run após correção | Evidência | Parecer e pendência |
|---|---|---|---|---|---|
| Preencher uma linha por mudança | | | | | |

Usar commits anonimizados por escopo, somente em `android` quando autorizado, sem force push. Conferir os arquivos preparados antes de publicar. Não incluir dados pessoais, segredos, APKs, capturas ou logs brutos na documentação pública.
