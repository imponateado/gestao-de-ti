<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // Aparências criadas pelas pessoas: um nome e duas cores (#rrggbb), à disposição de todos.
        Schema::create('aparencias', function (Blueprint $table) {
            $table->id();
            $table->string('nome', 40);
            $table->string('cor_fundo', 7);
            $table->string('cor_texto', 7);
            // Quem criou. Se a pessoa for excluída, a aparência continua, sem autor.
            $table->foreignId('pessoa_id')->nullable()->constrained('pessoas')->nullOnDelete();
            $table->timestamps();
        });

        Schema::table('pessoas', function (Blueprint $table) {
            // Aparência de usuário em uso; nula quando a pessoa usa uma fixa ou a automática.
            $table->foreignId('aparencia_id')->nullable()->constrained('aparencias')->nullOnDelete();
        });

        // A antiga paleta "personalizada" de cada pessoa vira uma aparência compartilhada,
        // e quem a estava usando continua vendo as mesmas cores.
        foreach (DB::table('pessoas')->whereNotNull('cor_fundo')->whereNotNull('cor_texto')->get() as $pessoa) {
            $id = DB::table('aparencias')->insertGetId([
                'nome' => mb_substr('Cores de '.$pessoa->nome, 0, 40),
                'cor_fundo' => $pessoa->cor_fundo,
                'cor_texto' => $pessoa->cor_texto,
                'pessoa_id' => $pessoa->id,
                'created_at' => now(),
                'updated_at' => now(),
            ]);

            if ($pessoa->paleta === 'personalizada') {
                DB::table('pessoas')->where('id', $pessoa->id)->update(['aparencia_id' => $id]);
            }
        }

        DB::table('pessoas')->where('paleta', 'personalizada')->update(['paleta' => null]);

        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn(['cor_fundo', 'cor_texto']);
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->string('cor_fundo', 7)->nullable();
            $table->string('cor_texto', 7)->nullable();
        });

        foreach (DB::table('pessoas')->whereNotNull('aparencia_id')->get() as $pessoa) {
            $aparencia = DB::table('aparencias')->find($pessoa->aparencia_id);
            DB::table('pessoas')->where('id', $pessoa->id)->update([
                'paleta' => 'personalizada',
                'cor_fundo' => $aparencia->cor_fundo,
                'cor_texto' => $aparencia->cor_texto,
            ]);
        }

        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropConstrainedForeignId('aparencia_id');
        });
        Schema::dropIfExists('aparencias');
    }
};
