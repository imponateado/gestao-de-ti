@extends('layouts.app')

@section('conteudo')
  <div class="barra">
    <h2>Diretrizes</h2>
    @can('diretrizes.criar')
      <button class="botao" type="button" data-novo>+ Adicionar diretriz</button>
    @endcan
  </div>

  <x-filtros />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th data-sem-filtro>Diretriz</th>
          <th>Vale para</th>
          <th>Criada em</th>
          @can('diretrizes.excluir')<th>Ações</th>@endcan
        </tr>
      </thead>
      <tbody>
        @forelse ($diretrizes as $diretriz)
          @php($nomes = $diretriz->projetos->whereNull('deleted_at')->pluck('nome'))
          <tr>
            <td class="fraco">{{ str_pad($diretriz->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="titulo">
              {{ $diretriz->titulo }}
              @if ($html = $diretriz->html())<div class="texto formatado fraco">{!! $html !!}</div>@endif
            </td>
            @if ($diretriz->projetos->isEmpty())
              <td data-valores="Todos os projetos">Todos os projetos</td>
            @else
              <td data-valores="{{ $nomes->join('|') ?: 'Projeto excluído' }}">{{ $nomes->join(', ') ?: 'Projeto excluído' }}</td>
            @endif
            <td data-ordem="{{ $diretriz->created_at->format('Y-m-d H:i') }}">{{ $diretriz->created_at->format('d/m/Y') }}</td>
            @can('diretrizes.excluir')
            <td>
              <form class="em-linha" method="post" action="{{ route('diretrizes.destroy', $diretriz) }}"
                    data-confirmar="Excluir a diretriz «{{ $diretriz->titulo }}»? Ela some das tarefas." data-confirmar-acao="Excluir">
                @csrf
                @method('DELETE')
                <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit"><x-icone nome="lixeira" /></button>
              </form>
            </td>
            @endcan
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ auth()->user()->can('diretrizes.excluir') ? 5 : 4 }}">Nenhuma diretriz cadastrada</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $diretrizes->count() }} {{ $diretrizes->count() === 1 ? 'diretriz' : 'diretrizes' }}
  </p>

  @can('diretrizes.criar')
  {{-- Só adicionar: diretriz não se edita --}}
  <dialog id="modal"
          data-url="{{ route('diretrizes.index') }}"
          data-titulo-novo="Adicionar diretriz"
          data-padrao="{{ json_encode(['titulo' => '', 'descricao' => '', 'projetos' => []]) }}"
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
        <label>Título <input name="titulo" required maxlength="120" autocomplete="off" placeholder="Ex.: Usar skeleton loading"></label>
        <label>Descrição (opcional, aceita Markdown) <textarea name="descricao" rows="6" maxlength="5000"></textarea></label>
        <fieldset class="opcoes">
          <legend>Projetos (nenhum marcado = todos, inclusive os que forem criados depois)</legend>
          @forelse ($projetos as $projeto)
            <label class="em-linha-campo"><input type="checkbox" name="projetos[]" value="{{ $projeto->id }}"> {{ $projeto->nome }}</label>
          @empty
            <span class="fraco">Nenhum projeto cadastrado: a diretriz vale para todas as tarefas.</span>
          @endforelse
        </fieldset>
      </div>
      <div class="modal-acoes">
        <button aria-label="Cancelar" title="Cancelar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
        <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
      </div>
    </form>
  </dialog>
  @endcan
@endsection
