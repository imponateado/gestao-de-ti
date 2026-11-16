@extends('layouts.app')

@php
  $classeSituacao = ['Planejada' => '', 'Em andamento' => 'andamento', 'Encerrada' => 'concluida'];
@endphp

@section('conteudo')
  <div class="barra">
    <h2>Sprints</h2>
    @can('sprints.criar')
      <button class="botao" type="button" data-novo>+ Adicionar sprint</button>
    @endcan
  </div>

  <x-filtros padrao="Situação" />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th data-sem-filtro>Nome</th>
          <th data-sem-filtro>Objetivo</th>
          <th data-sem-filtro>Início</th>
          <th data-sem-filtro>Fim</th>
          <th data-abas="Planejada|Em andamento|Encerrada">Situação</th>
          <th data-sem-filtro>Tarefas</th>
          @canany(['sprints.editar', 'sprints.excluir'])<th>Ações</th>@endcanany
        </tr>
      </thead>
      <tbody>
        @forelse ($sprints as $sprint)
          <tr>
            <td class="fraco">{{ str_pad($sprint->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="titulo">{{ $sprint->nome }}</td>
            <td @class(['objetivo', 'fraco' => ! $sprint->objetivo])>{{ $sprint->objetivo ?? '—' }}</td>
            <td>{{ $sprint->inicio->format('d/m/Y') }}</td>
            <td>{{ $sprint->fim->format('d/m/Y') }}</td>
            <td data-ordem="{{ array_search($sprint->situacao(), array_keys($classeSituacao)) }}">
              <span class="status {{ $classeSituacao[$sprint->situacao()] }}">{{ $sprint->situacao() }}</span>
            </td>
            {{-- Concluídas de quantas: dá a medida de como a sprint está andando --}}
            <td data-ordem="{{ $sprint->tarefas_count }}" @class(['fraco' => ! $sprint->tarefas_count])>
              {{ $sprint->tarefas_count ? $sprint->concluidas_count.' de '.$sprint->tarefas_count.' concluídas' : 'nenhuma' }}
            </td>
            @canany(['sprints.editar', 'sprints.excluir'])
            <td>
              @can('sprints.editar')
                <button title="Editar" aria-label="Editar" class="botao so-icone" type="button" data-editar="{{ json_encode([
                  'id' => $sprint->id,
                  'nome' => $sprint->nome,
                  'objetivo' => $sprint->objetivo,
                  'inicio' => $sprint->inicio->format('d/m/Y'),
                  'fim' => $sprint->fim->format('d/m/Y'),
                ]) }}"><x-icone nome="lapis" /></button>
              @endcan
              @can('sprints.excluir')
                <form class="em-linha" method="post" action="{{ route('sprints.destroy', $sprint) }}"
                      data-confirmar="Excluir a sprint {{ $sprint->nome }}?{{ $sprint->tarefas_count ? ' '.$sprint->tarefas_count.($sprint->tarefas_count === 1 ? ' tarefa fica' : ' tarefas ficam').' sem sprint.' : '' }}" data-confirmar-acao="Excluir">
                  @csrf
                  @method('DELETE')
                  <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit"><x-icone nome="lixeira" /></button>
                </form>
              @endcan
            </td>
            @endcanany
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ auth()->user()->canAny(['sprints.editar', 'sprints.excluir']) ? 8 : 7 }}">Nenhuma sprint cadastrada</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $sprints->count() }} {{ $sprints->count() === 1 ? 'sprint' : 'sprints' }}
  </p>

  @canany(['sprints.criar', 'sprints.editar'])
  {{-- Modal único: serve para adicionar e editar --}}
  <dialog id="modal"
          data-url="{{ route('sprints.index') }}"
          data-titulo-novo="Adicionar sprint"
          data-titulo-editar="Editar sprint"
          data-padrao="{{ json_encode(['nome' => '', 'objetivo' => '', 'inicio' => today()->format('d/m/Y'), 'fim' => today()->addDays(13)->format('d/m/Y')]) }}"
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
        <label>Nome <input name="nome" required maxlength="60" autocomplete="off" placeholder="Ex.: Sprint 12"></label>
        <label>Objetivo (opcional) <input name="objetivo" maxlength="500" autocomplete="off" placeholder="O que se quer entregar neste período"></label>
        <label>Início <x-campo-data nome="inicio" obrigatorio /></label>
        <label>Fim <x-campo-data nome="fim" obrigatorio /></label>
      </div>
      <div class="modal-acoes">
        <button aria-label="Cancelar" title="Cancelar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
        <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
      </div>
    </form>
  </dialog>
  @endcanany
@endsection
