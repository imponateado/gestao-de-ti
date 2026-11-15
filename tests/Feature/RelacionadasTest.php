<?php

namespace Tests\Feature;

use App\Models\Mensagem;
use App\Models\Tarefa;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Tests\TestCase;

class RelacionadasTest extends TestCase
{
    use RefreshDatabase;

    protected function setUp(): void
    {
        parent::setUp();
        $this->entrarComo();
    }

    private function tarefa(string $titulo): Tarefa
    {
        return Tarefa::create(['titulo' => $titulo, 'status' => 'Aberta', 'abertura' => today()]);
    }

    private function eventos(Tarefa $tarefa): array
    {
        return $tarefa->mensagens()->where('tipo', Mensagem::EVENTO)->orderBy('id')->pluck('texto')->all();
    }

    public function test_relacionar_pelo_formulario_vale_nos_dois_sentidos_e_fica_registrado(): void
    {
        [$a, $b, $c] = [$this->tarefa('Nota de maio'), $this->tarefa('Nota de junho'), $this->tarefa('Nota de julho')];

        $this->put("/tarefas/{$a->id}", [
            'titulo' => 'Nota de maio', 'status' => 'Aberta', '_relacionadas' => '1',
            'relacionadas' => [$b->id, $c->id, $a->id, $b->id], // a própria tarefa e repetidas são ignoradas
        ])->assertRedirect('/tarefas')->assertSessionHasNoErrors();

        $this->assertSame([$b->id, $c->id], $a->fresh()->relacionadas()->pluck('id')->all());
        $this->assertSame([$a->id], $b->fresh()->relacionadas()->pluck('id')->all());
        $this->assertSame(['Relacionada à tarefa 0002', 'Relacionada à tarefa 0003'], $this->eventos($a));
        $this->assertSame(['Relacionada à tarefa 0001'], $this->eventos($b));

        // Na lista, a linha mostra quantas, e o botão leva as relacionadas para o modal.
        $this->get('/tarefas')->assertOk()
            ->assertSee('title="Relacionada a 0002, 0003">↔ 2', false)
            ->assertSee('&quot;relacionadas&quot;:['.$b->id.','.$c->id.']', false)
            ->assertSee('<option value="#0003 · Nota de julho">', false);

        // Tirar uma desfaz a relação, de novo nas duas pontas.
        $this->put("/tarefas/{$a->id}", ['titulo' => 'Nota de maio', 'status' => 'Aberta', '_relacionadas' => '1', 'relacionadas' => [$c->id]]);
        $this->assertSame([$c->id], $a->fresh()->relacionadas()->pluck('id')->all());
        $this->assertSame([], $b->fresh()->relacionadas()->all());
        $this->assertContains('Relação com a tarefa 0002 desfeita', $this->eventos($a));
        $this->assertContains('Relação com a tarefa 0001 desfeita', $this->eventos($b));

        // Formulário sem o campo (outra tela) não mexe nas relações; com o campo vazio, tira todas.
        $this->put("/tarefas/{$a->id}", ['titulo' => 'Nota de maio', 'status' => 'Pausada']);
        $this->assertSame([$c->id], $a->fresh()->relacionadas()->pluck('id')->all());
        $this->put("/tarefas/{$a->id}", ['titulo' => 'Nota de maio', 'status' => 'Pausada', '_relacionadas' => '1']);
        $this->assertSame([], $a->fresh()->relacionadas()->all());
    }

    public function test_relacionada_inexistente_e_recusada_sem_salvar_nada(): void
    {
        $a = $this->tarefa('Nota de maio');

        $this->from('/tarefas')
            ->put("/tarefas/{$a->id}", ['titulo' => 'Outro título', 'status' => 'Aberta', '_relacionadas' => '1', 'relacionadas' => [999]])
            ->assertRedirect('/tarefas')->assertSessionHasErrors('relacionadas.0');

        $this->assertSame('Nota de maio', $a->fresh()->titulo);
    }

    public function test_nova_tarefa_ja_nasce_relacionada(): void
    {
        $a = $this->tarefa('Nota de maio');

        $this->post('/tarefas', ['titulo' => 'Nota de junho', 'status' => 'Aberta', '_relacionadas' => '1', 'relacionadas' => [$a->id]])
            ->assertRedirect('/tarefas')->assertSessionHasNoErrors();

        $nova = Tarefa::where('titulo', 'Nota de junho')->sole();
        $this->assertSame([$a->id], $nova->relacionadas()->pluck('id')->all());
        $this->assertSame(['Tarefa aberta.', 'Relacionada à tarefa 0001'], $this->eventos($nova));
    }

    public function test_mencionar_numero_na_conversa_relaciona(): void
    {
        [$a, $b] = [$this->tarefa('Nota de maio'), $this->tarefa('Nota de junho')];

        $this->postJson("/tarefas/{$a->id}/mensagens", ['texto' => 'Igual à #0002 (ou #2), não à #999 nem a esta, #1. NF&#38; não conta.'])
            ->assertCreated()
            ->assertJsonPath('texto', 'Igual à #0002 (ou #2), não à #999 nem a esta, #1. NF&#38; não conta.')
            ->assertJsonPath('relacionadas', [['id' => $b->id, 'titulo' => 'Nota de junho']]);

        $this->assertSame([$b->id], $a->fresh()->relacionadas()->pluck('id')->all());
        $this->assertSame(['Relacionada à tarefa 0002 (mencionada na conversa)'], $this->eventos($a));
        $this->assertSame(['Relacionada à tarefa 0001 (mencionada na conversa)'], $this->eventos($b));

        // Mencionar de novo não duplica nem registra outra vez.
        $this->postJson("/tarefas/{$a->id}/mensagens", ['texto' => 'De novo #0002'])->assertJsonPath('relacionadas', []);
        $this->assertCount(1, $this->eventos($a));
    }

    public function test_excluir_uma_tarefa_desfaz_as_relacoes_dela(): void
    {
        [$a, $b] = [$this->tarefa('Nota de maio'), $this->tarefa('Nota de junho')];
        $a->relacionar($b);

        $this->delete("/tarefas/{$b->id}")->assertRedirect('/tarefas');

        $this->assertSame([], $a->fresh()->relacionadas()->all());
        $this->get('/tarefas')->assertOk()->assertDontSee('↔');
    }
}
