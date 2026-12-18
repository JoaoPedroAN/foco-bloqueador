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
