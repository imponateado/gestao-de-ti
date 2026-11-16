@extends('layouts.app')

@use('App\Models\EmailRecebido')

@php
  $classeSituacao = [
      EmailRecebido::PENDENTE => 'andamento',
      EmailRecebido::APROVADO => 'concluida',
      EmailRecebido::ADICIONADO => 'concluida',
      EmailRecebido::REPROVADO => 'pausada',
  ];
  $buscando = $conexoes->filter->buscaEmails();
  $variasContas = $conexoes->count() > 1;
@endphp

@section('conteudo')
  <div class="barra">
    <h2>E-mails</h2>
    @if ($buscando->isNotEmpty())
      <form class="em-linha" method="post" action="{{ route('emails.buscar') }}">
        @csrf
        <button class="botao" type="submit">Buscar agora</button>
      </form>
    @endif
  </div>

  @if ($buscando->isEmpty())
    <p class="rodape">
      Nenhuma conta está trazendo e-mails. Em <a href="{{ route('configuracoes.conexoes.index') }}">Configurações → Conexões</a>,
      conecte a sua conta Google ou Microsoft e escolha a pasta (no Gmail, o marcador) cujos e-mails devem virar tarefa.
    </p>
  @else
    <ul class="contas-vigiadas">
      @foreach ($buscando as $conexao)
        <li>
          {{ \App\Models\Conexao::PROVEDORES[$conexao->provedor] }} · «{{ $conexao->pasta_nome }}» ·
          {{ $conexao->buscado_em ? 'última busca em '.$conexao->buscado_em->format('d/m/Y H:i') : 'ainda não buscou' }}
          @if ($conexao->erro_de_busca) <span class="status atrasada">{{ $conexao->erro_de_busca }}</span> @endif
        </li>
      @endforeach
    </ul>
  @endif

  <x-filtros padrao="Situação" />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th data-sem-filtro>Última mensagem</th>
          <th data-sem-filtro>Conversa</th>
          <th>Participantes</th>
          <th data-sem-filtro>Mensagens</th>
          @if ($variasContas)<th>Conta</th>@endif
          <th data-abas="{{ implode('|', EmailRecebido::SITUACOES) }}">Situação</th>
          <th data-sem-filtro>Tarefa</th>
          <th>Ações</th>
        </tr>
      </thead>
      <tbody>
        @forelse ($conversas as $conversa)
          @php($email = $conversa['email'])
          <tr>
            <td class="fraco" data-ordem="{{ $conversa['ultima']?->format('Y-m-d H:i:s') ?? '' }}">{{ $conversa['ultima']?->format('d/m/Y H:i') ?? '—' }}</td>
            <td class="titulo">{{ $conversa['assunto'] }}</td>
            <td data-valores="{{ implode('|', $conversa['participantes']) }}">{{ implode(', ', $conversa['participantes']) }}</td>
            <td data-ordem="{{ $conversa['quantidade'] }}">{{ $conversa['quantidade'] }}</td>
            @if ($variasContas)<td>{{ $conversa['conta'] }}</td>@endif
            <td data-ordem="{{ array_search($conversa['situacao'], array_keys(EmailRecebido::SITUACOES), true) }}" data-valores="{{ EmailRecebido::SITUACOES[$conversa['situacao']] }}">
              <span class="status {{ $classeSituacao[$conversa['situacao']] }}">{{ EmailRecebido::SITUACOES[$conversa['situacao']] }}</span>
            </td>
            <td @class(['fraco' => ! $conversa['tarefa']])>
              {{ $conversa['tarefa'] ? str_pad($conversa['tarefa']->id, 4, '0', STR_PAD_LEFT).' · '.$conversa['tarefa']->titulo : '—' }}
            </td>
            <td>
              @if ($conversa['situacao'] === EmailRecebido::PENDENTE && auth()->user()->cannot('tarefas.criar'))
                {{-- Aprovar cria uma tarefa: sem tarefas.criar, a conversa só pode ser vista aqui. --}}
                <span class="fraco" title="O seu papel não permite criar tarefas">sem permissão para aprovar</span>
              @elseif ($conversa['situacao'] === EmailRecebido::PENDENTE)
                <button title="Revisar" aria-label="Revisar" class="botao so-icone" type="button" data-editar="{{ json_encode([
                  'id' => $email->id,
                  'titulo' => $conversa['titulo'],
                  'status' => 'Aberta',
                  'responsavel_id' => '',
                  'triagem_id' => '',
                  'projeto_id' => '',
                  'sprint_id' => '',
                  'prazo' => '',
                  'assunto' => $conversa['assunto'],
                  'mensagens' => $conversa['mensagens'],
                ]) }}"><x-icone nome="lapis" /></button>
              @elseif ($conversa['situacao'] === EmailRecebido::REPROVADO)
                <form class="em-linha" method="post" action="{{ route('emails.restaurar', $email) }}">
                  @csrf
                  <button class="botao" type="submit">Voltar para revisão</button>
                </form>
              @else
                <span class="fraco">—</span>
              @endif
            </td>
          </tr>
        @empty
          <tr><td class="vazio" colspan="{{ $variasContas ? 8 : 7 }}">Nenhum e-mail recebido</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    {{ $conversas->count() }} {{ $conversas->count() === 1 ? 'conversa' : 'conversas' }} ({{ $totalDeEmails }} {{ $totalDeEmails === 1 ? 'e-mail' : 'e-mails' }}) ·
    as suas respostas, que ficam nos Enviados, também entram na conversa · respostas a conversas que já viraram tarefa entram direto nela.
  </p>

  {{-- Modal de revisão: aprovar cria a tarefa com estes campos e a conversa mostrada embaixo. --}}
  <dialog id="modal" class="largo revisar"
          data-url="{{ route('emails.index') }}"
          data-titulo-editar="Revisar conversa"
          data-usuario="{{ auth()->id() }}"
          data-chat="{{ auth()->user()->modoDeChat() }}"
          data-padrao="{{ json_encode([]) }}"
          @if ($errors->any()) data-reabrir="{{ json_encode(collect(old())->except(['_token', '_method'])) }}" @endif>
    <button class="modal-x" type="button" data-cancelar aria-label="Fechar" title="Fechar">×</button>
    <form class="modal-dados" method="post">
      @csrf
      <input type="hidden" name="_method" value="PUT">
      <input type="hidden" name="_id">
      <h2></h2>

      @if ($errors->any())
        <ul class="erros">
          @foreach ($errors->all() as $erro)
            <li>{{ $erro }}</li>
          @endforeach
        </ul>
      @endif

      {{-- Campos da tarefa à esquerda e a conversa à direita (empilhados no celular) --}}
      <div class="revisao">
        <div class="campos">
          <label># do e-mail <input name="numero" disabled></label>
          <label>Título da tarefa <input name="titulo" required maxlength="200" autocomplete="off"></label>
          <label>Status
            <select name="status">
              @foreach (\App\Models\Tarefa::STATUS as $status)
                <option>{{ $status }}</option>
              @endforeach
            </select>
          </label>
          <label>Responsável
            <select name="responsavel_id">
              <option value="">— sem responsável —</option>
              @foreach ($pessoas as $pessoa)
                <option value="{{ $pessoa->id }}">{{ $pessoa->nome }}</option>
              @endforeach
            </select>
          </label>
          <label>Triagem
            <select name="triagem_id">
              <option value="">— sem triagem —</option>
              @foreach ($triagens as $triagem)
                <option value="{{ $triagem->id }}">{{ $triagem->titulo }}</option>
              @endforeach
            </select>
          </label>
          <label>Projeto
            <select name="projeto_id">
              <option value="">— sem projeto —</option>
              @foreach ($projetos as $projeto)
                <option value="{{ $projeto->id }}">{{ $projeto->nome }}</option>
              @endforeach
            </select>
          </label>
          <label>Sprint
            <select name="sprint_id">
              <option value="">— sem sprint —</option>
              @foreach ($sprints as $sprint)
                <option value="{{ $sprint->id }}">{{ $sprint->nome }} ({{ $sprint->periodo() }})</option>
              @endforeach
            </select>
          </label>
          <label>Prazo (opcional) <x-campo-data nome="prazo" /></label>
        </div>

        <section class="previa">
          <h3 data-email-cabecalho></h3>
          <ol class="mensagens"></ol>
        </section>
      </div>

      <div class="modal-acoes">
        <button title="Fechar" aria-label="Fechar" class="botao so-icone" type="button" data-cancelar><x-icone nome="fechar" /></button>
        {{-- Envia o formulário de reprovar, logo abaixo (formulários não podem ficar um dentro do outro) --}}
        <button aria-label="Reprovar" title="Reprovar" class="botao so-icone" type="submit" form="reprovar-conversa"><x-icone nome="recusar" /></button>
        <button aria-label="Aprovar e criar tarefa" title="Aprovar e criar tarefa" class="botao so-icone cheio" type="submit"><x-icone nome="aprovar" /></button>
      </div>
    </form>
    {{-- O endereço e o texto da confirmação são preenchidos pelo emails.js ao abrir o modal --}}
    <form id="reprovar-conversa" method="post" hidden data-confirmar-acao="Reprovar">
      @csrf
    </form>
  </dialog>
@endsection

@push('scripts')
  <script src="{{ asset('js/emails.js') }}?v={{ filemtime(public_path('js/emails.js')) }}"></script>
@endpush
