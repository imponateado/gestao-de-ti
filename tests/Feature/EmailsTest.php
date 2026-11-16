<?php

namespace Tests\Feature;

use App\Models\Anexo;
use App\Models\Conexao;
use App\Models\EmailRecebido;
use App\Models\Mensagem;
use App\Models\Pessoa;
use App\Models\Tarefa;
use App\Services\LeitorDeEml;
use App\Services\RecebimentoDeEmails;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Illuminate\Support\Facades\Storage;
use Tests\TestCase;

class EmailsTest extends TestCase
{
    use RefreshDatabase;

    private const GMAIL = 'https://gmail.googleapis.com/gmail/v1/users/me';

    private const GRAPH = 'https://graph.microsoft.com/v1.0/me';

    /** Mensagens que a caixa falsa do Gmail entrega em formato bruto, por id. */
    private array $brutos = [];

    /** Ids cujo download foi pedido. */
    private array $baixados = [];

    /** O que a caixa falsa do Gmail responde agora (ver fingirGmail). */
    private array $gmailFalso = [];

    private bool $gmailFingido = false;

    /** Conversas (threads) da caixa falsa do Gmail: id da conversa => mensagens dela. */
    private array $conversas = [];

    /** Conversas pedidas à caixa falsa. */
    private array $conversasPedidas = [];

    private Pessoa $eu;

    protected function setUp(): void
    {
        parent::setUp();
        $this->eu = $this->entrarComo();
    }

    private function eml(string $messageId, string $assunto, string $corpo, array $extra = []): string
    {
        $cabecalhos = [
            'From' => $extra['from'] ?? '=?UTF-8?Q?Jo=C3=A3o_Cliente?= <joao@cliente.com>',
            'To' => $extra['to'] ?? 'Admin <admin@teste.com>',
            'Subject' => $assunto,
            'Date' => $extra['date'] ?? 'Thu, 12 Nov 2026 12:30:00 +0000',
            'Message-ID' => "<{$messageId}>",
        ];
        if (isset($extra['cc'])) {
            $cabecalhos['Cc'] = $extra['cc'];
        }
        if (isset($extra['responde'])) {
            $cabecalhos['In-Reply-To'] = "<{$extra['responde']}>";
            $cabecalhos['References'] = implode(' ', array_map(fn ($id) => "<{$id}>", (array) ($extra['referencias'] ?? $extra['responde'])));
        }

        $texto = '';
        foreach ($cabecalhos as $nome => $valor) {
            $texto .= "{$nome}: {$valor}\r\n";
        }

        $corpo = str_replace("\n", "\r\n", $corpo);
        if (empty($extra['anexos'])) {
            return $texto."MIME-Version: 1.0\r\nContent-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n{$corpo}\r\n";
        }

        // Com anexos: multipart/mixed, cada arquivo em base64.
        $mime = $texto."MIME-Version: 1.0\r\nContent-Type: multipart/mixed; boundary=\"limite\"\r\n\r\n"
            ."--limite\r\nContent-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n{$corpo}\r\n";
        foreach ($extra['anexos'] as [$nome, $tipo, $conteudo]) {
            $mime .= "--limite\r\nContent-Type: {$tipo}; name=\"{$nome}\"\r\nContent-Disposition: attachment; filename=\"{$nome}\"\r\n"
                ."Content-Transfer-Encoding: base64\r\n\r\n".chunk_split(base64_encode($conteudo))."\r\n";
        }

        return $mime."--limite--\r\n";
    }

    private function gmail(array $extra = []): Conexao
    {
        return $this->eu->conexoes()->create($extra + [
            'provedor' => 'google', 'id_externo' => 'g-1', 'email' => 'eu@gmail.com',
            'token' => 'token', 'expira_em' => now()->addHour(), 'escopos' => Conexao::ESCOPOS['google'],
            'pasta' => 'Label_1', 'pasta_nome' => 'GSTI',
        ]);
    }

    /**
     * Caixa do Gmail falsa: $listagem responde à primeira busca e $historico ao histórico.
     */
    private function fingirGmail(array $listagem = [], ?array $historico = null, string $historyId = '500'): void
    {
        // A caixa falsa lê estes valores a cada pedido: chamar de novo troca o que ela responde.
        $this->gmailFalso = compact('listagem', 'historico', 'historyId');
        if ($this->gmailFingido) {
            return;
        }
        $this->gmailFingido = true;

        Http::fake(function (Request $request) {
            ['listagem' => $listagem, 'historico' => $historico, 'historyId' => $historyId] = $this->gmailFalso;
            $url = $request->url();
            if (str_starts_with($url, self::GMAIL.'/profile')) {
                return Http::response(['historyId' => $historyId]);
            }
            if (str_starts_with($url, self::GMAIL.'/labels')) {
                return Http::response(['labels' => [
                    ['id' => 'INBOX', 'name' => 'INBOX', 'type' => 'system'],
                    ['id' => 'Label_2', 'name' => 'Pessoal', 'type' => 'user'],
                    ['id' => 'Label_1', 'name' => 'GSTI', 'type' => 'user'],
                ]]);
            }
            if (preg_match('#/threads/([^/?]+)#', $url, $conversa)) {
                $this->conversasPedidas[] = $conversa[1];

                return Http::response(['messages' => $this->conversas[$conversa[1]] ?? []]);
            }
            if (str_starts_with($url, self::GMAIL.'/history')) {
                return $historico === null ? Http::response([], 404) : Http::response($historico + ['historyId' => $historyId]);
            }
            if (preg_match('#/messages/([^/?]+)\?format=raw#', $url, $id)) {
                $this->baixados[] = $id[1];

                return isset($this->brutos[$id[1]])
                    ? Http::response(['raw' => rtrim(strtr(base64_encode($this->brutos[$id[1]]), '+/', '-_'), '=')])
                    : Http::response([], 404);
            }
            if (str_starts_with($url, self::GMAIL.'/messages')) {
                return Http::response(['messages' => $listagem]);
            }

            return Http::response([], 500);
        });
    }

    private function buscar(Conexao $conexao): int
    {
        return app(RecebimentoDeEmails::class)->buscar($conexao->fresh());
    }

    public function test_leitor_extrai_ids_da_conversa_e_corta_o_texto_citado(): void
    {
        $leitor = new LeitorDeEml;
        $email = $leitor->ler($this->eml('b@x', 'RE: Impressora', "Já troquei o toner.\n\nEm qui., 12 de nov. de 2026 às 09:30, Fulano <\nfulano@x.com> escreveu:\n> A impressora parou.", ['responde' => 'a@x', 'referencias' => ['raiz@x', 'a@x']]));

        $this->assertSame('b@x', $email['message_id']);
        $this->assertSame(['a@x', 'raiz@x'], $email['referencias']);
        $this->assertSame('joao@cliente.com', $email['de_email']);
        $this->assertSame('João Cliente <joao@cliente.com>', $email['de']);
        $this->assertSame('2026-11-12 09:30:00', $email['data']); // no fuso do app

        $this->assertSame('Já troquei o toner.', $leitor->textoNovo($email['corpo']));
        $this->assertSame('Pode fechar.', $leitor->textoNovo("Pode fechar.\r\n\r\n________________________________\r\nDe: Fulano\r\nEnviado: quinta-feira\r\n\r\nTexto antigo"));
        $this->assertSame('Ok', $leitor->textoNovo("Ok\n> citado\n> mais citado"));
        // Sem nada novo, devolve o texto inteiro em vez de uma mensagem vazia.
        $this->assertSame('> só citação', $leitor->textoNovo('> só citação'));
    }

    public function test_impressao_e_o_sha256_do_message_id_e_sem_ele_vem_do_conteudo(): void
    {
        $this->assertSame(hash('sha256', 'id:abc@x'), EmailRecebido::impressao('<abc@x>', 'a@b', null, 'corpo'));
        $this->assertSame(EmailRecebido::impressao('abc@x', 'outro@b', '2020-01-01', 'outro'), EmailRecebido::impressaoDoId('<abc@x>'));

        $semId = EmailRecebido::impressao(null, 'A@B.com', '2026-11-12 09:30:00', "Olá,\n  tudo bem?");
        $this->assertSame($semId, EmailRecebido::impressao(null, 'a@b.com', '2026-11-12 09:30:00', 'Olá, tudo bem?'));
        $this->assertNotSame($semId, EmailRecebido::impressao(null, 'a@b.com', '2026-11-12 09:31:00', 'Olá, tudo bem?'));
    }

    public function test_primeira_busca_traz_os_emails_da_pasta_para_revisao(): void
    {
        $conexao = $this->gmail();
        $this->brutos['m1'] = $this->eml('m1@cliente', 'Impressora parou', 'A impressora do 3º andar não liga.');
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1']], historyId: '777');

        $this->assertSame(1, $this->buscar($conexao));

        $email = EmailRecebido::sole();
        $this->assertSame([EmailRecebido::PENDENTE, 'm1', 't1', 'Impressora parou', 'joao@cliente.com'], [$email->situacao, $email->id_externo, $email->thread_id, $email->assunto, $email->de_email]);
        $this->assertSame(hash('sha256', 'id:m1@cliente'), $email->impressao);
        $conexao->refresh();
        $this->assertSame(['777', null], [$conexao->cursor, $conexao->erro_de_busca]);
        $this->assertNotNull($conexao->buscado_em);

        // Sem limite de data nem de quantidade: tudo o que tem o marcador.
        Http::assertSent(fn (Request $request) => str_contains($request->url(), 'labelIds=Label_1') && ! str_contains($request->url(), 'q=')
            && $request->hasHeader('Authorization', 'Bearer token'));

        // Buscar de novo não duplica.
        $conexao->update(['cursor' => null]);
        $this->assertSame(0, $this->buscar($conexao));
        $this->assertSame(1, EmailRecebido::count());
    }

    public function test_historico_traz_o_que_ganhou_o_marcador_e_respostas_de_conversas_que_ja_sao_tarefa(): void
    {
        $conexao = $this->gmail(['cursor' => '100']);
        $tarefa = Tarefa::create(['titulo' => 'Impressora', 'status' => 'Aberta', 'abertura' => today()]);
        $conexao->emailsRecebidos()->create([
            'id_externo' => 'm1', 'thread_id' => 't1', 'impressao' => EmailRecebido::impressaoDoId('m1@cliente'),
            'corpo' => 'x', 'situacao' => EmailRecebido::APROVADO, 'tarefa_id' => $tarefa->id,
        ]);

        $this->brutos['m2'] = $this->eml('m2@eu', 'RE: Impressora parou', "Troquei o toner, testa aí.\n\nEm qui., 12 de nov. de 2026 às 09:30, João <joao@cliente.com> escreveu:\n> A impressora não liga.", [
            'from' => 'Eu <eu@gmail.com>', 'responde' => 'm1@cliente', 'date' => 'Thu, 12 Nov 2026 14:00:00 +0000',
        ]);
        $this->brutos['m3'] = $this->eml('m3@cliente', 'Acesso à VPN', 'Não consigo entrar na VPN.');

        $this->fingirGmail(historico: ['history' => [
            ['messagesAdded' => [['message' => ['id' => 'm2', 'threadId' => 't1', 'labelIds' => ['SENT']]]]],
            ['messagesAdded' => [['message' => ['id' => 'm4', 'threadId' => 't9', 'labelIds' => ['INBOX']]]]],     // fora da pasta, conversa sem tarefa
            ['messagesAdded' => [['message' => ['id' => 'm5', 'threadId' => 't1', 'labelIds' => ['DRAFT']]]]],     // rascunho
            ['labelsAdded' => [['message' => ['id' => 'm3', 'threadId' => 't3', 'labelIds' => ['INBOX', 'Label_1']], 'labelIds' => ['Label_1']]]],
            ['labelsAdded' => [['message' => ['id' => 'm6', 'threadId' => 't6', 'labelIds' => ['INBOX', 'Label_2']], 'labelIds' => ['Label_2']]]],
        ]], historyId: '200');

        $this->assertSame(2, $this->buscar($conexao));
        $this->assertSame(['m2', 'm3'], $this->baixados); // o resto nem é baixado
        $this->assertSame('200', $conexao->fresh()->cursor);

        // A resposta entrou direto na tarefa, só com o texto novo, com o autor e a data do e-mail.
        $resposta = EmailRecebido::where('id_externo', 'm2')->sole();
        $this->assertSame([EmailRecebido::ADICIONADO, $tarefa->id], [$resposta->situacao, $resposta->tarefa_id]);
        $mensagem = $tarefa->mensagens()->sole();
        $this->assertSame(['Troquei o toner, testa aí.', $this->eu->id, $resposta->impressao], [$mensagem->texto, $mensagem->autor_id, $mensagem->impressao]);
        $this->assertSame('2026-11-12 11:00', $mensagem->created_at->format('Y-m-d H:i'));

        // O e-mail novo que ganhou o marcador espera revisão.
        $this->assertSame(EmailRecebido::PENDENTE, EmailRecebido::where('id_externo', 'm3')->value('situacao'));
    }

    public function test_historico_vencido_recomeca_como_primeira_busca(): void
    {
        $conexao = $this->gmail(['cursor' => '1']);
        $this->brutos['m1'] = $this->eml('m1@cliente', 'Oi', 'Texto');
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1']], historico: null, historyId: '900');

        $this->assertSame(1, $this->buscar($conexao));
        $this->assertSame('900', $conexao->fresh()->cursor);
    }

    public function test_acesso_recusado_marca_a_conexao_e_nao_anda_o_cursor(): void
    {
        $conexao = $this->gmail(['cursor' => '100']);
        Http::fake(['*' => Http::response(['error' => 'invalid_grant'], 401)]);

        $this->assertSame(0, $this->buscar($conexao));
        $conexao->refresh();
        $this->assertSame(['100', 'O provedor recusou o acesso. Conecte a conta de novo.'], [$conexao->cursor, $conexao->erro_de_busca]);

        $this->get('/emails')->assertSee('O provedor recusou o acesso');
        $this->get('/configuracoes/conexoes')->assertSee('O provedor recusou o acesso');
    }

    public function test_aprovar_cria_a_tarefa_e_puxa_o_resto_da_conversa(): void
    {
        $conexao = $this->gmail();
        $this->brutos = [
            'm1' => $this->eml('m1@cliente', 'Impressora parou', 'A impressora não liga.', ['date' => 'Thu, 12 Nov 2026 12:00:00 +0000']),
            'm2' => $this->eml('m2@cliente', 'RE: Impressora parou', "Esqueci: é a do 3º andar.\n\n> A impressora não liga.", ['responde' => 'm1@cliente', 'date' => 'Thu, 12 Nov 2026 12:10:00 +0000']),
        ];
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1'], ['id' => 'm2', 'threadId' => 't1']]);
        $this->buscar($conexao);
        $this->assertSame(2, EmailRecebido::where('situacao', EmailRecebido::PENDENTE)->count());

        // A mesma mensagem chegou também na caixa de outra pessoa.
        $outra = Pessoa::create(['nome' => 'Colega', 'email' => 'colega@teste.com', 'papel' => 'Analista']);
        $copia = $outra->conexoes()->create(['provedor' => 'google', 'id_externo' => 'g-2'])->emailsRecebidos()->create([
            'id_externo' => 'x1', 'impressao' => EmailRecebido::impressaoDoId('m1@cliente'), 'corpo' => 'A impressora não liga.',
        ]);

        $primeiro = EmailRecebido::where('id_externo', 'm1')->sole();
        $this->get('/emails')->assertOk()->assertSee('Impressora parou')->assertSee('Revisar')
            ->assertSee('1 conversa (2 e-mails)') // a cópia na caixa da outra pessoa não aparece
            // Na linha só há "Revisar"; reprovar fica no modal, num formulário que o script aponta para a conversa.
            ->assertSee('form="reprovar-conversa"', false)
            ->assertDontSee(route('emails.reprovar', $primeiro), false);

        $this->followingRedirects()
            ->put("/emails/{$primeiro->id}", ['titulo' => 'Impressora do 3º andar', 'status' => 'Aberta', 'responsavel_id' => $this->eu->id, 'prazo' => '20/11/2026'])
            ->assertSee('criada a partir do e-mail');

        $tarefa = Tarefa::sole();
        $this->assertSame(['Impressora do 3º andar', $this->eu->id, '2026-11-20'], [$tarefa->titulo, $tarefa->responsavel_id, $tarefa->prazo->format('Y-m-d')]);

        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertOk()
            ->assertJsonCount(3)
            ->assertJsonPath('0.autor', 'João Cliente <joao@cliente.com>')
            ->assertJsonPath('0.texto', 'A impressora não liga.')
            ->assertJsonPath('0.quando', '12/11/2026 09:00')
            ->assertJsonPath('1.texto', 'Esqueci: é a do 3º andar.')
            ->assertJsonPath('2.texto', 'Tarefa aberta a partir de um e-mail.');

        $this->assertSame([EmailRecebido::APROVADO, EmailRecebido::ADICIONADO, EmailRecebido::ADICIONADO], [
            $primeiro->fresh()->situacao, EmailRecebido::where('id_externo', 'm2')->value('situacao'), $copia->fresh()->situacao,
        ]);
        $this->assertSame($tarefa->id, $copia->fresh()->tarefa_id);
        // A cópia não repetiu a mensagem na conversa.
        $this->assertSame(2, Mensagem::where('tarefa_id', $tarefa->id)->whereNotNull('impressao')->count());

        // Aprovar de novo não cria outra tarefa.
        $this->followingRedirects()->put("/emails/{$primeiro->id}", ['titulo' => 'De novo', 'status' => 'Aberta'])->assertSee('já foi revisado');
        $this->assertSame(1, Tarefa::count());
    }

    public function test_email_que_responde_a_mensagem_de_uma_tarefa_entra_nela_mesmo_vindo_de_outra_caixa(): void
    {
        $tarefa = Tarefa::create(['titulo' => 'VPN', 'status' => 'Aberta', 'abertura' => today()]);
        $tarefa->mensagens()->create(['tipo' => Mensagem::MENSAGEM, 'texto' => 'Sem VPN', 'impressao' => EmailRecebido::impressaoDoId('raiz@cliente')]);

        $conexao = $this->gmail();
        $this->brutos['m9'] = $this->eml('m9@colega', 'RE: VPN', "Resolvido, era o certificado.\n\n> Sem VPN", ['from' => 'Colega <colega@teste.com>', 'responde' => 'raiz@cliente']);
        $this->fingirGmail([['id' => 'm9', 'threadId' => 'outra-conversa']]);

        $this->buscar($conexao);

        $this->assertSame([EmailRecebido::ADICIONADO, $tarefa->id], [EmailRecebido::sole()->situacao, EmailRecebido::sole()->tarefa_id]);
        $this->assertSame('Resolvido, era o certificado.', $tarefa->mensagens()->latest('id')->value('texto'));
    }

    public function test_reprovar_deixa_a_conversa_de_fora_e_pode_ser_desfeito(): void
    {
        $conexao = $this->gmail(['cursor' => '100']);
        $email = $conexao->emailsRecebidos()->create([
            'id_externo' => 'm1', 'thread_id' => 't1', 'impressao' => EmailRecebido::impressaoDoId('m1@spam'),
            'assunto' => 'Promoção imperdível', 'corpo' => 'Compre já', 'recebido_em' => now(),
        ]);

        $this->followingRedirects()->post("/emails/{$email->id}/reprovar")->assertSee('Conversa reprovada');
        $this->assertSame(EmailRecebido::REPROVADO, $email->fresh()->situacao);

        // Outro e-mail da mesma conversa, com o marcador, já chega reprovado.
        $this->brutos['m2'] = $this->eml('m2@spam', 'RE: Promoção imperdível', 'Última chance');
        $this->fingirGmail(historico: ['history' => [
            ['messagesAdded' => [['message' => ['id' => 'm2', 'threadId' => 't1', 'labelIds' => ['INBOX', 'Label_1']]]]],
        ]]);
        $this->buscar($conexao);
        $this->assertSame(EmailRecebido::REPROVADO, EmailRecebido::where('id_externo', 'm2')->value('situacao'));

        // Voltar para revisão vale para a conversa toda.
        $this->followingRedirects()->post("/emails/{$email->id}/restaurar")->assertSee('voltou para a revisão');
        $this->assertSame([EmailRecebido::PENDENTE, EmailRecebido::PENDENTE], EmailRecebido::orderBy('id')->pluck('situacao')->all());
        $this->followingRedirects()->post("/emails/{$email->id}/restaurar")->assertSee('Só um e-mail reprovado');
        $this->assertSame(0, Tarefa::count());
    }

    public function test_so_o_dono_da_caixa_revisa_os_emails_dela(): void
    {
        $email = $this->gmail()->emailsRecebidos()->create(['id_externo' => 'm1', 'impressao' => str_repeat('a', 64), 'corpo' => 'x']);

        $this->entrarComo(['nome' => 'Outra', 'email' => 'outra@teste.com', 'admin' => false]);
        $this->get('/emails')->assertOk()->assertSee('Nenhum e-mail recebido');
        $this->put("/emails/{$email->id}", ['titulo' => 'x', 'status' => 'Aberta'])->assertForbidden();
        $this->post("/emails/{$email->id}/reprovar")->assertForbidden();
        $this->assertSame(EmailRecebido::PENDENTE, $email->fresh()->situacao);
    }

    public function test_titulo_vem_do_assunto_e_aprovar_valida_os_campos(): void
    {
        $conexao = $this->gmail();
        $this->brutos['m1'] = $this->eml('m1@cliente', 'RE: ENC: Impressora parou', "A impressora não liga.\n\n> Texto citado");
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1']]);
        $this->buscar($conexao);

        $email = EmailRecebido::sole();
        $this->assertSame('Impressora parou', $email->tituloSugerido());
        $this->assertSame('A preencher', (new EmailRecebido(['assunto' => ' RE: ']))->tituloSugerido());
        $this->get('/emails')->assertSee('Impressora parou')->assertSee('Revisar');

        $this->from('/emails')->put("/emails/{$email->id}", ['titulo' => '', 'status' => 'Aberta'])
            ->assertRedirect('/emails')->assertSessionHasErrors('titulo');
        $this->from('/emails')->put("/emails/{$email->id}", ['titulo' => 'x', 'status' => 'Inventado'])
            ->assertSessionHasErrors('status');
        $this->assertSame([0, EmailRecebido::PENDENTE], [Tarefa::count(), $email->fresh()->situacao]);

        // Aprovado, o primeiro e-mail entra inteiro na conversa, com o trecho citado (é o contexto).
        $this->put("/emails/{$email->id}", ['titulo' => 'Impressora', 'status' => 'Aberta'])->assertRedirect('/emails');
        $mensagem = Tarefa::sole()->mensagens()->orderBy('id')->first();
        $this->assertSame(["A impressora não liga.\n\n> Texto citado", $email->impressao], [str_replace("\r\n", "\n", $mensagem->texto), $mensagem->impressao]);
    }

    public function test_microsoft_acompanha_a_pasta_a_caixa_de_entrada_e_os_enviados(): void
    {
        $conexao = $this->eu->conexoes()->create([
            'provedor' => 'microsoft', 'id_externo' => 'ms-1', 'email' => 'eu@outlook.com', 'token' => 'token',
            'expira_em' => now()->addHour(), 'escopos' => Conexao::ESCOPOS['microsoft'], 'pasta' => 'PASTA-1', 'pasta_nome' => 'GSTI',
        ]);
        $brutos = ['A' => $this->eml('a@cliente', 'Monitor piscando', 'O monitor pisca.')];

        Http::fake(function (Request $request) use ($brutos) {
            $url = urldecode($request->url());
            if (preg_match('#/messages/([^/]+)/\$value#', $url, $id)) {
                return isset($brutos[$id[1]]) ? Http::response($brutos[$id[1]]) : Http::response([], 404);
            }
            if (str_contains($url, '/me/messages?$filter=conversationId eq ')) {
                return Http::response(['value' => []]);
            }
            if (str_contains($url, '/mailFolders/PASTA-1/messages/delta')) {
                $this->assertSame('odata.maxpagesize=50', $request->header('Prefer')[0]);

                return Http::response(['value' => [['id' => 'A', 'conversationId' => 'c1']], '@odata.nextLink' => self::GRAPH.'/pagina-2']);
            }
            if (str_contains($url, '/pagina-2')) {
                return Http::response(['value' => [['id' => 'R', '@removed' => ['reason' => 'deleted']], ['id' => 'D', 'isDraft' => true]], '@odata.deltaLink' => self::GRAPH.'/delta-pasta']);
            }
            if (str_contains($url, '/mailFolders/inbox/messages/delta')) {
                return Http::response(['value' => [['id' => 'B', 'conversationId' => 'c-sem-tarefa']], '@odata.deltaLink' => self::GRAPH.'/delta-inbox']);
            }
            if (str_contains($url, '/mailFolders/sentitems/messages/delta')) {
                return Http::response(['value' => [], '@odata.deltaLink' => self::GRAPH.'/delta-enviados']);
            }

            return Http::response([], 500);
        });

        $this->assertSame(1, $this->buscar($conexao));
        $this->assertSame(['A', 'c1', EmailRecebido::PENDENTE], [EmailRecebido::sole()->id_externo, EmailRecebido::sole()->thread_id, EmailRecebido::sole()->situacao]);
        $this->assertSame(
            ['links' => ['pasta' => self::GRAPH.'/delta-pasta', 'inbox' => self::GRAPH.'/delta-inbox', 'sentitems' => self::GRAPH.'/delta-enviados']],
            json_decode($conexao->fresh()->cursor, true),
        );
        // A pasta escolhida vem inteira; a Caixa de Entrada só daqui para frente.
        Http::assertSent(fn (Request $request) => str_ends_with(urldecode($request->url()), '/mailFolders/PASTA-1/messages/delta?$select=id,conversationId,isDraft'));
        Http::assertSent(fn (Request $request) => str_contains(urldecode($request->url()), '/mailFolders/inbox/messages/delta?$select=id,conversationId,isDraft&$filter=receivedDateTime ge '));
    }

    public function test_escolher_a_pasta_lista_os_marcadores_e_recomeca_a_leitura(): void
    {
        $conexao = $this->gmail(['pasta' => null, 'pasta_nome' => null, 'cursor' => '123']);
        $this->fingirGmail();

        $this->get('/configuracoes/conexoes')->assertSee('nenhuma pasta')->assertSee('Escolher marcador');
        $this->get('/configuracoes/conexoes/google/pasta')->assertOk()
            ->assertSeeInOrder(['GSTI', 'Pessoal'])->assertDontSee('INBOX');

        $this->from('/configuracoes/conexoes/google/pasta')->put('/configuracoes/conexoes/google/pasta', ['pasta' => 'INBOX'])
            ->assertSessionHasErrors('pasta');

        $this->followingRedirects()->put('/configuracoes/conexoes/google/pasta', ['pasta' => 'Label_1'])
            ->assertSee('Os e-mails de «GSTI» vão aparecer na aba E-mails.');
        $conexao->refresh();
        $this->assertSame(['Label_1', 'GSTI', null], [$conexao->pasta, $conexao->pasta_nome, $conexao->cursor]);

        $this->followingRedirects()->put('/configuracoes/conexoes/google/pasta', ['pasta' => ''])->assertSee('Busca de e-mails desligada');
        $this->assertNull($conexao->fresh()->pasta);

        // Sem conexão (ou sem a permissão de e-mail) não há pasta para escolher.
        $this->followingRedirects()->get('/configuracoes/conexoes/microsoft/pasta')->assertSee('Conecte a conta Microsoft primeiro.');
        $conexao->update(['escopos' => ['openid']]);
        $this->followingRedirects()->get('/configuracoes/conexoes/google/pasta')->assertSee('sem a permissão de e-mail');
    }

    public function test_buscar_agora_e_o_comando_agendado_leem_as_caixas(): void
    {
        $this->followingRedirects()->post('/emails/buscar')->assertSee('Nenhuma conta busca e-mails ainda');

        $conexao = $this->gmail();
        $this->brutos['m1'] = $this->eml('m1@cliente', 'Impressora parou', 'Não liga.');
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1']]);

        $this->followingRedirects()->post('/emails/buscar')->assertSee('1 e-mail novo.')->assertSee('Impressora parou');

        $conexao->update(['cursor' => null]);
        $this->artisan('gsti:buscar-emails')->expectsOutputToContain('Google de Admin de Teste: 0 e-mail(s) novo(s).')->assertSuccessful();
    }

    public function test_a_conversa_vem_inteira_com_as_respostas_enviadas_e_vira_uma_tarefa_so(): void
    {
        $conexao = $this->gmail();
        $this->brutos = [
            'n1' => $this->eml('nf1@eu', 'Nota fiscal prestação de serviço.', 'Segue a nota de julho.', ['from' => 'Eu <eu@gmail.com>', 'date' => 'Thu, 02 Jul 2026 12:00:00 +0000']),
            'n2' => $this->eml('nf2@luis', 'Re: Nota fiscal prestação de serviço.', "O valor está errado.\n\n> Segue a nota de julho.", ['from' => 'Luis <luis@cliente.com>', 'responde' => 'nf1@eu', 'date' => 'Thu, 02 Jul 2026 12:30:00 +0000']),
            'n3' => $this->eml('nf3@eu', 'Re: Nota fiscal prestação de serviço.', "Desculpe, segue a certa.\n\nEm qui., 2 de jul. de 2026 às 09:30, Luis <luis@cliente.com> escreveu:\n> O valor está errado.", ['from' => 'Eu <eu@gmail.com>', 'responde' => 'nf2@luis', 'referencias' => ['nf1@eu', 'nf2@luis'], 'date' => 'Thu, 02 Jul 2026 13:00:00 +0000']),
            'n4' => $this->eml('nf4@luis', 'Re: Nota fiscal prestação de serviço.', "Agora sim, obrigado.\n\n> Desculpe, segue a certa.", ['from' => 'Luis <luis@cliente.com>', 'responde' => 'nf3@eu', 'referencias' => ['nf1@eu', 'nf2@luis', 'nf3@eu'], 'date' => 'Thu, 02 Jul 2026 13:30:00 +0000']),
            'outra' => $this->eml('vpn@cliente', 'VPN', 'Sem VPN.'),
        ];
        // Na pasta só estão as respostas do Luis; as minhas ficam nos Enviados.
        $this->conversas['t-nf'] = [
            ['id' => 'n1', 'threadId' => 't-nf', 'labelIds' => ['SENT']],
            ['id' => 'n2', 'threadId' => 't-nf', 'labelIds' => ['INBOX', 'Label_1']],
            ['id' => 'n3', 'threadId' => 't-nf', 'labelIds' => ['SENT']],
            ['id' => 'n4', 'threadId' => 't-nf', 'labelIds' => ['INBOX', 'Label_1']],
            ['id' => 'rascunho', 'threadId' => 't-nf', 'labelIds' => ['DRAFT']],
        ];
        $this->fingirGmail([['id' => 'n2', 'threadId' => 't-nf'], ['id' => 'n4', 'threadId' => 't-nf'], ['id' => 'outra', 'threadId' => 't-vpn']]);

        $this->assertSame(5, $this->buscar($conexao));
        $this->assertSame(['t-nf', 't-vpn'], collect($this->conversasPedidas)->sort()->values()->all());
        $this->assertNotContains('rascunho', $this->baixados);
        $this->assertSame(4, EmailRecebido::where('thread_id', 't-nf')->where('situacao', EmailRecebido::PENDENTE)->count());
        $this->assertTrue(EmailRecebido::where('thread_id', 't-nf')->get()->every->conversa_completa);

        // Cada conversa é completada uma vez só.
        $this->conversasPedidas = [];
        $conexao->update(['cursor' => null]);
        $this->buscar($conexao);
        $this->assertSame([], $this->conversasPedidas);

        // Uma linha por conversa.
        $this->get('/emails')->assertOk()->assertSee('2 conversas (5 e-mails)')
            ->assertSeeInOrder(['Nota fiscal prestação de serviço.', 'Admin de Teste, Luis &lt;luis@cliente.com&gt;', '4'], false)
            // A revisão segue o modo do chat e marca as mensagens de quem está logado, como nas tarefas.
            ->assertSee('data-chat="baloes"', false)
            ->assertSee('data-usuario="'.$this->eu->id.'"', false)
            ->assertSee('&quot;autor_id&quot;:'.$this->eu->id.',&quot;autor_avatar&quot;:&quot;https:', false)
            ->assertSee('&quot;autor_id&quot;:null,&quot;autor_avatar&quot;:null', false);

        // Aprovar a partir de qualquer e-mail da conversa cria uma tarefa só, com ela inteira e em ordem.
        $resposta = EmailRecebido::where('id_externo', 'n4')->sole();
        $this->put("/emails/{$resposta->id}", ['titulo' => 'Nota fiscal de julho', 'status' => 'Aberta'])->assertRedirect('/emails');

        $tarefa = Tarefa::sole();
        $this->assertSame(
            ['Segue a nota de julho.', 'O valor está errado.', 'Desculpe, segue a certa.', 'Agora sim, obrigado.', 'Tarefa aberta a partir de um e-mail.'],
            $tarefa->mensagens()->orderBy('id')->pluck('texto')->map(fn ($texto) => trim(str_replace("\r\n", "\n", $texto)))->all(),
        );
        $this->assertSame([$this->eu->id, null, $this->eu->id, null], $tarefa->mensagens()->where('tipo', Mensagem::MENSAGEM)->orderBy('id')->pluck('autor_id')->all());
        $this->assertSame(EmailRecebido::APROVADO, EmailRecebido::where('id_externo', 'n1')->value('situacao'));
        $this->assertSame(0, EmailRecebido::where('thread_id', 't-nf')->where('situacao', EmailRecebido::PENDENTE)->count());
        $this->assertSame(EmailRecebido::PENDENTE, EmailRecebido::where('id_externo', 'outra')->value('situacao'));
    }

    public function test_copia_da_mesma_mensagem_na_caixa_entra_uma_vez_so(): void
    {
        $conexao = $this->gmail();
        $this->brutos['a'] = $this->eml('mesma@cliente', 'Impressora', 'Não liga.');
        $this->brutos['a-copia'] = $this->brutos['a'];
        $this->fingirGmail([['id' => 'a', 'threadId' => 't1'], ['id' => 'a-copia', 'threadId' => 't1']]);

        $this->assertSame(1, $this->buscar($conexao));
        $this->assertSame(['a'], EmailRecebido::pluck('id_externo')->all());
    }

    public function test_microsoft_busca_a_conversa_inteira_pelo_conversation_id(): void
    {
        $conexao = $this->eu->conexoes()->create([
            'provedor' => 'microsoft', 'id_externo' => 'ms-1', 'email' => 'eu@outlook.com', 'token' => 'token',
            'expira_em' => now()->addHour(), 'escopos' => Conexao::ESCOPOS['microsoft'], 'pasta' => 'PASTA-1', 'pasta_nome' => 'GSTI',
            'cursor' => json_encode(['links' => ['pasta' => self::GRAPH.'/d-pasta', 'inbox' => self::GRAPH.'/d-inbox', 'sentitems' => self::GRAPH.'/d-env']]),
        ]);
        $brutos = [
            'L' => $this->eml('l@luis', 'Re: Nota', "Recebido.\n\n> Segue a nota", ['from' => 'Luis <luis@cliente.com>', 'responde' => 'e@eu']),
            'E' => $this->eml('e@eu', 'Nota', 'Segue a nota', ['from' => 'Eu <eu@outlook.com>', 'date' => 'Thu, 12 Nov 2026 10:00:00 +0000']),
        ];

        Http::fake(function (Request $request) use ($brutos) {
            $url = urldecode($request->url());
            if (preg_match('#/messages/([^/]+)/\$value#', $url, $id)) {
                return Http::response($brutos[$id[1]]);
            }
            if (str_contains($url, "/me/messages?\$filter=conversationId eq 'conv''1'")) {
                return Http::response(['value' => [['id' => 'E', 'conversationId' => "conv'1"], ['id' => 'L', 'conversationId' => "conv'1"], ['id' => 'R', 'conversationId' => "conv'1", 'isDraft' => true]]]);
            }
            if (str_contains($url, '/d-pasta')) {
                return Http::response(['value' => [['id' => 'L', 'conversationId' => "conv'1"]], '@odata.deltaLink' => self::GRAPH.'/d-pasta']);
            }

            return Http::response(['value' => [], '@odata.deltaLink' => $request->url()]);
        });

        $this->assertSame(2, $this->buscar($conexao));
        $this->assertSame(['E', 'L'], EmailRecebido::orderBy('recebido_em')->pluck('id_externo')->all());
        $this->assertSame(EmailRecebido::orderBy('recebido_em')->first()->autorId(), $this->eu->id);
    }

    public function test_participantes_de_fora_viram_solicitacao_de_adicao_quando_a_conversa_e_aprovada(): void
    {
        $colega = Pessoa::create(['nome' => 'Colega', 'email' => 'Colega@Teste.com', 'papel' => 'Analista']);

        $conexao = $this->gmail();
        $this->brutos = [
            'm1' => $this->eml('m1@luis', 'Nota fiscal', 'Segue a nota.', [
                'from' => 'Luis Cruz <Luis@Cliente.com>',
                'to' => 'Eu <eu@gmail.com>, financeiro@cliente.com',
                'cc' => '"Colega" <colega@teste.com>, Admin <admin@teste.com>',
                'date' => 'Thu, 12 Nov 2026 10:00:00 +0000',
            ]),
        ];
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1']]);
        $this->buscar($conexao);

        // Na busca, ninguém vira solicitação: só ao aprovar.
        $this->assertSame(0, Pessoa::where('situacao', Pessoa::PENDENTE)->count());

        $email = EmailRecebido::sole();
        $this->put("/emails/{$email->id}", ['titulo' => 'Nota', 'status' => 'Aberta'])->assertRedirect('/emails');
        $tarefa = Tarefa::sole();

        // Entram o remetente e quem estava em Para/Cc; o dono da caixa e quem já existe, não.
        $solicitacoes = Pessoa::where('situacao', Pessoa::PENDENTE)->orderBy('email')->get();
        $this->assertSame(['financeiro@cliente.com', 'luis@cliente.com'], $solicitacoes->pluck('email')->all());
        $this->assertSame(['financeiro', 'Luis Cruz'], $solicitacoes->pluck('nome')->all());
        $this->assertSame(['Analista'], $solicitacoes->pluck('papel')->unique()->values()->all());
        $origem = 'E-mail da tarefa '.str_pad($tarefa->id, 4, '0', STR_PAD_LEFT);
        $this->assertSame([$origem], $solicitacoes->pluck('origem')->unique()->values()->all());
        $this->assertSame(Pessoa::ATIVA, $colega->fresh()->situacao);
        $this->get('/pessoas')->assertSee('Luis Cruz')->assertSee($origem);

        // Aprovada a solicitação, a mensagem antiga dele passa a ser dele.
        $luis = $solicitacoes->firstWhere('email', 'luis@cliente.com');
        $this->post("/pessoas/{$luis->id}/aprovar")->assertRedirect();
        $this->assertSame($luis->id, $tarefa->mensagens()->where('tipo', Mensagem::MENSAGEM)->value('autor_id'));

        // Recusada, a solicitação volta quando a pessoa aparece de novo numa tarefa.
        $financeiro = $solicitacoes->firstWhere('email', 'financeiro@cliente.com');
        $this->delete("/pessoas/{$financeiro->id}")->assertRedirect();
        $this->brutos['m2'] = $this->eml('m2@luis', 'Re: Nota fiscal', "Corrigida.\n\n> Segue a nota.", [
            'from' => 'Luis Cruz <luis@cliente.com>', 'to' => 'financeiro@cliente.com', 'responde' => 'm1@luis',
        ]);
        $this->fingirGmail(historico: ['history' => [
            ['messagesAdded' => [['message' => ['id' => 'm2', 'threadId' => 't1', 'labelIds' => ['INBOX']]]]],
        ]]);
        $conexao->update(['cursor' => '100']);
        $this->buscar($conexao);
        $this->assertSame(['financeiro@cliente.com'], Pessoa::where('situacao', Pessoa::PENDENTE)->pluck('email')->all());
        // A resposta do Luis, já aprovado, entra com ele como autor.
        $this->assertSame($luis->id, $tarefa->mensagens()->where('tipo', Mensagem::MENSAGEM)->latest('id')->value('autor_id'));
    }

    public function test_participantes_sao_lidos_de_de_para_e_cc(): void
    {
        $email = new EmailRecebido([
            'de' => 'Luis Cruz <Luis@Cliente.com>',
            'para' => 'Eu <eu@gmail.com>, solto@x.com, quebrado',
            'cc' => '"Ana, do RH" <ana@x.com>, luis@cliente.com',
        ]);

        $this->assertSame([
            'luis@cliente.com' => 'Luis Cruz',
            'eu@gmail.com' => 'Eu',
            'solto@x.com' => null,
            'ana@x.com' => 'do RH',
        ], $email->participantes());
    }

    private const PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==';

    public function test_anexos_dos_emails_aprovados_entram_na_conversa_da_tarefa(): void
    {
        Storage::fake('local');
        $print = base64_decode(self::PNG);
        $outroPrint = $print."\0"; // outro arquivo (bytes diferentes)

        $conexao = $this->gmail();
        $this->brutos = [
            'm1' => $this->eml('m1@cliente', 'Nota fiscal', 'Segue a nota e o print.', ['date' => 'Thu, 12 Nov 2026 10:00:00 +0000', 'anexos' => [
                ['image.png', 'image/png', $print],
                ['nota.pdf', 'application/octet-stream', "%PDF-1.4\n%nota\n"], // tipo declarado errado
            ]]),
            // A resposta reanexa o mesmo print (histórico citado) e traz um novo.
            'm2' => $this->eml('m2@cliente', 'Re: Nota fiscal', "Mais um print.\n\n> Segue a nota e o print.", ['responde' => 'm1@cliente', 'date' => 'Thu, 12 Nov 2026 11:00:00 +0000', 'anexos' => [
                ['image.png', 'image/png', $print],
                ['image.png', 'image/png', $outroPrint],
            ]]),
        ];
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1'], ['id' => 'm2', 'threadId' => 't1']]);
        $this->buscar($conexao);
        $this->assertSame(['image.png', 'nota.pdf'], EmailRecebido::where('id_externo', 'm1')->value('anexos'));

        $this->baixados = [];
        $primeiro = EmailRecebido::where('id_externo', 'm1')->sole();
        $this->put("/emails/{$primeiro->id}", ['titulo' => 'Nota', 'status' => 'Aberta'])->assertRedirect('/emails');

        // Na aprovação, só os e-mails com anexo são baixados de novo, uma vez cada.
        $this->assertSame(['m1', 'm2'], collect($this->baixados)->sort()->values()->all());

        $tarefa = Tarefa::sole();
        [$m1, $m2] = $tarefa->mensagens()->where('tipo', Mensagem::MENSAGEM)->orderBy('id')->with('anexos')->get();
        $this->assertSame([['image.png', 'image/png'], ['nota.pdf', 'application/pdf']], $m1->anexos->map(fn ($anexo) => [$anexo->nome, $anexo->tipo])->all());
        $this->assertSame(['image.png'], $m2->anexos->pluck('nome')->all()); // o print repetido ficou de fora
        $this->assertSame($outroPrint, Storage::disk('local')->get($m2->anexos->first()->caminho));
        $this->assertStringStartsWith("anexos/{$tarefa->id}/", $m1->anexos->first()->caminho);

        // E aparecem no chat da tarefa, como os anexos enviados por lá.
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")->assertJsonPath('0.anexos.1.nome', 'nota.pdf')->assertJsonPath('0.anexos.0.imagem', true);

        // Resposta que chega depois entra com os anexos do próprio download da busca.
        $this->brutos['m3'] = $this->eml('m3@cliente', 'Re: Nota fiscal', 'Corrigida.', ['responde' => 'm2@cliente', 'anexos' => [['nota-corrigida.pdf', 'application/pdf', "%PDF-1.4\n%corrigida\n"]]]);
        $this->fingirGmail(historico: ['history' => [['messagesAdded' => [['message' => ['id' => 'm3', 'threadId' => 't1', 'labelIds' => ['INBOX']]]]]]]);
        $conexao->update(['cursor' => '100']);
        $this->baixados = [];
        $this->buscar($conexao);
        $this->assertSame(['m3'], $this->baixados);
        $this->assertSame(['nota-corrigida.pdf'], $tarefa->mensagens()->latest('id')->first()->anexos->pluck('nome')->all());
    }

    public function test_falha_ao_baixar_os_anexos_fica_registrada_na_tarefa(): void
    {
        Storage::fake('local');
        $conexao = $this->gmail();
        $this->brutos['m1'] = $this->eml('m1@cliente', 'Print', 'Veja o print.', ['anexos' => [['image.png', 'image/png', base64_decode(self::PNG)]]]);
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1']]);
        $this->buscar($conexao);

        unset($this->brutos['m1']); // apagado da caixa antes da aprovação
        $email = EmailRecebido::sole();
        $this->put("/emails/{$email->id}", ['titulo' => 'Print', 'status' => 'Aberta'])->assertRedirect('/emails');

        $tarefa = Tarefa::sole();
        $this->assertSame(0, Anexo::count());
        $this->assertTrue($tarefa->mensagens()->where('tipo', Mensagem::EVENTO)->where('texto', 'like', 'Os anexos do e-mail de João Cliente%não puderam ser baixados.')->exists());
        $this->assertSame('Veja o print.', trim($tarefa->mensagens()->where('tipo', Mensagem::MENSAGEM)->value('texto')));
    }
}
