<?php

namespace App\Http\Controllers;

use App\Models\Pessoa;
use Illuminate\Http\JsonResponse;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Illuminate\View\View;
use Laravel\Passkeys\Actions\GenerateRegistrationOptions;
use Laravel\Passkeys\Actions\StorePasskey;
use Laravel\Passkeys\Http\Requests\PasskeyRegistrationRequest;
use Laravel\Passkeys\Support\WebAuthn;

/**
 * Link de acesso: deixa uma pessoa cadastrar uma passkey sem estar logada.
 * É como alguém ganha a primeira passkey (ou uma nova, se perdeu o aparelho),
 * já que não existe senha. O link é de uso único e expira.
 */
class ConviteController extends Controller
{
    /**
     * Gera (ou troca) o link de acesso de uma pessoa. Quem tem o link entra como ela, por isso,
     * além da permissão pessoas.gerar_link, só vale para quem a pessoa logada pode gerenciar.
     */
    public function gerar(Request $request, Pessoa $pessoa): RedirectResponse
    {
        abort_if($request->user()->cannot('gerenciar', $pessoa), 403);

        return redirect()->route('pessoas.index')->with('convite', [
            'nome' => $pessoa->nome,
            'url' => $pessoa->gerarConvite(),
        ]);
    }

    public function formulario(Pessoa $pessoa, string $codigo): View
    {
        if (! $pessoa->conviteValido($codigo)) {
            abort(response()->view('auth.convite-invalido', status: 410));
        }

        return view('auth.convite', ['pessoa' => $pessoa, 'codigo' => $codigo]);
    }

    /** Entra pelo link sem cadastrar passkey, para navegadores que não suportam. Vale uma vez, como o cadastro. */
    public function entrar(Request $request, Pessoa $pessoa, string $codigo): RedirectResponse
    {
        abort_unless($pessoa->conviteValido($codigo), 410, 'Este link de acesso não vale mais.');

        if ($pessoa->situacao !== Pessoa::ATIVA) {
            return redirect()->route('login')->with('aviso', 'O seu acesso ainda aguarda a aprovação de um administrador.');
        }

        $pessoa->encerrarConvite();
        // Lembrado no navegador: sem passkey, sair significaria pedir outro link.
        Auth::login($pessoa, remember: true);
        $request->session()->regenerate();

        return redirect('/');
    }

    /** Desafio do WebAuthn para criar a passkey, guardado na sessão até a resposta voltar. */
    public function opcoes(Request $request, Pessoa $pessoa, string $codigo, GenerateRegistrationOptions $gerar): JsonResponse
    {
        abort_unless($pessoa->conviteValido($codigo), 410, 'Este link de acesso não vale mais.');

        $opcoes = $gerar($pessoa);
        $request->session()->put('passkey.registration_options', WebAuthn::toJson($opcoes));

        return response()->json(['options' => WebAuthn::toBrowserArray($opcoes)]);
    }

    public function store(PasskeyRegistrationRequest $request, Pessoa $pessoa, string $codigo, StorePasskey $guardar): JsonResponse
    {
        abort_unless($pessoa->conviteValido($codigo), 410, 'Este link de acesso não vale mais.');

        $guardar($pessoa, $request->string('name')->toString(), $request->credential(), $request->registrationOptions());
        $pessoa->encerrarConvite();

        // Quem ainda aguarda aprovação fica com a passkey pronta, mas não entra.
        if ($pessoa->situacao !== Pessoa::ATIVA) {
            $request->session()->flash('aviso', 'Passkey cadastrada. Você poderá entrar assim que um administrador aprovar o seu acesso.');

            return response()->json(['redirect' => route('login')]);
        }

        Auth::login($pessoa);
        $request->session()->regenerate();

        return response()->json(['redirect' => route('tarefas.index')]);
    }
}
