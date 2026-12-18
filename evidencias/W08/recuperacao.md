# W08 · Recuperação de permissões

Antes da implementação, em memória e arquivos temporários apenas.

1. Com originais contendo condições aceitas pelo Windows, simular sessão DEV, recriar aplicador e reverter. Esperar descritores originais intactos, sem quarentena. Se não houver leitura segura do original, recusar alteração dessa DACL antes da escrita.
2. Comparar originais e releituras com ordem de concessão e negação invertida, herança exclusiva alterada ou condição diferente. Nunca dar baixa em permissões diferentes. Aceitar representações equivalentes do mesmo SID. Na divergência manter backup e repetir com releitura correta.
3. Se uma operação dentro da trava falhar por E/S, devolver a falha sem repetir o callback. Só a espera para abrir a trava pode expirar. Tentar no próximo ciclo.
4. No fim da sessão, falha na remoção do bloco do hosts deve manter os dados de recuperação. Corrigir o acesso e repetir para concluir a limpeza.

Essas simulações não autorizam instalação nem demonstram restauração no Windows real.
Vermelho sobre 406d03b com filtro Recuperacao_. Cinco falhas W08 e dois controles verdes. A condição foi substituída pelo padrão, as duas divergências passaram indevidamente, o callback executou duas vezes e a tarefa foi retirada apesar do arquivo inacessível.
Após e97368d, os cinco novos casos passaram. A regressão anterior esperava remoção da tarefa antes da confirmação de limpeza. O teste agora exige limpeza das permissões imediatamente e retirada da tarefa assim que o hosts voltar a ser acessível. Regressão local isolada com 508 Núcleo, 24 App e 8 unidades de Sistema, zero falhas. Produção permanece suspensa.

## Concorrência no manifesto

No [Actions 50377470929](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50377470929), a limpeza terminou sem resíduos medidos. Porém, servico-dev.log registrou acesso simultâneo ao arquivo temporário do manifesto às 20h10min35 e 20h23min18 UTC. A trava da ACL compartilhada não cobria todo o ciclo do manifesto de um ambiente.

Caso ideal antes da correção. Dois aplicadores do mesmo ambiente e da mesma pasta temporária tentam restaurar o mesmo descritor. Suspender a primeira restauração após leitura. A segunda deve expirar sem executar a escrita, preservar manifesto e backup e permitir nova tentativa. Liberar a primeira operação e confirmar descritor original e ausência de pendência. Ambientes distintos continuam usando a trava compartilhada do hosts.
Vermelho em 83a090a. DoisLeitoresDoMesmoManifestoNaoGravamJuntos registrou duas escritas quando só o primeiro aplicador deveria gravar.
Verde após 04e284b. Compilação sem erros e 560 testes isolados passaram (528 Núcleo, 24 App e 8 unidades de Sistema). O acesso exclusivo por ambiente abrange a leitura, alteração e baixa do manifesto e do backup.
