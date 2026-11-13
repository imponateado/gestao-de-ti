@props(['pessoa', 'ampliar' => false])
{{-- Foto de perfil gerada (ver Pessoa::avatarUrl). É só enfeite: leitores de tela a ignoram. --}}
{{-- Com "ampliar", passar o mouse ou clicar mostra a foto maior (ver public/js/app.js). --}}
@if ($pessoa)
<span @class(['avatar', 'ampliavel' => $ampliar]) style="--avatar: url('{{ $pessoa->avatarUrl() }}')" aria-hidden="true"></span>
@endif
