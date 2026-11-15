<?php

namespace Tests\Feature;

use App\Models\Conexao;
use App\Models\EmailRecebido;
use App\Models\Mensagem;
use App\Models\Pessoa;
use App\Models\Tarefa;
use App\Models\Triagem;
use App\Services\RecebimentoDeEmails;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Tests\TestCase;

class ExclusaoLogicaTest extends TestCase
{
    use RefreshDatabase;

    private Pessoa $admin;

    protected function setUp(): void
    {
        parent::setUp();
        $this->admin = $this->entrarComo();
    }

    public function test_excluir_guarda_quando_e_quem_e_o_registro_some_das_telas(): void
    {
        $tarefa = Tarefa::create(['titulo' => 'Trocar toner', 'status' => 'Aberta', 'abertura' => today()]);
        $urgencia = Triagem::where('titulo', 'Urgência')->sole();

        $this->delete("/tarefas/{$tarefa->id}")->assertRedirect('/tarefas');
        $this->delete("/triagens/{$urgencia->id}")->assertRedirect('/triagens');

        foreach ([$tarefa, $urgencia] as $registro) {
            $guardado = $registro::withTrashed()->find($registro->id);
            $this->assertNotNull($guardado->deleted_at);
            $this->assertSame($this->admin->id, $guardado->excluido_por_id);
            $this->assertTrue($guardado->excluidoPor->is($this->admin));
        }

        $this->get('/tarefas')->assertDontSee('Trocar toner');
        $this->get('/triagens')->assertDontSee('Urgência')->assertSee('Emergência');

        // Restaurar (ainda sem tela) traz de volta e esquece quem excluiu.
        $tarefa = Tarefa::withTrashed()->find($tarefa->id);
        $tarefa->restore();
        $this->assertNull($tarefa->fresh()->excluido_por_id);
        $this->get('/tarefas')->assertSee('Trocar toner');
    }

    public function test_excluido_libera_o_nome_e_nao_vale_mais_nas_validacoes(): void
    {
        $urgencia = Triagem::where('titulo', 'Urgência')->sole();
        $this->delete("/triagens/{$urgencia->id}");

        // O título volta a poder ser usado...
        $this->post('/triagens', ['titulo' => 'Urgência', 'cor' => '#ffa000'])->assertSessionHasNoErrors();
        $this->assertSame(2, Triagem::withTrashed()->where('titulo', 'Urgência')->count());

        // ...e a triagem excluída não pode mais ser escolhida numa tarefa.
        $this->from('/tarefas')->post('/tarefas', ['titulo' => 'X', 'status' => 'Aberta', 'triagem_id' => $urgencia->id])
            ->assertSessionHasErrors('triagem_id');

        // Com pessoas também: o e-mail de quem foi excluído pode ser cadastrado de novo.
        $ana = Pessoa::create(['nome' => 'Ana', 'email' => 'ana@exemplo.com', 'papel' => 'Analista']);
        $this->delete("/pessoas/{$ana->id}");
        $this->post('/pessoas', ['nome' => 'Ana Nova', 'email' => 'ana@exemplo.com', 'papel' => 'Analista', 'admin' => '0'])
            ->assertSessionHasNoErrors();
        $this->assertSame(['Ana Nova'], Pessoa::where('email', 'ana@exemplo.com')->pluck('nome')->all());
    }

    public function test_excluir_pessoa_destroi_as_credenciais_e_recusar_solicitacao_apaga_de_verdade(): void
    {
        $ana = Pessoa::create(['nome' => 'Ana', 'email' => 'ana@exemplo.com', 'papel' => 'Analista']);
        $ana->gerarConvite();
        $conexao = $ana->conexoes()->create(['provedor' => 'google', 'id_externo' => 'g-1', 'token' => 'segredo', 'escopos' => Conexao::ESCOPOS['google']]);
        $conexao->emailsRecebidos()->create(['id_externo' => 'm1', 'impressao' => str_repeat('a', 64), 'corpo' => 'x']);

        $this->delete("/pessoas/{$ana->id}")->assertRedirect('/pessoas');

        $guardada = Pessoa::withTrashed()->find($ana->id);
        $this->assertTrue($guardada->trashed());
        $this->assertNull($guardada->convite_hash);
        $this->assertSame(0, Conexao::count());          // tokens apagados de verdade
        $this->assertSame(0, EmailRecebido::count());    // os e-mails daquela caixa vão junto

        $pedido = Pessoa::create(['nome' => 'Luis', 'email' => 'luis@cliente.com', 'papel' => 'Analista', 'situacao' => Pessoa::PENDENTE]);
        $this->delete("/pessoas/{$pedido->id}")->assertRedirect('/pessoas');
        $this->assertNull(Pessoa::withTrashed()->find($pedido->id));
    }

    public function test_resposta_por_email_nao_entra_em_tarefa_excluida(): void
    {
        $tarefa = Tarefa::create(['titulo' => 'Nota', 'status' => 'Aberta', 'abertura' => today()]);
        $tarefa->mensagens()->create(['tipo' => Mensagem::MENSAGEM, 'texto' => 'Segue a nota', 'impressao' => EmailRecebido::impressaoDoId('nota@eu')]);
        $tarefa->delete();

        $conexao = $this->admin->conexoes()->create(['provedor' => 'google', 'id_externo' => 'g-1']);
        $resposta = $conexao->emailsRecebidos()->make([
            'id_externo' => 'r1', 'impressao' => EmailRecebido::impressaoDoId('resposta@luis'),
            'referencias' => [EmailRecebido::impressaoDoId('nota@eu')], 'corpo' => 'Recebido.',
        ]);

        app(RecebimentoDeEmails::class)->destinar($resposta);

        $this->assertSame([EmailRecebido::PENDENTE, null], [$resposta->situacao, $resposta->tarefa_id]);
        $this->assertSame(1, Mensagem::where('tarefa_id', $tarefa->id)->count());
    }
}
