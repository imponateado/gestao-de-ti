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
          @can('administrar')<th>Ações</th>@endcan
        </tr>
      </thead>
      <tbody>
        @forelse ($papeis as $papel)
          <tr>
            <td class="fraco">{{ str_pad($papel->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="titulo">{{ $papel->nome }}</td>
            <td>{{ $usos[$papel->nome] ?? 0 }}</td>
            @can('administrar')
            <td>
              <button class="botao" type="button" data-editar="{{ json_encode(['id' => $papel->id, 'nome' => $papel->nome]) }}">Editar</button>
              <form class="em-linha" method="post" action="{{ route('papeis.destroy', $papel) }}"
                    data-confirmar="Excluir o papel {{ $papel->nome }}?" data-confirmar-acao="Excluir">
                @csrf
                @method('DELETE')
                <button class="botao" type="submit">Excluir</button>
              </form>
            </td>
            @endcan
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ auth()->user()->admin ? 4 : 3 }}">Nenhum papel cadastrado</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $papeis->count() }} {{ $papeis->count() === 1 ? 'papel' : 'papéis' }}
  </p>

  @can('administrar')
  {{-- Modal único: serve para adicionar e editar --}}
  <dialog id="modal"
          data-url="{{ route('papeis.index') }}"
          data-titulo-novo="Adicionar papel"
          data-titulo-editar="Editar papel"
          data-padrao="{{ json_encode(['nome' => '']) }}"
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
      </div>
      <div class="modal-acoes">
        <button class="botao" type="button" data-cancelar>Cancelar</button>
        <button class="botao cheio" type="submit">Salvar</button>
      </div>
    </form>
  </dialog>
  @endcan
@endsection
