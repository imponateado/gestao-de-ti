<?php

namespace App\Http\Controllers;

use App\Models\Pessoa;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Illuminate\Support\Facades\Hash;
use Illuminate\Validation\ValidationException;
use Illuminate\View\View;

class AutenticacaoController extends Controller
{
    public function formulario(): View
    {
        return view('auth.entrar');
    }

    public function entrar(Request $request): RedirectResponse
    {
        $dados = $request->validate([
            'email' => ['required', 'email'],
            'senha' => ['required', 'string'],
        ]);

        // Só pessoas ativas entram: solicitação pendente tem senha, mas ainda não tem acesso.
        $credenciais = ['email' => $dados['email'], 'password' => $dados['senha'], 'situacao' => Pessoa::ATIVA];

        if (! Auth::attempt($credenciais, $request->boolean('lembrar'))) {
            $pendente = Pessoa::where('email', $dados['email'])->where('situacao', Pessoa::PENDENTE)->first();
            $aguardando = $pendente && $pendente->senha && Hash::check($dados['senha'], $pendente->senha);

            throw ValidationException::withMessages([
                'email' => $aguardando
                    ? 'Seu pedido de acesso ainda aguarda a aprovação de um administrador.'
                    : 'E-mail ou senha incorretos.',
            ]);
        }

        $request->session()->regenerate();

        return redirect()->intended(route('tarefas.index'));
    }

    public function sair(Request $request): RedirectResponse
    {
        Auth::logout();
        $request->session()->invalidate();
        $request->session()->regenerateToken();

        return redirect()->route('login');
    }
}
