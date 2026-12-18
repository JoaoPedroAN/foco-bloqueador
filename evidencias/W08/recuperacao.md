# W08 · Recuperação de permissões

Antes da implementação, em memória e arquivos temporários apenas.

1. Com originais contendo condições aceitas pelo Windows, simular sessão DEV, recriar aplicador e reverter. Esperar descritores originais intactos, sem quarentena. Se não houver leitura segura do original, recusar alteração dessa DACL antes da escrita.
2. Comparar originais e releituras com ordem de concessão e negação invertida, herança exclusiva alterada ou condição diferente. Nunca dar baixa em permissões diferentes. Aceitar representações equivalentes do mesmo SID. Na divergência manter backup e repetir com releitura correta.
3. Se uma operação dentro da trava falhar por E/S, devolver a falha sem repetir o callback. Só a espera para abrir a trava pode expirar. Tentar no próximo ciclo.
4. No fim da sessão, falha na remoção do bloco do hosts deve manter os dados de recuperação. Corrigir o acesso e repetir para concluir a limpeza.

Essas simulações não autorizam instalação nem demonstram restauração no Windows real.
Vermelho sobre 406d03b com filtro Recuperacao_. Cinco falhas W08 e dois controles verdes. A condição foi substituída pelo padrão, as duas divergências passaram indevidamente, o callback executou duas vezes e a tarefa foi retirada apesar do arquivo inacessível.
Após e97368d, os cinco novos casos passaram. A regressão anterior esperava remoção da tarefa antes da confirmação de limpeza. O teste agora exige limpeza das permissões imediatamente e retirada da tarefa assim que o hosts voltar a ser acessível. Regressão local isolada com 508 Núcleo, 24 App e 8 unidades de Sistema, zero falhas. Produção permanece suspensa.
