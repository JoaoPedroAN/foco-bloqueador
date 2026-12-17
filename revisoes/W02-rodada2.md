# Revisão W02, rodada 2 (Opus 5.5, revisor)

**Veredito: APROVADO**

## Correção 1 (grupo Pornografia com sessão ativa): resolvida
- Categoria, lista externa e redirecionamento viraram `TipoItem` e entram em `ItensAtivos()`, então a trava de `Salvar` passou a cobri-los sem caminho especial. Os três também são validados em `Validar` e em `ItemLista.Criar`.
- **Repeti a reprodução da rodada 1** contra o código novo, com o mesmo programa à parte, no diretório temporário, sem tocar no repositório nem no sistema, usando a lista padrão e uma sessão ativa de 30 min:
  - desligar o grupo Pornografia: `aceita=False` (antes `True`);
  - esvaziar a categoria, a lista externa e a busca segura: `aceita=False` (antes `True`);
  - apagar o grupo inteiro: `aceita=False` (antes `True`).
- **Testei mais duas variações:**
  - trocar o destino da busca segura (`www.google.com` ⇒ `www.google.com`) com sessão ativa: `aceita=False`, correto;
  - adicionar um segundo redirecionamento conflitante para `www.google.com` com sessão ativa: `aceita=True`. Na lista isso não remove nada, então não fere R3, mas o W09 precisa de uma regra para o conflito. Registrei em `PENDENCIAS.md`.
- 14 casos novos no `casos-lista.json`:
  - com sessão ativa, recusados: desligar e apagar o grupo, remover a categoria, a lista externa e a busca segura;
  - sem sessão, os equivalentes são aceitos;
  - com sessão ativa, adicionar por `Salvar` e por `Adicionar` é aceito, e um item não normalizado é recusado.
- O teste veio antes: o print `rodada2-01-regressao-falhando` e o log mostram 15 falhas em 141, e o `rodada2-02` mostra 141 de 141 passando.
- A demo (print 03) mostra as três tentativas no grupo Pornografia recusadas com "Remoção travada até 07:30" e as proteções ainda ativas no fim.

## Sugestões da rodada 1: aplicadas
- `Lista_NaoBloqueiaDominiosEssenciais` passou a incluir `pubmed.ncbi.nlm.nih.gov`, `ncbi.nlm.nih.gov` e `whatsapp.com`.
- `ServicoLista.Adicionar` recusa um `ItemLista` montado sem normalizar (caso `sessao_ativa_adicionar_item_nao_normalizado_recusado`).

## Pendência do `googlevideo.com`
- A linha em `PENDENCIAS.md` foi atualizada como pedi: verificar no W04 ou no W09, no runner, com um vídeo público do Drive; o W11 fica como última checagem.

## Testes e Actions
- Notebook (`dotnet test windows/Foco.sln --filter "Categoria!=Sistema"`): 148 passaram (141 + 7), nenhum falhou.
- Actions 49959056716 (commit `019a8dc`): verde nos dois jobs.
- Prints conferidos: `rodada2-01`, `rodada2-02` e o 03 (demo).
- Segurança: núcleo puro, nada toca o sistema, nenhum segredo.

## O que registrei
- `PENDENCIAS.md`, nova linha para o W09: redirecionamentos conflitantes para o mesmo domínio de origem. A decisão do revisor é que vale o da lista padrão ou o mais antigo, nunca um destino que não seja de busca segura. A opção mais simples é `Validar` recusar `de` repetido, com teste nos dois casos.

## Sugestões (não bloqueiam)
- O valor `de=>para` vira texto. Se algum dia um domínio puder conter `=>` (hoje não pode, porque a normalização rejeita), trocar por um record. Nada a fazer agora.
