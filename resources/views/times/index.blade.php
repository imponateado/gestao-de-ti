@extends('layouts.app')

@section('conteudo')
  <div class="barra">
    <h2>Times</h2>
    @can('administrar')
      <button class="botao" type="button" data-novo>+ Adicionar time</button>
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
        @forelse ($times as $time)
          <tr>
            <td class="fraco">{{ str_pad($time->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="titulo">{{ $time->nome }}</td>
            <td>{{ $time->pessoas_count }}</td>
            @can('administrar')
            <td>
              <button class="botao" type="button" data-editar="{{ json_encode(['id' => $time->id, 'nome' => $time->nome]) }}">Editar</button>
              <form class="em-linha" method="post" action="{{ route('times.destroy', $time) }}"
                    data-confirmar="Excluir o time {{ $time->nome }}?{{ $time->pessoas_count ? ' '.$time->pessoas_count.($time->pessoas_count === 1 ? ' pessoa deixa' : ' pessoas deixam').' de fazer parte dele.' : '' }}" data-confirmar-acao="Excluir">
                @csrf
                @method('DELETE')
                <button class="botao" type="submit">Excluir</button>
              </form>
            </td>
            @endcan
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ auth()->user()->admin ? 4 : 3 }}">Nenhum time cadastrado</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $times->count() }} {{ $times->count() === 1 ? 'time' : 'times' }}
  </p>

  @can('administrar')
  {{-- Modal único: serve para adicionar e editar --}}
  <dialog id="modal"
          data-url="{{ route('times.index') }}"
          data-titulo-novo="Adicionar time"
          data-titulo-editar="Editar time"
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
