<?php

namespace App\Http\Controllers;

use App\Models\Papel;
use App\Models\Pessoa;
use App\Models\Projeto;
use App\Models\Time;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Arr;
use Illuminate\Support\Facades\DB;
use Illuminate\Validation\Rule;
use Illuminate\Validation\ValidationException;
use Illuminate\View\View;

/**
 * Aba Pessoas. Cada ação pede a sua permissão (pessoas.ver, .solicitar, .criar, .editar, .excluir,
 * .aprovar; ver routes/web.php). Quem não é administrador só mexe em quem pode gerenciar
 * (Pessoa::podeGerenciar()) e só dá papéis que pode atribuir (Pessoa::podeAtribuir()).
 * Tornar alguém administrador é só para administradores.
 */
class PessoaController extends Controller
{
    public function index(): View
    {
        return view('pessoas.index', [
            'pessoas' => Pessoa::emOrdemAlfabetica(Pessoa::with(['times', 'projetos', 'papelCadastrado'])->withCount(['tarefas', 'passkeys'])->where('situacao', Pessoa::ATIVA)),
            'solicitacoes' => Pessoa::emOrdemAlfabetica(Pessoa::with(['times', 'projetos', 'papelCadastrado'])->withCount('passkeys')->where('situacao', Pessoa::PENDENTE)),
            'papeis' => Papel::emOrdemAlfabetica(),
            'times' => Time::emOrdemAlfabetica(),
            'projetos' => Projeto::emOrdemAlfabetica(),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        $eu = $request->user();
        // Quem não pode criar direto só consegue solicitar, mesmo que envie o formulário de criação direta.
        $solicitacao = $request->boolean('solicitacao') || $eu->cannot('pessoas.criar');
        abort_if($eu->cannot($solicitacao ? 'pessoas.solicitar' : 'pessoas.criar'), 403);

        // A solicitação pode pedir qualquer papel: quem aprovar é que precisa poder dá-lo.
        $dados = $this->validar($request, $eu, papelLivre: $solicitacao, podeDefinirAdmin: ! $solicitacao);
        $times = Arr::pull($dados, 'times') ?? [];
        $projetos = Arr::pull($dados, 'projetos') ?? [];

        if ($solicitacao) {
            $pessoa = Pessoa::create($dados + ['situacao' => Pessoa::PENDENTE, 'admin' => false]);
            $pessoa->times()->sync($times);
            $pessoa->projetos()->sync($projetos);

            return redirect()->route('pessoas.index')
                ->with('aviso', 'Solicitação registrada. Ela aguarda aprovação.');
        }

        $pessoa = Pessoa::create($dados);
        $pessoa->times()->sync($times);
        $pessoa->projetos()->sync($projetos);
        $pessoa->assumirMensagensDeEmail();

        // Sem senha, a pessoa nova entra pelo link de acesso, onde cadastra a passkey dela.
        return redirect()->route('pessoas.index')
            ->with('aviso', 'Pessoa criada.')
            ->with('convite', ['nome' => $pessoa->nome, 'url' => $pessoa->gerarConvite()]);
    }

    public function update(Request $request, Pessoa $pessoa): RedirectResponse
    {
        abort_if($request->user()->cannot('gerenciar', $pessoa), 403);

        $dados = $this->validar($request, $request->user(), $pessoa);

        if ($pessoa->is($request->user()) && array_key_exists('admin', $dados) && ! $dados['admin']) {
            throw ValidationException::withMessages([
                'admin' => 'Você não pode tirar o seu próprio acesso de administrador.',
            ]);
        }

        $pessoa->times()->sync(Arr::pull($dados, 'times') ?? []);
        $pessoa->projetos()->sync(Arr::pull($dados, 'projetos') ?? []);
        $pessoa->update($dados);

        return redirect()->route('pessoas.index')->with('aviso', 'Pessoa atualizada.');
    }

    /** Aprova uma solicitação de adição: a pessoa passa a poder entrar no sistema. */
    public function aprovar(Request $request, Pessoa $pessoa): RedirectResponse
    {
        abort_unless($pessoa->situacao === Pessoa::PENDENTE, 404);
        // Aprovar pode gerar o link de acesso, que aparece para quem aprovou: por isso só aprova
        // quem já tem tudo o que o papel pedido permite.
        abort_if($request->user()->cannot('gerenciar', $pessoa), 403);

        $pessoa->update(['situacao' => Pessoa::ATIVA]);
        $pessoa->assumirMensagensDeEmail();

        $resposta = redirect()->route('pessoas.index')
            ->with('aviso', "Solicitação aprovada: {$pessoa->nome} agora faz parte do sistema.");

        // Quem pediu acesso pela tela de login já cadastrou a passkey; os demais precisam do link.
        return $pessoa->passkeys()->exists()
            ? $resposta
            : $resposta->with('convite', ['nome' => $pessoa->nome, 'url' => $pessoa->gerarConvite()]);
    }

    public function destroy(Request $request, Pessoa $pessoa): RedirectResponse
    {
        // Recusar uma solicitação é parte de aprovar; excluir alguém do sistema é outra permissão.
        $permissao = $pessoa->situacao === Pessoa::PENDENTE ? 'pessoas.aprovar' : 'pessoas.excluir';
        abort_if($request->user()->cannot($permissao) || $request->user()->cannot('gerenciar', $pessoa), 403);

        if ($pessoa->is($request->user())) {
            return redirect()->route('pessoas.index')->with('aviso', 'Você não pode excluir a si mesmo.');
        }

        // Solicitação recusada é apagada de verdade: nunca foi alguém do sistema, e assim pode
        // voltar a ser sugerida (por um e-mail, por exemplo).
        if ($pessoa->situacao === Pessoa::PENDENTE) {
            $pessoa->forceDelete();

            return redirect()->route('pessoas.index')->with('aviso', 'Solicitação recusada.');
        }

        // Pessoa do sistema: exclusão lógica (o nome continua nas mensagens dela), mas as credenciais
        // são destruídas de verdade, para ninguém mais entrar nem ler e-mails em nome dela.
        DB::transaction(function () use ($pessoa) {
            $pessoa->passkeys()->delete();
            $pessoa->conexoes()->delete();
            $pessoa->forceFill(['convite_hash' => null, 'convite_expira_em' => null, 'remember_token' => null])->save();
            $pessoa->delete();
        });

        return redirect()->route('pessoas.index')->with('aviso', 'Pessoa excluída.');
    }

    /**
     * @param  Pessoa  $eu  quem está salvando
     * @param  bool  $papelLivre  aceita qualquer papel cadastrado (solicitação); senão, só os que $eu pode atribuir
     * @param  bool  $podeDefinirAdmin  o formulário pode ligar ou desligar "administrador" (e $eu precisa ser administrador)
     * @return array<string, mixed>
     */
    private function validar(Request $request, Pessoa $eu, ?Pessoa $pessoa = null, bool $papelLivre = false, bool $podeDefinirAdmin = true): array
    {
        $papel = ['required', 'string', Rule::exists('papeis', 'nome')->withoutTrashed()];
        if (! $papelLivre && ! $eu->admin) {
            $papel[] = Rule::in($eu->papeisQuePodeAtribuir());
        }

        $dados = $request->validate([
            'nome' => ['required', 'string', 'max:120'],
            'email' => ['required', 'email', 'max:255', Rule::unique('pessoas', 'email')->withoutTrashed()->ignore($pessoa)],
            'times' => ['nullable', 'array'],
            'times.*' => ['integer', 'distinct', Rule::exists('times', 'id')->withoutTrashed()],
            'projetos' => ['nullable', 'array'],
            'projetos.*' => ['integer', 'distinct', Rule::exists('projetos', 'id')->withoutTrashed()],
            'papel' => $papel,
            'admin' => ['nullable', 'boolean'],
        ]);

        if ($podeDefinirAdmin && $eu->admin && $request->filled('admin')) {
            $dados['admin'] = $request->boolean('admin');
        } else {
            unset($dados['admin']);
        }

        return $dados;
    }
}
