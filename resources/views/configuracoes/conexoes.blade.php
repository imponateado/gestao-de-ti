@extends('layouts.app')

@section('subabas')
  @include('configuracoes._subabas')
@endsection

@section('conteudo')
  <div class="barra">
    <h2>Conexões</h2>
  </div>

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>Provedor</th>
          <th>Conta</th>
          <th>Conectada em</th>
          <th>Vira tarefa</th>
          <th>Ações</th>
        </tr>
      </thead>
      <tbody>
        @foreach ($provedores as $chave => $provedor)
          <tr>
            <td class="titulo">{{ $provedor['nome'] }}</td>
            @if ($provedor['conexao'])
              <td>
                {{ $provedor['conexao']->email ?? $provedor['conexao']->nome ?? 'conta conectada' }}
                @unless ($provedor['conexao']->podeUsarEmail()) <span class="status atrasada">Sem permissão de e-mail</span> @endunless
              </td>
              <td class="fraco">{{ $provedor['conexao']->updated_at->format('d/m/Y H:i') }}</td>
              {{-- A pasta (no Gmail, o marcador) cujos e-mails vão para a revisão na aba E-mails --}}
              <td @class(['fraco' => ! $provedor['conexao']->pasta])>
                {{ $provedor['conexao']->pasta ? '«'.$provedor['conexao']->pasta_nome.'»' : 'nenhuma pasta' }}
                @if ($provedor['conexao']->responder_por_email) · responde por e-mail @endif
                @if ($provedor['conexao']->erro_de_busca) <span class="status atrasada">{{ $provedor['conexao']->erro_de_busca }}</span> @endif
              </td>
              <td>
                @if ($provedor['conexao']->podeUsarEmail())
                  <a class="botao" href="{{ route('configuracoes.conexoes.pasta', $chave) }}">{{ $chave === 'google' ? 'Escolher marcador' : 'Escolher pasta' }}</a>
                @endif
                <form class="em-linha" method="post" action="{{ route('configuracoes.conexoes.destroy', $chave) }}"
                      data-confirmar="Desconectar a conta {{ $provedor['nome'] }}?" data-confirmar-acao="Desconectar">
                  @csrf
                  @method('DELETE')
                  <button class="botao" type="submit">Desconectar</button>
                </form>
                @unless ($provedor['conexao']->podeUsarEmail())
                  <a class="botao" href="{{ route('configuracoes.conexoes.conectar', $chave) }}">Entrar de novo</a>
                @endunless
              </td>
            @elseif ($provedor['configurado'])
              <td class="fraco">nenhuma</td>
              <td class="fraco">—</td>
              <td class="fraco">—</td>
              <td><a class="botao" href="{{ route('configuracoes.conexoes.conectar', $chave) }}">Entrar com a conta {{ $provedor['nome'] }}</a></td>
            @else
              <td class="fraco">nenhuma</td>
              <td class="fraco">—</td>
              <td class="fraco">—</td>
              <td class="fraco">não configurado</td>
            @endif
          </tr>
        @endforeach
      </tbody>
    </table>
  </div>

  <p class="rodape">
    Ao entrar com uma conta, você autoriza o sistema a ler e enviar e-mails em seu nome por ela.
    Isso não muda a forma de entrar no sistema: o login continua sendo só por passkey.
  </p>

  @can('administrar')
    @if ($provedores->contains('configurado', false))
      <div class="barra secao">
        <h2>Provedores não configurados</h2>
      </div>
      <p class="rodape">
        Só administradores veem isto. Cada provedor precisa de um aplicativo OAuth criado no site dele,
        com as credenciais no arquivo <code>.env</code> (veja o README) e este endereço de retorno:
      </p>
      <div class="rolagem">
        <table>
          <thead>
            <tr>
              <th>Provedor</th>
              <th>Endereço de retorno</th>
            </tr>
          </thead>
          <tbody>
            @foreach ($provedores->where('configurado', false) as $chave => $provedor)
              <tr>
                <td class="titulo">{{ $provedor['nome'] }}</td>
                <td class="fraco">{{ $provedor['retorno'] }}</td>
              </tr>
            @endforeach
          </tbody>
        </table>
      </div>
    @endif
  @endcan
@endsection
