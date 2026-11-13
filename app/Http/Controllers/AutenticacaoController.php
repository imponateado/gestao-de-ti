<?php

namespace App\Http\Controllers;

use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Illuminate\View\View;

/**
 * A entrada é só por passkey: esta tela mostra o botão, e quem confere a passkey
 * e abre a sessão são as rotas do pacote laravel/passkeys.
 */
class AutenticacaoController extends Controller
{
    public function formulario(): View
    {
        return view('auth.entrar');
    }

    public function sair(Request $request): RedirectResponse
    {
        Auth::logout();
        $request->session()->invalidate();
        $request->session()->regenerateToken();

        return redirect()->route('login');
    }
}
