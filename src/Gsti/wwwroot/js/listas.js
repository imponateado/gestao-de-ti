// Ordenação e filtros das listas. Tudo acontece no navegador, sobre as linhas que já vieram na página.
// A escolha fica guardada enquanto a aba do navegador estiver aberta, para não se perder ao salvar algo.
(() => {
  const tabelas = [...document.querySelectorAll('main table')].filter((tabela) => tabela.tHead && tabela.tBodies[0]);

  const chave = `listas:${location.pathname}`;
  let estado = { projeto: '', valor: '', ordens: {} };
  try { estado = { ...estado, ...JSON.parse(sessionStorage.getItem(chave) || '{}') }; } catch { /* sem armazenamento: segue sem lembrar */ }
  const guardar = () => { try { sessionStorage.setItem(chave, JSON.stringify(estado)); } catch { /* idem */ } };
  // Trocar de aba do filtro anima a tela (o destaque desliza até a aba nova; ver app.css), onde o navegador permite.
  const movimento = matchMedia('(prefers-reduced-motion: no-preference)');
  const animado = (mudar) => (document.startViewTransition && movimento.matches ? document.startViewTransition(mudar) : mudar());

  // Linhas de dados: as de aviso ("Nenhuma tarefa") ficam de fora.
  const linhasDe = (tabela) => [...tabela.tBodies[0].rows].filter((linha) => !linha.querySelector('td.vazio'));

  // ---------- Ordenação: clicar no nome da coluna ----------
  const VAZIOS = ['', '—', 'nenhum', 'nenhuma', 'nunca'];
  const comparador = new Intl.Collator('pt-BR', { numeric: true, sensitivity: 'base' });
  const simples = (texto) => texto.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();

  // Valor usado para comparar: data-ordem da célula, se houver; senão o texto (datas viram ano-mês-dia).
  const valorDaCelula = (linha, coluna) => {
    const celula = linha.cells[coluna];
    if (!celula) return '';
    if (celula.dataset.ordem !== undefined) return celula.dataset.ordem;
    const texto = celula.textContent.trim().replace(/\s+/g, ' ');
    const data = texto.match(/^(\d{2})\/(\d{2})\/(\d{4})(?: (\d{2}:\d{2}))?$/);
    return data ? `${data[3]}-${data[2]}-${data[1]} ${data[4] ?? ''}` : texto;
  };

  tabelas.forEach((tabela, numero) => {
    const original = linhasDe(tabela); // ordem em que o servidor mandou
    const cabecalhos = [...tabela.tHead.rows[0].cells];

    // No telefone a tabela vira uma pilha de cartões (ver app.css): cada célula mostra o nome
    // da própria coluna, e como não há cabeçalho para clicar, a ordenação vai para uma seleção.
    for (const linha of original) {
      [...linha.cells].forEach((celula, coluna) => { celula.dataset.rotulo = cabecalhos[coluna]?.textContent.trim() ?? ''; });
    }
    let seletor = null;

    const ordenar = () => {
      const ordem = estado.ordens[numero];
      const corpo = tabela.tBodies[0];
      let linhas = [...original];
      if (ordem) {
        const sentido = ordem.direcao === 'desc' ? -1 : 1;
        linhas.sort((a, b) => {
          const va = valorDaCelula(a, ordem.coluna);
          const vb = valorDaCelula(b, ordem.coluna);
          const vazioA = VAZIOS.includes(va.toLowerCase());
          const vazioB = VAZIOS.includes(vb.toLowerCase());
          if (vazioA !== vazioB) return vazioA ? 1 : -1; // sem valor vai sempre para o fim
          return sentido * comparador.compare(va, vb);
        });
      }
      corpo.prepend(...linhas);
      if (seletor) seletor.value = ordem ? `${ordem.coluna}:${ordem.direcao}` : '';
      cabecalhos.forEach((th, coluna) => {
        if (!th.dataset.ordenavel) return;
        const ativa = ordem && ordem.coluna === coluna;
        th.setAttribute('aria-sort', ativa ? (ordem.direcao === 'desc' ? 'descending' : 'ascending') : 'none');
      });
    };

    cabecalhos.forEach((th, coluna) => {
      if (['Ações', ''].includes(th.textContent.trim()) || !original.length) return; // sem nome: a coluna das caixas de seleção
      th.dataset.ordenavel = '1';
      th.tabIndex = 0;
      th.title = 'Clique para ordenar por esta coluna';
      const alternar = () => {
        const atual = estado.ordens[numero];
        // crescente → decrescente → de volta à ordem original
        if (!atual || atual.coluna !== coluna) estado.ordens[numero] = { coluna, direcao: 'asc' };
        else if (atual.direcao === 'asc') estado.ordens[numero] = { coluna, direcao: 'desc' };
        else delete estado.ordens[numero];
        guardar();
        ordenar();
      };
      th.addEventListener('click', alternar);
      th.addEventListener('keydown', (evento) => {
        if (evento.key === 'Enter' || evento.key === ' ') { evento.preventDefault(); alternar(); }
      });
    });

    if (original.length > 1) {
      const rotulo = document.createElement('label');
      rotulo.className = 'ordenar-movel';
      seletor = document.createElement('select');
      seletor.add(new Option('ordem padrão', ''));
      cabecalhos.forEach((th, coluna) => {
        if (!th.dataset.ordenavel) return;
        const nome = th.textContent.trim();
        seletor.add(new Option(`${nome} ↑`, `${coluna}:asc`));
        seletor.add(new Option(`${nome} ↓`, `${coluna}:desc`));
      });
      seletor.addEventListener('change', () => {
        const [coluna, direcao] = seletor.value.split(':');
        if (seletor.value) estado.ordens[numero] = { coluna: Number(coluna), direcao };
        else delete estado.ordens[numero];
        guardar();
        ordenar();
      });
      rotulo.append('Ordenar por ', seletor);
      (tabela.closest('.rolagem') ?? tabela).before(rotulo);
    }

    if (estado.ordens[numero] && !cabecalhos[estado.ordens[numero].coluna]?.dataset.ordenavel) delete estado.ordens[numero];
    ordenar();
  });

  // ---------- Filtros: escolhe-se a coluna (seleção) e um dos valores dela (abas) ----------
  // Cada coluna guarda a sua escolha: trocar de coluna na seleção não desfaz o filtro das outras,
  // e uma linha só aparece se passar em todos (mais a busca). Os filtros ativos viram etiquetas.
  // Cada barra [data-filtros] vale para a primeira tabela que vem depois dela na página.
  estado.filtros ??= {};
  const textoDe = (celula) => celula.textContent.trim().replace(/\s+/g, ' ');
  // Valores de uma célula para o filtro: data-valores ("A|B") quando ela junta mais de um; senão o texto.
  const valoresDe = (celula) => {
    if (!celula) return [];
    if (celula.dataset.valores !== undefined) return celula.dataset.valores.split('|').filter(Boolean);
    return [textoDe(celula)];
  };

  // ---------- Filtro das visões do Kanban: as tarefas vêm em data-filtros-tarefas ----------
  // Cada item de tarefa em qualquer visão traz [data-tarefa-id]; o filtro só esconde esses itens e acerta
  // contadores, grupos da Lista, rodapés/aviso das Tabelas, "sem prazo" do Calendário e a Atividade.
  function filtroDeTarefas(barra, numero, dados) {
    const tarefas = dados.tarefas ?? {};
    const colunas = (dados.colunas ?? []).map((coluna) => ({ nome: coluna.nome, abas: coluna.abas ?? [] }));
    if (!Object.keys(tarefas).length || !colunas.length) return;

    const selecao = barra.querySelector('[data-filtro-coluna]');
    const abas = barra.querySelector('.filtro-abas');
    const ativos = barra.querySelector('[data-filtros-ativos]');
    for (const { nome } of colunas) selecao.add(new Option(nome, nome));

    const guardado = estado.filtros[numero] ?? {};
    const filtro = { coluna: guardado.coluna, valores: { ...(guardado.valores ?? {}) }, busca: guardado.busca ?? '' };
    if (guardado.valor != null && guardado.coluna) filtro.valores[guardado.coluna] ??= guardado.valor;
    if (!colunas.some((c) => c.nome === filtro.coluna)) {
      filtro.coluna = colunas.find((c) => c.nome === barra.dataset.colunaPadrao)?.nome ?? colunas[0].nome;
    }

    const colunaAtual = () => colunas.find((c) => c.nome === filtro.coluna);
    const valorDe = (nome) => filtro.valores[nome] ?? null;
    const valoresDeTarefa = (tarefa, nome) => String(tarefa?.valores?.[nome] ?? '').split('|').filter(Boolean);
    // As datas só entram na busca quando se digita uma ("05/01"): senão "7" acharia tudo de 2027.
    const ehData = (valor) => /^\d{2}\/\d{2}\/\d{4}$/.test(valor);
    const textoDaTarefa = (tarefa, comDatas) => simples([tarefa.busca ?? '',
      ...Object.values(tarefa.valores ?? {}).filter((valor) => comDatas || !ehData(valor))].join(' '));
    const busca = barra.querySelector('[data-filtro-busca]');
    const passaNaBusca = (id) => simples(filtro.busca).split(/\s+/).filter(Boolean)
      .every((palavra) => (/^#\d+$/.test(palavra) ? Number(palavra.slice(1)) === Number(id)
        : textoDaTarefa(tarefas[id], palavra.includes('/')).includes(palavra)));
    const passa = (id) => !!tarefas[id] && filtradas().every(({ nome }) => valoresDeTarefa(tarefas[id], nome).includes(valorDe(nome)))
      && passaNaBusca(id);

    const valoresDaColuna = (coluna) => {
      const fixos = coluna.abas;
      const achados = new Set(Object.values(tarefas).flatMap((tarefa) => valoresDeTarefa(tarefa, coluna.nome)));
      // O valor escolhido continua valendo mesmo sem tarefa com ele nesta visão: trocar de visão não perde o filtro.
      if (valorDe(coluna.nome) !== null) achados.add(valorDe(coluna.nome));
      const resto = [...achados].filter((v) => !fixos.includes(v)).sort((a, b) => {
        const vazioA = VAZIOS.includes(a.toLowerCase());
        const vazioB = VAZIOS.includes(b.toLowerCase());
        if (vazioA !== vazioB) return vazioA ? 1 : -1;
        const data = (v) => v.replace(/^(\d{2})\/(\d{2})\/(\d{4})/, '$3-$2-$1');
        return comparador.compare(data(a), data(b));
      });
      return [...fixos, ...resto];
    };
    const filtradas = () => colunas.filter(({ nome }) => valorDe(nome) !== null);

    const ajustarEstrutura = (emUso) => {
      // Contadores das colunas do Quadro e dos quadrantes da matriz.
      for (const zona of document.querySelectorAll('[data-soltar][id]')) {
        const visiveis = [...zona.querySelectorAll('[data-itens] > [data-tarefa-id]')].filter((item) => !item.hidden).length;
        for (const contador of document.querySelectorAll(`[data-contador][data-de="${CSS.escape(zona.id)}"]`)) {
          contador.dataset.contador = visiveis;
          contador.textContent = visiveis;
        }
      }
      // Lista: grupo sem linha visível some; os totais de grupo e de seção acompanham.
      for (const grupo of document.querySelectorAll('.lista-grupo')) {
        const visiveis = [...grupo.querySelectorAll('.lista-linha')].filter((linha) => !linha.hidden).length;
        grupo.hidden = visiveis === 0;
        const total = grupo.querySelector(':scope > summary .lista-total');
        if (total) total.textContent = `${visiveis} ${visiveis === 1 ? 'tarefa' : 'tarefas'}`;
      }
      // Com filtro ou busca, o quadro sem nenhum resultado some. data-tarefas: todas as do quadro, porque o
      // Calendário só desenha as do mês.
      const filtrando = emUso.length > 0 || filtro.busca.trim() !== '';
      const secoes = [...document.querySelectorAll('.lista-projeto, .quadro-secao')];
      for (const secao of secoes) {
        const ids = new Set(secao.dataset.tarefas !== undefined ? secao.dataset.tarefas.split(',').filter(passa)
          : [...secao.querySelectorAll('[data-tarefa-id]')].filter((item) => !item.hidden).map((item) => item.dataset.tarefaId));
        const total = secao.querySelector(':scope > header .lista-total');
        if (total) total.textContent = `${ids.size} ${ids.size === 1 ? 'tarefa' : 'tarefas'}`;
        secao.hidden = filtrando && ids.size === 0;
      }
      let semNada = document.querySelector('[data-sem-secoes]');
      if (!semNada) {
        semNada = document.createElement('p');
        semNada.className = 'quadro-vazio';
        semNada.dataset.semSecoes = '';
        semNada.textContent = 'Nenhuma tarefa com estes filtros.';
        barra.after(semNada);
      }
      semNada.hidden = !secoes.length || secoes.some((secao) => !secao.hidden);
      // Tabela: aviso de vazio e rodapé por tabela.
      for (const tabela of document.querySelectorAll('main table')) {
        const corpo = tabela.tBodies[0];
        if (!corpo) continue;
        const linhas = [...corpo.rows].filter((linha) => linha.dataset.tarefaId);
        if (!linhas.length) continue;
        const visiveis = linhas.filter((linha) => !linha.hidden).length;
        let aviso = corpo.querySelector('tr[data-sem-resultado]');
        if (!aviso) {
          aviso = corpo.insertRow();
          aviso.dataset.semResultado = '1';
          const celula = aviso.insertCell();
          celula.className = 'vazio';
          celula.colSpan = tabela.tHead.rows[0].cells.length;
          celula.textContent = 'Nada encontrado com esse filtro';
        }
        aviso.hidden = visiveis > 0;
        const rodape = tabela.closest('.rolagem')?.nextElementSibling;
        if (rodape?.classList.contains('rodape')) {
          rodape.dataset.total ??= rodape.textContent.trim().replace(/\s+/g, ' ');
          rodape.textContent = emUso.length || filtro.busca.trim() !== '' ? `${rodape.dataset.total} · mostrando ${visiveis}` : rodape.dataset.total;
        }
      }
      // Calendário: "Sem prazo:" some se tudo dele foi filtrado.
      for (const bloco of document.querySelectorAll('.visao-sem-prazo')) {
        bloco.hidden = !bloco.querySelector('[data-tarefa-id]:not([hidden])');
      }
      // Atividade: aviso quando o filtro esconde todos os eventos.
      const atividade = document.querySelector('.visao-atividade');
      if (atividade) {
        const visiveis = [...atividade.children].some((item) => !item.hidden);
        let aviso = atividade.nextElementSibling?.matches?.('[data-vazio-filtro]') ? atividade.nextElementSibling : null;
        if (!aviso) {
          aviso = document.createElement('p');
          aviso.className = 'quadro-vazio';
          aviso.dataset.vazioFiltro = '';
          aviso.textContent = 'Nenhuma atividade com estes filtros.';
          atividade.after(aviso);
        }
        aviso.hidden = visiveis;
      }
    };

    const aplicar = () => {
      const emUso = filtradas();
      for (const item of document.querySelectorAll('[data-tarefa-id]')) {
        item.hidden = !passa(item.dataset.tarefaId);
      }
      for (const aba of abas.children) {
        aba.setAttribute('aria-pressed', String((aba.dataset.valor ?? null) === valorDe(filtro.coluna)));
      }
      for (const opcao of selecao.options) {
        opcao.textContent = valorDe(opcao.value) === null ? opcao.value : `${opcao.value} •`;
      }
      desenharAtivos(emUso);
      ajustarEstrutura(emUso);
      estado.filtros[numero] = filtro;
      guardar();
    };

    const escolher = (nome, valor) => {
      if (valor === null) delete filtro.valores[nome];
      else filtro.valores[nome] = valor;
    };

    const desenharAtivos = (emUso) => {
      ativos.replaceChildren();
      for (const { nome } of emUso) {
        const etiqueta = document.createElement('button');
        etiqueta.type = 'button';
        etiqueta.className = 'filtro-ativo';
        etiqueta.title = `Tirar o filtro de ${nome}`;
        etiqueta.append(`${nome}: ${valorDe(nome)} `);
        const x = document.createElement('span');
        x.setAttribute('aria-hidden', 'true');
        x.textContent = '×';
        etiqueta.append(x);
        etiqueta.addEventListener('click', () => { escolher(nome, null); aplicar(); });
        ativos.append(etiqueta);
      }
      if (emUso.length > 1) {
        const limpar = document.createElement('button');
        limpar.type = 'button';
        limpar.className = 'filtro-limpar';
        limpar.textContent = 'Limpar filtros';
        limpar.addEventListener('click', () => { filtro.valores = {}; aplicar(); });
        ativos.append(limpar);
      }
      ativos.hidden = emUso.length === 0;
    };

    for (const nome of Object.keys(filtro.valores)) {
      if (!colunas.some((c) => c.nome === nome)) delete filtro.valores[nome];
    }

    const montarAbas = () => {
      abas.replaceChildren();
      const criar = (rotulo, valor) => {
        const aba = document.createElement('button');
        aba.type = 'button';
        aba.textContent = rotulo;
        if (valor !== null) aba.dataset.valor = valor;
        aba.addEventListener('click', () => animado(() => { escolher(filtro.coluna, valor); aplicar(); }));
        abas.append(aba);
      };
      criar('Todos', null);
      valoresDaColuna(colunaAtual()).forEach((valor) => criar(valor, valor));
      aplicar();
    };

    selecao.value = filtro.coluna;
    selecao.addEventListener('change', () => { filtro.coluna = selecao.value; montarAbas(); });
    busca.value = filtro.busca;
    busca.addEventListener('input', () => { filtro.busca = busca.value; aplicar(); });
    barra.hidden = false;
    montarAbas();
    // Arrastar um card muda o status, a triagem ou o quadro: o filtro passa a valer pelos valores novos.
    document.addEventListener('tarefa:movida', ({ detail }) => {
      if (!tarefas[detail.id]) return;
      tarefas[detail.id].valores = detail.valores;
      montarAbas();
    });
  }

  const barras = [...document.querySelectorAll('[data-filtros]')];
  const dadosDasTarefas = document.querySelector('[data-filtros-tarefas]')?.dataset.filtrosTarefas;
  barras.forEach((barra, numero) => {
    if (dadosDasTarefas) {
      filtroDeTarefas(barra, numero, JSON.parse(dadosDasTarefas));
      return;
    }
    // Uma barra vale para as tabelas que vêm depois dela até a próxima barra (o Kanban empilha uma tabela por quadro).
    const proximaBarra = barras[numero + 1] ?? null;
    const tabelasDaBarra = tabelas.filter((t) => (barra.compareDocumentPosition(t) & Node.DOCUMENT_POSITION_FOLLOWING)
      && (!proximaBarra || (t.compareDocumentPosition(proximaBarra) & Node.DOCUMENT_POSITION_FOLLOWING)));
    const tabela = tabelasDaBarra[0];
    if (!tabela) return;
    const linhasPorTabela = new Map(tabelasDaBarra.map((t) => [t, linhasDe(t)]));
    const linhas = [...linhasPorTabela.values()].flat();
    const cabecalhos = [...tabela.tHead.rows[0].cells];
    // Colunas que servem de filtro: ficam de fora "#", "Ações" e as marcadas com data-sem-filtro
    // (título, nome, e-mail: cada linha tem o seu, não agrupam nada).
    const colunas = cabecalhos
      .map((th, indice) => ({ th, indice, nome: th.textContent.trim() }))
      .filter(({ th, nome }) => nome !== '#' && nome !== 'Ações' && th.dataset.semFiltro === undefined);
    if (!linhas.length || !colunas.length) return;

    const selecao = barra.querySelector('[data-filtro-coluna]');
    const abas = barra.querySelector('.filtro-abas');
    const ativos = barra.querySelector('[data-filtros-ativos]');
    for (const { nome } of colunas) selecao.add(new Option(nome, nome));

    // filtro = { coluna: a que está na seleção, valores: { "Status": "A fazer", ... }, busca }.
    // Coluna guardada que não existe mais volta ao padrão da tela.
    const guardado = estado.filtros[numero] ?? {};
    const filtro = { coluna: guardado.coluna, valores: { ...(guardado.valores ?? {}) }, busca: guardado.busca ?? '' };
    // Formato antigo (um filtro só: coluna + valor)
    if (guardado.valor != null && guardado.coluna) filtro.valores[guardado.coluna] ??= guardado.valor;
    if (!colunas.some((c) => c.nome === filtro.coluna)) {
      filtro.coluna = colunas.find((c) => c.nome === barra.dataset.colunaPadrao)?.nome ?? colunas[0].nome;
    }

    const colunaAtual = () => colunas.find((c) => c.nome === filtro.coluna);
    const valorDe = (nome) => filtro.valores[nome] ?? null; // null = "Todos"

    // Busca: procura o que foi digitado em todas as colunas da linha (menos "Ações"), sem
    // diferenciar maiúsculas nem acentos. Cada palavra digitada precisa aparecer em algum lugar.
    const indiceAcoes = cabecalhos.findIndex((th) => th.textContent.trim() === 'Ações');
    const textoDaLinha = new Map(linhas.map((linha) => [linha, simples(
      [...linha.cells].filter((_, i) => i !== indiceAcoes)
        .map((celula) => `${textoDe(celula)} ${celula.dataset.valores ?? ''}`).join(' '),
    )]));
    const busca = barra.querySelector('[data-filtro-busca]');
    const passaNaBusca = (linha) => simples(filtro.busca).split(/\s+/).filter(Boolean)
      .every((palavra) => textoDaLinha.get(linha).includes(palavra));

    // Valores da coluna escolhida, na ordem pedida pelo cabeçalho (data-abas) e depois em ordem alfabética.
    const valoresDaColuna = ({ th, indice }) => {
      const fixos = (th.dataset.abas ?? '').split('|').filter(Boolean);
      const achados = new Set(linhas.flatMap((linha) => valoresDe(linha.cells[indice])));
      const resto = [...achados].filter((v) => !fixos.includes(v)).sort((a, b) => {
        const vazioA = VAZIOS.includes(a.toLowerCase());
        const vazioB = VAZIOS.includes(b.toLowerCase());
        if (vazioA !== vazioB) return vazioA ? 1 : -1;
        const data = (v) => v.replace(/^(\d{2})\/(\d{2})\/(\d{4})/, '$3-$2-$1');
        return comparador.compare(data(a), data(b));
      });
      return [...fixos, ...resto];
    };

    // Colunas com um valor escolhido, na ordem em que aparecem na tabela.
    const filtradas = () => colunas.filter(({ nome }) => valorDe(nome) !== null);

    const aplicar = () => {
      const emUso = filtradas();
      for (const linha of linhas) {
        linha.hidden = !(emUso.every(({ nome, indice }) => valoresDe(linha.cells[indice]).includes(valorDe(nome))) && passaNaBusca(linha));
      }
      for (const aba of abas.children) {
        aba.setAttribute('aria-pressed', String((aba.dataset.valor ?? null) === valorDe(filtro.coluna)));
      }
      // Na seleção, a coluna que tem filtro ganha uma marca ("Status •"); o valor está nas etiquetas.
      for (const opcao of selecao.options) {
        opcao.textContent = valorDe(opcao.value) === null ? opcao.value : `${opcao.value} •`;
      }
      desenharAtivos(emUso);

      for (const [tabelaAtual, linhasDaTabela] of linhasPorTabela) {
        if (linhasDaTabela.length === 0) continue;
        const visiveis = linhasDaTabela.filter((linha) => !linha.hidden).length;
        // Nada passou no filtro: uma linha de aviso no lugar.
        let aviso = tabelaAtual.tBodies[0].querySelector('tr[data-sem-resultado]');
        if (!aviso) {
          aviso = tabelaAtual.tBodies[0].insertRow();
          aviso.dataset.semResultado = '1';
          const celula = aviso.insertCell();
          celula.className = 'vazio';
          celula.colSpan = cabecalhos.length;
          celula.textContent = 'Nada encontrado com esse filtro';
        }
        aviso.hidden = visiveis > 0;

        // O rodapé da tabela ("4 tarefas") avisa quantas estão aparecendo.
        const rodape = tabelaAtual.closest('.rolagem')?.nextElementSibling;
        if (rodape?.classList.contains('rodape')) {
          rodape.dataset.total ??= rodape.textContent.trim().replace(/\s+/g, ' ');
          rodape.textContent = emUso.length || filtro.busca.trim() !== '' ? `${rodape.dataset.total} · mostrando ${visiveis}` : rodape.dataset.total;
        }
      }

      estado.filtros[numero] = filtro;
      guardar();
    };

    const escolher = (nome, valor) => {
      if (valor === null) delete filtro.valores[nome];
      else filtro.valores[nome] = valor;
    };

    // Etiquetas dos filtros ativos ("Status: A fazer ×"); com mais de um, também "Limpar filtros".
    const desenharAtivos = (emUso) => {
      if (!ativos) return;
      ativos.replaceChildren();
      for (const { nome } of emUso) {
        const etiqueta = document.createElement('button');
        etiqueta.type = 'button';
        etiqueta.className = 'filtro-ativo';
        etiqueta.title = `Tirar o filtro de ${nome}`;
        etiqueta.append(`${nome}: ${valorDe(nome)} `);
        const x = document.createElement('span');
        x.setAttribute('aria-hidden', 'true');
        x.textContent = '×';
        etiqueta.append(x);
        etiqueta.addEventListener('click', () => { escolher(nome, null); aplicar(); });
        ativos.append(etiqueta);
      }
      if (emUso.length > 1) {
        const limpar = document.createElement('button');
        limpar.type = 'button';
        limpar.className = 'filtro-limpar';
        limpar.textContent = 'Limpar filtros';
        limpar.addEventListener('click', () => { filtro.valores = {}; aplicar(); });
        ativos.append(limpar);
      }
      ativos.hidden = emUso.length === 0;
    };

    // Valor guardado que sumiu da tabela (a tarefa mudou, foi excluída...) deixa de filtrar.
    for (const coluna of colunas) {
      const valor = valorDe(coluna.nome);
      if (valor !== null && !valoresDaColuna(coluna).includes(valor)) escolher(coluna.nome, null);
    }
    for (const nome of Object.keys(filtro.valores)) {
      if (!colunas.some((c) => c.nome === nome)) delete filtro.valores[nome];
    }

    const montarAbas = () => {
      abas.replaceChildren();
      const criar = (rotulo, valor) => {
        const aba = document.createElement('button');
        aba.type = 'button';
        aba.textContent = rotulo;
        if (valor !== null) aba.dataset.valor = valor;
        aba.addEventListener('click', () => animado(() => { escolher(filtro.coluna, valor); aplicar(); }));
        abas.append(aba);
      };
      criar('Todos', null); // sempre a primeira: nenhum valor escolhido nesta coluna
      valoresDaColuna(colunaAtual()).forEach((valor) => criar(valor, valor));
      aplicar();
    };

    selecao.value = filtro.coluna;
    selecao.addEventListener('change', () => { filtro.coluna = selecao.value; montarAbas(); });
    busca.value = filtro.busca;
    busca.addEventListener('input', () => { filtro.busca = busca.value; aplicar(); });
    barra.hidden = false;
    montarAbas();
  });
})();
