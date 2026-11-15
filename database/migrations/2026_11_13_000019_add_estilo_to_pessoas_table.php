<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // Estilo visual escolhido em Configurações → Aparência; nulo = o padrão do sistema (GSTI_ESTILO).
        Schema::table('pessoas', function (Blueprint $table) {
            $table->string('estilo', 20)->nullable();
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn('estilo');
        });
    }
};
