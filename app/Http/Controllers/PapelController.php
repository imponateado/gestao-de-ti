<?php

namespace App\Http\Controllers;

use App\Models\Papel;
use App\Models\Pessoa;
use Illuminate\Http\RedirectResponse;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\DB;
use Illuminate\Validation\Rule;
use Illuminate\View\View;

/**
 * Configurações → Papel.
 * TODO: quando existir login, restringir estas ações a administradores.
 */
class PapelController extends Controller
{
    public function index(): View
    {
        return view('configuracoes.papeis', [
            'papeis' => Papel::emOrdemAlfabetica(),
            // Quantas pessoas (ativas ou pendentes) usam cada papel, pelo nome.
            'usos' => Pessoa::query()->selectRaw('papel, count(*) as total')->groupBy('papel')->pluck('total', 'papel'),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        Papel::create($this->validar($request));

        return redirect()->route('configuracoes.papeis.index')->with('aviso', 'Papel adicionado.');
    }

    public function update(Request $request, Papel $papel): RedirectResponse
    {
        $dados = $this->validar($request, $papel);
        $antigo = $papel->nome;

        DB::transaction(function () use ($papel, $dados, $antigo) {
            $papel->update($dados);
            // Quem tinha o papel continua com ele, agora com o nome novo.
            Pessoa::where('papel', $antigo)->update(['papel' => $papel->nome]);
        });

        return redirect()->route('configuracoes.papeis.index')->with('aviso', 'Papel atualizado.');
    }

    public function destroy(Papel $papel): RedirectResponse
    {
        $emUso = Pessoa::where('papel', $papel->nome)->count();
        if ($emUso > 0) {
            $quem = $emUso === 1 ? '1 pessoa tem' : "{$emUso} pessoas têm";

            return redirect()->route('configuracoes.papeis.index')
                ->with('aviso', "Não dá para excluir \"{$papel->nome}\": {$quem} esse papel. Troque o papel delas antes.");
        }

        $papel->delete();

        return redirect()->route('configuracoes.papeis.index')->with('aviso', 'Papel excluído.');
    }

    /** @return array<string, mixed> */
    private function validar(Request $request, ?Papel $papel = null): array
    {
        $request->merge(['nome' => trim((string) $request->input('nome'))]);

        return $request->validate([
            'nome' => ['required', 'string', 'max:60', Rule::unique('papeis', 'nome')->ignore($papel)],
        ]);
    }
}
