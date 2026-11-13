<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('mensagens', function (Blueprint $table) {
            // Autor de fora do cadastro de pessoas (remetente de um e-mail importado).
            $table->string('autor_nome', 120)->nullable()->after('autor_id');
        });
    }

    public function down(): void
    {
        Schema::table('mensagens', function (Blueprint $table) {
            $table->dropColumn('autor_nome');
        });
    }
};
