<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            // As duas cores da paleta "personalizada", como #rrggbb. As demais tonalidades saem delas.
            $table->string('cor_fundo', 7)->nullable();
            $table->string('cor_texto', 7)->nullable();
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn(['cor_fundo', 'cor_texto']);
        });
    }
};
