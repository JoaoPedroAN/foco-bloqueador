# Casos de aceitação antes da correção

Base caa124d. R4 exige devolver o estado original e preservar mudanças posteriores. Erros deixam prova e retentativa. Ambiente real exclusivamente em runner descartável.

* C01/A03/A04. Com A e B no loopback, retirar B, restaurar A e interromper após cada persistência, inclusive no fim. Alterar A, reconectar B e recriar o serviço. Só B deve voltar ao original. Disputar a trava por mais de cinco segundos e medir consultas durante a espera. Alternar DEV e PROD nos dois sentidos. Um registro antigo sem resolvedor funcional não autoriza entrega.
* C02. Inventariar regras com marca ausente, inválida ou duplicada antes de remover. Preservar terceiros e manter conflito do grupo pendente até identificação segura, inclusive após reinício.
* C03. Interromper inclusão, atualização e remoção antes e depois de escrever, truncar e sincronizar. Reabrir sem trocar o objeto. Conferir bytes sem quebra final e com texto após bloco. Recusar divergências externas sem descartar o diário.
* C04/A06. Expirar com serviço parado e política legada inacessível, ou falhar ao iniciar DNS com firewall residual. Exigir erro sem sucesso prematuro e manter vigia até todas as camadas confirmarem recuperação na próxima tentativa.
* A01/A02. Sem origem comprovada, preservar ACL personalizada semelhante. No mesmo processo capturar permissões antes da sessão e comparar após expiração. Nunca transferir originais entre processos.
* A07/M01. Simular espera vencida e saída não zero. Cada falha reprova antes da emergência. DNS exige resposta não vazia e zeros da família pedida.
* A05/W04. Comparar antes, durante e depois por protocolo e porta, DoH externo e abas pré-abertas nos quatro navegadores. Ausência de controle positivo é inconclusiva. Conferir Bing e reprodução real separadamente.
* W10. Em runner limpo comparar retratos antes e depois de instalar, registrar e remover. Recusar remoção manual, agendada, sobreposta ou com estado incerto. Recuperar sujeira fora da sessão antes de excluir o serviço. Preservar diagnóstico em falha.
* W11 depende de aprovação e autorização explícita. W04 e W08 seguem suspensas. Nenhuma prova DEV libera produção.

## Refinamento após o primeiro ensaio W10

Em runner sem dados DEV nem coordenação preexistentes, ambas as pastas devem desaparecer. Qualquer arquivo ou diretório remanescente reprova. Proteger conteúdo desconhecido e recusar o pacote se as pastas já existirem. Medir também a presença da chave de desinstalação, atalho, binários e serviço.

## Exclusão entre ambientes e confirmação final da tarefa

Com um ambiente já redirecionado, o segundo deve recusar a sobreposição de responsáveis, sem criar regras. Após devolução confirmada, repetir o ciclo inverso. Com o backup aberto sem permissão de exclusão ou remoção simulada da tarefa sem efeito, a limpeza deve falhar, manter a tarefa e terminar na retentativa.

## Recuperação do pacote no runner

Com o serviço DEV instalado e parado, injetar os bytes de um bloco real anterior e exigir que o script retome o serviço, confirme inatividade e restauração e só então use o desinstalador. Recusar se o estado estiver ativo, sem referência ou em caso de resíduo estranho ao pacote. O comparador precisa reprovar alterações independentes de proprietário, grupo e DACL mesmo se o resumo agregado não mudar. Repetir a medição após a remoção.
