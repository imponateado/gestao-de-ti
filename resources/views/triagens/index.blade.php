@extends('layouts.app')

@section('conteudo')
  <div class="barra">
    <h2>Triagem</h2>
    @can('triagens.criar')
      <button class="botao" type="button" data-novo>+ Adicionar triagem</button>
    @endcan
  </div>

  <x-filtros />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th data-sem-filtro>Cor</th>
          <th data-sem-filtro>Título</th>
          <th>Tarefas</th>
          @canany(['triagens.editar', 'triagens.excluir'])<th>Ações</th>@endcanany
        </tr>
      </thead>
      <tbody>
        @forelse ($triagens as $triagem)
          <tr>
            <td class="fraco">{{ str_pad($triagem->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td data-ordem="{{ $triagem->cor }}" data-valores="{{ $triagem->cor }}"><x-triagem :triagem="$triagem" /> <span class="fraco">{{ $triagem->cor }}</span></td>
            <td class="titulo">{{ $triagem->titulo }}</td>
            <td>{{ $triagem->tarefas_count }}</td>
            @canany(['triagens.editar', 'triagens.excluir'])
            <td>
              @can('triagens.editar')
                <button title="Editar" aria-label="Editar" class="botao so-icone" type="button" data-editar="{{ json_encode(['id' => $triagem->id, 'titulo' => $triagem->titulo, 'cor' => $triagem->cor]) }}"><x-icone nome="lapis" /></button>
              @endcan
              @can('triagens.excluir')
                <form class="em-linha" method="post" action="{{ route('triagens.destroy', $triagem) }}"
                      data-confirmar="Excluir a triagem {{ $triagem->titulo }}?{{ $triagem->tarefas_count ? ' '.$triagem->tarefas_count.($triagem->tarefas_count === 1 ? ' tarefa fica' : ' tarefas ficam').' sem triagem.' : '' }}" data-confirmar-acao="Excluir">
                  @csrf
                  @method('DELETE')
                  <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit"><x-icone nome="lixeira" /></button>
                </form>
              @endcan
            </td>
            @endcanany
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ auth()->user()->canAny(['triagens.editar', 'triagens.excluir']) ? 5 : 4 }}">Nenhuma triagem cadastrada</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $triagens->count() }} {{ $triagens->count() === 1 ? 'triagem' : 'triagens' }}
  </p>

  @canany(['triagens.criar', 'triagens.editar'])
  {{-- Modal único: serve para adicionar e editar --}}
  <dialog id="modal"
          data-url="{{ route('triagens.index') }}"
          data-titulo-novo="Adicionar triagem"
          data-titulo-editar="Editar triagem"
          data-padrao="{{ json_encode(['titulo' => '', 'cor' => '#cc0000']) }}"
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
        <label>Título <input name="titulo" required maxlength="60" autocomplete="off"></label>
        <label>Cor <input name="cor" type="color" required></label>
      </div>
      <div class="modal-acoes">
        <button aria-label="Cancelar" title="Cancelar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
        <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
      </div>
    </form>
  </dialog>
  @endcanany
@endsection
