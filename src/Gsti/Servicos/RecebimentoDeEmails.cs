using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using Gsti.Dados;
using Gsti.Infra;
using Gsti.Modelos;
using Gsti.Servicos.Email;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Gsti.Servicos;

/// <summary>O tipo de um arquivo pelo conteúdo, não pelo que foi declarado (o finfo do PHP).</summary>
public static class TipoDeArquivo
{
    // shortcut: só as assinaturas que mudam algo na tela (imagens abrem no navegador) e as comuns; o resto é octet-stream.
    public static string Detectar(byte[] conteudo)
    {
        bool Comeca(string assinatura) => conteudo.AsSpan().StartsWith(Encoding.Latin1.GetBytes(assinatura));

        if (Comeca("\x89PNG\r\n\x1a\n")) return "image/png";
        if (Comeca("\xFF\xD8\xFF")) return "image/jpeg";
        if (Comeca("GIF87a") || Comeca("GIF89a")) return "image/gif";
        if (Comeca("RIFF") && conteudo.Length >= 12 && Encoding.ASCII.GetString(conteudo, 8, 4) == "WEBP") return "image/webp";
        if (Comeca("%PDF-")) return "application/pdf";
        if (Comeca("PK\x03\x04")) return "application/zip";
        if (Array.IndexOf(conteudo, (byte)0) >= 0) return "application/octet-stream";

        try
        {
            var texto = new UTF8Encoding(false, true).GetString(conteudo, 0, Math.Min(conteudo.Length, 4096)).TrimStart();
            return texto.StartsWith('<') && System.Text.RegularExpressions.Regex.IsMatch(texto, "<(html|head|body|script|div|p|!doctype)", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                ? "text/html" : "text/plain";
        }
        catch (DecoderFallbackException)
        {
            return "application/octet-stream";
        }
    }
}

/// <summary>
/// Traz os e-mails das caixas conectadas e decide o destino de cada um, pela impressão (sha256 do Message-ID):
/// já está numa tarefa → não entra de novo; resposta de conversa que já é tarefa → entra direto nela;
/// conversa reprovada → fica de fora; senão, espera revisão na aba E-mails.
/// </summary>
public class RecebimentoDeEmails(Banco banco, LeitorDeEml leitor, Disco disco, ContasOAuth contas, IServiceProvider servicos, ILogger<RecebimentoDeEmails> log)
{
    /// <summary>"Buscar agora" e a busca agendada não leem a mesma caixa ao mesmo tempo.</summary>
    // shortcut: trava dentro do processo (a busca agendada roda no mesmo processo do site); usar uma trava no banco se o comando de terminal passar a rodar junto.
    private static readonly ConcurrentDictionary<int, SemaphoreSlim> Travas = new();

    /// <summary>E-mails brutos já em mãos, pela impressão: os anexos saem deles.</summary>
    private readonly Dictionary<string, byte[]?> _brutos = new();

    public ICaixaDeEmail Caixa(Conexao conexao) => conexao.Provedor == "google"
        ? servicos.GetRequiredService<Gmail>()
        : servicos.GetRequiredService<Outlook>();

    /// <summary>Lê as novidades de uma conexão. Devolve quantos e-mails novos foram registrados.</summary>
    public async Task<int> Buscar(Conexao conexao)
    {
        if (!conexao.BuscaEmails())
        {
            return 0;
        }

        var trava = Travas.GetOrAdd(conexao.Id, _ => new SemaphoreSlim(1, 1));
        if (!await trava.WaitAsync(0))
        {
            return 0;
        }

        try
        {
            return await BuscarSemConcorrencia(conexao);
        }
        finally
        {
            trava.Release();
        }
    }

    private async Task<int> BuscarSemConcorrencia(Conexao conexao)
    {
        var token = await contas.TokenDeAcesso(conexao);
        if (token is null)
        {
            conexao.ErroDeBusca = "O acesso à conta venceu. Conecte a conta de novo.";
            banco.SaveChanges();
            return 0;
        }

        Novidades novidades;
        var registrados = 0;
        try
        {
            var caixa = Caixa(conexao);
            novidades = await caixa.NovidadesDesde(token, conexao.Pasta!, conexao.Cursor);
            foreach (var mensagem in novidades.Mensagens)
            {
                registrados += await Registrar(conexao, caixa, token, mensagem) ? 1 : 0;
            }
            registrados += await CompletarConversas(conexao, caixa, token);
        }
        catch (ErroDoProvedor erro)
        {
            var recusado = erro.Status is 401 or 403;
            if (!recusado)
            {
                log.LogError(erro, "Erro do provedor ao buscar e-mails da conexão {Id}", conexao.Id);
            }
            conexao.ErroDeBusca = recusado
                ? "O provedor recusou o acesso. Conecte a conta de novo."
                : $"O provedor respondeu com erro ({erro.Status}). A próxima busca tenta de novo.";
            banco.SaveChanges();
            return 0;
        }
        catch (Exception erro) when (erro is HttpRequestException or TaskCanceledException)
        {
            conexao.ErroDeBusca = "Não foi possível falar com o provedor. A próxima busca tenta de novo.";
            banco.SaveChanges();
            return 0;
        }

        // O cursor só anda depois de tudo registrado: se algo falhar no meio, a próxima busca relê o trecho.
        conexao.Cursor = novidades.Cursor;
        conexao.BuscadoEm = Relogio.Agora;
        conexao.ErroDeBusca = null;
        banco.SaveChanges();
        return registrados;
    }

    /// <summary>
    /// Aprovar: cria uma tarefa com a conversa inteira, em ordem cronológica. O e-mail mais antigo entra
    /// completo; os outros, só com o texto novo de cada resposta.
    /// </summary>
    public async Task<Tarefa> Aprovar(EmailRecebido email, Action<Tarefa> preencher)
    {
        var conversa = PendentesDaConversa(email).Append(email)
            .OrderBy(e => e.RecebidoEm ?? DateTime.MaxValue).ThenBy(e => e.Id)
            .ToList();
        var primeiro = conversa[0];
        conversa.RemoveAt(0);

        // Os anexos não ficam guardados enquanto o e-mail espera revisão: baixa de novo, antes de abrir a
        // transação, só os que têm algum.
        foreach (var item in conversa.Append(primeiro))
        {
            if (item.Anexos is { Count: > 0 } && !_brutos.ContainsKey(item.Impressao))
            {
                _brutos[item.Impressao] = await Baixar(item);
            }
        }

        await using var transacao = await banco.Database.BeginTransactionAsync();
        var tarefa = new Tarefa { Abertura = Relogio.Hoje };
        preencher(tarefa);
        banco.Tarefas.Add(tarefa);
        banco.SaveChanges();

        await GravarMensagem(primeiro, tarefa, primeiro.Corpo);
        primeiro.Situacao = EmailRecebido.Aprovado;
        primeiro.TarefaId = tarefa.Id;
        Salvar(primeiro); // o que chega pelo endereço de um quadro ainda não está no banco

        foreach (var resposta in conversa)
        {
            await Destinar(resposta);
        }

        banco.RegistrarEvento(tarefa.Id, "Tarefa aberta a partir de um e-mail.");
        await transacao.CommitAsync();
        return tarefa;
    }

    /// <summary>Reprovar: o e-mail e o resto da conversa ficam de fora, inclusive o que chegar depois.</summary>
    public void Reprovar(EmailRecebido email)
    {
        email.Situacao = EmailRecebido.Reprovado;
        foreach (var outro in PendentesDaConversa(email))
        {
            outro.Situacao = EmailRecebido.Reprovado;
        }
        banco.SaveChanges();
    }

    /// <summary>Desfaz a reprovação: a conversa volta a esperar revisão.</summary>
    public void Restaurar(EmailRecebido email)
    {
        var temConversa = !string.IsNullOrEmpty(email.ThreadId);
        banco.EmailsRecebidos
            .Where(e => e.Situacao == EmailRecebido.Reprovado)
            .Where(e => e.Id == email.Id || (temConversa && e.ConexaoId == email.ConexaoId && e.ThreadId == email.ThreadId))
            .ExecuteUpdate(s => s.SetProperty(e => e.Situacao, EmailRecebido.Pendente).SetProperty(e => e.UpdatedAt, Relogio.Agora));
    }

    /// <summary>Decide e grava a situação de um e-mail novo ou ainda pendente.</summary>
    public async Task Destinar(EmailRecebido email)
    {
        // Já está numa tarefa: chegou por outra caixa, ou veio citado dentro de um e-mail aprovado.
        var impressao = email.Impressao;
        var contido = "%" + impressao + "%";
        var tarefaId = banco.Mensagens.Where(m => m.Impressao == impressao && banco.Tarefas.Any(t => t.Id == m.TarefaId))
                           .OrderBy(m => m.Id).Select(m => (int?)m.TarefaId).FirstOrDefault()
                       ?? banco.EmailsRecebidos.Where(e => banco.Tarefas.Any(t => t.Id == e.TarefaId) && EF.Functions.Like(e.ReferenciasJson!, contido))
                           .OrderBy(e => e.Id).Select(e => e.TarefaId).FirstOrDefault();
        if (tarefaId is not null)
        {
            email.Situacao = EmailRecebido.Adicionado;
            email.TarefaId = tarefaId;
            Salvar(email);
            return;
        }

        if (TarefaDaConversa(email) is { } tarefa)
        {
            await Adicionar(email, tarefa);
            return;
        }

        // Enviado ao endereço de um quadro (voce+token@...): vira tarefa direto, sem revisão. Dentro de uma aprovação
        // (respostas da conversa) já caiu na tarefa acima.
        if (banco.Database.CurrentTransaction is null && QuadroDoEndereco(email) is { } quadro && !ConversaReprovada(email))
        {
            await Aprovar(email, tarefa => PreencherPeloQuadro(tarefa, email, quadro));
            return;
        }

        email.Situacao = ConversaReprovada(email) ? EmailRecebido.Reprovado : EmailRecebido.Pendente;
        Salvar(email);
    }

    private Quadro? QuadroDoEndereco(EmailRecebido email)
    {
        var destinatarios = $"{email.Para} {email.Cc}";
        if (!destinatarios.Contains('+')) return null;
        return banco.Quadros.Where(q => q.TokenDeEmail != null).ToList()
            .FirstOrDefault(q => destinatarios.Contains("+" + q.TokenDeEmail + "@", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Título = assunto sem "Re:"/"Fwd:" e sem os atalhos; #tag (que já existe) e @apelido (começo do e-mail de uma pessoa ativa).</summary>
    private void PreencherPeloQuadro(Tarefa tarefa, EmailRecebido email, Quadro quadro)
    {
        var tags = banco.Tarefas.Select(t => t.Tags).ToList().SelectMany(t => t).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pessoas = banco.Pessoas.Where(p => p.Situacao == Pessoa.Ativa).ToList()
            .GroupBy(p => p.Email.Split('@')[0], StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single(), StringComparer.OrdinalIgnoreCase);
        var (titulo, achadas, apelidos) = Quadro.LerAtalhos(email.TituloSugerido(), tags, pessoas.Keys);

        tarefa.Titulo = titulo == "" ? EmailRecebido.TituloAPreencher : titulo;
        tarefa.Status = quadro.StatusDoEmail;
        tarefa.ProjetoId = quadro.ProjetoId;
        tarefa.QuadroId = quadro.Id;
        tarefa.Tags = achadas;
        // Sem @apelido, fica com o dono da caixa que recebeu (senão a tarefa só seria vista por quem vê todas).
        tarefa.ResponsavelId = apelidos.Count > 0 ? pessoas[apelidos[0]].Id
            : (email.Conexao ?? banco.Conexoes.First(c => c.Id == email.ConexaoId)).PessoaId;
    }

    private void Salvar(EmailRecebido email)
    {
        if (banco.Entry(email).State == EntityState.Detached)
        {
            banco.EmailsRecebidos.Add(email);
        }
        banco.SaveChanges();
    }

    private async Task<bool> Registrar(Conexao conexao, ICaixaDeEmail caixa, string token, MensagemNaCaixa mensagem)
    {
        if (banco.EmailsRecebidos.Any(e => e.ConexaoId == conexao.Id && e.IdExterno == mensagem.Id))
        {
            return false;
        }

        // Fora da pasta escolhida (enviadas, caixa de entrada), só interessa o que é de uma conversa que já
        // está no sistema: esperando revisão ou já virou tarefa. Reprovada, não.
        if (!mensagem.NaPasta)
        {
            var daConversa = !string.IsNullOrEmpty(mensagem.ThreadId) && banco.EmailsRecebidos.Any(e =>
                e.ConexaoId == conexao.Id && e.ThreadId == mensagem.ThreadId
                && (e.Situacao == EmailRecebido.Pendente || banco.Tarefas.Any(t => t.Id == e.TarefaId)));
            if (!daConversa)
            {
                return false;
            }
        }

        var bruto = await caixa.Bruto(token, mensagem.Id);
        if (bruto is null)
        {
            return false; // apagado entre a listagem e o download
        }

        var lido = leitor.Ler(bruto);
        var impressao = EmailRecebido.CalcularImpressao(lido.MessageId, lido.DeEmail, lido.Data, lido.Corpo);

        // Cópia de uma mensagem que já está aqui (a mesma mensagem duas vezes na caixa).
        if (banco.EmailsRecebidos.Any(e => e.ConexaoId == conexao.Id && e.Impressao == impressao))
        {
            return false;
        }

        var email = new EmailRecebido
        {
            ConexaoId = conexao.Id,
            Conexao = conexao,
            IdExterno = mensagem.Id,
            ThreadId = mensagem.ThreadId,
            MessageId = lido.MessageId is null ? null : Texto.Limitar(lido.MessageId, 250, ""),
            Impressao = impressao,
            Referencias = lido.Referencias.Select(EmailRecebido.ImpressaoDoId).ToList(),
            Assunto = Texto.Limitar(lido.Assunto, 250),
            De = Texto.Limitar(lido.De, 250),
            DeEmail = lido.DeEmail is null ? null : Texto.Limitar(lido.DeEmail, 250, ""),
            Para = lido.Para,
            Cc = lido.Cc,
            RecebidoEm = lido.Data is null ? null : DateTime.Parse(lido.Data, CultureInfo.InvariantCulture),
            Corpo = lido.Corpo,
            Anexos = lido.Anexos,
        };

        _brutos[impressao] = bruto; // se entrar direto numa tarefa, os anexos saem daqui
        try
        {
            await Destinar(email);
        }
        catch (DbUpdateException erro) when (erro.InnerException is SqliteException { SqliteErrorCode: 19 })
        {
            DescartarPendentes();
            return false; // outra busca registrou o mesmo e-mail enquanto este era baixado
        }
        finally
        {
            _brutos.Remove(impressao);
        }

        return true;
    }

    /// <summary>
    /// A pasta só tem parte de cada conversa: as respostas que a pessoa enviou ficam nos Enviados. Para cada
    /// conversa pendente ainda não completada, busca as outras mensagens na caixa inteira, uma vez só.
    /// </summary>
    private async Task<int> CompletarConversas(Conexao conexao, ICaixaDeEmail caixa, string token)
    {
        var conversas = banco.EmailsRecebidos
            .Where(e => e.ConexaoId == conexao.Id && e.Situacao == EmailRecebido.Pendente && !e.ConversaCompleta && e.ThreadId != null)
            .Select(e => e.ThreadId!).Distinct().ToList();

        var registrados = 0;
        foreach (var threadId in conversas)
        {
            foreach (var mensagem in await caixa.Conversa(token, threadId))
            {
                registrados += await Registrar(conexao, caixa, token, mensagem) ? 1 : 0;
            }
            banco.EmailsRecebidos.Where(e => e.ConexaoId == conexao.Id && e.ThreadId == threadId)
                .ExecuteUpdate(s => s.SetProperty(e => e.ConversaCompleta, true).SetProperty(e => e.UpdatedAt, Relogio.Agora));
            foreach (var carregado in banco.ChangeTracker.Entries<EmailRecebido>().Where(e => e.Entity.ConexaoId == conexao.Id && e.Entity.ThreadId == threadId))
            {
                carregado.Entity.ConversaCompleta = true;
                carregado.State = EntityState.Unchanged;
            }
        }

        return registrados;
    }

    /// <summary>Responde a uma conversa que já é tarefa: pela conversa no provedor ou pelas referências do e-mail.</summary>
    private Tarefa? TarefaDaConversa(EmailRecebido email)
    {
        int? tarefaId = null;
        if (!string.IsNullOrEmpty(email.ThreadId))
        {
            tarefaId = banco.EmailsRecebidos
                .Where(e => e.ConexaoId == email.ConexaoId && e.ThreadId == email.ThreadId && banco.Tarefas.Any(t => t.Id == e.TarefaId)) // tarefa excluída não puxa mais a conversa
                .OrderBy(e => e.Id).Select(e => e.TarefaId).FirstOrDefault();
        }

        var referencias = email.Referencias;
        if (tarefaId is null && referencias.Count > 0)
        {
            tarefaId = banco.Mensagens.Where(m => referencias.Contains(m.Impressao!) && banco.Tarefas.Any(t => t.Id == m.TarefaId))
                           .OrderBy(m => m.Id).Select(m => (int?)m.TarefaId).FirstOrDefault()
                       ?? banco.EmailsRecebidos.Where(e => referencias.Contains(e.Impressao) && banco.Tarefas.Any(t => t.Id == e.TarefaId))
                           .OrderBy(e => e.Id).Select(e => e.TarefaId).FirstOrDefault();
        }

        return tarefaId is null ? null : banco.Tarefas.FirstOrDefault(t => t.Id == tarefaId);
    }

    private bool ConversaReprovada(EmailRecebido email)
    {
        var reprovados = banco.EmailsRecebidos.Where(e => e.Situacao == EmailRecebido.Reprovado && (email.Id == 0 || e.Id != email.Id));

        if (!string.IsNullOrEmpty(email.ThreadId) && reprovados.Any(e => e.ConexaoId == email.ConexaoId && e.ThreadId == email.ThreadId))
        {
            return true;
        }

        var referencias = email.Referencias;
        return referencias.Count > 0 && reprovados.Any(e => referencias.Contains(e.Impressao));
    }

    /// <summary>Entra na conversa da tarefa só o que foi escrito nesta resposta, com a data do e-mail.</summary>
    private async Task Adicionar(EmailRecebido email, Tarefa tarefa)
    {
        var propria = banco.Database.CurrentTransaction is null ? await banco.Database.BeginTransactionAsync() : null;
        await GravarMensagem(email, tarefa, leitor.TextoNovo(email.Corpo));
        email.Situacao = EmailRecebido.Adicionado;
        email.TarefaId = tarefa.Id;
        Salvar(email);
        if (propria is not null)
        {
            await propria.CommitAsync();
            await propria.DisposeAsync();
        }
    }

    /// <summary>Grava o e-mail na conversa da tarefa, com o remetente, a data e a impressão dele.</summary>
    private async Task GravarMensagem(EmailRecebido email, Tarefa tarefa, string texto)
    {
        var limpo = texto.Trim();
        var mensagem = new Mensagem
        {
            TarefaId = tarefa.Id,
            Tipo = Mensagem.TipoMensagem,
            AutorId = banco.AutorIdDoEmail(email),
            AutorNome = string.IsNullOrEmpty(email.De) ? null : Texto.Limitar(email.De, 117),
            Texto = Texto.Limitar(limpo == "" ? "(e-mail sem texto)" : limpo, EmailRecebido.MaximoDeTexto - 3),
            Impressao = email.Impressao,
            CreatedAt = email.RecebidoEm,
        };
        banco.Mensagens.Add(mensagem);
        banco.SaveChanges();

        await AnexarArquivos(email, mensagem, tarefa);
        SolicitarAdicao(email, tarefa);
    }

    /// <summary>
    /// Os arquivos do e-mail viram anexos da mensagem, como os do chat. Arquivo idêntico a outro que já está
    /// na tarefa (a mesma imagem reanexada no histórico de cada resposta) não entra de novo.
    /// </summary>
    private async Task AnexarArquivos(EmailRecebido email, Mensagem mensagem, Tarefa tarefa)
    {
        if (email.Anexos is not { Count: > 0 })
        {
            return;
        }

        var bruto = _brutos.TryGetValue(email.Impressao, out var guardado) ? guardado : await Baixar(email);
        if (bruto is null)
        {
            banco.RegistrarEvento(tarefa.Id, "Os anexos do e-mail de " + (string.IsNullOrEmpty(email.De) ? "remetente desconhecido" : email.De)
                + (email.RecebidoEm is { } quando ? " de " + quando.ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture) : "") + " não puderam ser baixados.");
            return;
        }

        var naTarefa = banco.Anexos.Where(a => a.Mensagem!.TarefaId == tarefa.Id && a.Impressao != null).Select(a => a.Impressao!).ToHashSet();
        foreach (var arquivo in leitor.Arquivos(bruto))
        {
            var impressao = Texto.Sha256(arquivo.Conteudo);
            if (!naTarefa.Add(impressao))
            {
                continue;
            }

            // No disco, nome sorteado e sem extensão, como os anexos do chat.
            var caminho = Anexo.PastaDaTarefa(tarefa.Id) + "/" + Texto.Aleatorio(40);
            disco.Gravar(caminho, arquivo.Conteudo);
            mensagem.Anexos.Add(new Anexo
            {
                Nome = Texto.Limitar(arquivo.Nome, 200, ""),
                Caminho = caminho,
                // Tipo detectado pelo conteúdo, não o declarado no e-mail (que pode mentir).
                Tipo = Texto.Limitar(TipoDeArquivo.Detectar(arquivo.Conteudo), 100, ""),
                Tamanho = arquivo.Conteudo.Length,
                Impressao = impressao,
            });
        }
        banco.SaveChanges();
    }

    /// <summary>O e-mail em formato bruto, baixado de novo da caixa; null se não der (acesso vencido, apagado).</summary>
    private async Task<byte[]?> Baixar(EmailRecebido email)
    {
        var conexao = email.Conexao ?? banco.Conexoes.Find(email.ConexaoId);
        var token = conexao is null ? null : await contas.TokenDeAcesso(conexao);
        if (token is null)
        {
            return null;
        }

        try
        {
            return await Caixa(conexao!).Bruto(token, email.IdExterno);
        }
        catch (Exception erro)
        {
            log.LogError(erro, "Não foi possível baixar o e-mail {Id}", email.Id);
            return null;
        }
    }

    /// <summary>
    /// Quem participa de uma conversa que virou tarefa (De, Para e Cc) e ainda não está no sistema vira uma
    /// solicitação de adição na aba Pessoas. Recusada, é apagada e volta se a pessoa aparecer de novo.
    /// </summary>
    private void SolicitarAdicao(EmailRecebido email, Tarefa tarefa)
    {
        var papel = banco.PapeisEmOrdem().FirstOrDefault()?.Nome;
        if (papel is null)
        {
            return; // sem papéis cadastrados não dá para criar a solicitação
        }

        // O dono da caixa já está no sistema, mesmo que o e-mail da conta seja outro.
        var conexao = email.Conexao ?? banco.Conexoes.Find(email.ConexaoId);
        var dono = conexao is null ? null : banco.Pessoas.FirstOrDefault(p => p.Id == conexao.PessoaId);
        var donos = new[] { conexao?.Email, dono?.Email }.Where(e => !string.IsNullOrEmpty(e)).Select(e => e!.ToLowerInvariant()).ToList();

        foreach (var (endereco, nome) in email.Participantes())
        {
            if (donos.Contains(endereco) || endereco.Length > 255 || banco.Pessoas.Any(p => p.Email.ToLower() == endereco))
            {
                continue;
            }

            var pessoa = new Pessoa
            {
                Nome = Texto.Limitar(nome ?? endereco[..endereco.IndexOf('@')], 120, ""),
                Email = endereco,
                Papel = papel,
                Situacao = Pessoa.Pendente,
                Admin = false,
                Origem = "E-mail da tarefa " + tarefa.Numero(),
            };
            banco.Pessoas.Add(pessoa);
            try
            {
                banco.SaveChanges();
            }
            catch (DbUpdateException erro) when (erro.InnerException is SqliteException { SqliteErrorCode: 19 })
            {
                banco.Entry(pessoa).State = EntityState.Detached; // criada ao mesmo tempo por outra busca
            }
        }
    }

    /// <summary>
    /// Os outros e-mails pendentes ligados a este: a mesma conversa na mesma caixa, a mesma mensagem em
    /// outra caixa, e respostas a ele ou mensagens a que ele responde.
    /// </summary>
    private List<EmailRecebido> PendentesDaConversa(EmailRecebido email)
    {
        var impressao = email.Impressao;
        var contido = "%" + impressao + "%";
        var referencias = email.Referencias;
        var temConversa = !string.IsNullOrEmpty(email.ThreadId);

        return banco.EmailsRecebidos
            .Where(e => e.Situacao == EmailRecebido.Pendente && e.Id != email.Id)
            .Where(e => e.Impressao == impressao
                        || EF.Functions.Like(e.ReferenciasJson!, contido)
                        || referencias.Contains(e.Impressao)
                        || (temConversa && e.ConexaoId == email.ConexaoId && e.ThreadId == email.ThreadId))
            .OrderBy(e => e.RecebidoEm).ThenBy(e => e.Id)
            .ToList();
    }

    /// <summary>Tira do contexto o que ficou por gravar numa tentativa que falhou.</summary>
    private void DescartarPendentes()
    {
        foreach (var entrada in banco.ChangeTracker.Entries().Where(e => e.State == EntityState.Added).ToList())
        {
            entrada.State = EntityState.Detached;
        }
    }
}
