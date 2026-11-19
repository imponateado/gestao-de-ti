<?php

namespace Tests\Feature;

use App\Models\Conexao;
use App\Models\EmailRecebido;
use App\Models\Mensagem;
use App\Models\Tarefa;
use App\Services\LeitorDeEml;
use App\Services\RecebimentoDeEmails;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\Client\Request;
use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\Http;
use Illuminate\Support\Facades\Storage;
use Tests\TestCase;

class RespostaPorEmailTest extends TestCase
{
    use RefreshDatabase;

    private const GMAIL = 'https://gmail.googleapis.com/gmail/v1/users/me';

    private const GRAPH = 'https://graph.microsoft.com/v1.0/me';

    private Tarefa $tarefa;

    /** Tarefa que veio de um e-mail do João, com a Ana em cópia, recebido na caixa conectada. */
    private function tarefaDeEmail(string $provedor = 'google', bool $responder = true): Conexao
    {
        $eu = $this->entrarComo();
        $conexao = $eu->conexoes()->create([
            'provedor' => $provedor, 'id_externo' => 'c-1', 'email' => 'eu@gmail.com', 'nome' => 'Eu',
            'token' => 'token', 'expira_em' => now()->addHour(), 'escopos' => Conexao::ESCOPOS[$provedor],
            'pasta' => 'Label_1', 'responder_por_email' => $responder,
        ]);
        $this->tarefa = Tarefa::create(['titulo' => 'Impressora', 'status' => 'Aberta', 'abertura' => today()]);
        $conexao->emailsRecebidos()->create([
            'id_externo' => 'm1', 'thread_id' => 't1', 'message_id' => 'm1@cliente', 'impressao' => EmailRecebido::impressaoDoId('m1@cliente'),
            'assunto' => 'Impressora parou', 'de' => 'João <joao@cliente.com>', 'de_email' => 'joao@cliente.com',
            'para' => 'Eu <eu@gmail.com>', 'cc' => 'Ana <ana@cliente.com>', 'recebido_em' => now()->subHour(),
            'corpo' => 'A impressora não liga.', 'situacao' => EmailRecebido::APROVADO, 'tarefa_id' => $this->tarefa->id,
        ]);

        return $conexao;
    }

    public function test_mensagem_da_conversa_sai_como_resposta_pelo_gmail_e_a_copia_nao_volta_para_a_tarefa(): void
    {
        Storage::fake('local');
        $this->tarefaDeEmail();
        Http::fake([
            self::GMAIL.'/messages/send' => Http::response(['id' => 's1', 'threadId' => 't1']),
            self::GMAIL.'/messages/s1*' => Http::response(['payload' => ['headers' => [['name' => 'Message-Id', 'value' => '<saiu@mail.gmail.com>']]]]),
        ]);

        $this->post("/tarefas/{$this->tarefa->id}/mensagens", [
            'texto' => 'Já troquei o cabo.',
            'anexos' => [UploadedFile::fake()->createWithContent('foto.txt', 'conteudo')],
        ], ['Accept' => 'application/json'])->assertCreated()->assertJsonPath('recarregar', false);

        Http::assertSent(function (Request $request) {
            if ($request->url() !== self::GMAIL.'/messages/send') {
                return false;
            }
            $email = app(LeitorDeEml::class)->ler(base64_decode(strtr($request['raw'], '-_', '+/')));

            return $request['threadId'] === 't1'
                && $email['referencias'] === ['m1@cliente']
                && $email['assunto'] === 'Re: Impressora parou'
                && $email['para'] === 'joao@cliente.com, ana@cliente.com' // sem a própria caixa
                && str_starts_with($email['corpo'], 'Já troquei o cabo.')
                && str_ends_with($email['corpo'], 'Admin de Teste') // quem escreveu assina
                && $email['anexos'] === ['foto.txt'];
        });

        $mensagem = Mensagem::where('tipo', Mensagem::MENSAGEM)->sole();
        $this->assertSame(EmailRecebido::impressaoDoId('saiu@mail.gmail.com'), $mensagem->impressao);

        // A busca acha a resposta nos Enviados: ela é reconhecida e não se repete na conversa.
        $copia = Conexao::sole()->emailsRecebidos()->make([
            'id_externo' => 's1', 'thread_id' => 't1', 'impressao' => $mensagem->impressao, 'corpo' => 'Já troquei o cabo.',
        ]);
        app(RecebimentoDeEmails::class)->destinar($copia);
        $this->assertSame([EmailRecebido::ADICIONADO, 1], [$copia->situacao, Mensagem::where('tipo', Mensagem::MENSAGEM)->count()]);
    }

    public function test_pelo_outlook_envia_o_mime_pelo_send_mail(): void
    {
        $this->tarefaDeEmail('microsoft');
        Http::fake([self::GRAPH.'/sendMail' => Http::response(null, 202)]);

        $this->postJson("/tarefas/{$this->tarefa->id}/mensagens", ['texto' => 'Oi'])->assertCreated();

        $mime = null;
        Http::assertSent(function (Request $request) use (&$mime) {
            $mime = base64_decode($request->body());

            return $request->url() === self::GRAPH.'/sendMail' && str_contains($mime, 'In-Reply-To: <m1@cliente>');
        });
        Http::assertSentCount(1); // nada de rascunho, que pediria Mail.ReadWrite
        // Sem resposta do Graph, vale o Message-ID gerado aqui: é ele que a cópia dos Enviados vai trazer.
        $this->assertSame(EmailRecebido::impressaoDoId((new LeitorDeEml)->ler($mime)['message_id']), Mensagem::where('tipo', Mensagem::MENSAGEM)->value('impressao'));
    }

    public function test_mensagem_em_markdown_sai_formatada_e_tambem_em_texto(): void
    {
        $this->tarefaDeEmail('microsoft');
        auth()->user()->update(['formato_texto' => 'markdown']);
        Http::fake([self::GRAPH.'/sendMail' => Http::response(null, 202)]);

        $this->postJson("/tarefas/{$this->tarefa->id}/mensagens", ['texto' => 'Troquei o **cabo**'])->assertCreated();

        Http::assertSent(function (Request $request) {
            $mime = quoted_printable_decode(base64_decode($request->body()));

            return str_contains($mime, 'text/html') && str_contains($mime, 'Troquei o <strong>cabo</strong>')
                && str_contains($mime, 'text/plain') && str_contains($mime, 'Troquei o **cabo**');
        });
    }

    public function test_falha_no_envio_fica_registrada_e_a_mensagem_continua_na_conversa(): void
    {
        $this->tarefaDeEmail();
        Http::fake([self::GMAIL.'/*' => Http::response(['error' => 'x'], 500)]);

        $this->postJson("/tarefas/{$this->tarefa->id}/mensagens", ['texto' => 'Oi'])
            ->assertCreated()->assertJsonPath('recarregar', true);

        $this->assertNull(Mensagem::where('tipo', Mensagem::MENSAGEM)->sole()->impressao);
        $this->assertStringContainsString('Não foi possível enviar', Mensagem::where('tipo', Mensagem::EVENTO)->sole()->texto);
    }

    public function test_sem_a_opcao_ligada_ou_sem_email_na_tarefa_nada_e_enviado(): void
    {
        $this->tarefaDeEmail(responder: false);
        Http::fake();

        $this->postJson("/tarefas/{$this->tarefa->id}/mensagens", ['texto' => 'Só aqui'])->assertCreated();
        $outra = Tarefa::create(['titulo' => 'Sem e-mail', 'status' => 'Aberta', 'abertura' => today()]);
        Conexao::sole()->update(['responder_por_email' => true]);
        $this->postJson("/tarefas/{$outra->id}/mensagens", ['texto' => 'Também'])->assertCreated();

        Http::assertNothingSent();
    }

    public function test_a_opcao_e_ligada_na_tela_da_pasta(): void
    {
        $conexao = $this->tarefaDeEmail(responder: false);
        Http::fake([self::GMAIL.'/labels' => Http::response(['labels' => [['id' => 'Label_1', 'name' => 'GSTI', 'type' => 'user']]])]);

        $this->get('/configuracoes/conexoes/google/pasta')->assertOk()->assertSee('Responder por e-mail');
        $this->put('/configuracoes/conexoes/google/pasta', ['pasta' => 'Label_1', 'responder_por_email' => '1'])->assertRedirect();
        $this->assertTrue($conexao->fresh()->responder_por_email);
        $this->put('/configuracoes/conexoes/google/pasta', ['pasta' => 'Label_1'])->assertRedirect();
        $this->assertFalse($conexao->fresh()->responder_por_email);
    }
}
