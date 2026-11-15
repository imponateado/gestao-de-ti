<?php

use Illuminate\Database\Migrations\Migration;
use Illuminate\Support\Facades\DB;

return new class extends Migration
{
    /** As triagens com que todo banco começa, nas cores de semáforo da triagem. */
    private const TRIAGENS = [
        'Emergência' => '#d32f2f',
        'Urgência' => '#f9a825',
        'Não urgente' => '#388e3c',
    ];

    public function up(): void
    {
        // Fica na migration (e não no seeder) porque o banco criado sozinho na primeira vez só
        // recebe as migrations. Uma triagem que já existe com o mesmo título é mantida como está.
        foreach (self::TRIAGENS as $titulo => $cor) {
            DB::table('triagens')->insertOrIgnore(['titulo' => $titulo, 'cor' => $cor, 'created_at' => now(), 'updated_at' => now()]);
        }
    }

    public function down(): void
    {
        DB::table('triagens')->whereIn('titulo', array_keys(self::TRIAGENS))->delete();
    }
};
