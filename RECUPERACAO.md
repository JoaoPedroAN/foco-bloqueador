# Recuperação do Windows · W10 em preparação

**Se a remoção retornar 10:** o estado mudou ou não pôde ser confirmado entre a consulta e a parada. O auxiliar preserva os arquivos e solicita a retomada do serviço se estiver parado. Verifique o estado, espere a sessão e a limpeza terminarem e repita a conferência. Não apague arquivos para forçar a remoção. Os testes abaixo continuam exclusivos do Windows descartável.

**Instalação bloqueada.** Este roteiro cobre diagnóstico e conservação de originais. O instalador, a remoção automática e o uso real dependem de R4. Usar somente em runner descartável.

## Distribuição pessoal R6 em validação — não instalar no notebook

Estes passos descrevem apenas o pacote pessoal. Não use scripts do laboratório no computador pessoal. O atalho de ajuda abre uma cópia local; a consulta não exige internet.

1. Se o tempo zerou, aguarde a confirmação de limpeza. Se houver agenda sobreposta, o bloqueio continua. Salve os trabalhos; não encerre processos do navegador.
2. Se o serviço parou ou está ausente, abra **Iniciar → Foco pessoal → Recuperar conexão e bloqueios**, na conta que instalou o programa. Confirme a elevação somente se reconhecer a instalação. **Sim** pede a devolução da rede; isso não encerra a sessão nem garante internet do provedor. **Não** pede a limpeza de hosts e DNS após o prazo. **Cancelar** não modifica nada.
3. O assistente deve recusar identidade divergente, serviço em atividade ou prazo incerto. A estimativa monotônica vale na mesma inicialização. Não force a limpeza após reinício, com agenda pendente ou dados ilegíveis. Reconecte adaptadores ausentes e repita a conferência. Preserve o diretório do Foco e procure assistência se houver divergência. Não apague originais nem substitua o DNS por valores genéricos.
4. Resultado 0 confirma somente o escopo solicitado, 1 indica pendência e 2 indica recusa ou resultado inconclusivo. São códigos do reparo, não os do instalador. Depois da liberação, atualize manualmente apenas páginas de erro. A recuperação não desinstala o programa.

## Se o tempo terminou e algo continua bloqueado

Este guia serve para reconhecer um problema e preservar o que será necessário para resolvê-lo. Ainda não há ferramenta aprovada para reparar um computador pessoal. Os procedimentos experimentais abaixo são exclusivos do laboratório.

1. Confira o horário de fim e veja se existe outro período de estudos agendado em andamento. Se não conseguir ver o estado da sessão, anote isso.
2. Se o horário já passou, tente abrir uma página de estudo e outra página comum. Anote se o problema atinge um site, um navegador ou toda a internet. Evite iniciar outra sessão enquanto houver dúvida.
3. Guarde a hora, a versão e o texto do aviso, sem publicar dados da sua conta. Se a internet estiver indisponível, use outro dispositivo para pedir suporte.
4. Preserve os arquivos de recuperação. Apagar a pasta do programa ou copiar configurações de outra máquina pode impedir a recuperação das suas preferências. Não altere manualmente permissões, endereços de rede ou regras de comunicação com base neste guia experimental.
5. Peça ao suporte para comparar as configurações atuais com as anteriores à sessão. Só considere o problema resolvido quando seus sites e aplicativos voltarem a funcionar e a conferência terminar sem diferenças inesperadas.

## Para quem conduz o teste no laboratório

- Em [CHECKLIST-WINDOWS.md](CHECKLIST-WINDOWS.md), identifique a versão e o teste. Guarde o relatório anterior à limpeza de emergência.
- Em `remocao-dev.log`, leia a última fase. `status` consulta o serviço, `originais` verifica pendências, `parada` solicita a parada, `aguardar` espera a confirmação, `excluir` solicita a remoção, `conferir` procura o serviço e `ausente` confirma que o Windows já não o encontra. Exija também código zero. O marcador `FOCO_PRAZO` junto com 124 indica espera excessiva. A saída -1 isolada no registro antigo não identifica a etapa. Desde b54baaf, o teste dá código 125 quando há saída zero mas a sequência está incompleta ou fora de ordem. O campo ultima mostra a última etapa reconhecida. O código 81 nos sete ensaios de falha é provocado pela cópia temporária de teste.
- Se o endereço atual diferir tanto do filtro local quanto da configuração anterior, preserve a escolha e examine o histórico. Se os registros discordarem e a placa continuar apontando para o filtro, não encerre a investigação. Um teste com arquivos simulados pode repor a referência conhecida. Ele não ensina a adivinhar a configuração perdida de uma máquina real.
- Em caso de dúvida, mantenha a entrega suspensa. Registre o resultado e o próximo passo no checklist antes de descartar o ambiente.

## Caso ideal da conferência

Antes da sessão, com a rede estável e sem bloqueios, registrar uma referência local do conteúdo e das permissões do hosts, configuração DNS por placa e políticas de navegador. Na mesma máquina e ambiente, depois da expiração e da limpeza normal, comparar novamente. Conferir marcadores, tarefa, SafeBoot, grupo de firewall e manifestos pendentes. Para a comparação final, o serviço DEV e o cadastro do instalador devem estar ausentes. A saída não deve conter nomes de placas, usuários, endereços ou valores de políticas.

- Código 0 significa que os itens medidos estão iguais e sem resíduos identificados.
- Código 1 sinaliza divergência. Preservar os dados e repetir após a recuperação.
- Código 2 significa verificação inconclusiva, por exemplo uma referência incompleta, leitura sem permissão ou falta de referência. Nunca interpretar como limpeza.
- A comparação não distingue alterações manuais de resíduos. Não substituir o DNS ou permissões atuais pelos valores da referência. O arquivo usa resumos e não serve de backup.

## Limites da recuperação

Fora de sessão e agenda, com estado confirmado e sem concorrência, preservar os originais por ambiente. Remover apenas regras próprias, confirmar a saída externa e só então restaurar DNS por GUID. Conservar pendências para placas ausentes. Reverter apenas o bloco do Foco e as políticas legadas identificadas, comparar DACLs e confirmar ausência de resíduos antes de remover dados de recuperação. Se a sessão estiver ativa ou o estado for incerto, recusar remoção e registrar o motivo. A prova exigida parte de instalação suja em runner descartável e termina com comparação independente. A liberação produtiva continua bloqueada.
Prova inicial do comparador com referência sintética em ferramentas/testes/recuperacao.Tests.ps1. O controle idêntico passou e dez casos falharam por falso resultado limpo antes da implementação.

## Uso no Actions

O workflow Windows grava a referência com `-Dev -RegistrarReferencia` em RUNNER_TEMP e chama `-Dev -SoConferir` com a mesma referência antes da limpeza de emergência. O arquivo de resumo permanece no runner. O artefato evidencias contém apenas o resultado em w10-conferencia.log. A comparação cobre atributos retornados por DNSClient, conteúdo e SDDL do hosts, valores HKLM dos quatro navegadores, sinais DEV e registros compartilhados. A versão atual também confere o arquivo policies.json nos caminhos padrão do Firefox, serviço DEV, cadastro do instalador e diário do hosts. Perfis não padrão, DACL de processo e navegação dependem de testes específicos. Os testes específicos continuam necessários.

O comparador passou nos 11 casos sintéticos e em mais dois controles de serialização e de resumo. Nenhum dos controles locais consulta o Windows real.

## Pacote experimental sem distribuição

O workflow manual instalador-dev publica o app e serviço DEV autocontidos e compila FocoInstalar.exe no runner Windows hospedado. Ele exige pastas novas. Não há instalador de produção neste fluxo. A entrada aparece em Programas e Recursos. O teste chama o desinstalador silencioso e exige retorno interno 5, cadastro intacto e serviço ativo durante a sessão, a agenda e a sobreposição. A remoção interativa está bloqueada.

O ensaio guarda um bloco real do hosts somente na memória do runner. Depois da expiração, para o serviço, reinsere o bloco e executa o modo explícito -RecuperarInstalacaoDev com -Dev e a referência original. O script exige pacote conhecido e runner hospedado, inicia o serviço, consulta seu estado e aguarda a restauração normal. Na pré-conferência admite somente cadastro e serviço do pacote. Qualquer divergência persistente impede a remoção. O desinstalador confere o estado novamente, espera a parada e exige o erro 1060 da consulta após a exclusão. Só arquivos conhecidos do ambiente novo estão listados para remoção. Um diretório restante reprova o ensaio. A conferência externa repete a comparação após a saída.

O diagnóstico -SoConferir não altera o computador. A recuperação não resolve automaticamente conflitos de propriedade ou originais ausentes. O ensaio de sujeira injeta o bloco do hosts, sem simular corrupção simultânea de todas as camadas. As consultas de estado e a parada do serviço não formam uma transação única. O pacote permanece exclusivo do runner.

## Se houver divergência

Preservar os arquivos da pasta de dados do ambiente e de FocoCompartilhado. Não apagar manifesto, backup, quarentena ou firewall-id.txt. Verificar o horário da sessão e da última janela. Aguardar um ciclo de limpeza e repetir a conferência no mesmo runner. Se uma placa sumiu, aguardar que retorne com o mesmo GUID. Se houver colisão de nomes ou identificação ausente, não apagar regras pelo grupo. Se persistir diferença de permissões, preservar o descritor original e a releitura. Manter a entrega bloqueada e guardar apenas registros anonimizados.

## Diferença detectada na execução 50371772378

O commit afe8f13 passou nos 32 testes de sistema, mas o artefato evidencias/w10-conferencia.log apontou Permissoes. O SDDL completo do hosts diferiu da referência. A verificação anterior da DACL isolada não identifica mudança de proprietário ou grupo. O relatório não distingue qual campo variou.

Caso ideal antes da correção. Usar arquivo temporário com um leitor que admite escrita e impede substituição. Adicionar, atualizar e retirar o bloco preservando a identidade do arquivo e os bytes alheios. Se outra edição surgir entre leitura e escrita, recusar escrita e repetir com dados atuais. Sob falha de E/S preservar a cópia de recuperação. No runner exigir a mesma conferência de SDDL integral depois da suíte, sem ignorar qualquer campo.
Vermelho local em afe8f13. AplicadorHosts_IdentidadeDoArquivoPermanece lançou IOException por substituição com leitor aberto. AplicadorHosts_IdentidadeRecusaEdicaoConcorrente não detectou conteúdo alterado.
Verde local após d1caaf6. Passaram 527 Núcleo, 24 App e 8 unidades de Sistema, além dos 13 casos de conferência. A gravação do hosts confere os bytes sob exclusão de outros escritores e mantém o mesmo arquivo. O backup continua com troca atômica. A alteração do sufixo do hosts não é atômica em queda de energia. Manter o backup até a conferência. O diagnóstico de diferença agora discrimina proprietário, grupo e DACL sem revelar valores.

## Coordenação DNS ilegível

Se uma placa já foi liberada, o manifesto e o backup podem ainda listar o DNS antigo. A coordenação válida prevalece mesmo quando a lista de interfaces está vazia. Em 456d34e, um JSON truncado ou sem campos obrigatórios deixa a limpeza pendente em tentativas sucessivas. Conservar o arquivo no lugar. Renomear ou apagar a coordenação pode fazer as réplicas antigas voltarem a ser usadas pelo caminho de compatibilidade.

O teste com duas placas simuladas repõe a cópia íntegra do mesmo instante e comprova a devolução somente da placa restante. O serviço não reconstrói essa cópia. Sem origem comprovada, a recuperação requer análise manual e a conectividade não está garantida. Também faltam provas para exclusão total do arquivo, corrupção com estrutura ainda válida e interrupção entre a alteração no Windows e a confirmação em disco.

## Repetição da falha de remoção em laboratório

Em Actions, selecionar o fluxo manual remocao-dev. Ele cria oito computadores descartáveis. Todos cancelam uma operação de comunicação com Chrome durante a sessão. Um executa a retirada normal. Os outros usam uma cópia do auxiliar de teste que termina com código 81 em uma fase predeterminada. Nenhuma opção de injeção é adicionada ao instalador. Uma falha provocada na marca ausente é posterior à remoção efetiva.

Consultar cancelamento.log e remocao-dev.log de cada máquina. Nas sete falhas esperadas, conferir também fixture-antes-emergencia.log e fixture-falha.log. Se o serviço já foi excluído, o campo Serviço pode ficar vazio. O teste exige separadamente o código 1060 do Windows e o conteúdo original do arquivo de endereços. A comparação externa em conferencia.log deve passar em todas as máquinas. A repetição não permite descobrir em que etapa o incidente anterior parou.

A partir de 52c50ad, o preparo para recuperação do pacote DEV lê o estado do serviço antes e depois do inventário. Dados incompletos ou alterados impedem uma confirmação limpa naquela tentativa. A corrida entre a última leitura e a parada efetiva ainda não foi eliminada. A ferramenta é exclusiva do laboratório.
