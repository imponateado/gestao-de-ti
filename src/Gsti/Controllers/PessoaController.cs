using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Controllers;

/// <summary>
/// Aba Pessoas. Quem não é administrador só mexe em quem pode gerenciar (Pessoa.PodeGerenciar()) e só dá
/// papéis que pode atribuir (Pessoa.PodeAtribuir()). Tornar alguém administrador é só para administradores.
/// </summary>
public class PessoaController : ControladorBase
{
    public record Linha(Pessoa Pessoa, int Tarefas, int Passkeys);

    public record Tela(List<Linha> Pessoas, List<Linha> Solicitacoes, List<Papel> Papeis, List<Time> Times, List<Projeto> Projetos);

    [HttpGet("/pessoas"), Pode("pessoas.ver")]
    public IActionResult Index()
    {
        List<Linha> Lista(string situacao)
        {
            var linhas = Banco.Pessoas.Where(p => p.Situacao == situacao)
                .Include(p => p.Times.OrderBy(t => t.Nome)).Include(p => p.Projetos.OrderBy(p => p.Nome))
                .Select(p => new Linha(p, Banco.Tarefas.Count(t => t.ResponsavelId == p.Id), Banco.Passkeys.Count(k => k.UserId == p.Id)))
                .ToList()
                .EmOrdemAlfabetica(l => l.Pessoa.Nome, l => l.Pessoa.Id);
            Banco.CarregarPapeis(linhas.Select(l => l.Pessoa));
            return linhas;
        }

        return View(new Tela(Lista(Pessoa.Ativa), Lista(Pessoa.Pendente), Banco.PapeisEmOrdem(),
            Banco.Times.ToList().EmOrdemAlfabetica(t => t.Nome), Banco.Projetos.ToList().EmOrdemAlfabetica(p => p.Nome)));
    }

    /// <summary>Serve a quem cria direto (pessoas.criar) e a quem só solicita (pessoas.solicitar).</summary>
    [HttpPost("/pessoas")]
    public async Task<IActionResult> Salvar()
    {
        var entrada = await LerEntrada();
        // Quem não pode criar direto só consegue solicitar, mesmo que envie o formulário de criação direta.
        var solicitacao = entrada.Booleano("solicitacao") || !Eu.TemPermissao("pessoas.criar");
        if (!Eu.TemPermissao(solicitacao ? "pessoas.solicitar" : "pessoas.criar"))
        {
            return Proibido();
        }

        // A solicitação pode pedir qualquer papel: quem aprovar é que precisa poder dá-lo.
        var admin = Validar(entrada, null, papelLivre: solicitacao, podeDefinirAdmin: !solicitacao);
        var pessoa = new Pessoa();
        Preencher(pessoa, entrada, admin);
        SincronizarVinculos(Banco, pessoa, entrada);

        if (solicitacao)
        {
            pessoa.Situacao = Pessoa.Pendente;
            pessoa.Admin = false;
            Banco.Pessoas.Add(pessoa);
            Banco.SaveChanges();
            return Voltar("/pessoas", "Solicitação registrada. Ela aguarda aprovação.");
        }

        Banco.Pessoas.Add(pessoa);
        Banco.SaveChanges();
        Banco.AssumirMensagensDeEmail(pessoa);

        // Sem senha, a pessoa nova entra pelo link de acesso, onde cadastra a passkey ou cria uma senha.
        var url = pessoa.GerarConvite(HttpContext.EnderecoBase());
        Banco.SaveChanges();
        Flash.Gravar(HttpContext, "convite", new { nome = pessoa.Nome, url });
        return Voltar("/pessoas", "Pessoa criada.");
    }

    [HttpPut("/pessoas/{id:int}"), Pode("pessoas.editar")]
    public async Task<IActionResult> Atualizar(int id)
    {
        var pessoa = Banco.Pessoas.Include(p => p.Times).Include(p => p.Projetos).FirstOrDefault(p => p.Id == id);
        if (pessoa is null)
        {
            return NotFound();
        }

        Banco.CarregarPapeis([pessoa]);
        if (!Eu.PodeGerenciar(pessoa))
        {
            return Proibido();
        }

        var entrada = await LerEntrada();
        var admin = Validar(entrada, pessoa);
        if (pessoa.Id == Eu.Id && admin == false)
        {
            throw ErroDeValidacao.Com("admin", "Você não pode tirar o seu próprio acesso de administrador.");
        }

        SincronizarVinculos(Banco, pessoa, entrada);
        Preencher(pessoa, entrada, admin);
        Banco.SaveChanges();
        return Voltar("/pessoas", "Pessoa atualizada.");
    }

    /// <summary>Aprova uma solicitação de adição: a pessoa passa a poder entrar no sistema.</summary>
    [HttpPost("/pessoas/{id:int}/aprovar"), Pode("pessoas.aprovar")]
    public IActionResult Aprovar(int id)
    {
        var pessoa = Banco.Pessoas.FirstOrDefault(p => p.Id == id);
        if (pessoa is null || pessoa.Situacao != Pessoa.Pendente)
        {
            return NotFound();
        }

        // Aprovar pode gerar o link de acesso, que aparece para quem aprovou: só aprova quem já tem tudo o
        // que o papel pedido permite.
        Banco.CarregarPapeis([pessoa]);
        if (!Eu.PodeGerenciar(pessoa))
        {
            return Proibido();
        }

        pessoa.Situacao = Pessoa.Ativa;
        Banco.SaveChanges();
        Banco.AssumirMensagensDeEmail(pessoa);

        // Quem pediu acesso pela tela de login já cadastrou a passkey; os demais precisam do link.
        if (!Banco.Passkeys.Any(p => p.UserId == pessoa.Id))
        {
            var url = pessoa.GerarConvite(HttpContext.EnderecoBase());
            Banco.SaveChanges();
            Flash.Gravar(HttpContext, "convite", new { nome = pessoa.Nome, url });
        }

        return Voltar("/pessoas", $"Solicitação aprovada: {pessoa.Nome} agora faz parte do sistema.");
    }

    /// <summary>Recusar uma solicitação (pessoas.aprovar) ou excluir alguém (pessoas.excluir).</summary>
    [HttpDelete("/pessoas/{id:int}")]
    public IActionResult Excluir(int id)
    {
        var pessoa = Banco.Pessoas.FirstOrDefault(p => p.Id == id);
        if (pessoa is null)
        {
            return NotFound();
        }

        Banco.CarregarPapeis([pessoa]);
        var permissao = pessoa.Situacao == Pessoa.Pendente ? "pessoas.aprovar" : "pessoas.excluir";
        if (!Eu.TemPermissao(permissao) || !Eu.PodeGerenciar(pessoa))
        {
            return Proibido();
        }
        if (pessoa.Id == Eu.Id)
        {
            return Voltar("/pessoas", "Você não pode excluir a si mesmo.");
        }

        // Solicitação recusada é apagada de verdade: nunca foi alguém do sistema, e assim pode voltar a ser
        // sugerida (por um e-mail, por exemplo).
        if (pessoa.Situacao == Pessoa.Pendente)
        {
            Banco.Pessoas.Remove(pessoa);
            Banco.SaveChanges();
            return Voltar("/pessoas", "Solicitação recusada.");
        }

        // Pessoa do sistema: exclusão lógica (o nome continua nas mensagens dela), mas as credenciais são
        // destruídas de verdade, para ninguém mais entrar nem ler e-mails em nome dela.
        using var transacao = Banco.Database.BeginTransaction();
        Banco.Passkeys.Where(p => p.UserId == pessoa.Id).ExecuteDelete();
        Banco.Conexoes.Where(c => c.PessoaId == pessoa.Id).ExecuteDelete();
        Banco.ChavesDeAcesso.Where(c => c.PessoaId == pessoa.Id).ExecuteDelete();
        pessoa.EncerrarConvite();
        pessoa.RememberToken = null;
        Banco.Excluir(pessoa);
        Banco.SaveChanges();
        transacao.Commit();

        return Voltar("/pessoas", "Pessoa excluída.");
    }

    /// <summary>
    /// Valida o formulário. papelLivre aceita qualquer papel cadastrado (solicitação); senão, só os que quem
    /// salva pode atribuir. Devolve o valor de "administrador" a gravar, ou null para não mexer nele.
    /// </summary>
    private bool? Validar(Entrada entrada, Pessoa? pessoa, bool papelLivre = false, bool podeDefinirAdmin = true)
    {
        var regrasDoPapel = new List<Validador.Regra> { Validador.Obrigatorio, Validador.ComoTexto, Validador.Existe(n => Banco.Papeis.Any(p => p.Nome == n)) };
        if (!papelLivre && !Eu.Admin)
        {
            regrasDoPapel.Add(Validador.Em(Banco.PapeisQuePodeAtribuir(Eu), "Você não pode dar esse perfil: ele permite coisas que o seu não permite."));
        }

        var id = pessoa?.Id ?? 0;
        new Validador(entrada)
            .Campo("nome", Validador.Obrigatorio, Validador.ComoTexto, Validador.Max(120))
            .Campo("email", Validador.Obrigatorio, Validador.ComoTexto, Validador.Email, Validador.Max(255), Validador.Unico(e => Banco.Pessoas.Any(p => p.Email == e && p.Id != id)))
            .Lista("times", [], [Validador.Inteiro, Validador.Distinto, Validador.Existe(t => Banco.Times.Any(x => x.Id.ToString() == t))])
            .Lista("projetos", [], [Validador.Inteiro, Validador.Distinto, Validador.Existe(t => Banco.Projetos.Any(x => x.Id.ToString() == t))])
            .Campo("papel", [.. regrasDoPapel])
            .Campo("admin", Validador.Booleano)
            .Validar();

        return podeDefinirAdmin && Eu.Admin && entrada.Texto("admin") is not null ? entrada.Booleano("admin") : null;
    }

    private static void Preencher(Pessoa pessoa, Entrada entrada, bool? admin)
    {
        pessoa.Nome = entrada.Texto("nome")!;
        pessoa.Email = entrada.Texto("email")!;
        pessoa.Papel = entrada.Texto("papel")!;
        if (admin is not null)
        {
            pessoa.Admin = admin.Value;
        }
    }

    /// <summary>Times e projetos marcados no formulário (o sync() do Laravel).</summary>
    public static void SincronizarVinculos(Banco banco, Pessoa pessoa, Entrada entrada)
    {
        var times = entrada.Lista("times").Select(int.Parse).ToList();
        var projetos = entrada.Lista("projetos").Select(int.Parse).ToList();
        pessoa.Times.Clear();
        pessoa.Times.AddRange(banco.Times.Where(t => times.Contains(t.Id)));
        pessoa.Projetos.Clear();
        pessoa.Projetos.AddRange(banco.Projetos.Where(p => projetos.Contains(p.Id)));
    }
}
