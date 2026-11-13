<?php

namespace App\Http\Controllers;

use App\Models\Conexao;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\View\View;
use Laravel\Socialite\Facades\Socialite;
use Laravel\Socialite\Two\InvalidStateException;
use Symfony\Component\HttpFoundation\RedirectResponse as RedirecionamentoExterno;
use Throwable;

/**
 * Configurações → Conexões: a pessoa logada entra com a conta de e-mail dela (OAuth2) e
 * autoriza o sistema a receber e enviar e-mails em seu nome.
 * Conectar não cria login nem troca a forma de entrar no sistema.
 */
class ConexaoController extends Controller
{
    public function index(Request $request): View
    {
        $conexoes = $request->user()->conexoes()->get()->keyBy('provedor');

        return view('configuracoes.conexoes', [
            'provedores' => collect(Conexao::PROVEDORES)->map(fn (string $nome, string $chave) => [
                'nome' => $nome,
                'configurado' => Conexao::configurado($chave),
                'conexao' => $conexoes->get($chave),
                'retorno' => route('configuracoes.conexoes.retorno', $chave),
            ]),
        ]);
    }

    /** Manda a pessoa para a tela de autorização do provedor. */
    public function conectar(string $provedor): RedirecionamentoExterno|RedirectResponse
    {
        if (! Conexao::configurado($provedor)) {
            return $this->voltar(Conexao::PROVEDORES[$provedor].' ainda não está configurado neste sistema.');
        }

        return $this->driver($provedor)->redirect();
    }

    /** O provedor devolve a pessoa para cá, com o código que vira a conexão. */
    public function retorno(Request $request, string $provedor): RedirectResponse
    {
        $nome = Conexao::PROVEDORES[$provedor];

        if (! Conexao::configurado($provedor)) {
            return $this->voltar("{$nome} ainda não está configurado neste sistema.");
        }
        if ($request->filled('error') || ! $request->filled('code')) {
            return $this->voltar("A conexão com {$nome} foi cancelada.");
        }

        try {
            $conta = $this->driver($provedor)->user();
        } catch (InvalidStateException) {
            return $this->voltar("A conexão com {$nome} expirou ou foi iniciada em outra aba. Tente de novo.");
        } catch (Throwable $erro) {
            report($erro);

            return $this->voltar("Não foi possível concluir a conexão com {$nome}.");
        }

        $pessoa = $request->user();
        $idExterno = (string) $conta->getId();

        if ($idExterno === '') {
            return $this->voltar("{$nome} não informou qual é a conta.");
        }
        if (Conexao::where('provedor', $provedor)->where('id_externo', $idExterno)->where('pessoa_id', '!=', $pessoa->id)->exists()) {
            return $this->voltar("Essa conta {$nome} já está conectada a outra pessoa do sistema.");
        }

        $anterior = $pessoa->conexoes()->where('provedor', $provedor)->first();

        $pessoa->conexoes()->updateOrCreate(['provedor' => $provedor], [
            'id_externo' => $idExterno,
            'nome' => $conta->getName() ?: $conta->getNickname() ?: $anterior?->nome,
            'email' => $conta->getEmail() ?: $anterior?->email,
            'token' => $conta->token ?? null,
            'token_de_renovacao' => $conta->refreshToken ?? $anterior?->token_de_renovacao,
            'expira_em' => isset($conta->expiresIn) ? now()->addSeconds((int) $conta->expiresIn) : null,
            'escopos' => $conta->approvedScopes ?? null,
        ]);

        $conexao = $pessoa->conexoes()->where('provedor', $provedor)->first();

        return $this->voltar($conexao->podeUsarEmail()
            ? "Conta {$nome} conectada."
            : "Conta {$nome} conectada, mas sem a permissão de ler e enviar e-mails. Conecte de novo e aceite as permissões pedidas.");
    }

    public function destroy(Request $request, string $provedor): RedirectResponse
    {
        $request->user()->conexoes()->where('provedor', $provedor)->delete();

        return $this->voltar('Conta '.Conexao::PROVEDORES[$provedor].' desconectada.');
    }

    private function driver(string $provedor)
    {
        $driver = Socialite::driver($provedor)
            ->redirectUrl(route('configuracoes.conexoes.retorno', $provedor))
            ->setScopes(Conexao::ESCOPOS[$provedor]);

        // O Google só entrega o token de renovação (acesso sem a pessoa presente) quando pedido assim.
        return $provedor === 'google' ? $driver->with(['access_type' => 'offline', 'prompt' => 'consent']) : $driver;
    }

    private function voltar(string $aviso): RedirectResponse
    {
        return redirect()->route('configuracoes.conexoes.index')->with('aviso', $aviso);
    }
}
