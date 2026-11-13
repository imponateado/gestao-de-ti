// Conversa da tarefa, dentro do modal "Interagir". Carregado antes do app.js,
// que avisa pelo evento "modal:aberto" qual registro foi aberto.
(() => {
  const modal = document.getElementById('modal');
  const chat = modal.querySelector('.chat');
  const lista = chat.querySelector('.mensagens');
  const envio = chat.querySelector('.chat-envio');
  const texto = envio.elements.texto;
  const erro = chat.querySelector('.chat-erro');
  const botaoEnviar = envio.querySelector('[type="submit"]');
  const token = document.querySelector('meta[name="csrf-token"]').content;
  const abas = modal.querySelector('.modal-abas');
  const resumo = chat.querySelector('[data-resumo]');
  const form = modal.querySelector('.modal-dados');
  const usuarioId = modal.dataset.usuario; // quem está logado: as mensagens dele ficam à direita

  let tarefaId = null;
  let mensagens = [];

  const urlMensagens = (id) => `${modal.dataset.url}/${id}/mensagens`;

  function mostrarErro(mensagem) {
    erro.textContent = mensagem || '';
    erro.hidden = !mensagem;
  }

  function desenhar(aviso = null) {
    lista.replaceChildren();

    if (aviso || !mensagens.length) {
      const li = document.createElement('li');
      li.className = 'evento';
      li.textContent = aviso || 'Nenhuma mensagem ainda.';
      lista.append(li);
      return;
    }

    for (const mensagem of mensagens) {
      const li = document.createElement('li');
      if (mensagem.tipo === 'evento') {
        li.className = 'evento';
        li.textContent = [mensagem.texto, mensagem.autor ? `por ${mensagem.autor}` : null, mensagem.quando]
          .filter(Boolean).join(' · ');
      } else {
        li.className = 'mensagem';
        if (mensagem.autor_id != null && String(mensagem.autor_id) === usuarioId) li.classList.add('minha');
        const meta = document.createElement('span');
        meta.className = 'meta';
        if (mensagem.autor_avatar) {
          const avatar = document.createElement('span');
          avatar.className = 'avatar';
          avatar.style.setProperty('--avatar', `url("${mensagem.autor_avatar}")`);
          avatar.setAttribute('aria-hidden', 'true');
          meta.append(avatar, ' ');
        }
        meta.append(`${mensagem.autor ?? 'Pessoa removida'} · ${mensagem.quando}`);
        li.append(meta, mensagem.texto);
      }
      lista.append(li);
    }
    lista.scrollTop = lista.scrollHeight;
  }

  async function carregar(id) {
    try {
      const resposta = await fetch(urlMensagens(id), { headers: { Accept: 'application/json' } });
      if (!resposta.ok) throw new Error(`HTTP ${resposta.status}`);
      const dados = await resposta.json();
      if (id !== tarefaId) return; // a pessoa já abriu outra tarefa
      mensagens = dados;
      desenhar();
    } catch {
      if (id === tarefaId) desenhar('Não foi possível carregar a conversa.');
    }
  }

  function trocarAba(nome) {
    modal.dataset.aba = nome;
    for (const botao of abas.querySelectorAll('[data-aba]')) {
      botao.setAttribute('aria-selected', botao.dataset.aba === nome);
    }
    (nome === 'conversa' ? texto : form.elements.titulo).focus();
  }

  abas.addEventListener('click', (evento) => {
    const botao = evento.target.closest('[data-aba]');
    if (botao) trocarAba(botao.dataset.aba);
  });

  modal.addEventListener('modal:aberto', (evento) => {
    const { id, registro, comErros } = evento.detail;
    tarefaId = id ? Number(id) : null;
    modal.classList.toggle('com-chat', !!tarefaId);
    chat.hidden = !tarefaId;
    abas.hidden = !tarefaId;
    if (!tarefaId) {
      delete modal.dataset.aba; // "Nova tarefa": sem abas, só os dados
      return;
    }

    const numero = String(tarefaId).padStart(4, '0');
    const responsavel = form.elements.responsavel_id.selectedOptions[0];
    modal.querySelector('h2').textContent = `Tarefa ${numero} · ${registro.titulo ?? ''}`;
    resumo.textContent = [
      registro.status,
      responsavel && responsavel.value ? responsavel.textContent : 'sem responsável',
      `aberta em ${registro.abertura}`,
      form.elements.projeto_id.selectedOptions[0]?.value ? `projeto ${form.elements.projeto_id.selectedOptions[0].textContent}` : null,
      registro.prazo ? `prazo ${registro.prazo.split('-').reverse().join('/')}` : null,
      registro.atrasada ? 'ATRASADA' : null,
    ].filter(Boolean).join(' · ');

    mensagens = [];
    texto.value = '';
    mostrarErro(null);
    desenhar('Carregando…');
    carregar(tarefaId);

    // Abre na conversa; se o servidor recusou os dados, abre onde estão os erros.
    trocarAba(comErros ? 'dados' : 'conversa');
  });

  texto.addEventListener('keydown', (evento) => {
    if (evento.key === 'Enter' && !evento.shiftKey && !evento.isComposing) {
      evento.preventDefault();
      envio.requestSubmit();
    }
  });

  envio.addEventListener('submit', async (evento) => {
    evento.preventDefault();
    const id = tarefaId;
    const conteudo = texto.value.trim();
    if (!id || !conteudo) { texto.value = ''; return; }

    botaoEnviar.disabled = true;
    mostrarErro(null);
    try {
      const resposta = await fetch(urlMensagens(id), {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json', 'X-CSRF-TOKEN': token },
        body: JSON.stringify({ texto: conteudo }),
      });
      const dados = await resposta.json().catch(() => ({}));
      if (!resposta.ok) {
        const primeiro = dados.errors ? Object.values(dados.errors)[0][0] : null;
        throw new Error(primeiro || 'Não foi possível enviar a mensagem.');
      }
      if (id === tarefaId) {
        mensagens.push(dados);
        texto.value = '';
        desenhar();
      }
    } catch (falha) {
      mostrarErro(falha.message);
    } finally {
      botaoEnviar.disabled = false;
      texto.focus();
    }
  });
})();
