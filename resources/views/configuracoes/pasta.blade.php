@extends('layouts.app')

@section('subabas')
  @include('configuracoes._subabas')
@endsection

@section('conteudo')
  <form class="cartao" method="post" action="{{ route('configuracoes.conexoes.pasta.update', $provedor) }}">
    @csrf
    @method('PUT')
    <h2>{{ $provedor === 'google' ? 'Marcador' : 'Pasta' }} da conta {{ $nome }}</h2>

    @if ($errors->any())
      <ul class="erros">
        @foreach ($errors->all() as $erro)
          <li>{{ $erro }}</li>
        @endforeach
      </ul>
    @endif

    <div class="campos">
      <label>{{ $provedor === 'google' ? 'Marcador' : 'Pasta' }}
        <select name="pasta" autofocus>
          <option value="">— não buscar e-mails —</option>
          @foreach ($pastas as $id => $pasta)
            <option value="{{ $id }}" @selected((string) old('pasta', $conexao->pasta) === (string) $id)>{{ $pasta }}</option>
          @endforeach
        </select>
      </label>
      <label class="em-linha-campo">
        <input type="checkbox" name="responder_por_email" value="1" @checked(old('responder_por_email', $conexao->responder_por_email))>
        Responder por e-mail: o que for escrito na conversa de uma tarefa que veio desta caixa sai como resposta a todos, por ela
      </label>
    </div>
    <p class="cartao-nota">
      Os e-mails que entrarem {{ $provedor === 'google' ? 'com este marcador' : 'nesta pasta' }} aparecem na aba E-mails para você
      aprovar ou reprovar; na primeira busca vem tudo o que já está {{ $provedor === 'google' ? 'com ele' : 'nela' }}, de qualquer data.
      Respostas de conversas que já viraram tarefa entram direto na tarefa, estejam onde estiverem.
      @if ($provedor === 'google' && $pastas === [])
        Você ainda não tem marcadores: crie um no Gmail (por exemplo, «GSTI») e volte aqui.
      @endif
    </p>
    <div class="modal-acoes">
      <a class="botao" href="{{ route('configuracoes.conexoes.index') }}">Voltar</a>
      <button aria-label="Salvar" title="Salvar" class="botao so-icone cheio" type="submit"><x-icone nome="salvar" /></button>
    </div>
  </form>
@endsection
