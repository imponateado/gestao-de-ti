@props(['triagem'])
{{-- A cor de uma triagem, como um quadradinho. O título aparece ao passar o mouse e para leitores de tela. --}}
@if ($triagem)
<span class="triagem-cor" style="background: {{ $triagem->cor }}" title="{{ $triagem->titulo }}" role="img" aria-label="Triagem: {{ $triagem->titulo }}"></span>
@endif
