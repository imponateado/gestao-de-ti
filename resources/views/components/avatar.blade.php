@props(['pessoa'])
{{-- Foto de perfil gerada (ver Pessoa::avatarUrl). É só enfeite: leitores de tela a ignoram. --}}
@if ($pessoa)
<span class="avatar" style="--avatar: url('{{ $pessoa->avatarUrl() }}')" aria-hidden="true"></span>
@endif
