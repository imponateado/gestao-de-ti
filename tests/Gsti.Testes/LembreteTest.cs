using System.Globalization;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Testes;

public class LembreteTest : TesteBase
{
    private static string Iso(DateTime d) => d.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);

    private Lembrete Criar(Pessoa pessoa, string titulo, DateTime quando, string repetir = "nunca", DateTime? tocadoAte = null)
    {
        var lembrete = new Lembrete { PessoaId = pessoa.Id, Titulo = titulo, Quando = quando, Repetir = repetir, TocadoAte = tocadoAte };
        Banco.Lembretes.Add(lembrete);
        Banco.SaveChanges();
        return lembrete;
    }

    private Lembrete Recarregar(Lembrete lembrete) => Banco.Lembretes.IgnoreQueryFilters().AsNoTracking().Single(l => l.Id == lembrete.Id);

    [Fact]
    public void Proxima_ocorrencia_por_repeticao()
    {
        var sexta = new DateTime(2026, 11, 20, 9, 5, 0);

        Assert.Equal(new DateTime(2026, 11, 23, 9, 5, 0), new Lembrete { Quando = sexta, Repetir = "dias_uteis", TocadoAte = sexta }.Proxima());
        Assert.Equal(new DateTime(2026, 11, 21, 9, 5, 0), new Lembrete { Quando = sexta, Repetir = "diario", TocadoAte = sexta }.Proxima());
        Assert.Equal(new DateTime(2026, 11, 27, 9, 5, 0), new Lembrete { Quando = sexta, Repetir = "semanal", TocadoAte = sexta }.Proxima());
        Assert.Null(new Lembrete { Quando = sexta, Repetir = "nunca", TocadoAte = sexta }.Proxima());
        Assert.Equal(sexta, new Lembrete { Quando = sexta, Repetir = "nunca" }.Proxima());
        // Dispensar uma ocorrência antiga ainda deixa as atrasadas da série para trás: a próxima é a primeira depois de TocadoAte
        Assert.Equal(new DateTime(2026, 11, 25, 9, 5, 0), new Lembrete { Quando = sexta, Repetir = "dias_uteis", TocadoAte = new DateTime(2026, 11, 24, 9, 5, 0) }.Proxima());
    }

    [Fact]
    public void Adiar_nao_muda_a_serie()
    {
        var eu = EntrarComo();
        var quando = Relogio.Agora.AddMinutes(-1);
        var lembrete = Criar(eu, "Beber água", quando, "diario");
        var adiado = Relogio.Agora.AddMinutes(10);

        PutJson($"/lembretes/{lembrete.Id}", new { adiado_ate = Iso(adiado) }).AssertOk();

        var salvo = Recarregar(lembrete);
        Assert.Equal(adiado.ToString("s"), salvo.TocaEm()!.Value.ToString("s"));
        Assert.Equal(quando, salvo.Quando);
        Assert.Null(salvo.TocadoAte);
    }

    [Fact]
    public void Dispensar_avanca_para_a_proxima()
    {
        var eu = EntrarComo();
        var quando = Relogio.Agora.AddMinutes(-1);
        var lembrete = Criar(eu, "Daily", quando, "diario");
        Banco.Lembretes.Single().AdiadoAte = Relogio.Agora.AddMinutes(5);
        Banco.SaveChanges();

        PutJson($"/lembretes/{lembrete.Id}", new { tocado_ate = Iso(quando) }).AssertOk();

        var salvo = Recarregar(lembrete);
        Assert.Null(salvo.AdiadoAte);
        Assert.True(salvo.TocadoAte >= quando);
        Assert.Equal(quando.AddDays(1), salvo.Proxima());
    }

    [Fact]
    public void Dispensar_ocorrencia_atrasada_dispensa_tudo_ate_agora()
    {
        var eu = EntrarComo();
        var quando = Relogio.Agora.AddDays(-5);
        var lembrete = Criar(eu, "Beber água", quando, "diario");

        // Ignorado por 5 dias: um só Dispensar basta, a próxima já é no futuro.
        PutJson($"/lembretes/{lembrete.Id}", new { tocado_ate = Iso(quando) }).AssertOk();

        Assert.True(Recarregar(lembrete).Proxima() > Relogio.Agora);
    }

    [Fact]
    public void Proximos_traz_so_os_meus_das_proximas_24h()
    {
        var eu = EntrarComo();
        var outra = CriarPessoa("Outra", "outra@exemplo.com");
        var meu = Criar(eu, "Meu em 1 h", Relogio.Agora.AddHours(1));
        Criar(eu, "Meu em 2 dias", Relogio.Agora.AddDays(2));
        Criar(outra, "Dela em 1 h", Relogio.Agora.AddHours(1));

        var resposta = GetJson("/lembretes/proximos").AssertOk()
            .AssertJsonPath("0.id", meu.Id)
            .AssertJsonPath("0.titulo", "Meu em 1 h");
        Assert.Single(resposta.Json()!.AsArray());
    }

    [Fact]
    public void Dispensar_e_adiar_aceitam_horario_com_fuso()
    {
        var eu = EntrarComo();
        var lembrete = Criar(eu, "Daily", new DateTime(2099, 11, 20, 9, 5, 0), "diario");

        PutJson($"/lembretes/{lembrete.Id}", new { tocado_ate = "2099-11-20T09:05:00-03:00" }).AssertOk();
        Assert.Equal(new DateTime(2099, 11, 20, 9, 5, 0), Recarregar(lembrete).TocadoAte);

        PutJson($"/lembretes/{lembrete.Id}", new { adiado_ate = "2099-11-21T12:30:00.000Z" }).AssertOk();
        Assert.Equal(new DateTime(2099, 11, 21, 9, 30, 0), Recarregar(lembrete).AdiadoAte);
    }

    [Fact]
    public void Lembrete_de_outra_pessoa_e_proibido()
    {
        EntrarComo();
        var outra = CriarPessoa("Outra", "outra@exemplo.com");
        var dela = Criar(outra, "Segredo da outra", Relogio.Agora.AddHours(1));

        PutJson($"/lembretes/{dela.Id}", new { adiado_ate = Iso(Relogio.Agora.AddHours(2)) }).AssertForbidden();
        Delete($"/lembretes/{dela.Id}").AssertForbidden();
        Assert.Null(Recarregar(dela).DeletedAt);
        Get("/lembretes").AssertOk().AssertDontSee("Segredo da outra");
    }

    [Fact]
    public void Menu_mostra_quantos_tocam_hoje_e_nao_ha_mais_sino()
    {
        var eu = EntrarComo();
        Get("/lembretes").AssertOk().AssertSee("data-lembretes-hoje title=\"Lembretes de hoje: 0\" hidden>0</b>", escapar: false);

        Criar(eu, "Hoje", Relogio.Hoje.ToDateTime(new TimeOnly(23, 59)));
        Criar(eu, "Daqui a uma semana", Relogio.Hoje.AddDays(7).ToDateTime(new TimeOnly(10, 0)));

        Get("/lembretes").AssertOk()
            .AssertSee("Lembretes<b class=\"nav-contador\" data-lembretes-hoje title=\"Lembretes de hoje: 1\" >1</b></a>", escapar: false)
            .AssertDontSee("data-sino", escapar: false)
            .AssertSee("data-ativar-notificacoes hidden", escapar: false);
    }

    [Fact]
    public void Cria_edita_e_exclui_o_proprio_lembrete()
    {
        var eu = EntrarComo();

        Post("/lembretes", new { titulo = "Ligar para o fornecedor", quando = "2026-11-25T09:30", repetir = "semanal" }).AssertRedirect("/lembretes#editar-1");
        var lembrete = Banco.Lembretes.Single();
        Assert.Equal(eu.Id, lembrete.PessoaId);
        Assert.Equal(new DateTime(2026, 11, 25, 9, 30, 0), lembrete.Quando);

        Put($"/lembretes/{lembrete.Id}", new { titulo = "Ligar", quando = "2026-11-26T10:00", repetir = "nunca" }).AssertRedirect("/lembretes");
        Assert.Equal("Ligar", Recarregar(lembrete).Titulo);

        Post("/lembretes", new { titulo = "", quando = "2026-11-25T09:30", repetir = "talvez" }).AssertSessionHasErrors("titulo", "repetir");

        Delete($"/lembretes/{lembrete.Id}").AssertRedirect("/lembretes");
        Assert.NotNull(Recarregar(lembrete).DeletedAt);
    }
}
