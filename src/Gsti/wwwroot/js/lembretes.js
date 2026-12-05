// Alarme dos lembretes (carregado no layout para quem tem lembretes.usar).
// Busca /lembretes/proximos ao carregar e a cada 60 s, agenda um setTimeout para cada um e, na hora:
// bipe (Web Audio), notificação do navegador e um aviso na página com "Dispensar" e "Adiar 10 min".
(() => {
  const token = document.querySelector('meta[name="csrf-token"]').content;
  const sino = document.querySelector('[data-sino]');
  const agendados = new Map();   // chave (id|toca_em) -> timeout
  // Chaves (id|ocorrência) que já tocaram nesta sessão do navegador: o app tem várias páginas, e sem isso
  // um alarme ignorado tocaria a cada clique, em todas as abas.
  const lerVistos = () => { try { return JSON.parse(sessionStorage.getItem('lembretes-vistos')) || []; } catch { return []; } };
  const mostrados = new Set(lerVistos());
  const lembrar = (k) => {
    mostrados.add(k);
    try { sessionStorage.setItem('lembretes-vistos', JSON.stringify([...mostrados].slice(-200))); } catch { /* sem armazenamento: vale só nesta página */ }
  };
  const esperando = [];          // avisos que aguardam a aba voltar a ficar visível
  let pilha;

  const chave = (l) => l.id + '|' + (l.ocorrencia || '') + '|' + l.toca_em;

  // --- Som: dois tons de 880 Hz de 180 ms. Sem arquivo; se o navegador ainda não liberou o áudio, fica mudo.
  let audio;
  const bipar = () => {
    try {
      audio ??= new AudioContext();
      if (audio.state === 'suspended') { audio.resume(); }
      [0, 0.28].forEach((atraso) => {
        const inicio = audio.currentTime + atraso;
        const osc = audio.createOscillator();
        const ganho = audio.createGain();
        osc.frequency.value = 880;
        ganho.gain.setValueAtTime(0.0001, inicio);
        ganho.gain.exponentialRampToValueAtTime(0.25, inicio + 0.02);
        ganho.gain.exponentialRampToValueAtTime(0.0001, inicio + 0.18);
        osc.connect(ganho).connect(audio.destination);
        osc.start(inicio);
        osc.stop(inicio + 0.2);
      });
    } catch { /* sem áudio: o aviso na tela basta */ }
  };

  // --- Notificação do navegador: só se a pessoa já permitiu (a permissão é pedida no primeiro clique no sino)
  const notificar = (l) => {
    if (!('Notification' in window) || Notification.permission !== 'granted') { return; }
    try { new Notification(l.titulo, { body: l.conteudo || undefined, tag: chave(l) }); } catch { /* alguns navegadores só notificam por service worker */ }
  };

  sino?.addEventListener('click', (e) => {
    if (e.button !== 0 || e.ctrlKey || e.metaKey || e.shiftKey || e.altKey) { return; }
    if (!('Notification' in window) || Notification.permission !== 'default') { return; }
    e.preventDefault();
    const ir = () => { location.href = sino.href; };
    Notification.requestPermission().then(ir, ir);
  });

  const mudar = (l, corpo) => fetch('/lembretes/' + l.id, {
    method: 'PUT',
    headers: { 'Content-Type': 'application/json', Accept: 'application/json', 'X-CSRF-TOKEN': token },
    body: JSON.stringify(corpo),
  });

  // --- Aviso dentro da página
  const fechar = (aviso) => {
    aviso.classList.add('saindo');
    const remover = () => aviso.remove();
    aviso.addEventListener('animationend', remover, { once: true });
    setTimeout(remover, 300);
  };

  const mostrar = (l) => {
    pilha ??= document.body.appendChild(Object.assign(document.createElement('div'), { className: 'alarmes' }));
    const aviso = document.createElement('div');
    aviso.className = 'alarme';
    aviso.setAttribute('role', 'alert');
    aviso.innerHTML = '<svg class="icone alarme-sino" aria-hidden="true"><use href="#i-lembretes"/></svg>'
      + '<div class="alarme-texto"><strong></strong><p></p><p data-erro hidden>Sem conexão: tente de novo.</p></div>'
      + '<div class="alarme-acoes"><button class="botao" type="button" data-adiar>Adiar 10 min</button>'
      + '<button class="botao cheio" type="button" data-dispensar>Dispensar</button></div>';
    aviso.querySelector('strong').textContent = l.titulo;
    aviso.querySelector('p').textContent = l.conteudo || '';
    aviso.querySelector('p').hidden = !l.conteudo;

    // Fecha só depois de o servidor responder: sem conexão, o aviso fica aberto para tentar de novo.
    const agir = async (corpo) => {
      const botoes = aviso.querySelectorAll('button');
      botoes.forEach((b) => { b.disabled = true; });
      try {
        const resposta = await mudar(l, corpo);
        fechar(aviso);
        if (resposta.ok) { buscar(); }
      } catch {
        botoes.forEach((b) => { b.disabled = false; });
        aviso.querySelector('[data-erro]').hidden = false;
      }
    };
    aviso.querySelector('[data-dispensar]').addEventListener('click', () => agir({ tocado_ate: l.ocorrencia || l.toca_em }));
    aviso.querySelector('[data-adiar]').addEventListener('click', () =>
      agir({ adiado_ate: new Date(Date.now() + 10 * 60000).toISOString() }));

    pilha.appendChild(aviso);
  };

  const tocar = (l) => {
    if (mostrados.has(chave(l))) { return; }
    lembrar(chave(l));
    // Atrasado de verdade (a aba estava fechada, por exemplo): aparece, mas sem som nem notificação.
    if (Date.now() - new Date(l.toca_em).getTime() < 2 * 60000) {
      notificar(l);    // sai na hora, mesmo com a aba escondida
      bipar();
    }
    if (document.hidden) { esperando.push(l); } else { mostrar(l); }
  };

  document.addEventListener('visibilitychange', () => {
    if (!document.hidden) { esperando.splice(0).forEach(mostrar); }
  });

  // --- Sino: quantos tocam até o fim de hoje (como o LembretesDeHoje do servidor), a cada busca.
  // shortcut: meia-noite do navegador, não do APP_TIMEZONE, usar o fuso do servidor se houver gente em outro fuso.
  const contarHoje = (lista) => {
    if (!sino) { return; }
    const fim = new Date();
    fim.setHours(24, 0, 0, 0);
    const n = lista.filter((l) => new Date(l.toca_em) < fim).length;
    sino.title = 'Lembretes de hoje: ' + n;
    sino.setAttribute('aria-label', sino.title);
    let contador = sino.querySelector('.sino-contador');
    if (n === 0) { contador?.remove(); return; }
    contador ??= sino.appendChild(Object.assign(document.createElement('b'), { className: 'sino-contador' }));
    contador.setAttribute('aria-hidden', 'true');
    contador.textContent = n;
  };

  // --- Agenda
  const buscar = async () => {
    let lista;
    try {
      const resposta = await fetch('/lembretes/proximos', { headers: { Accept: 'application/json' } });
      if (!resposta.ok) { return; }
      lista = await resposta.json();
    } catch { return; }
    contarHoje(lista);

    const vigentes = new Set(lista.map(chave));
    for (const [k, id] of agendados) {
      if (!vigentes.has(k)) { clearTimeout(id); agendados.delete(k); }
    }
    for (const l of lista) {
      const k = chave(l);
      if (agendados.has(k) || mostrados.has(k)) { continue; }
      const espera = new Date(l.toca_em).getTime() - Date.now();
      // setTimeout guarda o atraso em 32 bits: o que está além de 24 h nem chega aqui, mas por segurança
      agendados.set(k, setTimeout(() => { agendados.delete(k); tocar(l); }, Math.max(0, Math.min(espera, 2 ** 31 - 1))));
    }
  };

  buscar();
  setInterval(buscar, 60000);
})();
