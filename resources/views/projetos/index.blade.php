@extends('layouts.app')

@section('conteudo')
  <div class="barra">
    <h2>Projetos</h2>
    @can('projetos.criar')
      <button class="botao" type="button" data-novo>+ Adicionar projeto</button>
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
          <th>Tarefas</th>
          @canany(['projetos.editar', 'projetos.excluir'])<th>Ações</th>@endcanany
        </tr>
      </thead>
      <tbody>
        @forelse ($projetos as $projeto)
          <tr>
            <td class="fraco">{{ str_pad($projeto->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="titulo">{{ $projeto->nome }}</td>
            <td>{{ $projeto->pessoas_count }}</td>
            <td>{{ $projeto->tarefas_count }}</td>
            @canany(['projetos.editar', 'projetos.excluir'])
            <td>
              @can('projetos.editar')
                <button title="Editar" aria-label="Editar" class="botao so-icone" type="button" data-editar="{{ json_encode(['id' => $projeto->id, 'nome' => $projeto->nome]) }}"><x-icone nome="lapis" /></button>
              @endcan
              @can('projetos.excluir')
                <form class="em-linha" method="post" action="{{ route('projetos.destroy', $projeto) }}"
                      data-confirmar="Excluir o projeto {{ $projeto->nome }}?{{ $projeto->pessoas_count ? ' '.$projeto->pessoas_count.($projeto->pessoas_count === 1 ? ' pessoa deixa' : ' pessoas deixam').' de fazer parte dele.' : '' }}" data-confirmar-acao="Excluir">
                  @csrf
                  @method('DELETE')
                  <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit"><x-icone nome="lixeira" /></button>
                </form>
              @endcan
            </td>
            @endcanany
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ auth()->user()->canAny(['projetos.editar', 'projetos.excluir']) ? 5 : 4 }}">Nenhum projeto cadastrado</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $projetos->count() }} {{ $projetos->count() === 1 ? 'projeto' : 'projetos' }}
  </p>

  @canany(['projetos.criar', 'projetos.editar'])
  {{-- Modal único: serve para adicionar e editar --}}
  <dialog id="modal"
          data-url="{{ route('projetos.index') }}"
          data-titulo-novo="Adicionar projeto"
          data-titulo-editar="Editar projeto"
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
        <button aria-label="Cancelar" title="Cancelar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
        <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
      </div>
    </form>
  </dialog>
  @endcanany
@endsection
