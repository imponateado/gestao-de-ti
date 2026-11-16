@extends('layouts.app')

@section('conteudo')
  @if (session('convite'))
    {{-- Link de acesso recém-gerado: só aparece agora, porque o banco guarda apenas o hash dele. --}}
    <div class="convite" role="status">
      <p>
        Link de acesso de <strong>{{ session('convite')['nome'] }}</strong>. Envie para a pessoa: com ele, ela cadastra a passkey
        e entra. Vale {{ \App\Models\Pessoa::HORAS_DO_CONVITE }} horas, funciona uma vez só e não será mostrado de novo.
      </p>
      <div class="convite-linha">
        <input class="campo-solto" readonly value="{{ session('convite')['url'] }}" aria-label="Link de acesso" data-copiar-origem>
        <button class="botao" type="button" data-copiar>Copiar</button>
      </div>
    </div>
  @endif

  <div class="barra">
    <h2>Pessoas</h2>
    <div class="barra-acoes">
      @can('pessoas.solicitar')
        <button class="botao" type="button" data-novo
                data-titulo="Solicitar adição de pessoa"
                data-extra="{{ json_encode(['solicitacao' => '1']) }}">Solicitar adição de pessoa</button>
      @endcan
      @can('pessoas.criar')
        <button class="botao" type="button" data-novo>+ Nova pessoa</button>
      @endcan
    </div>
  </div>

  <x-filtros padrao="Times" />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th data-sem-filtro>Nome</th>
          <th data-sem-filtro>E-mail</th>
          <th>Times</th>
          <th>Projetos</th>
          <th>Papel</th>
          <th>Tarefas</th>
          <th>Passkeys</th>
          @canany(['pessoas.editar', 'pessoas.gerar_link', 'pessoas.excluir']) <th>Ações</th> @endcanany
        </tr>
      </thead>
      <tbody>
        @forelse ($pessoas as $pessoa)
          <tr>
            <td class="fraco">{{ str_pad($pessoa->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="manchete"><x-avatar :pessoa="$pessoa" ampliar /> {{ $pessoa->nome }}</td>
            <td class="fraco">{{ $pessoa->email }}</td>
            <td @class(['fraco' => $pessoa->times->isEmpty()]) data-valores="{{ $pessoa->times->pluck('nome')->join('|') ?: 'nenhum' }}">{{ $pessoa->times->pluck('nome')->join(', ') ?: 'nenhum' }}</td>
            <td @class(['fraco' => $pessoa->projetos->isEmpty()]) data-valores="{{ $pessoa->projetos->pluck('nome')->join('|') ?: 'nenhum' }}">{{ $pessoa->projetos->pluck('nome')->join(', ') ?: 'nenhum' }}</td>
            <td data-valores="{{ $pessoa->papel }}{{ $pessoa->admin ? '|Admin' : '' }}">
              <span class="status">{{ $pessoa->papel }}</span>
              @if ($pessoa->admin) <span class="status andamento">Admin</span> @endif
            </td>
            <td>{{ $pessoa->tarefas_count }}</td>
            <td @class(['fraco' => ! $pessoa->passkeys_count])>{{ $pessoa->passkeys_count ?: 'nenhuma' }}</td>
            @canany(['pessoas.editar', 'pessoas.gerar_link', 'pessoas.excluir'])
              <td>
                {{-- Quem não é administrador só mexe em quem não é administrador nem tem papel mais forte que o seu --}}
                @can('gerenciar', $pessoa)
                  @can('pessoas.editar')
                    <button title="Editar" aria-label="Editar" class="botao so-icone" type="button" data-editar="{{ json_encode([
                      'id' => $pessoa->id,
                      'nome' => $pessoa->nome,
                      'email' => $pessoa->email,
                      'times' => $pessoa->times->pluck('id'),
                      'projetos' => $pessoa->projetos->pluck('id'),
                      'papel' => $pessoa->papel,
                      'admin' => $pessoa->admin ? '1' : '0',
                    ]) }}"><x-icone nome="lapis" /></button>
                  @endcan
                  @can('pessoas.gerar_link')
                    <form class="em-linha" method="post" action="{{ route('pessoas.convite', $pessoa) }}">
                      @csrf
                      <button aria-label="Link de acesso" class="botao so-icone" type="submit" title="Gera um link para a pessoa cadastrar uma passkey"><x-icone nome="link" /></button>
                    </form>
                  @endcan
                  @can('pessoas.excluir')
                    @unless ($pessoa->is(auth()->user()))
                      <form class="em-linha" method="post" action="{{ route('pessoas.destroy', $pessoa) }}"
                            data-confirmar="Excluir {{ $pessoa->nome }}?{{ $pessoa->tarefas_count ? ' As tarefas dessa pessoa ficam sem responsável.' : '' }} As mensagens continuam com o nome dela; as passkeys e as contas de e-mail conectadas são removidas."
                            data-confirmar-acao="Excluir">
                        @csrf
                        @method('DELETE')
                        <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit"><x-icone nome="lixeira" /></button>
                      </form>
                    @endunless
                  @endcan
                @else
                  <span class="fraco">—</span>
                @endcan
              </td>
            @endcanany
          </tr>
        @empty
          <tr><td class="vazio" colspan="9">Nenhuma pessoa</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">{{ $pessoas->count() }} {{ $pessoas->count() === 1 ? 'pessoa' : 'pessoas' }}</p>

  {{-- Solicitações de adição: viram pessoas do sistema quando alguém com pessoas.aprovar aprova. --}}
  <div class="barra secao">
    <h2>Solicitações de adição</h2>
  </div>

  <x-filtros padrao="Times" />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th data-sem-filtro>Nome</th>
          <th data-sem-filtro>E-mail</th>
          <th>Times</th>
          <th>Projetos</th>
          <th>Papel</th>
          <th>Solicitada em</th>
          <th>Passkeys</th>
          @can('pessoas.aprovar') <th>Ações</th> @endcan
        </tr>
      </thead>
      <tbody>
        @forelse ($solicitacoes as $solicitacao)
          <tr>
            <td class="fraco">{{ str_pad($solicitacao->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="manchete"><x-avatar :pessoa="$solicitacao" ampliar /> {{ $solicitacao->nome }}</td>
            <td class="fraco">{{ $solicitacao->email }}</td>
            <td @class(['fraco' => $solicitacao->times->isEmpty()]) data-valores="{{ $solicitacao->times->pluck('nome')->join('|') ?: 'nenhum' }}">{{ $solicitacao->times->pluck('nome')->join(', ') ?: 'nenhum' }}</td>
            <td @class(['fraco' => $solicitacao->projetos->isEmpty()]) data-valores="{{ $solicitacao->projetos->pluck('nome')->join('|') ?: 'nenhum' }}">{{ $solicitacao->projetos->pluck('nome')->join(', ') ?: 'nenhum' }}</td>
            <td><span class="status pausada">{{ $solicitacao->papel }}</span></td>
            <td class="fraco">{{ $solicitacao->created_at->format('d/m/Y H:i') }}@if ($solicitacao->origem)<br>{{ $solicitacao->origem }}@endif</td>
            <td @class(['fraco' => ! $solicitacao->passkeys_count])>{{ $solicitacao->passkeys_count ?: 'nenhuma' }}</td>
            @can('pessoas.aprovar')
              <td>
                {{-- Só aprova quem tem tudo o que o papel pedido permite --}}
                @cannot('gerenciar', $solicitacao)
                  <span class="fraco" title="O papel pedido permite coisas que o seu não permite">papel acima do seu</span>
                @else
                <form class="em-linha" method="post" action="{{ route('pessoas.aprovar', $solicitacao) }}">
                  @csrf
                  <button aria-label="Aprovar" title="Aprovar" class="botao so-icone" type="submit"><x-icone nome="aprovar" /></button>
                </form>
                <form class="em-linha" method="post" action="{{ route('pessoas.destroy', $solicitacao) }}"
                      data-confirmar="Recusar a solicitação de {{ $solicitacao->nome }}? Ela será apagada."
                      data-confirmar-acao="Recusar">
                  @csrf
                  @method('DELETE')
                  <button aria-label="Recusar" title="Recusar" class="botao so-icone" type="submit"><x-icone nome="recusar" /></button>
                </form>
                @endcannot
              </td>
            @endcan
          </tr>
        @empty
          <tr><td class="vazio" colspan="9">Nenhuma solicitação pendente</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $solicitacoes->count() }} {{ $solicitacoes->count() === 1 ? 'solicitação pendente' : 'solicitações pendentes' }}.
    Quem pode aprovar ou recusar depende do papel.
  </p>

  {{-- Modal único: serve para adicionar, solicitar adição e editar --}}
  <dialog id="modal"
          data-url="{{ route('pessoas.index') }}"
          data-titulo-novo="Nova pessoa"
          data-titulo-editar="Editar pessoa"
          data-titulo-solicitacao="Solicitar adição de pessoa"
          data-padrao="{{ json_encode(['times' => [], 'projetos' => [], 'papel' => $papeis->first()?->nome ?? '', 'admin' => '0']) }}"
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
        <fieldset class="opcoes">
          {{-- Cadastrados na aba Times; a pessoa pode estar em nenhum, um ou vários --}}
          <legend>Times</legend>
          @forelse ($times as $time)
            <label class="em-linha-campo"><input type="checkbox" name="times[]" value="{{ $time->id }}"> {{ $time->nome }}</label>
          @empty
            <span class="fraco">Nenhum time cadastrado ainda.</span>
          @endforelse
        </fieldset>
        <fieldset class="opcoes">
          {{-- Cadastrados na aba Projetos; a pessoa pode estar em nenhum, um ou vários --}}
          <legend>Projetos</legend>
          @forelse ($projetos as $projeto)
            <label class="em-linha-campo"><input type="checkbox" name="projetos[]" value="{{ $projeto->id }}"> {{ $projeto->nome }}</label>
          @empty
            <span class="fraco">Nenhum projeto cadastrado ainda.</span>
          @endforelse
        </fieldset>
        <label>Papel
          <select name="papel">
            {{-- Cadastrados na aba Papéis --}}
            @foreach ($papeis as $papel)
              <option>{{ $papel->nome }}</option>
            @endforeach
          </select>
        </label>
        @can('administrar')
          {{-- Não aparece em solicitações: quem é solicitado nunca entra como administrador. --}}
          <label data-so-sem="solicitacao">Administrador
            <select name="admin">
              <option value="0">Não</option>
              <option value="1">Sim</option>
            </select>
          </label>
        @endcan
      </div>
      <div class="modal-acoes">
        <button aria-label="Cancelar" title="Cancelar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
        <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
      </div>
    </form>
  </dialog>
@endsection
