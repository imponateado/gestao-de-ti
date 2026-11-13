<?php

namespace Tests;

use App\Models\Pessoa;
use Illuminate\Foundation\Testing\TestCase as BaseTestCase;

abstract class TestCase extends BaseTestCase
{
    /** Cria uma pessoa ativa e entra como ela. Por padrão é administradora. */
    protected function entrarComo(array $dados = []): Pessoa
    {
        $pessoa = Pessoa::create($dados + [
            'nome' => 'Admin de Teste',
            'email' => 'admin@teste.com',
            'senha' => 'senha-de-teste',
            'time' => 'Testes',
            'papel' => 'Gestor',
            'admin' => true,
        ]);

        $this->actingAs($pessoa);

        return $pessoa;
    }
}
