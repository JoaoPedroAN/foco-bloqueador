# W11 · Roteiro de validação manual no Windows 11

**Liberado para validação manual supervisionada no notebook (20/12/2026).** Parecer independente atualizado em [revisoes/W10-avaliacao-independente.md](revisoes/W10-avaliacao-independente.md) sobre o commit `9e3c6140b050240360396d748437e4ea9f43caea` (correção CP850/PT-BR no `schtasks.exe`): `FocoPessoal.exe` versão `1.0.0.7`, SHA-256 `4EBD2E1125542E4F6468BC01C967FE54ED8DF9B1552A91AA32564604DA7DF047`. Workflows verdes no mesmo SHA: [windows 50669083980](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50669083980) e [instalador-candidato 50669083458](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50669083458). W04 e W08 seguem desativadas em produção por R4. Consulte também [RECUPERACAO.md](RECUPERACAO.md) e [WINDOWS-R5.md](WINDOWS-R5.md).

## Preparação pelo usuário

- [ ] Confirmar versão e origem da entrega, roteiro de recuperação validado e acesso ao suporte por outro aparelho. Guardar os originais de rede e permissões em local privado.
- [ ] Reservar uma janela sem outra agenda, salvar documentos e fechar qualquer trabalho sensível. Conferir que Instagram, YouTube e sites de estudo abrem antes da sessão, sem registrar contas ou histórico.
- [ ] Após liberação, instalar pelo pacote oficial e confirmar que o app fica inativo. Registrar a referência limpa da versão de produção antes do primeiro bloqueio. Sem essa referência, interromper.

- [ ] Antes de iniciar, confirmar cadastro, conectividade e remoção sem sessão. Comparar com a referência anterior à instalação. Só reinstalar após resultado limpo.
- [ ] Se for adotada a [opção local](ferramentas/local/LEIA-ME.md), validar a ponte no perfil correto e depois de fechar e reabrir o navegador. A opção usa modo de desenvolvedor do navegador. Não presumir ativação por haver uma pasta no disco.

## Sessão de dez minutos

- [ ] Iniciar dez minutos, anotar o horário e o fim previsto. Em Chrome e Edge, testar cada destino em aba já aberta e em aba nova. Registrar o que aconteceu e se houve demora.
- [ ] Confirmar que PubMed, Drive e reprodução de um vídeo de estudo continuam disponíveis. Verificar busca segura. Não abrir sites adultos.
- [ ] Completar o primeiro ciclo sem interrupção. Só após conferência limpa, repetir o ciclo e reiniciar normalmente durante a segunda sessão após salvar o trabalho. Confirmar a mesma hora de fim e bloqueio nos dois navegadores. Se o prazo já passou ao voltar, registrar o teste de reinício como inconclusivo.
- [ ] Ao expirar, confirmar navegação liberada nos mesmos processos e estado inativo. Registrar tempo até a liberação e qualquer falha de resolução.
- [ ] Comparar com a referência por meio da futura conferência de produção. Exigir ausência de resíduos, permissões originais, DNS por placa e políticas externas intactas.
- [ ] Em caso de divergência, não iniciar nova sessão nem apagar arquivos. Usar apenas o procedimento de recuperação validado para a versão. Não improvisar restauração de DNS, políticas ou permissões.

## Cobertura complementar após liberação e autorização

- [ ] Repetir o ciclo em Brave e Firefox. Abrir o alvo antes da sessão, manter uma aba com reprodução em curso, abrir outra durante o bloqueio e medir a liberação em cada processo. Separar conteúdo já carregado, novas requisições e falhas de DNS.
- [ ] Em Chrome e Edge, incluir os mesmos controles e comparar as opções efetivamente selecionadas de busca segura no Google e no Bing. Conferir Drive com áudio, avanço e retomada. Registrar apenas resultados.
- [ ] Para aplicativos Store e PWA já disponíveis, identificar o pacote e conferir bloqueio durante a janela e abertura normal ao final. Confirmar que abas e aplicativos sem relação continuam abertos.
- [ ] Sobrepor uma janela agendada à sessão manual. Testar os dois finais em ordens diferentes. A primeira expiração deve manter o bloqueio, a última deve liberar e permitir remoção.
- [ ] Verificar boot e logon, passagem por indisponibilidade de rede e retorno de placa desconectada. Confirmar DNS, permissões e ausência de tarefas ou regras residuais após liberação. SafeBoot com rede só entra no roteiro se W08 for reativada e autorizada.
- [ ] Se a recuperação indicar política ilegível, propriedade incerta, arquivo divergente ou placa pendente, preservar originais, interromper novas sessões e seguir o procedimento aprovado daquela versão. Não provocar falhas destrutivas no notebook.
- [ ] Desinstalar após a última expiração e comparar cadastro, binários, atalhos, serviço e pastas com a referência de produção. Registrar divergências sem publicar conteúdo do dispositivo.

## Quando interromper

Interromper se a navegação falhar, a aula parar, o prazo mudar sem explicação, houver risco para um documento ou o estado ficar incerto. Preservar os originais e registrar o horário e o sintoma. Não repetir a sessão, não improvisar alterações e não publicar dados pessoais. Fazer testes de suspensão, hibernação, troca de rede e sobreposição em ciclos separados.

## Registro privado

| Observação | Resultado | Hora |
|---|---|---|
| Antes e depois da sessão | Pendente | |
| Chrome e Edge, antes e após reinício | Pendente | |
| Serviços de estudo e busca segura | Pendente | |
| Conferência de resíduos e recuperação | Pendente | |

Capturas dependem de autorização separada. Não publicar nomes de usuário, redes, contas ou dados do aparelho.
