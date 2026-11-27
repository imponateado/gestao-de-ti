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
  const campoArquivos = envio.querySelector('[data-anexos-arquivos]');
  const listaPendentes = envio.querySelector('[data-anexos-pendentes]');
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

  // Arquivos escolhidos e ainda não enviados.
  let pendentes = [];

  function desenharPendentes() {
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

  const tamanhoLegivel = (bytes) => bytes >= 1024 * 1024
    ? `${(bytes / 1024 / 1024).toFixed(1).replace('.', ',')} MB`
    : `${Math.max(1, Math.round(bytes / 1024))} KB`;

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
    for (const campo of form.querySelectorAll('.campos input, .campos select')) {
      if (!sempreDesabilitados.has(campo)) campo.disabled = sim;
    }
    form.querySelector('[data-salvar]').hidden = sim;
  }

  // Sem permissão de escrever na conversa, ela só é lida.
  envio.hidden = modal.dataset.podeComentar === '0';

  modal.addEventListener('modal:aberto', (evento) => {
    const { id, registro, comErros } = evento.detail;
    tarefaId = id ? Number(id) : null;
    somenteLeitura(!!tarefaId && !podeEditar);
    modal.classList.toggle('com-chat', !!tarefaId);
    chat.hidden = !tarefaId;
    abas.hidden = !tarefaId;
    exportar.hidden = !tarefaId;
    if (tarefaId) exportar.href = `${urlMensagens(tarefaId)}/exportar`;
    if (excluir) {
      excluir.hidden = !tarefaId;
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
      form.elements.triagem_id.selectedOptions[0]?.value ? `triagem ${form.elements.triagem_id.selectedOptions[0].textContent}` : null,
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
    pendentes = [];
    desenharPendentes();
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

  // Barra de formatação (só em Markdown e HTML): aparece enquanto há um trecho selecionado no campo
  // e troca a seleção pela mesma com a marcação do formato da pessoa.
  const ferramentas = envio.querySelector('[data-ferramentas]');
  if (ferramentas) {
    const envolver = (antes, depois) => (trecho) => antes + trecho + depois;
    const porLinha = (prefixo) => (trecho) => trecho.split('\n').map((linha) => prefixo + linha).join('\n');
    const marcas = {
      markdown: {
        negrito: envolver('**', '**'), italico: envolver('_', '_'), riscado: envolver('~~', '~~'), codigo: envolver('`', '`'),
        link: envolver('[', '](https://)'), lista: porLinha('- '), citacao: porLinha('> '),
      },
      html: {
        negrito: envolver('<strong>', '</strong>'), italico: envolver('<em>', '</em>'), riscado: envolver('<s>', '</s>'),
        codigo: envolver('<code>', '</code>'), link: envolver('<a href="https://">', '</a>'),
        lista: (trecho) => `<ul>\n${trecho.split('\n').map((linha) => `<li>${linha}</li>`).join('\n')}\n</ul>`,
        citacao: envolver('<blockquote>', '</blockquote>'),
      },
    }[ferramentas.dataset.ferramentas];

    const mostrarFerramentas = () => { ferramentas.hidden = texto.selectionStart === texto.selectionEnd; };
    for (const nome of ['select', 'keyup', 'mouseup', 'input']) texto.addEventListener(nome, mostrarFerramentas);
    // Enviar e abrir outra tarefa limpam o campo por script, sem evento "input".
    for (const [alvo, nome] of [[envio, 'submit'], [modal, 'modal:aberto']]) alvo.addEventListener(nome, () => { ferramentas.hidden = true; });

    // mousedown sem efeito: o clique no botão não tira o foco (nem a seleção) do campo.
    ferramentas.addEventListener('mousedown', (evento) => evento.preventDefault());
    ferramentas.addEventListener('click', (evento) => {
      const marca = marcas[evento.target.closest('[data-ferramenta]')?.dataset.ferramenta];
      if (!marca) return;
      const { selectionStart: inicio, selectionEnd: fim } = texto;
      const novo = marca(texto.value.slice(inicio, fim));
      texto.focus();
      // execCommand entra no desfazer (Ctrl+Z) do campo; setRangeText é a saída onde ele não existe.
      if (!document.execCommand('insertText', false, novo)) texto.setRangeText(novo, inicio, fim, 'end');
      mostrarFerramentas();
    });
  }

  envio.querySelector('[data-anexar]').addEventListener('click', () => campoArquivos.click());
  campoArquivos.addEventListener('change', () => {
    juntarPendentes([...campoArquivos.files]);
    campoArquivos.value = ''; // para poder escolher o mesmo arquivo de novo
  });
  // Colar uma imagem (um print, por exemplo) no campo de texto também anexa.
  texto.addEventListener('paste', (evento) => {
    const colados = [...(evento.clipboardData?.files ?? [])];
    if (colados.length) { evento.preventDefault(); juntarPendentes(colados); }
  });

  envio.addEventListener('submit', async (evento) => {
    evento.preventDefault();
    const id = tarefaId;
    const conteudo = texto.value.trim();
    if (!id || (!conteudo && !pendentes.length)) { texto.value = ''; return; }

    const corpo = new FormData();
    if (conteudo) corpo.append('texto', conteudo);
    for (const arquivo of pendentes) corpo.append('anexos[]', arquivo);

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
        pendentes = [];
        desenharPendentes();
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
