@extends('layouts.app')

@section('conteudo')
  <div class="barra">
    <h2>Papéis</h2>
    @can('administrar')
      <button class="botao" type="button" data-novo>+ Adicionar papel</button>
    @endcan
  </div>

  <x-filtros />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th data-sem-filtro>Nome</th>
          <th>Pessoas</th>
          <th data-sem-filtro>Permissões</th>
          @can('administrar')<th>Ações</th>@endcan
        </tr>
      </thead>
      <tbody>
        @forelse ($papeis as $papel)
          <tr>
            <td class="fraco">{{ str_pad($papel->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="titulo">{{ $papel->nome }}</td>
            <td>{{ $usos[$papel->nome] ?? 0 }}</td>
            @php($marcadas = $papel->listaDePermissoes())
            {{-- Por recurso, as ações que o papel permite (ex.: "Tarefas: Ver, Criar") --}}
            <td class="permissoes" data-ordem="{{ count($marcadas) }}">
              @foreach (\App\Models\Papel::PERMISSOES as $recurso => $grupo)
                @php($acoes = collect($grupo['acoes'])->filter(fn ($rotulo, $acao) => in_array("{$recurso}.{$acao}", $marcadas, true)))
                @if ($acoes->isNotEmpty())
                  <span class="permissao"><strong>{{ $grupo['rotulo'] }}:</strong> {{ $acoes->join(', ') }}</span>
                @endif
              @endforeach
              @if ($marcadas === [])<span class="fraco">nenhuma</span>@endif
            </td>
            @can('administrar')
            <td>
              <button title="Editar" aria-label="Editar" class="botao so-icone" type="button" data-editar="{{ json_encode(['id' => $papel->id, 'nome' => $papel->nome, 'permissoes' => $marcadas]) }}"><x-icone nome="lapis" /></button>
              <form class="em-linha" method="post" action="{{ route('papeis.destroy', $papel) }}"
                    data-confirmar="Excluir o papel {{ $papel->nome }}?" data-confirmar-acao="Excluir">
                @csrf
                @method('DELETE')
                <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit"><x-icone nome="lixeira" /></button>
              </form>
            </td>
            @endcan
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ auth()->user()->admin ? 5 : 4 }}">Nenhum papel cadastrado</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $papeis->count() }} {{ $papeis->count() === 1 ? 'papel' : 'papéis' }} ·
    o papel decide o que a pessoa pode fazer; administradores podem tudo, qualquer que seja o papel.
  </p>

  @can('administrar')
  {{-- Modal único: serve para adicionar e editar --}}
  <dialog id="modal" class="largo"
          data-url="{{ route('papeis.index') }}"
          data-titulo-novo="Adicionar papel"
          data-titulo-editar="Editar papel"
          data-padrao="{{ json_encode(['nome' => '', 'permissoes' => \App\Models\Papel::PADRAO]) }}"
          @if ($errors->any()) data-reabrir="{{ json_encode(collect(old())->except(['_token', '_method'])) }}" @endif>
    <button class="modal-x" type="button" data-cancelar aria-label="Fechar" title="Fechar">×</button>
    <form method="post">
      @csrf
      <input type="hidden" name="_method" value="POST">
      <input type="hidden" name="_id">
      <h2></h2>

      @if ($errors->any())
        <ul class="erros">
          @foreach ($errors->all() as $erro)
            <li>{{ $erro }}</li>
          @endforeach
        </ul>
      @endif

      <div class="campos">
        <label># <input name="numero" disabled></label>
        <label>Nome <input name="nome" required maxlength="60" autocomplete="off"></label>
        {{-- Uma caixa por permissão. Sem o marcador _permissoes, o servidor deixaria as permissões como estão. --}}
        <input type="hidden" name="_permissoes" value="1">
        @foreach (\App\Models\Papel::PERMISSOES as $recurso => $grupo)
          <fieldset class="opcoes">
            <legend>{{ $grupo['rotulo'] }}</legend>
            @foreach ($grupo['acoes'] as $acao => $rotulo)
              <label class="em-linha-campo"><input type="checkbox" name="permissoes[]" value="{{ $recurso }}.{{ $acao }}"> {{ $rotulo }}</label>
            @endforeach
          </fieldset>
        @endforeach
        <p class="fraco">Criar, editar e excluir papéis e tornar alguém administrador ficam só com os administradores.</p>
      </div>
      <div class="modal-acoes">
        <button aria-label="Cancelar" title="Cancelar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
        <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
      </div>
    </form>
  </dialog>
  @endcan
@endsection
