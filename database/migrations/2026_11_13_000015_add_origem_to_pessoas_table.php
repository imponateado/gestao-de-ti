<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        // De onde veio uma solicitação de adição criada pelo sistema (ex.: "E-mail da tarefa 0012").
        Schema::table('pessoas', function (Blueprint $table) {
            $table->string('origem')->nullable();
        });
    }

    public function down(): void
    {
        Schema::table('pessoas', function (Blueprint $table) {
            $table->dropColumn('origem');
        });
    }
};
