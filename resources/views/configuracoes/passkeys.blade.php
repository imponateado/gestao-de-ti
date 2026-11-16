@extends('layouts.app')

@section('subabas')
  @include('configuracoes._subabas')
@endsection

@section('conteudo')
  <div class="barra">
    <h2>Passkeys</h2>
    <form class="barra-acoes" data-passkey-cadastrar
          data-opcoes="{{ route('passkey.registration-options') }}" data-url="{{ route('passkey.store') }}">
      <input class="campo-solto" name="nome" required maxlength="255" autocomplete="off"
             placeholder="Nome (ex.: Notebook, Celular)" aria-label="Nome da passkey">
      <button class="botao" type="submit">+ Adicionar passkey</button>
    </form>
  </div>

  <p class="chat-erro" role="alert" data-passkey-erro hidden></p>

  <x-filtros />

  <div class="rolagem">
    <table>
      <thead>
        <tr>
          <th>#</th>
          <th data-sem-filtro>Nome</th>
          <th>Dispositivo</th>
          <th>Criada em</th>
          <th>Último uso</th>
          <th>Ações</th>
        </tr>
      </thead>
      <tbody>
        @forelse ($passkeys as $passkey)
          <tr>
            <td class="fraco">{{ str_pad($passkey->id, 4, '0', STR_PAD_LEFT) }}</td>
            <td class="titulo">{{ $passkey->name }}</td>
            <td @class(['fraco' => ! $passkey->authenticator])>{{ $passkey->authenticator ?? '—' }}</td>
            <td class="fraco">{{ $passkey->created_at->format('d/m/Y H:i') }}</td>
            <td class="fraco">{{ $passkey->last_used_at?->format('d/m/Y H:i') ?? 'nunca' }}</td>
            <td>
              <form class="em-linha" method="post" action="{{ route('passkey.destroy', $passkey) }}"
                    data-confirmar="Excluir a passkey {{ $passkey->name }}? Não será mais possível entrar com ela.{{ $passkeys->count() === 1 ? ' É a sua única passkey: sem ela, você só volta a entrar com um novo link de acesso gerado por um administrador.' : '' }}"
                    data-confirmar-acao="Excluir">
                @csrf
                @method('DELETE')
                <button title="Excluir" aria-label="Excluir" class="botao so-icone" type="submit"><x-icone nome="lixeira" /></button>
              </form>
            </td>
          </tr>
        @empty
          <tr><td class="vazio" colspan="6">Nenhuma passkey cadastrada</td></tr>
        @endforelse
      </tbody>
    </table>
  </div>

  <p class="rodape">
    A passkey é o único jeito de entrar: a digital, o rosto ou o PIN do próprio aparelho.
    Cadastre uma em cada aparelho que você usa, para não ficar de fora se perder um deles.
  </p>
@endsection

@push('scripts')
  <script src="{{ asset('js/passkeys.js') }}?v={{ filemtime(public_path('js/passkeys.js')) }}"></script>
@endpush
