# Revisão W02, rodada 1 (Opus 5.5, revisor)

**Veredito: REPROVADO** (1 correção)

## O que conferi
- Diff `5625416..0232c01`: `ListaBloqueio` com grupos liga/desliga, `Dominios.Normalizar`, `ItemLista` (domínio, processo, pacote), `ServicoLista.Adicionar`/`Salvar`, `especificacao/casos-lista.json`, `listas/padrao.json` e `padrao-dev.json` embutidos no assembly, demo de console.
- Teste veio antes: o print 01 e o log mostram erro de compilação porque `ItemLista`, `ServicoLista` e `ListaBloqueio` ainda não existiam.
- Testes no notebook (`dotnet test windows/Foco.sln --filter "Categoria!=Sistema"`): 130 passaram (123 + 7), nenhum falhou.
- Actions 49957857936 (commit `4ae1d8b`): verde nos dois jobs.
- Prints 01, 02 e 03 (demo) mostram o que afirmam. A demo mostra adição aceita na hora, remoção de `instagram.com` recusada com "Remoção travada até 07:30" e o grupo YouTube impedido de desligar.
- Os 4 testes que o plano pede existem: `Lista_RecusaRemocaoComSessaoAtiva`, `Lista_AceitaAdicaoComSessaoAtiva`, `Lista_NormalizaDominios` (pelo menos 10 válidos e 10 rejeitados) e `Lista_PadraoContemInstagramYoutube`.
- Segurança: núcleo puro, nada toca o sistema, nenhum segredo.

### A lista padrão segue Q2, Q3 e Q4?
- **Q2:** sim. O YouTube está inteiro, `googlevideo.com` incluído. `drive.google.com`, `docs.google.com` e `googleusercontent.com` não são bloqueados (teste `Lista_NaoBloqueiaDominiosEssenciais`).
- **Q3:** sim. O Telegram está presente (`telegram.org`, `t.me`, `telegram.me`, o app Android, o Telegram X e `telegram.exe`), e `web.telegram.org` fica coberto como subdomínio. LinkedIn e WhatsApp ficam fora (teste `Lista_PadraoTemTelegramENaoTemLinkedinNemWhatsapp`).
- **Q4 / R3:** adicionar é aceito com sessão ativa e vale na hora. Remover ou desligar domínios, processos e pacotes é recusado, **mas há uma brecha no grupo Pornografia** (correção 1).
- Os domínios e os pacotes conferem com a tabela da seção 5 do plano.

## Correção

### 1. Com sessão ativa, dá para desligar, esvaziar ou apagar o grupo Pornografia (fere R3/Q4)
- **Arquivo:** `windows/Foco.Nucleo/ServicoLista.cs` (`Salvar`), mais casos em `especificacao/casos-lista.json`.
- **Causa:** `Salvar` só compara `ItensAtivos()` (domínios, processos e pacotes). O grupo Pornografia não tem nenhum desses itens: a proteção dele está em `Categorias`, `ListasExternas` e `Redirecionamentos`. Por isso, mexer nele não muda nada em `ItensAtivos()` e passa pela trava.
- **Reproduzi** com um programa à parte, no meu diretório temporário, sem tocar no repositório nem no sistema, usando a lista padrão e uma sessão ativa de 30 min:
  - `Salvar(atual, atual.ComGrupoAtivo("pornografia", false), sessao)`: `aceita=True`.
  - Esvaziar `Categorias`, `ListasExternas` e `Redirecionamentos` do grupo: `aceita=True`.
  - Apagar o grupo inteiro: `aceita=True`.
- **Impacto:** quando o W09 usar esses campos, bastará salvar a lista sem o grupo, no meio da sessão, para perder o bloqueio de pornografia e a busca segura.
- **O que mudar:** com sessão ativa, `Salvar` também tem de recusar quando, nos grupos ativos da lista anterior, alguma categoria, lista externa ou redirecionamento deixar de estar ativo na nova lista. O jeito fica a critério do construtor: novos `TipoItem` (`Categoria`, `ListaExterna`, `Redirecionamento`) dentro de `ItensAtivos()`, ou um conjunto separado de "proteções ativas" comparado do mesmo modo. A mensagem continua "Remoção travada até HH:MM", com o que seria perdido.
- **Testes novos** (casos no JSON compartilhado, para o Android herdar):
  - Com sessão ativa, recusados: `sessao_ativa_desligar_grupo_pornografia_recusado`, `sessao_ativa_apagar_grupo_pornografia_recusado`, `sessao_ativa_remover_categoria_recusado`, `sessao_ativa_remover_lista_externa_recusado` e `sessao_ativa_remover_busca_segura_recusado`.
  - Sem sessão, os equivalentes são aceitos (pelo menos desligar o grupo Pornografia).
  - Com sessão ativa, adicionar uma categoria, lista externa ou redirecionamento por `Salvar` continua aceito, porque só aperta.
- **Prova de que o teste veio antes:** print `rodada2-01` com os casos novos falhando e `rodada2-02` passando.

## Pontos pedidos pelo orquestrador
- **Pendência do `googlevideo.com` (vídeos do Drive):** aceita como pendência, com um ajuste. O plano manda bloquear e o Q2 confirma o YouTube inteiro, então a lista fica como está. Mas conferir só no W11 é tarde: em W04/W09, o runner do Actions pode abrir um vídeo **público** do Google Drive no Chrome headless com a lista ativa, registrar os hosts acessados e dizer se toca. O construtor deve atualizar a linha em `PENDENCIAS.md` para "verificar no W04 ou no W09 (runner); W11 como última checagem". Observação técnica: o hosts não bloqueia os subdomínios aleatórios de vídeo (`rN---sn-*.googlevideo.com`), então o efeito real só aparece com o filtro DNS (W09). É lá que a verificação realmente decide.
- **Decisões autônomas:** aceito todas.
  - Telegram no grupo "Redes sociais": é exatamente como está na tabela da seção 5, e o usuário pode adicionar itens.
  - Grupo "personalizados" que liga ao adicionar: necessário para Q4 (vale na hora) e só aperta.
  - Normalização de domínio, processo e pacote: razoável e bem testada; rejeitar IP é coerente com o hosts.
  - `Salvar` recusa itens não normalizados e troca de item ativo: fecha a brecha de "editar o texto" do item.
  - Lista dev separada e embutida a partir de `listas/*.json`, fonte única: segue a seção 3.3.

## Sugestões (não bloqueiam)
- Incluir `pubmed.ncbi.nlm.nih.gov` e `whatsapp.com` em `Lista_NaoBloqueiaDominiosEssenciais`, como pede a tabela de riscos da seção 8.
- `ItemLista` tem construtor público, então dá para criar `new ItemLista(TipoItem.Dominio, "HTTP://X")` sem normalizar e passá-lo a `Adicionar`. Validar em `ServicoLista.Adicionar` (recusar se `ItemLista.Criar(tipo, valor)?.Valor != valor`) ou tornar o construtor privado.
