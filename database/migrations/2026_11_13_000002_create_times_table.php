<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::create('times', function (Blueprint $table) {
            $table->id();
            $table->string('nome', 60)->unique();
            $table->timestamps();
        });

        // Uma pessoa pode estar em vários times.
        Schema::create('pessoa_time', function (Blueprint $table) {
            $table->foreignId('pessoa_id')->constrained('pessoas')->cascadeOnDelete();
            $table->foreignId('time_id')->constrained('times')->cascadeOnDelete();
            $table->primary(['pessoa_id', 'time_id']);
        });

        // O time deixa de ser um texto livre na pessoa: o que cada uma tinha vira cadastro e vínculo.
        foreach (DB::table('pessoas')->get(['id', 'time']) as $pessoa) {
            $nome = trim((string) $pessoa->time);
            if ($nome === '') {
                continue;
            }

            $timeId = DB::table('times')->where('nome', $nome)->value('id')
                ?? DB::table('times')->insertGetId(['nome' => $nome, 'created_at' => now(), 'updated_at' => now()]);

            DB::table('pessoa_time')->insert(['pessoa_id' => $pessoa->id, 'time_id' => $timeId]);
        }

        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn('time');
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->string('time', 60)->default('');
        });

        // Volta a caber um só: fica o primeiro time de cada pessoa, em ordem alfabética.
        $vinculos = DB::table('pessoa_time')->join('times', 'times.id', '=', 'pessoa_time.time_id')
            ->orderByDesc('times.nome')->get(['pessoa_id', 'nome']);
        foreach ($vinculos as $vinculo) {
            DB::table('pessoas')->where('id', $vinculo->pessoa_id)->update(['time' => $vinculo->nome]);
        }

        Schema::dropIfExists('pessoa_time');
        Schema::dropIfExists('times');
    }
};
