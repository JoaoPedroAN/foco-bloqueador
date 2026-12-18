# W09 · Evidências

[Recuperação, regressões e resultado final de 782b808](recuperacao-r3.md)

## Histórico da rodada 1


| Prova | Origem |
|---|---|
| Testes antes da implementação | Commit `61a8482` e [log anonimizado](01-teste-falhando.log), com erros de compilação pela ausência das classes de DNS. |
| Testes após a implementação | [Log local anonimizado](02-teste-passando.log) com 491 aprovações no Núcleo, 24 no App e 8 testes sem Sistema na suíte de Sistema. O [teste DEV](02b-dev.log) passou em uma execução separada. |
| Execução pública no Windows descartável | [Actions 50326076354](https://github.com/JoaoPedroAN/foco-bloqueador/actions/runs/50326076354) em `26b89bd`. Unitários 524 + 1 DEV; sistema 11/32. [Resumo anonimizado](rodada1-50326076354.log). |

## Cobertura da rodada

O [parecer da rodada 1](../../revisoes/W09-rodada1.md) reprovou o recurso. Os testes de sistema requerem o domínio sintético da lista externa em `0.0.0.0`, o destino de busca segura do Google com a sessão ativa, a falha da consulta ao DNS externo durante a sessão e a restauração das interfaces e das regras de firewall ao final. Os unitários incluem consultas locais UDP/TCP em porta efêmera, conflitos de redirecionamento, falha controlada do resolvedor e verificação da lista com hash esperado fornecido pelo teste.

O teste da busca segura produz a captura de terminal com DNS e firewall quando chega à etapa de prova. A captura do Chrome headless, a validação no Bing em sistema, o DNS de terceiros por HTTPS e a reprodução de um vídeo real do Drive seguem pendentes. O acesso prévio ao domínio do Drive foi verificado no W04, sem prova de reprodução. [Pendências](../../PENDENCIAS.md)
