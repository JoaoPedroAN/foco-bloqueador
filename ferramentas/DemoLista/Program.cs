using Foco.Nucleo;
using Foco.Nucleo.Testes.Falsos;

// Demonstração da lista de bloqueios (W02). Uso: dotnet run --project ferramentas/DemoLista
// Nada aqui toca no sistema: só objetos em memória e relógios falsos.
var fuso = TimeZoneInfo.CreateCustomTimeZone("UTC-3", TimeSpan.FromHours(-3), "UTC-3", "UTC-3");
var servico = new ServicoLista(fuso);
var lista = ListaPadrao.Carregar(dev: false);
var inicio = new DateTimeOffset(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
var relogios = new Relogios(new MonotonicoFalso(TimeSpan.FromHours(1)), new SistemaFalso { AgoraUtc = inicio }, new RedeFalsa { Hora = inicio });

string Ok(bool b) => b ? "BLOQUEADO" : "livre";
void Estado(string titulo)
{
    Console.WriteLine($"   [{titulo}] instagram.com={Ok(lista.Bloqueia("instagram.com"))}  m.youtube.com={Ok(lista.Bloqueia("m.youtube.com"))}  t.me={Ok(lista.Bloqueia("t.me"))}  linkedin.com={Ok(lista.Bloqueia("linkedin.com"))}  drive.google.com={Ok(lista.Bloqueia("drive.google.com"))}  novo-site.com={Ok(lista.Bloqueia("novo-site.com"))}");
}
void Mostrar(string acao, ResultadoLista r)
{
    Console.WriteLine($"   {acao} -> {(r.Aceita ? "ACEITO" : "RECUSADO: " + r.Mensagem)}");
    if (!r.Aceita && r.Recusados.Count > 0) Console.WriteLine($"      itens que seriam removidos/desligados: {string.Join(", ", r.Recusados.Select(i => i.Valor))}");
    lista = r.Lista;
}

Console.WriteLine("=== Demonstração da lista de bloqueios (W02) ===");
Console.WriteLine($"Lista padrão: {lista.Grupos.Count} grupos ({string.Join(", ", lista.Grupos.Select(g => g.Nome))}); {lista.ItensAtivos().Count} itens ativos");
Estado("padrão");
Console.WriteLine();
Console.WriteLine("1) Normalização: https://www.Instagram.com/  =>  " + Dominios.Normalizar("https://www.Instagram.com/"));
Console.WriteLine("   'não é um site' => " + (Dominios.Normalizar("não é um site") ?? "REJEITADO") + "; '192.168.0.1' => " + (Dominios.Normalizar("192.168.0.1") ?? "REJEITADO"));
Console.WriteLine();

Console.WriteLine("2) FORA da sessão: remover e desligar são aceitos");
Mostrar("remover instagram.com", servico.Salvar(lista, lista.SemDominio("instagram.com"), null));
Mostrar("desligar grupo YouTube", servico.Salvar(lista, lista.ComGrupoAtivo("youtube", false), null));
Estado("sem sessão");
lista = ListaPadrao.Carregar(dev: false); // volta ao padrão
Console.WriteLine();

var sessao = Sessao.Iniciar(TimeSpan.FromMinutes(30), relogios, Limites.Producao).Sessao!;
Console.WriteLine($"3) SESSÃO ATIVA de 30 min (termina às {TimeZoneInfo.ConvertTime(sessao.FimUtc, fuso):HH:mm} no fuso UTC-3)");
Mostrar("adicionar 'https://www.Novo-Site.com/pagina'", servico.Adicionar(lista, ItemLista.Criar(TipoItem.Dominio, "https://www.Novo-Site.com/pagina")!, sessao));
Estado("depois de adicionar");
Mostrar("remover instagram.com", servico.Salvar(lista, lista.SemDominio("instagram.com"), sessao));
Mostrar("desligar grupo YouTube", servico.Salvar(lista, lista.ComGrupoAtivo("youtube", false), sessao));
Mostrar("desligar grupo Pornografia", servico.Salvar(lista, lista.ComGrupoAtivo("pornografia", false), sessao));
var semPorno = new ListaBloqueio { Versao = lista.Versao, Grupos = [.. lista.Grupos.Where(g => g.Id != "pornografia")] };
Mostrar("apagar grupo Pornografia", servico.Salvar(lista, semPorno, sessao));
var semBuscaSegura = new ListaBloqueio { Versao = lista.Versao, Grupos = [.. lista.Grupos.Select(g => g.Id == "pornografia" ? g with { Redirecionamentos = [] } : g)] };
Mostrar("remover a busca segura", servico.Salvar(lista, semBuscaSegura, sessao));
Estado("depois das tentativas");
Console.WriteLine($"   proteções ainda ativas: categorias=[{string.Join(", ", lista.ItensAtivos().Where(i => i.Tipo == TipoItem.Categoria).Select(i => i.Valor))}] listas externas=[{string.Join(", ", lista.ItensAtivos().Where(i => i.Tipo == TipoItem.ListaExterna).Select(i => i.Valor))}] buscas seguras={lista.ItensAtivos().Count(i => i.Tipo == TipoItem.Redirecionamento)}");
return 0;
