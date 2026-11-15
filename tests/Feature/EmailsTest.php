<?php

namespace Tests\Feature;

use App\Models\Conexao;
use App\Models\EmailRecebido;
use App\Models\Mensagem;
use App\Models\Pessoa;
use App\Models\Tarefa;
use App\Services\LeitorDeEml;
use App\Services\RecebimentoDeEmails;
use App\Services\SugestorDeTarefa;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Support\Facades\Http;
use Mockery\MockInterface;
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

    private Pessoa $eu;

    protected function setUp(): void
    {
        parent::setUp();
        config(['services.anthropic.key' => null]);
        $this->eu = $this->entrarComo();
    }

    private function eml(string $messageId, string $assunto, string $corpo, array $extra = []): string
    {
        $cabecalhos = [
            'From' => $extra['from'] ?? '=?UTF-8?Q?Jo=C3=A3o_Cliente?= <joao@cliente.com>',
            'To' => 'Admin <admin@teste.com>',
            'Subject' => $assunto,
            'Date' => $extra['date'] ?? 'Thu, 12 Nov 2026 12:30:00 +0000',
            'Message-ID' => "<{$messageId}>",
        ];
        if (isset($extra['responde'])) {
            $cabecalhos['In-Reply-To'] = "<{$extra['responde']}>";
            $cabecalhos['References'] = implode(' ', array_map(fn ($id) => "<{$id}>", (array) ($extra['referencias'] ?? $extra['responde'])));
        }

        $texto = '';
        foreach ($cabecalhos as $nome => $valor) {
            $texto .= "{$nome}: {$valor}\r\n";
        }

        return $texto."MIME-Version: 1.0\r\nContent-Type: text/plain; charset=UTF-8\r\nContent-Transfer-Encoding: 8bit\r\n\r\n".str_replace("\n", "\r\n", $corpo)."\r\n";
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
        Http::fake(function (Request $request) use ($listagem, $historico, $historyId) {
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

        Http::assertSent(fn (Request $request) => str_contains($request->url(), 'labelIds=Label_1') && str_contains(urldecode($request->url()), 'newer_than:7d')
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
            ->assertDontSee('x1'); // os e-mails da outra pessoa não aparecem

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
            ->assertJsonPath('1.texto', 'Tarefa aberta a partir de um e-mail.')
            ->assertJsonPath('2.texto', 'Esqueci: é a do 3º andar.');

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

        $this->followingRedirects()->post("/emails/{$email->id}/reprovar")->assertSee('E-mail reprovado');
        $this->assertSame(EmailRecebido::REPROVADO, $email->fresh()->situacao);

        // Outro e-mail da mesma conversa, com o marcador, já chega reprovado.
        $this->brutos['m2'] = $this->eml('m2@spam', 'RE: Promoção imperdível', 'Última chance');
        $this->fingirGmail(historico: ['history' => [
            ['messagesAdded' => [['message' => ['id' => 'm2', 'threadId' => 't1', 'labelIds' => ['INBOX', 'Label_1']]]]],
        ]]);
        $this->buscar($conexao);
        $this->assertSame(EmailRecebido::REPROVADO, EmailRecebido::where('id_externo', 'm2')->value('situacao'));

        $this->followingRedirects()->post("/emails/{$email->id}/restaurar")->assertSee('voltou para a revisão');
        $this->assertSame(EmailRecebido::PENDENTE, $email->fresh()->situacao);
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

    public function test_aprovar_valida_os_campos_e_usa_a_sugestao_da_ia(): void
    {
        config(['services.anthropic.key' => 'chave-de-teste']);
        $this->mock(SugestorDeTarefa::class, function (MockInterface $mock) {
            $mock->shouldReceive('sugerir')->once()
                ->withArgs(fn (array $email) => $email['assunto'] === 'Impressora parou' && str_contains($email['corpo'], 'não liga'))
                ->andReturn([
                    'titulo' => 'Impressora do 3º andar não liga',
                    'status' => 'Inventado',      // fora da lista: vira "Aberta"
                    'responsavel_id' => 999,       // pessoa inexistente: vira null
                    'mensagens' => [
                        ['autor_id' => null, 'autor_nome' => 'João', 'quando' => '2026-11-11T08:00', 'texto' => 'Ontem já estava estranha.'],
                        ['autor_id' => 999, 'autor_nome' => 'João', 'quando' => 'sei lá', 'texto' => 'Hoje não liga.'],
                        ['autor_id' => null, 'autor_nome' => 'Vazio', 'quando' => null, 'texto' => '   '],
                    ],
                ]);
        });

        $conexao = $this->gmail();
        $this->brutos['m1'] = $this->eml('m1@cliente', 'Impressora parou', 'A impressora não liga.');
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1']]);
        $this->buscar($conexao); // a fila é síncrona nos testes: a sugestão já fica pronta

        $email = EmailRecebido::sole();
        $this->assertSame(['titulo' => 'Impressora do 3º andar não liga', 'status' => 'Aberta', 'responsavel_id' => null], array_slice($email->sugestao, 0, 3));
        $this->assertCount(2, $email->sugestao['mensagens']);
        $this->get('/emails')->assertSee('Preenchido pela IA');

        $this->from('/emails')->put("/emails/{$email->id}", ['titulo' => '', 'status' => 'Aberta'])
            ->assertRedirect('/emails')->assertSessionHasErrors('titulo');
        $this->assertSame(0, Tarefa::count());

        $this->put("/emails/{$email->id}", ['titulo' => 'Impressora', 'status' => 'Aberta'])->assertRedirect('/emails');
        $mensagens = Tarefa::sole()->mensagens()->orderBy('id')->get();
        $this->assertSame(['Ontem já estava estranha.', 'Hoje não liga.', 'Tarefa aberta a partir de um e-mail.'], $mensagens->pluck('texto')->all());
        // A impressão do e-mail fica na mensagem mais recente; a anterior veio citada dentro dele.
        $this->assertSame([null, $email->impressao], [$mensagens[0]->impressao, $mensagens[1]->impressao]);
        $this->assertSame('2026-11-11 08:00', $mensagens[0]->created_at->format('Y-m-d H:i'));
    }

    public function test_falha_da_ia_fica_anotada_e_o_email_continua_revisavel(): void
    {
        config(['services.anthropic.key' => 'chave-de-teste']);
        $this->mock(SugestorDeTarefa::class, fn (MockInterface $mock) => $mock->shouldReceive('sugerir')->andThrow(new \RuntimeException('fora do ar')));

        $conexao = $this->gmail();
        $this->brutos['m1'] = $this->eml('m1@cliente', 'RE: Impressora parou', 'Socorro');
        $this->fingirGmail([['id' => 'm1', 'threadId' => 't1']]);
        $this->buscar($conexao);

        $email = EmailRecebido::sole();
        $this->assertNull($email->sugestao);
        $this->assertSame('A IA não conseguiu processar o e-mail: fora do ar', $email->sugestao_erro);
        // Sem sugestão, o título vem do assunto sem o "RE:".
        $this->assertSame('Impressora parou', $email->tituloSugerido());
        $this->get('/emails')->assertSee('fora do ar');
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
        Http::assertSent(fn (Request $request) => str_contains(urldecode($request->url()), '/mailFolders/PASTA-1/messages/delta?$select=id,conversationId,isDraft&$filter=receivedDateTime ge '));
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
}
