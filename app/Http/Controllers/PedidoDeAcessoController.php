<?php

namespace App\Http\Controllers;

use App\Models\Papel;
use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Time;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Arr;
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
        return view('auth.pedir-acesso', ['papeis' => Papel::emOrdemAlfabetica(), 'times' => Time::emOrdemAlfabetica(), 'projetos' => Projeto::emOrdemAlfabetica()]);
    }

    public function store(Request $request): RedirectResponse
    {
        $dados = $request->validate([
            'nome' => ['required', 'string', 'max:120'],
            'email' => ['required', 'email', 'max:255', Rule::unique('pessoas', 'email')->withoutTrashed()],
            'times' => ['nullable', 'array'],
            'times.*' => ['integer', 'distinct', Rule::exists('times', 'id')->withoutTrashed()],
            'projetos' => ['nullable', 'array'],
            'projetos.*' => ['integer', 'distinct', Rule::exists('projetos', 'id')->withoutTrashed()],
            'papel' => ['required', 'string', Rule::exists('papeis', 'nome')->withoutTrashed()],
        ]);

        $times = Arr::pull($dados, 'times') ?? [];
        $projetos = Arr::pull($dados, 'projetos') ?? [];
        $pessoa = Pessoa::create($dados + ['situacao' => Pessoa::PENDENTE, 'admin' => false]);
        $pessoa->times()->sync($times);
        $pessoa->projetos()->sync($projetos);

        return redirect($pessoa->gerarConvite())
            ->with('aviso', 'Pedido enviado. Agora cadastre a passkey que você vai usar para entrar.');
    }
}
