@extends('layouts.app')

@section('conteudo')
  <div class="barra">
    <h2>Pessoas</h2>
    <div class="barra-acoes">
      <button class="botao" type="button" data-novo
              data-titulo="Solicitar adição de pessoa"
              data-extra="{{ json_encode(['solicitacao' => '1']) }}">Solicitar adição de pessoa</button>
      <button class="botao" type="button" data-novo>+ Nova pessoa</button>
    </div>
  </div>

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th>Nome</th>
          <th>E-mail</th>
          <th>Time</th>
          <th>Papel</th>
          <th>Tarefas</th>
          <th>Ações</th>
        </tr>
      </thead>
      <tbody>
        @forelse ($pessoas as $pessoa)
          <tr>
            <td class="fraco">{{ str_pad($pessoa->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td>{{ $pessoa->nome }}</td>
            <td class="fraco">{{ $pessoa->email }}</td>
            <td>{{ $pessoa->time }}</td>
            <td><span class="status">{{ $pessoa->papel }}</span></td>
            <td>{{ $pessoa->tarefas_count }}</td>
            <td>
              <button class="botao" type="button" data-editar="{{ json_encode([
                'id' => $pessoa->id,
                'nome' => $pessoa->nome,
                'email' => $pessoa->email,
                'time' => $pessoa->time,
                'papel' => $pessoa->papel,
              ]) }}">Editar</button>
              <form class="em-linha" method="post" action="{{ route('pessoas.destroy', $pessoa) }}"
                    data-confirmar="Excluir {{ $pessoa->nome }}?{{ $pessoa->tarefas_count ? ' As tarefas dessa pessoa ficam sem responsável.' : '' }}">
                @csrf
                @method('DELETE')
                <button class="botao" type="submit">Excluir</button>
              </form>
            </td>
          </tr>
        @empty
          <tr><td class="vazio" colspan="7">Nenhuma pessoa</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">{{ $pessoas->count() }} {{ $pessoas->count() === 1 ? 'pessoa' : 'pessoas' }}</p>

  {{-- Solicitações de adição: viram pessoas do sistema quando aprovadas. --}}
  <div class="barra secao">
    <h2>Solicitações de adição</h2>
  </div>

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th>Nome</th>
          <th>E-mail</th>
          <th>Time</th>
          <th>Papel</th>
          <th>Solicitada em</th>
          <th>Ações</th>
        </tr>
      </thead>
      <tbody>
        @forelse ($solicitacoes as $solicitacao)
          <tr>
            <td class="fraco">{{ str_pad($solicitacao->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td>{{ $solicitacao->nome }}</td>
            <td class="fraco">{{ $solicitacao->email }}</td>
            <td>{{ $solicitacao->time }}</td>
            <td><span class="status pausada">{{ $solicitacao->papel }}</span></td>
            <td class="fraco">{{ $solicitacao->created_at->format('d/m/Y H:i') }}</td>
            <td>
              <form class="em-linha" method="post" action="{{ route('pessoas.aprovar', $solicitacao) }}">
                @csrf
                <button class="botao" type="submit">Aprovar</button>
              </form>
              <form class="em-linha" method="post" action="{{ route('pessoas.destroy', $solicitacao) }}"
                    data-confirmar="Recusar a solicitação de {{ $solicitacao->nome }}? Ela será apagada.">
                @csrf
                @method('DELETE')
                <button class="botao" type="submit">Recusar</button>
              </form>
            </td>
          </tr>
        @empty
          <tr><td class="vazio" colspan="7">Nenhuma solicitação pendente</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $solicitacoes->count() }} {{ $solicitacoes->count() === 1 ? 'solicitação pendente' : 'solicitações pendentes' }}.
    Por enquanto qualquer pessoa pode aprovar ou recusar; no futuro, só administradores.
  </p>

  {{-- Modal único: serve para adicionar, solicitar adição e editar --}}
  <dialog id="modal"
          data-url="{{ route('pessoas.index') }}"
          data-titulo-novo="Nova pessoa"
          data-titulo-editar="Editar pessoa"
          data-titulo-solicitacao="Solicitar adição de pessoa"
          data-padrao="{{ json_encode(['papel' => $papeis->first()?->nome ?? '']) }}"
          @if ($errors->any()) data-reabrir="{{ json_encode(collect(old())->except(['_token', '_method'])) }}" @endif>
    <button class="modal-x" type="button" data-cancelar aria-label="Fechar" title="Fechar">×</button>
    <form method="post">
      @csrf
      <input type="hidden" name="_method" value="POST">
      <input type="hidden" name="_id">
      {{-- "1" quando o modal foi aberto pelo botão de solicitar adição --}}
      <input type="hidden" name="solicitacao">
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
        <label>Nome <input name="nome" required maxlength="120" autocomplete="off"></label>
        <label>E-mail <input name="email" type="email" required maxlength="255" autocomplete="off"></label>
        <label>Time <input name="time" required maxlength="60" autocomplete="off"></label>
        <label>Papel
          <select name="papel">
            {{-- Cadastrados em Configurações → Papel --}}
            @foreach ($papeis as $papel)
              <option>{{ $papel->nome }}</option>
            @endforeach
          </select>
        </label>
      </div>
      <div class="modal-acoes">
        <button class="botao" type="button" data-cancelar>Cancelar</button>
        <button class="botao cheio" type="submit">Salvar</button>
      </div>
    </form>
  </dialog>
@endsection
