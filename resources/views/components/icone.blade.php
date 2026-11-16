@props(['nome'])
{{-- Ícone da folha do layout (layouts/app.blade.php). Num botão só com ícone, o nome vai em title e aria-label do botão. --}}
<svg class="icone" aria-hidden="true"><use href="#i-{{ $nome }}"/></svg>