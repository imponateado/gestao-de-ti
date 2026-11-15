<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // A mesma mensagem duas vezes na mesma caixa (uma cópia dentro da pasta) fica só uma vez.
        DB::statement('
            delete from emails_recebidos
            where exists (
                select 1 from emails_recebidos anterior
                where anterior.conexao_id = emails_recebidos.conexao_id
                  and anterior.impressao = emails_recebidos.impressao
                  and anterior.id < emails_recebidos.id
            )
        ');

        Schema::table('emails_recebidos', function (Blueprint $table) {
            // Já foram buscadas na caixa as outras mensagens da conversa (as enviadas, por exemplo)?
            $table->boolean('conversa_completa')->default(false);
            $table->unique(['conexao_id', 'impressao']);
        });
    }

    public function down(): void
    {
        Schema::table('emails_recebidos', function (Blueprint $table) {
            $table->dropUnique(['conexao_id', 'impressao']);
            $table->dropColumn('conversa_completa');
        });
    }
};
