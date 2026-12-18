# Recuperação do Windows · W10 em preparação

**Instalação bloqueada.** Este roteiro cobre diagnóstico e conservação de originais. O instalador, a remoção automática e o uso real dependem de R4. Usar somente em runner descartável.

## Caso ideal da conferência

Antes da sessão, com a rede estável e sem bloqueios, registrar uma referência local do conteúdo e das permissões do hosts, configuração DNS por placa e políticas de navegador. Na mesma máquina e ambiente, depois da expiração e da limpeza normal, comparar novamente. Conferir marcadores, tarefa, SafeBoot, grupo de firewall e manifestos pendentes. O serviço pode continuar instalado. A saída não deve conter nomes de placas, usuários, endereços ou valores de políticas.

- Código 0 significa que os itens medidos estão iguais e sem resíduos identificados.
- Código 1 sinaliza divergência. Preservar os dados e repetir após a recuperação.
- Código 2 significa verificação inconclusiva, por exemplo uma referência incompleta, leitura sem permissão ou falta de referência. Nunca interpretar como limpeza.
- A comparação não distingue alterações manuais de resíduos. Não substituir o DNS ou permissões atuais pelos valores da referência. O arquivo usa resumos e não serve de backup.

## Caso ideal da recuperação futura

Fora de sessão e agenda, com estado confirmado e sem concorrência, preservar os originais por ambiente. Remover apenas regras próprias, confirmar a saída externa e só então restaurar DNS por GUID. Conservar pendências para placas ausentes. Reverter apenas o bloco do Foco e as políticas legadas identificadas, comparar DACLs e confirmar ausência de resíduos antes de remover dados de recuperação. Se a sessão estiver ativa ou o estado for incerto, recusar remoção e registrar o motivo. A prova exigida parte de instalação suja em runner descartável e termina com comparação independente. Essa etapa continua bloqueada.
Prova inicial do comparador com referência sintética em ferramentas/testes/recuperacao.Tests.ps1. O controle idêntico passou e dez casos falharam por falso resultado limpo antes da implementação.

## Uso no Actions

O workflow Windows grava a referência com `-Dev -RegistrarReferencia` em RUNNER_TEMP e chama `-Dev -SoConferir` com a mesma referência antes da limpeza de emergência. O arquivo de resumo permanece no runner. O artefato evidencias contém apenas o resultado em w10-conferencia.log. A comparação cobre atributos retornados por DNSClient, conteúdo e SDDL do hosts, valores HKLM dos quatro navegadores, sinais DEV e registros compartilhados. Não cobre arquivo de políticas do Firefox, serviço instalado, permissões do serviço nem prova de navegação. Os testes específicos continuam necessários.

O comparador passou nos 11 casos sintéticos e em mais dois controles de serialização e de resumo. Nenhum dos controles locais consulta o Windows real.

## Se houver divergência

Preservar os arquivos da pasta de dados do ambiente e de FocoCompartilhado. Não apagar manifesto, backup, quarentena ou firewall-id.txt. Verificar o horário da sessão e da última janela. Aguardar um ciclo de limpeza e repetir a conferência no mesmo runner. Se uma placa sumiu, aguardar que retorne com o mesmo GUID. Se houver colisão de nomes ou identificação ausente, não apagar regras pelo grupo. Se persistir diferença de permissões, preservar o descritor original e a releitura. Manter a entrega bloqueada e guardar apenas registros anonimizados.

## Diferença detectada na execução 50371772378

O commit afe8f13 passou nos 32 testes de sistema, mas o artefato evidencias/w10-conferencia.log apontou Permissoes. O SDDL completo do hosts diferiu da referência. A verificação anterior da DACL isolada não identifica mudança de proprietário ou grupo. O relatório não distingue qual campo variou.

Caso ideal antes da correção. Usar arquivo temporário com um leitor que admite escrita e impede substituição. Adicionar, atualizar e retirar o bloco preservando a identidade do arquivo e os bytes alheios. Se outra edição surgir entre leitura e escrita, recusar escrita e repetir com dados atuais. Sob falha de E/S preservar a cópia de recuperação. No runner exigir a mesma conferência de SDDL integral depois da suíte, sem ignorar qualquer campo.
Vermelho local em afe8f13. AplicadorHosts_IdentidadeDoArquivoPermanece lançou IOException por substituição com leitor aberto. AplicadorHosts_IdentidadeRecusaEdicaoConcorrente não detectou conteúdo alterado.
Verde local após d1caaf6. Passaram 527 Núcleo, 24 App e 8 unidades de Sistema, além dos 13 casos de conferência. A gravação do hosts confere os bytes sob exclusão de outros escritores e mantém o mesmo arquivo. O backup continua com troca atômica. A alteração do sufixo do hosts não é atômica em queda de energia. Manter o backup até a conferência. O diagnóstico de diferença agora discrimina proprietário, grupo e DACL sem revelar valores.
