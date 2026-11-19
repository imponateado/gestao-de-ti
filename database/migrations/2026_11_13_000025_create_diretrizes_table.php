<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

/**
 * Diretrizes: regras que valem para as tarefas de alguns projetos (ou de todos, quando não têm
 * projeto) e aparecem no modal da tarefa. Só se criam e excluem; errou, exclui e cria de novo.
 * Gestor e Administrador ganham as três permissões novas (os demais papéis não veem a aba).
 */
return new class extends Migration
{
    private const PAPEIS = ['Gestor', 'Administrador'];

    private const PERMISSOES = ['diretrizes.ver', 'diretrizes.criar', 'diretrizes.excluir'];

    public function up(): void
    {
        Schema::create('diretrizes', function (Blueprint $table) {
            $table->id();
            $table->string('titulo', 120);
            $table->text('descricao')->nullable(); // Markdown
            $table->timestamps();
            $table->softDeletes();
            $table->foreignId('excluido_por_id')->nullable()->constrained('pessoas')->nullOnDelete();
        });

        // Sem nenhuma linha aqui, a diretriz vale para todas as tarefas.
        Schema::create('diretriz_projeto', function (Blueprint $table) {
            $table->foreignId('diretriz_id')->constrained('diretrizes')->cascadeOnDelete();
            $table->foreignId('projeto_id')->constrained('projetos')->cascadeOnDelete();
            $table->primary(['diretriz_id', 'projeto_id']);
        });

        $this->trocar(fn (array $permissoes) => array_values(array_unique([...$permissoes, ...self::PERMISSOES])));
    }

    public function down(): void
    {
        $this->trocar(fn (array $permissoes) => array_values(array_diff($permissoes, self::PERMISSOES)));
        Schema::dropIfExists('diretriz_projeto');
        Schema::dropIfExists('diretrizes');
    }

    private function trocar(callable $mudanca): void
    {
        foreach (DB::table('papeis')->whereIn('nome', self::PAPEIS)->get() as $papel) {
            $permissoes = json_decode($papel->permissoes ?? '[]', true) ?: [];
            DB::table('papeis')->where('id', $papel->id)->update(['permissoes' => json_encode($mudanca($permissoes))]);
        }
    }
};
