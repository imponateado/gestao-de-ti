// Conversa da tarefa, dentro do modal "Interagir". Carregado antes do app.js,
// que avisa pelo evento "modal:aberto" qual registro foi aberto.
(() => {
  const modal = document.getElementById('modal');
  const chat = modal.querySelector('.chat');
  const lista = chat.querySelector('.mensagens');
  const envio = chat.querySelector('.chat-envio');
  const autor = envio.elements.autor_id;
  const texto = envio.elements.texto;
  const erro = chat.querySelector('.chat-erro');
  const botaoEnviar = envio.querySelector('[type="submit"]');
  const token = document.querySelector('meta[name="csrf-token"]').content;
  const abas = modal.querySelector('.modal-abas');
  const resumo = chat.querySelector('[data-resumo]');
  const form = modal.querySelector('.modal-dados');
  const CHAVE_AUTOR = 'gsti.autor';

  let tarefaId = null;
  let mensagens = [];

  const urlMensagens = (id) => `${modal.dataset.url}/${id}/mensagens`;

  function autorLembrado() {
    try { return localStorage.getItem(CHAVE_AUTOR); } catch { return null; }
  }
  function lembrarAutor(id) {
    try { localStorage.setItem(CHAVE_AUTOR, id); } catch { /* sem armazenamento: segue sem lembrar */ }
  }
  function temOpcao(valor) {
    return valor != null && [...autor.options].some((opcao) => opcao.value === String(valor));
  }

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
        li.textContent = `${mensagem.texto} · ${mensagem.quando}`;
      } else {
        li.className = 'mensagem';
        if (String(mensagem.autor_id) === autor.value) li.classList.add('minha');
        const meta = document.createElement('span');
        meta.className = 'meta';
        meta.textContent = `${mensagem.autor ?? 'Pessoa removida'} · ${mensagem.quando}`;
        li.append(meta, mensagem.texto);
      }
      lista.append(li);
    }
    lista.scrollTop = lista.scrollHeight;
  }

  function atualizarContagem() {
    const total = mensagens.filter((mensagem) => mensagem.tipo === 'mensagem').length;
    for (const botao of document.querySelectorAll('[data-editar]')) {
      if (JSON.parse(botao.dataset.editar).id === tarefaId) {
        botao.querySelector('[data-contagem]').textContent = total ? `(${total})` : '';
      }
    }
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
    const foco = nome === 'conversa' ? texto : form.elements.titulo;
    if (!foco.disabled) foco.focus();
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
    ].join(' · ');

    mensagens = [];
    texto.value = '';
    mostrarErro(null);

    // Quem fala: a última escolha, senão o responsável da tarefa, senão a primeira pessoa.
    const candidatos = [autorLembrado(), registro.responsavel_id];
    const escolhido = candidatos.find(temOpcao);
    if (escolhido != null) autor.value = String(escolhido);

    const semPessoas = autor.options.length === 0;
    texto.disabled = botaoEnviar.disabled = semPessoas;
    if (semPessoas) mostrarErro('Cadastre uma pessoa na aba Pessoas para poder conversar.');

    desenhar('Carregando…');
    carregar(tarefaId);

    // Abre na conversa; se o servidor recusou os dados, abre onde estão os erros.
    trocarAba(comErros ? 'dados' : 'conversa');
  });

  autor.addEventListener('change', () => {
    lembrarAutor(autor.value);
    desenhar(); // "minha" depende de quem está falando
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
        body: JSON.stringify({ texto: conteudo, autor_id: autor.value }),
      });
      const dados = await resposta.json().catch(() => ({}));
      if (!resposta.ok) {
        const primeiro = dados.errors ? Object.values(dados.errors)[0][0] : null;
        throw new Error(primeiro || 'Não foi possível enviar a mensagem.');
      }
      lembrarAutor(autor.value);
      if (id === tarefaId) {
        mensagens.push(dados);
        texto.value = '';
        desenhar();
        atualizarContagem();
      }
    } catch (falha) {
      mostrarErro(falha.message);
    } finally {
      botaoEnviar.disabled = false;
      texto.focus();
    }
  });
})();
