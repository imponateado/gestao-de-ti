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
  const exportar = form.querySelector('[data-exportar]');
  const excluir = form.querySelector('[data-excluir]'); // só existe com a permissão tarefas.excluir
  const formExcluir = document.getElementById('excluir-tarefa');
  lista.dataset.chat = modal.dataset.chat || 'baloes'; // modo escolhido em Configurações → Aparência
  const usuarioId = modal.dataset.usuario; // quem está logado: as mensagens dele ficam à direita

  let tarefaId = null;
  let mensagens = [];

  const urlMensagens = (id) => `${modal.dataset.url}/${id}/mensagens`;

  function mostrarErro(mensagem) {
    erro.textContent = mensagem || '';
    erro.hidden = !mensagem;
  }

  // Anexos de uma mensagem: imagem vira miniatura que abre em tamanho real; o resto, um link para baixar.
  function listaDeAnexos(anexos) {
    const ul = document.createElement('ul');
    ul.className = 'anexos';
    for (const anexo of anexos) {
      const li = document.createElement('li');
      const link = document.createElement('a');
      link.href = anexo.url;
      link.target = '_blank';
      link.rel = 'noopener';
      link.title = `${anexo.nome} · ${anexo.tamanho}`;
      if (anexo.imagem) {
        link.className = 'anexo-imagem';
        const img = document.createElement('img');
        img.src = anexo.url;
        img.alt = anexo.nome;
        img.loading = 'lazy';
        img.addEventListener('load', () => { lista.scrollTop = lista.scrollHeight; }, { once: true });
        link.append(img);
      } else {
        link.className = 'anexo-arquivo';
        link.download = anexo.nome;
        const nome = document.createElement('strong');
        nome.textContent = anexo.nome;
        link.append('Arquivo · ', nome, ` · ${anexo.tamanho}`);
      }
      li.append(link);
      ul.append(li);
    }
    return ul;
  }

  const tamanhoLegivel = (bytes) => bytes >= 1024 * 1024
    ? `${(bytes / 1024 / 1024).toFixed(1).replace('.', ',')} MB`
    : `${Math.max(1, Math.round(bytes / 1024))} KB`;

  // Arquivos escolhidos e ainda não enviados no chat.
  function seletorDeAnexos(raiz, mostrarErro) {
    const campoArquivos = raiz.querySelector('[data-anexos-arquivos]');
    const listaPendentes = raiz.querySelector('[data-anexos-pendentes]');
    let pendentes = [];

    function desenharPendentes() {
      // O campo guarda sempre a lista inteira: é ele que vai no envio do formulário da tarefa nova.
      const todos = new DataTransfer();
      for (const arquivo of pendentes) todos.items.add(arquivo);
      campoArquivos.files = todos.files;
      for (const img of listaPendentes.querySelectorAll('img')) URL.revokeObjectURL(img.src);
      listaPendentes.replaceChildren();
      listaPendentes.hidden = !pendentes.length;
      pendentes.forEach((arquivo, indice) => {
        const li = document.createElement('li');
        li.className = 'anexo-pendente';
        if (arquivo.type.startsWith('image/') && arquivo.type !== 'image/svg+xml') {
          const img = document.createElement('img');
          img.src = URL.createObjectURL(arquivo);
          img.alt = '';
          li.append(img);
        }
        const nome = document.createElement('span');
        nome.textContent = `${arquivo.name} · ${tamanhoLegivel(arquivo.size)}`;
        const tirar = document.createElement('button');
        tirar.type = 'button';
        tirar.className = 'botao';
        tirar.textContent = '×';
        tirar.title = 'Tirar este arquivo';
        tirar.setAttribute('aria-label', `Tirar ${arquivo.name}`);
        tirar.addEventListener('click', () => { pendentes.splice(indice, 1); desenharPendentes(); });
        li.append(nome, tirar);
        listaPendentes.append(li);
      });
    }

    function juntarPendentes(arquivos) {
      const maximo = Number(campoArquivos.dataset.maximo);
      const limiteKb = Number(campoArquivos.dataset.limiteKb);
      const recusados = [];
      for (const arquivo of arquivos) {
        if (arquivo.size > limiteKb * 1024) recusados.push(`"${arquivo.name}" passa de ${tamanhoLegivel(limiteKb * 1024)}`);
        else if (pendentes.length >= maximo) recusados.push(`"${arquivo.name}" ficou de fora: o máximo é ${maximo} arquivos por mensagem`);
        else pendentes.push(arquivo);
      }
      mostrarErro(recusados.length ? recusados.join('; ') + '.' : null);
      desenharPendentes();
    }

    raiz.querySelector('[data-anexar]').addEventListener('click', () => campoArquivos.click());
    campoArquivos.addEventListener('change', () => juntarPendentes([...campoArquivos.files]));
    // Fechar a janela de arquivos sem escolher dispara um "cancel" que subiria até o modal e o fecharia.
    campoArquivos.addEventListener('cancel', (evento) => evento.stopPropagation());
    // Colar uma imagem (um print, por exemplo) no campo de texto também anexa.
    raiz.querySelector('textarea').addEventListener('paste', (evento) => {
      const colados = [...(evento.clipboardData?.files ?? [])];
      if (colados.length) { evento.preventDefault(); juntarPendentes(colados); }
    });

    return {
      arquivos: () => pendentes,
      limpar() { pendentes = []; desenharPendentes(); mostrarErro(null); },
    };
  }

  const anexosDoChat = seletorDeAnexos(envio, mostrarErro);

  // "#0012" numa mensagem (e "tarefa 0012" numa linha automática) vira um link que abre aquela
  // tarefa, se ela está na lista da página. O resto continua texto puro.
  function comLinksDeTarefas(texto, padrao) {
    const pedacos = document.createDocumentFragment();
    let ultimo = 0;
    for (const achado of texto.matchAll(padrao)) {
      const id = String(Number(achado[1]));
      const botao = [...document.querySelectorAll('main [data-editar]')]
        .find((candidato) => String(JSON.parse(candidato.dataset.editar).id) === id);
      if (!botao || id === String(tarefaId)) continue;

      pedacos.append(texto.slice(ultimo, achado.index));
      const link = document.createElement('button');
      link.type = 'button';
      link.className = 'mencao';
      link.title = 'Abrir esta tarefa';
      link.textContent = achado[0];
      link.addEventListener('click', () => { modal.close(); botao.click(); });
      pedacos.append(link);
      ultimo = achado.index + achado[0].length;
    }
    pedacos.append(texto.slice(ultimo));
    return pedacos;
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
        li.append(comLinksDeTarefas([mensagem.texto, mensagem.autor ? `por ${mensagem.autor}` : null, mensagem.quando]
          .filter(Boolean).join(' · '), /tarefa (\d{4,})/g));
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
        li.append(meta);
        if (mensagem.texto) {
          const corpo = document.createElement('span');
          corpo.className = 'texto';
          const mencoes = (pedaco) => comLinksDeTarefas(pedaco, /(?<![\w&#])#(\d{1,9})\b/g);
          if (mensagem.html != null) {
            // Markdown/HTML: o servidor já higienizou; aqui só os textos soltos ganham links e menções.
            corpo.classList.add('formatado');
            corpo.innerHTML = mensagem.html;
            const andarilho = document.createTreeWalker(corpo, NodeFilter.SHOW_TEXT, {
              acceptNode: (no) => (no.parentElement.closest('a, code, pre') ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT),
            });
            const soltos = [];
            while (andarilho.nextNode()) soltos.push(andarilho.currentNode);
            for (const no of soltos) no.replaceWith(comLinks(no.data, mencoes));
          } else {
            corpo.append(comLinks(mensagem.texto, mencoes));
          }
          li.append(corpo);
        }
        if (mensagem.anexos?.length) li.append(listaDeAnexos(mensagem.anexos));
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

  // Sem permissão de editar tarefas, as Informações de uma tarefa existente ficam só para leitura
  // (o servidor recusa de qualquer jeito). Os campos que já nascem desabilitados continuam assim.
  const podeEditar = modal.dataset.podeEditar !== '0';
  const sempreDesabilitados = new Set(form.querySelectorAll(':disabled'));
  function somenteLeitura(sim) {
    for (const campo of form.querySelectorAll('.campos input, .campos select, .campos textarea')) {
      if (!sempreDesabilitados.has(campo)) campo.disabled = sim;
    }
    form.querySelector('[data-salvar]').hidden = sim;
  }

  // Sem permissão de escrever na conversa, ela só é lida.
  envio.hidden = modal.dataset.podeComentar === '0';

  // Projeto e quadro andam juntos; a coluna era do quadro anterior, então o servidor escolhe outra pelo status.
  const { projeto_id: projeto, quadro_id: quadro, coluna_id: coluna } = form.elements;
  quadro.addEventListener('change', () => {
    projeto.value = quadro.selectedOptions[0].parentElement.dataset.projeto ?? '';
    coluna.value = '';
  });
  projeto.addEventListener('change', () => {
    quadro.value = quadro.querySelector(`optgroup[data-projeto="${projeto.value}"] option`)?.value ?? '';
    coluna.value = '';
  });

  // Salvar recarrega a página e reabre a tarefa: a mensagem ainda não enviada atravessa por aqui.
  form.addEventListener('submit', () => {
    if (tarefaId) sessionStorage.setItem('gsti-tarefa-salva', JSON.stringify({ id: tarefaId, texto: texto.value }));
  });

  modal.addEventListener('modal:aberto', (evento) => {
    const { id, registro, comErros } = evento.detail;
    const salva = JSON.parse(sessionStorage.getItem('gsti-tarefa-salva'));
    sessionStorage.removeItem('gsti-tarefa-salva');
    tarefaId = id ? Number(id) : null;
    somenteLeitura(!!tarefaId && !podeEditar);
    modal.classList.toggle('com-chat', !!tarefaId);
    chat.hidden = !tarefaId;
    abas.hidden = !tarefaId;
    exportar.hidden = !tarefaId;
    if (tarefaId) exportar.href = `${urlMensagens(tarefaId)}/exportar`;
    if (excluir) {
      excluir.hidden = !tarefaId || !registro.pode_excluir;
      if (tarefaId) formExcluir.action = `/tarefas/${tarefaId}`;
    }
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
      form.elements.sprint_id.selectedOptions[0]?.value ? `sprint ${form.elements.sprint_id.selectedOptions[0].textContent}` : null,
      form.elements.triagem.value ? `triagem ${form.elements.triagem.value}` : null,
      form.elements.projeto_id.selectedOptions[0]?.value ? `projeto ${form.elements.projeto_id.selectedOptions[0].textContent}` : null,
      registro.prazo ? `prazo ${registro.prazo}` : null,
      registro.atrasada ? 'ATRASADA' : null,
    ].filter(Boolean).join(' · ');

    // Diretrizes: as sem projeto e as do projeto da tarefa; "nova" = criada depois da abertura.
    const diretrizes = chat.querySelector('[data-diretrizes]');
    if (diretrizes) {
      const projeto = String(registro.projeto_id ?? '');
      const abertura = (registro.abertura ?? '').split('/').reverse().join('-'); // dd/mm/aaaa → aaaa-mm-dd
      let total = 0;
      let novas = 0;
      for (const item of diretrizes.querySelectorAll('li[data-criada]')) {
        const projetos = item.dataset.projetos ? item.dataset.projetos.split('|') : [];
        item.hidden = projetos.length > 0 && !projetos.includes(projeto);
        const nova = !item.hidden && !!abertura && item.dataset.criada > abertura;
        item.querySelector('[data-nova]').hidden = !nova;
        total += !item.hidden;
        novas += nova;
      }
      diretrizes.hidden = !total;
      diretrizes.open = false;
      diretrizes.querySelector('[data-diretrizes-total]').textContent = total;
      const aviso = diretrizes.querySelector('[data-diretrizes-novas]');
      aviso.hidden = !novas;
      aviso.textContent = novas === 1 ? '1 nova' : `${novas} novas`;
    }

    mensagens = [];
    texto.value = '';
    fecharSugestoes();
    anexosDoChat.limpar();
    desenhar('Carregando…');
    carregar(tarefaId);

    // Abre na conversa; depois de salvar os dados (ou de o servidor recusá-los), continua neles.
    const continua = salva?.id === tarefaId;
    trocarAba(comErros || continua ? 'dados' : 'conversa');
    // Depois do retrato do app.js, para fechar ainda perguntar pela mensagem não enviada.
    if (continua) queueMicrotask(() => { texto.value = salva.texto; });
  });

  // Autocompletar do @apelido (o começo do e-mail, que é o que marca): a lista abre enquanto se digita
  // depois de um @, filtrando pelo apelido ou pelo nome. Mesmo início de marcação que o servidor reconhece.
  const apelidos = JSON.parse(texto.dataset.apelidos || '[]');
  const sugestoes = document.getElementById('apelidos');
  let escolhida = 0;
  const marcacaoAntes = (trecho) => trecho.match(/(?<![\p{L}\p{N}._@-])@([\p{L}\p{N}._-]*)$/u);

  function fecharSugestoes() {
    sugestoes.hidden = true;
    texto.removeAttribute('aria-activedescendant');
  }

  function destacar(indice) {
    const itens = [...sugestoes.children];
    escolhida = (indice + itens.length) % itens.length;
    itens.forEach((item, i) => item.setAttribute('aria-selected', i === escolhida));
    texto.setAttribute('aria-activedescendant', itens[escolhida].id);
    itens[escolhida].scrollIntoView({ block: 'nearest' });
  }

  function sugerir() {
    const achado = texto.selectionStart === texto.selectionEnd && marcacaoAntes(texto.value.slice(0, texto.selectionStart));
    const busca = achado ? achado[1].toLocaleLowerCase() : null;
    const opcoes = busca === null ? [] : apelidos
      .filter((p) => p.apelido.toLocaleLowerCase().startsWith(busca) || p.nome.toLocaleLowerCase().includes(busca))
      .slice(0, 8);
    if (!opcoes.length) { fecharSugestoes(); return; }
    sugestoes.replaceChildren(...opcoes.map((pessoa, i) => {
      const item = document.createElement('li');
      item.id = `apelido-${i}`;
      item.setAttribute('role', 'option');
      item.dataset.apelido = pessoa.apelido;
      const apelido = document.createElement('strong');
      apelido.textContent = `@${pessoa.apelido}`;
      item.append(apelido, ` ${pessoa.nome}`);
      return item;
    }));
    sugestoes.hidden = false;
    destacar(0);
  }

  function completar(item) {
    const depois = texto.value.slice(texto.selectionStart);
    const antes = texto.value.slice(0, texto.selectionStart).replace(/@[\p{L}\p{N}._-]*$/u, `@${item.dataset.apelido}`)
      + (/^\s/.test(depois) ? '' : ' ');
    texto.value = antes + depois;
    texto.setSelectionRange(antes.length, antes.length);
    fecharSugestoes();
    texto.focus();
  }

  texto.addEventListener('input', sugerir);
  texto.addEventListener('blur', fecharSugestoes);
  // mousedown (e não click): o campo não perde o foco antes de a escolha entrar.
  sugestoes.addEventListener('mousedown', (evento) => {
    evento.preventDefault();
    const item = evento.target.closest('li');
    if (item) completar(item);
  });

  texto.addEventListener('keydown', (evento) => {
    if (!sugestoes.hidden && !evento.isComposing) {
      if (evento.key === 'ArrowDown' || evento.key === 'ArrowUp') {
        evento.preventDefault();
        destacar(escolhida + (evento.key === 'ArrowDown' ? 1 : -1));
        return;
      }
      if ((evento.key === 'Enter' || evento.key === 'Tab') && !evento.shiftKey) {
        evento.preventDefault();
        completar(sugestoes.children[escolhida]);
        return;
      }
      if (evento.key === 'Escape') {
        evento.preventDefault(); // fecha só a lista, não o modal
        fecharSugestoes();
        return;
      }
    }
    if (evento.key === 'Enter' && !evento.shiftKey && !evento.isComposing) {
      evento.preventDefault();
      envio.requestSubmit();
    }
  });

  envio.addEventListener('submit', async (evento) => {
    evento.preventDefault();
    const id = tarefaId;
    const conteudo = texto.value.trim();
    if (!id || (!conteudo && !anexosDoChat.arquivos().length)) { texto.value = ''; return; }

    const corpo = new FormData();
    if (conteudo) corpo.append('texto', conteudo);
    for (const arquivo of anexosDoChat.arquivos()) corpo.append('anexos[]', arquivo);

    botaoEnviar.disabled = true;
    mostrarErro(null);
    try {
      const resposta = await fetch(urlMensagens(id), {
        method: 'POST',
        headers: { Accept: 'application/json', 'X-CSRF-TOKEN': token },
        body: corpo,
      });
      const dados = await resposta.json().catch(() => ({}));
      if (!resposta.ok) {
        if (resposta.status === 413) throw new Error('Os arquivos juntos são grandes demais para um envio só. Mande em mensagens separadas.');
        const primeiro = dados.errors ? Object.values(dados.errors)[0][0] : null;
        throw new Error(primeiro || 'Não foi possível enviar a mensagem.');
      }
      if (id === tarefaId) {
        mensagens.push(dados);
        texto.value = '';
        anexosDoChat.limpar();
        desenhar();
        // A mensagem mencionou "#0012" e relacionou tarefas: o campo da aba Informações é avisado.
        if (dados.relacionadas?.length) {
          modal.dispatchEvent(new CustomEvent('tarefa:relacionadas', { detail: { relacionadas: dados.relacionadas } }));
        }
        // A conversa ganhou linhas automáticas (relação, falha no envio por e-mail): recarrega.
        if (dados.recarregar) carregar(id);
      }
    } catch (falha) {
      mostrarErro(falha.message);
    } finally {
      botaoEnviar.disabled = false;
      texto.focus();
    }
  });
})();
