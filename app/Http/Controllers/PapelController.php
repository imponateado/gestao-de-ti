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
 * Aba Papéis. Ver pede papeis.ver; adicionar, editar e excluir são só para administradores
 * (ver routes/web.php), porque é aqui que se marca o que cada papel pode fazer.
 */
class PapelController extends Controller
{
    public function index(): View
    {
        return view('papeis.index', [
            'papeis' => Papel::emOrdemAlfabetica(),
            // Quantas pessoas (ativas ou pendentes) usam cada papel, pelo nome.
            'usos' => Pessoa::query()->selectRaw('papel, count(*) as total')->groupBy('papel')->pluck('total', 'papel'),
        ]);
    }

    public function store(Request $request): RedirectResponse
    {
        // Sem a grade de permissões no envio, o papel começa com o padrão.
        Papel::create($this->validar($request) + ['permissoes' => Papel::PADRAO]);

        return redirect()->route('papeis.index')->with('aviso', 'Papel adicionado.');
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

        return redirect()->route('papeis.index')->with('aviso', 'Papel atualizado.');
    }

    public function destroy(Papel $papel): RedirectResponse
    {
        $emUso = Pessoa::where('papel', $papel->nome)->count();
        if ($emUso > 0) {
            $quem = $emUso === 1 ? '1 pessoa tem' : "{$emUso} pessoas têm";

            return redirect()->route('papeis.index')
                ->with('aviso', "Não dá para excluir \"{$papel->nome}\": {$quem} esse papel. Troque o papel delas antes.");
        }

        $papel->delete();

        return redirect()->route('papeis.index')->with('aviso', 'Papel excluído.');
    }

    /**
     * O formulário manda permissoes[] com as caixas marcadas e o marcador _permissoes; sem o
     * marcador, as permissões ficam como estão (nenhuma caixa marcada = nenhuma permissão).
     *
     * @return array<string, mixed>
     */
    private function validar(Request $request, ?Papel $papel = null): array
    {
        $request->merge(['nome' => trim((string) $request->input('nome'))]);

        $dados = $request->validate([
            'nome' => ['required', 'string', 'max:60', Rule::unique('papeis', 'nome')->withoutTrashed()->ignore($papel)],
            'permissoes' => ['nullable', 'array'],
            'permissoes.*' => ['string', Rule::in(Papel::todasAsPermissoes())],
        ]);

        unset($dados['permissoes']);
        if ($request->has('_permissoes')) {
            // Guardadas na ordem de Papel::PERMISSOES, sem repetir.
            $dados['permissoes'] = array_values(array_intersect(Papel::todasAsPermissoes(), $request->input('permissoes', [])));
        }

        return $dados;
    }
}
