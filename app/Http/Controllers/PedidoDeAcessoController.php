<?php

namespace App\Http\Controllers;

use App\Models\Papel;
use App\Models\Pessoa;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Pedido de acesso feito na tela de login, por quem ainda não tem conta.
 * Vira uma solicitação pendente, igual às feitas de dentro do sistema, e a pessoa
 * já segue para cadastrar a passkey dela (que só passa a abrir a porta depois da aprovação).
 */
class PedidoDeAcessoController extends Controller
{
    public function formulario(): View
    {
        return view('auth.pedir-acesso', ['papeis' => Papel::emOrdemAlfabetica()]);
    }

    public function store(Request $request): RedirectResponse
    {
        $dados = $request->validate([
            'nome' => ['required', 'string', 'max:120'],
            'email' => ['required', 'email', 'max:255', Rule::unique('pessoas', 'email')],
            'time' => ['required', 'string', 'max:60'],
            'papel' => ['required', 'string', Rule::exists('papeis', 'nome')],
        ]);

        $pessoa = Pessoa::create($dados + ['situacao' => Pessoa::PENDENTE, 'admin' => false]);

        return redirect($pessoa->gerarConvite())
            ->with('aviso', 'Pedido enviado. Agora cadastre a passkey que você vai usar para entrar.');
    }
}
