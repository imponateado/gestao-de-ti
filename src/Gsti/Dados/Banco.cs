using System.Globalization;
using System.Text.RegularExpressions;
using System.Text.Json;
using Gsti.Infra;
using Gsti.Modelos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Gsti.Dados;

/// <summary>
/// O banco SQLite.
/// Excluídos logicamente somem de todas as consultas (filtro global); para vê-los, IgnoreQueryFilters().
/// </summary>
public partial class Banco(DbContextOptions<Banco> opcoes) : DbContext(opcoes)
{
    /// <summary>Quem está logado nesta requisição: assina os eventos e as exclusões. Nulo em tarefas de fundo.</summary>
    public int? UsuarioAtualId { get; set; }

    public DbSet<Pessoa> Pessoas => Set<Pessoa>();
    public DbSet<Papel> Papeis => Set<Papel>();
    public DbSet<Tarefa> Tarefas => Set<Tarefa>();
    public DbSet<TarefaRelacionada> TarefasRelacionadas => Set<TarefaRelacionada>();
    public DbSet<Mensagem> Mensagens => Set<Mensagem>();
    public DbSet<Anexo> Anexos => Set<Anexo>();
    public DbSet<Notificacao> Notificacoes => Set<Notificacao>();
    public DbSet<Time> Times => Set<Time>();
    public DbSet<Projeto> Projetos => Set<Projeto>();
    public DbSet<Quadro> Quadros => Set<Quadro>();
    public DbSet<Coluna> Colunas => Set<Coluna>();
    public DbSet<Sprint> Sprints => Set<Sprint>();
    public DbSet<Diretriz> Diretrizes => Set<Diretriz>();
    public DbSet<BlocoDoPlanner> BlocosDoPlanner => Set<BlocoDoPlanner>();
    public DbSet<Lembrete> Lembretes => Set<Lembrete>();
    public DbSet<PostIt> PostIts => Set<PostIt>();
    public DbSet<PlanoDaSprint> PlanosDaSprint => Set<PlanoDaSprint>();
    public DbSet<PaginaWiki> PaginasWiki => Set<PaginaWiki>();
    public DbSet<Aparencia> Aparencias => Set<Aparencia>();
    public DbSet<Conexao> Conexoes => Set<Conexao>();
    public DbSet<EmailRecebido> EmailsRecebidos => Set<EmailRecebido>();
    public DbSet<Passkey> Passkeys => Set<Passkey>();
    public DbSet<ConfiguracaoDaLlm> ConfiguracoesDaLlm => Set<ConfiguracaoDaLlm>();
    public DbSet<ConversaDoAssistente> ConversasDoAssistente => Set<ConversaDoAssistente>();
    public DbSet<MensagemDoAssistente> MensagensDoAssistente => Set<MensagemDoAssistente>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configuracao)
    {
        configuracao.Properties<DateOnly>().HaveConversion<ConversorData>();
        configuracao.Properties<DateTime>().HaveConversion<ConversorDataHora>();
        configuracao.Properties<TimeOnly>().HaveConversion<ConversorHora>();
        configuracao.Properties<List<string>>().HaveConversion<ConversorLista, ComparadorLista>();
    }

    // Conexão e mensagem de pessoa/tarefa excluída sumirem junto com ela é o desejado, como o whereHas('tarefa') do Laravel.
    protected override void OnConfiguring(DbContextOptionsBuilder opcoes) =>
        opcoes.ConfigureWarnings(w => w.Ignore(CoreEventId.PossibleIncorrectRequiredNavigationWithQueryFilterInteractionWarning));

    protected override void OnModelCreating(ModelBuilder modelo)
    {
        modelo.Entity<Pessoa>(e =>
        {
            e.ToTable("pessoas");
            e.Property(p => p.TemaEscolhido).HasColumnName("tema");
            e.HasQueryFilter(p => p.DeletedAt == null);
            e.HasIndex(p => p.Email).IsUnique().HasFilter("deleted_at is null");
            e.HasOne(p => p.Aparencia).WithMany().HasForeignKey(p => p.AparenciaId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(p => p.Conexoes).WithOne(c => c.Pessoa).HasForeignKey(c => c.PessoaId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Passkeys).WithOne().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Times).WithMany(t => t.Pessoas).UsingEntity("pessoa_time",
                r => r.HasOne(typeof(Time)).WithMany().HasForeignKey("time_id").OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne(typeof(Pessoa)).WithMany().HasForeignKey("pessoa_id").OnDelete(DeleteBehavior.Cascade),
                j => j.HasKey("pessoa_id", "time_id"));
            e.HasMany(p => p.Projetos).WithMany(p => p.Pessoas).UsingEntity("pessoa_projeto",
                r => r.HasOne(typeof(Projeto)).WithMany().HasForeignKey("projeto_id").OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne(typeof(Pessoa)).WithMany().HasForeignKey("pessoa_id").OnDelete(DeleteBehavior.Cascade),
                j => j.HasKey("pessoa_id", "projeto_id"));
        });

        modelo.Entity<Papel>(e =>
        {
            e.ToTable("papeis");
            e.HasQueryFilter(p => p.DeletedAt == null);
            e.HasIndex(p => p.Nome).IsUnique().HasFilter("deleted_at is null");
        });

        modelo.Entity<Tarefa>(e =>
        {
            e.ToTable("tarefas");
            e.HasQueryFilter(t => t.DeletedAt == null);
            e.HasOne(t => t.Responsavel).WithMany().HasForeignKey(t => t.ResponsavelId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(t => t.Criador).WithMany().HasForeignKey(t => t.CriadorId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(t => t.Projeto).WithMany(p => p.Tarefas).HasForeignKey(t => t.ProjetoId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(t => t.Sprint).WithMany(s => s.Tarefas).HasForeignKey(t => t.SprintId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(t => t.Mensagens).WithOne(m => m.Tarefa).HasForeignKey(m => m.TarefaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Quadro>().WithMany().HasForeignKey(t => t.QuadroId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Coluna>().WithMany().HasForeignKey(t => t.ColunaId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(t => t.RelacionadasComoA).WithMany(t => t.RelacionadasComoB).UsingEntity<TarefaRelacionada>(
                r => r.HasOne<Tarefa>().WithMany().HasForeignKey(x => x.TarefaBId).OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne<Tarefa>().WithMany().HasForeignKey(x => x.TarefaAId).OnDelete(DeleteBehavior.Cascade),
                j =>
                {
                    j.ToTable("tarefas_relacionadas");
                    j.HasKey(x => x.Id);
                    j.HasIndex(x => new { x.TarefaAId, x.TarefaBId }).IsUnique();
                });
        });

        modelo.Entity<Mensagem>(e =>
        {
            e.ToTable("mensagens");
            e.HasOne(m => m.Autor).WithMany().HasForeignKey(m => m.AutorId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(m => m.Anexos).WithOne(a => a.Mensagem).HasForeignKey(a => a.MensagemId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(m => new { m.TarefaId, m.Impressao }).IsUnique();
            e.HasIndex(m => m.Impressao);
        });

        modelo.Entity<Notificacao>(e =>
        {
            e.ToTable("notificacoes");
            e.HasOne<Pessoa>().WithMany().HasForeignKey(n => n.PessoaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(n => n.Tarefa).WithMany().HasForeignKey(n => n.TarefaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(n => n.Mensagem).WithMany().HasForeignKey(n => n.MensagemId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(n => new { n.PessoaId, n.TarefaId });
        });

        modelo.Entity<Anexo>(e =>
        {
            e.ToTable("anexos");
            e.HasIndex(a => a.Impressao);
        });

        modelo.Entity<Time>(e =>
        {
            e.ToTable("times");
            e.HasQueryFilter(t => t.DeletedAt == null);
            e.HasIndex(t => t.Nome).IsUnique().HasFilter("deleted_at is null");
        });

        modelo.Entity<Projeto>(e =>
        {
            e.ToTable("projetos");
            e.HasQueryFilter(p => p.DeletedAt == null);
            e.HasIndex(p => p.Nome).IsUnique().HasFilter("deleted_at is null");
        });

        modelo.Entity<Quadro>(e =>
        {
            e.ToTable("quadros");
            e.HasQueryFilter(q => q.DeletedAt == null && q.Projeto!.DeletedAt == null);
            e.HasIndex(q => q.ProjetoId);
            e.HasIndex(q => q.TokenDeEmail).IsUnique();
        });

        modelo.Entity<Coluna>(e =>
        {
            e.ToTable("colunas");
            e.HasQueryFilter(c => c.DeletedAt == null && c.Quadro!.DeletedAt == null);
            e.HasIndex(c => c.QuadroId);
        });

        modelo.Entity<Sprint>(e =>
        {
            e.ToTable("sprints");
            e.HasQueryFilter(s => s.DeletedAt == null);
            e.HasIndex(s => s.Nome).IsUnique().HasFilter("deleted_at is null");
        });

        modelo.Entity<PlanoDaSprint>(e =>
        {
            e.ToTable("planos_sprint");
            e.HasQueryFilter(p => p.DeletedAt == null && p.Sprint!.DeletedAt == null);
            e.HasIndex(p => new { p.SprintId, p.PessoaId });
            e.HasOne(p => p.Sprint).WithMany(s => s.Planos).HasForeignKey(p => p.SprintId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(p => p.Pessoa).WithMany().HasForeignKey(p => p.PessoaId).OnDelete(DeleteBehavior.Cascade);
        });

        modelo.Entity<Diretriz>(e =>
        {
            e.ToTable("diretrizes");
            e.HasQueryFilter(d => d.DeletedAt == null);
            e.HasMany(d => d.Projetos).WithMany().UsingEntity("diretriz_projeto",
                r => r.HasOne(typeof(Projeto)).WithMany().HasForeignKey("projeto_id").OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne(typeof(Diretriz)).WithMany().HasForeignKey("diretriz_id").OnDelete(DeleteBehavior.Cascade),
                j => j.HasKey("diretriz_id", "projeto_id"));
            e.HasMany(d => d.Times).WithMany().UsingEntity("diretriz_time",
                r => r.HasOne(typeof(Time)).WithMany().HasForeignKey("time_id").OnDelete(DeleteBehavior.Cascade),
                l => l.HasOne(typeof(Diretriz)).WithMany().HasForeignKey("diretriz_id").OnDelete(DeleteBehavior.Cascade),
                j => j.HasKey("diretriz_id", "time_id"));
        });

        modelo.Entity<PaginaWiki>(e =>
        {
            e.ToTable("paginas_wiki");
            e.HasQueryFilter(p => p.DeletedAt == null);
            e.HasIndex(p => p.Titulo).IsUnique().HasFilter("deleted_at is null");
        });

        modelo.Entity<BlocoDoPlanner>(e =>
        {
            e.ToTable("blocos_planner");
            e.HasQueryFilter(b => b.DeletedAt == null);
            e.HasOne(b => b.Pessoa).WithMany().HasForeignKey(b => b.PessoaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(b => b.Tarefa).WithMany().HasForeignKey(b => b.TarefaId).OnDelete(DeleteBehavior.SetNull);
        });

        modelo.Entity<Lembrete>(e =>
        {
            e.ToTable("lembretes");
            e.HasQueryFilter(l => l.DeletedAt == null);
            e.HasOne(l => l.Pessoa).WithMany().HasForeignKey(l => l.PessoaId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(l => l.BlocoDoPlanner).WithMany().HasForeignKey(l => l.BlocoDoPlannerId).OnDelete(DeleteBehavior.SetNull);
        });

        modelo.Entity<PostIt>(e =>
        {
            e.ToTable("post_its");
            e.HasQueryFilter(p => p.DeletedAt == null);
            e.HasOne(p => p.Pessoa).WithMany().HasForeignKey(p => p.PessoaId).OnDelete(DeleteBehavior.Cascade);
        });

        modelo.Entity<Aparencia>(e =>
        {
            e.ToTable("aparencias");
            e.HasQueryFilter(a => a.DeletedAt == null);
            e.HasOne(a => a.Autor).WithMany().HasForeignKey(a => a.PessoaId).OnDelete(DeleteBehavior.SetNull);
        });

        modelo.Entity<Conexao>(e =>
        {
            e.ToTable("conexoes");
            e.Property(c => c.EscoposConcedidos).HasColumnName("escopos");
            var cifrado = new ValueConverter<string?, string?>(v => v == null ? null : CifraLaravel.Cifrar(v), v => v == null ? null : CifraLaravel.Decifrar(v));
            e.Property(c => c.Token).HasConversion(cifrado);
            e.Property(c => c.TokenDeRenovacao).HasConversion(cifrado);
            e.HasMany(c => c.EmailsRecebidos).WithOne(m => m.Conexao).HasForeignKey(m => m.ConexaoId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => new { c.PessoaId, c.Provedor }).IsUnique();     // uma conta de cada provedor por pessoa
            e.HasIndex(c => new { c.Provedor, c.IdExterno }).IsUnique();    // a mesma conta externa não serve a duas pessoas
        });

        modelo.Entity<EmailRecebido>(e =>
        {
            e.ToTable("emails_recebidos");
            e.Ignore(m => m.Referencias);
            e.Property(m => m.ReferenciasJson).HasColumnName("referencias");
            e.HasOne(m => m.Tarefa).WithMany().HasForeignKey(m => m.TarefaId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(m => new { m.ConexaoId, m.IdExterno }).IsUnique();
            e.HasIndex(m => new { m.ConexaoId, m.Impressao }).IsUnique();
            e.HasIndex(m => new { m.ConexaoId, m.ThreadId });
            e.HasIndex(m => m.Impressao);
        });

        modelo.Entity<Passkey>(e =>
        {
            e.ToTable("passkeys");
            e.HasIndex(p => p.CredentialId).IsUnique();
            e.HasIndex(p => p.UserId);
        });

        modelo.Entity<ConfiguracaoDaLlm>(e =>
        {
            e.ToTable("configuracao_da_llm");
            e.Property(c => c.Chave).HasConversion(new ValueConverter<string?, string?>(v => v == null ? null : CifraLaravel.Cifrar(v), v => v == null ? null : CifraLaravel.Decifrar(v)));
        });

        modelo.Entity<ConversaDoAssistente>(e =>
        {
            e.ToTable("conversas_do_assistente");
            e.HasQueryFilter(c => c.DeletedAt == null);
            e.HasOne<Pessoa>().WithMany().HasForeignKey(c => c.PessoaId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(c => c.Mensagens).WithOne().HasForeignKey(m => m.ConversaId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(c => c.PessoaId);
        });

        modelo.Entity<MensagemDoAssistente>(e => e.ToTable("mensagens_do_assistente"));

        // Colunas em snake_case, como as do Laravel (ResponsavelId → responsavel_id).
        foreach (var entidade in modelo.Model.GetEntityTypes())
        {
            foreach (var propriedade in entidade.GetProperties())
            {
                if (propriedade.GetColumnName() is var nome && nome == propriedade.Name)
                {
                    propriedade.SetColumnName(SnakeCase(nome));
                }
            }
        }
    }

    // "CreatedAt" → "created_at"
    private static string SnakeCase(string nome) => Regex.Replace(nome, @"(?<!^)\p{Lu}", "_$0").ToLowerInvariant();

    /// <summary>created_at e updated_at, como o Eloquent: created_at já preenchido (data do e-mail) é respeitado.</summary>
    public override int SaveChanges(bool aceitar)
    {
        foreach (var tarefa in ChangeTracker.Entries<Tarefa>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToList())
        {
            EncaixarNoQuadro(tarefa);
        }

        var agora = Relogio.Agora;
        foreach (var entrada in ChangeTracker.Entries<Registro>())
        {
            if (entrada.State == EntityState.Added)
            {
                entrada.Entity.CreatedAt ??= agora;
                entrada.Entity.UpdatedAt ??= agora;
            }
            else if (entrada.State == EntityState.Modified)
            {
                entrada.Entity.UpdatedAt = agora;
            }
        }

        return base.SaveChanges(aceitar);
    }

    public override Task<int> SaveChangesAsync(bool aceitar, CancellationToken cancelamento = default) =>
        Task.FromResult(SaveChanges(aceitar));

    /// <summary>
    /// Mantém quadro e coluna coerentes com o projeto e o status: sem projeto, nenhum; quadro de outro projeto (ou nenhum),
    /// o primeiro quadro do projeto. Mudou só a coluna (arrastou): o status vira o dela. Senão, a coluna segue o status.
    /// </summary>
    private void EncaixarNoQuadro(Microsoft.EntityFrameworkCore.ChangeTracking.EntityEntry<Tarefa> entrada)
    {
        var tarefa = entrada.Entity;
        if (tarefa.ProjetoId is not { } projetoId)
        {
            (tarefa.QuadroId, tarefa.ColunaId) = (null, null);
            return;
        }

        var quadros = Quadros.Include(q => q.Colunas).Where(q => q.ProjetoId == projetoId).OrderBy(q => q.Id).ToList();
        var nova = entrada.State == EntityState.Added;
        var mudouColuna = nova ? tarefa.ColunaId is not null : entrada.Property(t => t.ColunaId).IsModified;
        // Arrastou para a coluna de outro quadro do mesmo projeto: muda de quadro.
        var daColuna = mudouColuna ? quadros.FirstOrDefault(q => q.Colunas.Any(c => c.Id == tarefa.ColunaId)) : null;
        var quadro = daColuna ?? quadros.FirstOrDefault(q => q.Id == tarefa.QuadroId) ?? quadros.FirstOrDefault();
        tarefa.QuadroId = quadro?.Id;
        var coluna = quadro?.Colunas.FirstOrDefault(c => c.Id == tarefa.ColunaId);
        var mudouStatus = !nova && entrada.Property(t => t.Status).IsModified;
        if (coluna is not null && mudouColuna && !mudouStatus)
        {
            tarefa.Status = coluna.Status;
        }
        else if (coluna is null || coluna.Status != tarefa.Status)
        {
            tarefa.ColunaId = quadro?.Colunas.OrderBy(c => c.Ordem).ThenBy(c => c.Id).FirstOrDefault(c => c.Status == tarefa.Status)?.Id;
        }
    }

    /// <summary>
    /// Tarefas com projeto e sem quadro vão para o primeiro quadro do projeto, na coluna do status delas. Em SQL, para não
    /// mexer no updated_at (a coluna Concluída usa a data para mostrar só as recentes).
    /// </summary>
    public void EncaixarTarefasSemQuadro(int? projetoId = null)
    {
        Database.ExecuteSql($"""
            update tarefas set quadro_id = (select min(q.id) from quadros q where q.projeto_id = tarefas.projeto_id and q.deleted_at is null)
            where projeto_id is not null and quadro_id is null and ({projetoId} is null or projeto_id = {projetoId})
            """);
        Database.ExecuteSql($"""
            update tarefas set coluna_id = (select c.id from colunas c where c.quadro_id = tarefas.quadro_id and c.status = tarefas.status
                and c.deleted_at is null order by c.ordem, c.id limit 1)
            where quadro_id is not null and coluna_id is null and ({projetoId} is null or projeto_id = {projetoId})
            """);
    }

    /// <summary>Exclusão lógica: guarda quando e quem. Quem chama salva.</summary>
    public void Excluir(IExclusaoLogica registro)
    {
        registro.DeletedAt = Relogio.Agora;
        registro.ExcluidoPorId = UsuarioAtualId;
    }

    /// <summary>Desfaz a exclusão lógica (o restore() do Laravel) e esquece quem excluiu. Quem chama salva.</summary>
    public void Restaurar(IExclusaoLogica registro)
    {
        registro.DeletedAt = null;
        registro.ExcluidoPorId = null;
    }

    /// <summary>
    /// O banco não vai para o repositório: num clone novo o arquivo ainda não existe. Aqui ele é criado
    /// com o esquema final das migrations do Laravel e os dados que elas inseriam.
    /// </summary>
    public void CriarSeNaoExistir()
    {
        // shortcut: sem migrations do EF, o esquema nasce inteiro e cada tabela nova num banco antigo vai à mão
        // em AtualizarBancoExistente(); passando de duas ou três, adotar `dotnet ef migrations`.
        if (!Database.EnsureCreated())
        {
            AtualizarBancoExistente();
            return;
        }

        // Migration 000006 (Analista, Gestor), 000021 (Papel::PADRAO), 000022 (ver_todas) e 000025 (diretrizes).
        Papeis.Add(new Papel { Nome = "Analista", Permissoes = [.. Papel.Padrao] });
        Papeis.Add(new Papel { Nome = "Gestor", Permissoes = [.. Papel.Padrao, "tarefas.ver_todas", "diretrizes.ver", "diretrizes.criar", "diretrizes.excluir", "wiki.excluir", .. Papel.ExtrasDoGestor] });
        SaveChanges();
        Database.ExecuteSqlRaw("pragma user_version = 2");
    }

    public bool TemTabela(string tabela) =>
        Database.SqlQuery<int>($"select count(*) as Value from sqlite_master where type = 'table' and name = {tabela}").Single() > 0;

    public bool TemColuna(string tabela, string coluna) =>
        Database.SqlQuery<int>($"select count(*) as Value from pragma_table_info({tabela}) where name = {coluna}").Single() > 0;

    /// <summary>
    /// O que entrou no modelo depois do banco existente ter sido criado (pelo Laravel ou por EnsureCreated).
    /// Cada passo é independente e idempotente: confere o que falta e só então mexe.
    /// </summary>
    /// <summary>Soma a cada papel (também os excluídos) as permissões que a função der para ele, e grava.</summary>
    private void AcrescentarPermissoes(Func<Papel, IEnumerable<string>> novas)
    {
        foreach (var papel in Papeis.IgnoreQueryFilters().ToList())
        {
            papel.Permissoes = [.. (papel.Permissoes ?? []).Union(novas(papel))];
        }
        SaveChanges();
    }

    /// <summary>O pragma user_version: quais atualizações de uma vez só o banco já recebeu.</summary>
    private int VersaoDoBanco() => Database.SqlQuery<int>($"select user_version as Value from pragma_user_version").Single();

    private void AtualizarBancoExistente()
    {
        if (!TemTabela("paginas_wiki"))
        {
            Database.ExecuteSqlRaw("""
                create table paginas_wiki ("id" integer primary key autoincrement not null, "titulo" text not null, "conteudo" text,
                    "created_at" text, "updated_at" text, "deleted_at" text, "excluido_por_id" integer);
                create unique index "IX_paginas_wiki_titulo" on paginas_wiki ("titulo") where deleted_at is null;
                """);
            // Os papéis que já existiam ganham o que um papel novo ganha da Wiki; quem já exclui diretrizes, também exclui páginas.
            AcrescentarPermissoes(papel => papel.Permissoes?.Contains("diretrizes.excluir") == true
                ? ["wiki.ver", "wiki.criar", "wiki.editar", "wiki.excluir"]
                : ["wiki.ver", "wiki.criar", "wiki.editar"]);
        }

        if (!TemTabela("blocos_planner"))
        {
            Database.ExecuteSqlRaw("""
                create table blocos_planner ("id" integer primary key autoincrement not null, "pessoa_id" integer not null, "titulo" text not null,
                    "observacao" text, "data" text not null, "hora" text, "duracao_minutos" integer not null,
                    "repetir_semanalmente" integer not null, "concluido_em" text not null, "tarefa_id" integer,
                    "created_at" text, "updated_at" text, "deleted_at" text, "excluido_por_id" integer,
                    foreign key ("pessoa_id") references pessoas ("id") on delete cascade,
                    foreign key ("tarefa_id") references tarefas ("id") on delete set null);
                create index "IX_blocos_planner_pessoa_id" on blocos_planner ("pessoa_id");
                create index "IX_blocos_planner_tarefa_id" on blocos_planner ("tarefa_id");
                """);
        }

        if (!TemTabela("lembretes"))
        {
            Database.ExecuteSqlRaw("""
                create table lembretes ("id" integer primary key autoincrement not null, "pessoa_id" integer not null, "titulo" text not null,
                    "conteudo" text, "quando" text not null, "repetir" text not null, "tocado_ate" text, "adiado_ate" text,
                    "created_at" text, "updated_at" text, "deleted_at" text, "excluido_por_id" integer,
                    foreign key ("pessoa_id") references pessoas ("id") on delete cascade);
                create index "IX_lembretes_pessoa_id" on lembretes ("pessoa_id");
                """);
        }

        if (!TemColuna("pessoas", "tema"))
        {
            Database.ExecuteSqlRaw("alter table pessoas add column tema text null");
        }

        if (!TemTabela("post_its"))
        {
            Database.ExecuteSqlRaw("""
                create table post_its ("id" integer primary key autoincrement not null, "pessoa_id" integer not null, "texto" text not null,
                    "cor" text not null, "created_at" text, "updated_at" text, "deleted_at" text, "excluido_por_id" integer,
                    foreign key ("pessoa_id") references pessoas ("id") on delete cascade);
                create index "IX_post_its_pessoa_id" on post_its ("pessoa_id");
                """);
        }

        // Sprint semanal: o que cada pessoa tem em cada sprint (uma por semana, de segunda a domingo).
        if (!TemTabela("planos_sprint"))
        {
            Database.ExecuteSqlRaw("""
                create table planos_sprint ("id" integer primary key autoincrement not null, "sprint_id" integer not null,
                    "pessoa_id" integer not null, "texto" text not null, "situacao" text not null default 'Parado', "created_at" text, "updated_at" text,
                    "deleted_at" text, "excluido_por_id" integer,
                    foreign key ("sprint_id") references sprints ("id") on delete cascade,
                    foreign key ("pessoa_id") references pessoas ("id") on delete cascade);
                create index "IX_planos_sprint_sprint_id_pessoa_id" on planos_sprint ("sprint_id", "pessoa_id");
                create index "IX_planos_sprint_pessoa_id" on planos_sprint ("pessoa_id");
                """);
        }

        // A primeira versão (de 21/11/2026) tinha um texto por pessoa; agora são várias tarefas, com exclusão lógica.
        if (!TemColuna("planos_sprint", "deleted_at"))
        {
            Database.ExecuteSqlRaw("""
                alter table planos_sprint add column deleted_at text null;
                alter table planos_sprint add column excluido_por_id integer null;
                drop index if exists "IX_planos_sprint_sprint_id_pessoa_id";
                create index "IX_planos_sprint_sprint_id_pessoa_id" on planos_sprint ("sprint_id", "pessoa_id");
                """);
        }

        // O item da sprint era feito/não feito (coluna feito, de 21/11/2026); virou um status, com texto livre.
        if (!TemColuna("planos_sprint", "situacao"))
        {
            Database.ExecuteSqlRaw("alter table planos_sprint add column situacao text not null default 'Parado'");
            if (TemColuna("planos_sprint", "feito"))
            {
                Database.ExecuteSqlRaw("update planos_sprint set situacao = 'Feito' where feito = 1");
            }
        }

        if (!TemColuna("tarefas", "tags"))
        {
            Database.ExecuteSqlRaw("alter table tarefas add column tags text not null default '[]'");
            Database.ExecuteSqlRaw("alter table tarefas add column checklist text not null default '[]'");
        }

        if (!TemColuna("tarefas", "descricao"))
        {
            Database.ExecuteSqlRaw("alter table tarefas add column descricao text null");
        }

        if (!TemColuna("tarefas", "criador_id"))
        {
            Database.ExecuteSqlRaw("""
                alter table tarefas add column criador_id integer null references pessoas ("id") on delete set null;
                create index if not exists "IX_tarefas_criador_id" on tarefas ("criador_id");
                """);
        }

        // Tarefas antigas: o criador é quem assinou a linha automática de abertura (quando ela tem autor).
        Database.ExecuteSqlRaw("""
            update tarefas set criador_id = (
                select m.autor_id from mensagens m
                where m.tarefa_id = tarefas.id and m.tipo = 'evento'
                  and m.texto in ('Tarefa aberta.', 'Tarefa aberta a partir de um e-mail.')
                  and m.autor_id is not null
                order by m.id limit 1)
            where criador_id is null
            """);

        // Ferramentas de planejamento, uma vez só (user_version < 1): senão uma permissão que o admin
        // tirou voltaria a cada inicialização. Todo papel ganha o padrão novo; os extras, só o Gestor.
        if (VersaoDoBanco() < 1)
        {
            var planejamento = Papel.Padrao.Where(p => p.Split('.')[0] is "planner" or "lembretes").ToList();
            AcrescentarPermissoes(papel => papel.Nome == "Gestor" ? [.. planejamento, .. Papel.ExtrasDoGestor] : planejamento);
            Database.ExecuteSqlRaw("pragma user_version = 1");
        }

        // Post-its, uma vez só (user_version < 2), pelo mesmo motivo: todo papel ganha postits.usar.
        if (VersaoDoBanco() < 2)
        {
            AcrescentarPermissoes(_ => ["postits.usar"]);
            Database.ExecuteSqlRaw("pragma user_version = 2");
        }

        // Quadros e colunas por projeto. Projeto sem quadro continua com o quadro de sempre (os seis status).
        if (!TemTabela("quadros"))
        {
            Database.ExecuteSqlRaw("""
                create table quadros ("id" integer primary key autoincrement not null, "projeto_id" integer not null, "nome" text not null,
                    "token_de_email" text null, "status_do_email" text not null, "created_at" text, "updated_at" text, "deleted_at" text, "excluido_por_id" integer,
                    foreign key ("projeto_id") references projetos ("id") on delete cascade);
                create index "IX_quadros_projeto_id" on quadros ("projeto_id");
                create unique index "IX_quadros_token_de_email" on quadros ("token_de_email");
                create table colunas ("id" integer primary key autoincrement not null, "quadro_id" integer not null, "titulo" text not null,
                    "status" text not null, "ordem" integer not null, "created_at" text, "updated_at" text, "deleted_at" text, "excluido_por_id" integer,
                    foreign key ("quadro_id") references quadros ("id") on delete cascade);
                create unique index "IX_colunas_quadro_id_status" on colunas ("quadro_id", "status") where deleted_at is null;
                """);
        }

        // Cada quadro com as suas tarefas e colunas livres (várias podem contar como o mesmo status).
        if (!TemColuna("tarefas", "quadro_id"))
        {
            Database.ExecuteSqlRaw("""
                alter table tarefas add column quadro_id integer null references quadros ("id") on delete set null;
                alter table tarefas add column coluna_id integer null references colunas ("id") on delete set null;
                create index "IX_tarefas_quadro_id" on tarefas ("quadro_id");
                create index "IX_tarefas_coluna_id" on tarefas ("coluna_id");
                drop index if exists "IX_colunas_quadro_id_status";
                create index if not exists "IX_colunas_quadro_id" on colunas ("quadro_id");
                """);
            EncaixarTarefasSemQuadro();
        }

        // Projeto sem quadro (os de antes dos quadros) ganha o "Principal", com as tarefas dele.
        var semQuadro = Projetos.Where(p => !Quadros.Any(q => q.ProjetoId == p.Id)).Select(p => p.Id).ToList();
        if (semQuadro.Count > 0)
        {
            Quadros.AddRange(semQuadro.Select(id => Quadro.Novo(id, "Principal")));
            SaveChanges();
            EncaixarTarefasSemQuadro();
        }

        // Entrar com e-mail e senha, para quem não tem passkey.
        if (!TemColuna("pessoas", "senha_hash"))
        {
            Database.ExecuteSqlRaw("alter table pessoas add column senha_hash text null");
        }

        // Bloco do planner que avisa: o aviso fica no bloco e o alarme é um lembrete ligado a ele.
        if (!TemColuna("blocos_planner", "avisar_minutos_antes"))
        {
            Database.ExecuteSqlRaw("""
                alter table blocos_planner add column avisar_minutos_antes integer null;
                alter table lembretes add column bloco_do_planner_id integer null references blocos_planner ("id") on delete set null;
                create index "IX_lembretes_bloco_do_planner_id" on lembretes ("bloco_do_planner_id");
                """);
        }

        if (!TemColuna("post_its", "titulo"))
        {
            Database.ExecuteSqlRaw("alter table post_its add column titulo text null");
        }

        // O Assistente (LLM), as notificações de marcação e os times das diretrizes: as tabelas saem do próprio modelo, como o EnsureCreated faria.
        foreach (var tabela in new[] { "configuracao_da_llm", "conversas_do_assistente", "mensagens_do_assistente", "notificacoes", "diretriz_time" }.Where(t => !TemTabela(t)))
        {
            CriarTabelaDoModelo(tabela);
        }

        // A triagem virou uma lista fixa no código (Tarefa.Triagens). Fica por último: refaz tarefas com todas as colunas acima.
        if (TemTabela("triagens"))
        {
            TrocarTriagemPeloNome();
        }

        // Nomes antigos das triagens → nome do quadrante (urgente/importante).
        Database.ExecuteSqlRaw("""
            update tarefas set triagem = case triagem
                when 'Emergência' then 'Urgente + Importante'
                when 'Urgência' then 'Urgente + Não importante'
                when 'Importante' then 'Não urgente + Importante'
                when 'Não urgente' then 'Não urgente + Não importante'
                else triagem end
            where triagem in ('Emergência', 'Urgência', 'Importante', 'Não urgente')
            """);

        // "Aberta" deixou de existir: a tarefa ainda não começada é "A fazer".
        Database.ExecuteSqlRaw("update tarefas set status = 'A fazer' where status = 'Aberta'");
    }

    /// <summary>O create table (e os índices) de uma tabela, tirados do esquema que o EnsureCreated geraria.</summary>
    private void CriarTabelaDoModelo(string tabela)
    {
        var script = Database.GenerateCreateScript().Split(";", StringSplitOptions.TrimEntries);
        foreach (var comando in script.Where(c => c.StartsWith($"CREATE TABLE \"{tabela}\" (") || c.StartsWith("CREATE") && c.Contains($" ON \"{tabela}\" ")))
        {
            Database.ExecuteSqlRaw(comando);
        }
    }

    /// <summary>
    /// A tarefa passa a guardar o nome da triagem: o título antigo, se ele está na lista; senão o nível das caixas
    /// urgente/importante (que decidiam o quadrante). Somem a tabela triagens e as colunas triagem_id, urgente e importante.
    /// </summary>
    // EF1002: o SQL montado aqui só leva nomes de colunas e triagens do próprio código, nada que o usuário digite.
#pragma warning disable EF1002
    private void TrocarTriagemPeloNome()
    {
        string Marcada(string coluna) => TemColuna("tarefas", coluna) ? $"{coluna} = 1" : "0";
        var (urgente, importante) = (Marcada("urgente"), Marcada("importante"));
        string Nome(bool u, bool i) => Tarefa.Triagens.Single(n => n.Urgente == u && n.Importante == i).Nome;
        var antigos = new Dictionary<string, string>
        {
            ["Emergência"] = Nome(true, true),
            ["Urgência"] = Nome(true, false),
            ["Importante"] = Nome(false, true),
            ["Não urgente"] = Nome(false, false),
        };
        var nomes = string.Join(", ", antigos.Keys.Select(n => $"'{n}'"));
        var mapa = string.Join(" ", antigos.Select(p => $"when '{p.Key}' then '{p.Value}'"));
        // O SQLite não apaga coluna presa numa chave estrangeira: a tabela é refeita pelo esquema do modelo.
        var script = Database.GenerateCreateScript().Split(";", StringSplitOptions.TrimEntries);
        var criarTabela = script.Single(c => c.StartsWith("CREATE TABLE \"tarefas\" ("));
        var indices = script.Where(c => c.StartsWith("CREATE INDEX") && c.Contains(" ON \"tarefas\" ")).ToList();

        // pragma foreign_keys só muda fora de transação e vale por conexão: a mesma conexão vai até o fim.
        Database.OpenConnection();
        try
        {
            Database.ExecuteSqlRaw("pragma foreign_keys = off");
            using var transacao = Database.BeginTransaction();
            Database.ExecuteSqlRaw("alter table tarefas add column triagem text null");
            Database.ExecuteSqlRaw($"""
                update tarefas set triagem = coalesce(
                    (select case titulo {mapa} end from triagens where triagens.id = tarefas.triagem_id and titulo in ({nomes})),
                    case when {urgente} and {importante} then '{Nome(true, true)}' when {urgente} then '{Nome(true, false)}'
                         when {importante} then '{Nome(false, true)}' when triagem_id is not null then '{Nome(false, false)}' end)
                """);
            Database.ExecuteSqlRaw(criarTabela.Replace("CREATE TABLE \"tarefas\" (", "CREATE TABLE \"tarefas_nova\" ("));
            var colunas = string.Join(", ", Database.SqlQuery<string>(
                $"select '\"' || name || '\"' as Value from pragma_table_info('tarefas_nova') where name in (select name from pragma_table_info('tarefas'))").ToList());
            Database.ExecuteSqlRaw($"insert into tarefas_nova ({colunas}) select {colunas} from tarefas");
            Database.ExecuteSqlRaw("drop table tarefas; alter table tarefas_nova rename to tarefas; drop table triagens");
            indices.ForEach(i => Database.ExecuteSqlRaw(i));
            transacao.Commit();
        }
        finally
        {
            Database.ExecuteSqlRaw("pragma foreign_keys = on");
            Database.CloseConnection();
        }

#pragma warning restore EF1002
        // Saíram da matriz: a aba Triagem e as Ausências (a tabela ausencias fica nos bancos antigos, sem uso, para não perder dados). As chaves não ficam sobrando nos papéis.
        foreach (var papel in Papeis.IgnoreQueryFilters().ToList())
        {
            papel.Permissoes = [.. (papel.Permissoes ?? []).Where(p => !p.StartsWith("triagens.") && !p.StartsWith("ausencias."))];
        }
        SaveChanges();
    }
}

/// <summary>Datas como o Laravel grava os casts "date": "2026-11-18 00:00:00".</summary>
public class ConversorData() : ValueConverter<DateOnly, string>(
    d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + " 00:00:00",
    s => DateOnly.ParseExact(s.Substring(0, 10), "yyyy-MM-dd", CultureInfo.InvariantCulture));

/// <summary>Data e hora como o Laravel grava: "2026-11-18 14:05:00", no fuso do sistema.</summary>
public class ConversorDataHora() : ValueConverter<DateTime, string>(
    d => d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
    s => DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.None));

/// <summary>Hora sem data: "09:30:00".</summary>
public class ConversorHora() : ValueConverter<TimeOnly, string>(
    h => h.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
    s => TimeOnly.ParseExact(s, "HH:mm:ss", CultureInfo.InvariantCulture));

/// <summary>Colunas JSON com lista de textos (permissões, escopos, nomes de anexos).</summary>
public class ConversorLista() : ValueConverter<List<string>, string>(
    l => JsonSerializer.Serialize(l, (JsonSerializerOptions?)null),
    s => JsonSerializer.Deserialize<List<string>>(s, (JsonSerializerOptions?)null) ?? new List<string>());

public class ComparadorLista() : ValueComparer<List<string>>(
    (a, b) => a == null ? b == null : b != null && a.SequenceEqual(b),
    l => l.Aggregate(0, (h, v) => HashCode.Combine(h, v.GetHashCode())),
    l => l.ToList());
