<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Database\Schema\Blueprint;
use Illuminate\Support\Facades\Schema;

return new class extends Migration
{
    public function up(): void
    {
        Schema::table('tarefas', function (Blueprint $table) {
            // Opcional. Passado o prazo sem a tarefa estar concluída, ela aparece como atrasada.
            $table->date('prazo')->nullable()->after('abertura');
        });
    }

    public function down(): void
    {
        Schema::table('tarefas', function (Blueprint $table) {
            $table->dropColumn('prazo');
        });
    }
};
