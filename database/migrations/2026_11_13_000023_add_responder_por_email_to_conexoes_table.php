<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

/** O dono da caixa escolhe se as mensagens das tarefas que vieram dela são respondidas por e-mail. */
return new class extends Migration
{
    public function up(): void
    {
        Schema::table('conexoes', function (Blueprint $table) {
            $table->boolean('responder_por_email')->default(false)->after('pasta_nome');
        });
    }

    public function down(): void
    {
        Schema::table('conexoes', function (Blueprint $table) {
            $table->dropColumn('responder_por_email');
        });
    }
};
