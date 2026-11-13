// Ordenação e filtros das listas. Tudo acontece no navegador, sobre as linhas que já vieram na página.
// A escolha fica guardada enquanto a aba do navegador estiver aberta, para não se perder ao salvar algo.
(() => {
  const tabelas = [...document.querySelectorAll('main table')].filter((tabela) => tabela.tHead && tabela.tBodies[0]);
  if (!tabelas.length) return;

  const chave = `listas:${location.pathname}`;
  let estado = { projeto: '', valor: '', ordens: {} };
  try { estado = { ...estado, ...JSON.parse(sessionStorage.getItem(chave) || '{}') }; } catch { /* sem armazenamento: segue sem lembrar */ }
  const guardar = () => { try { sessionStorage.setItem(chave, JSON.stringify(estado)); } catch { /* idem */ } };

  // Linhas de dados: as de aviso ("Nenhuma tarefa") ficam de fora.
  const linhasDe = (tabela) => [...tabela.tBodies[0].rows].filter((linha) => !linha.querySelector('td.vazio'));

  // ---------- Ordenação: clicar no nome da coluna ----------
  const VAZIOS = ['', '—', 'nenhum', 'nenhuma', 'nunca'];
  const comparador = new Intl.Collator('pt-BR', { numeric: true, sensitivity: 'base' });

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
      if (th.textContent.trim() === 'Ações' || !original.length) return;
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
  // Cada barra [data-filtros] vale para a primeira tabela que vem depois dela na página.
  estado.filtros ??= {};
  const textoDe = (celula) => celula.textContent.trim().replace(/\s+/g, ' ');
  // Valores de uma célula para o filtro: data-valores ("A|B") quando ela junta mais de um; senão o texto.
  const valoresDe = (celula) => {
    if (!celula) return [];
    if (celula.dataset.valores !== undefined) return celula.dataset.valores.split('|').filter(Boolean);
    return [textoDe(celula)];
  };

  [...document.querySelectorAll('[data-filtros]')].forEach((barra, numero) => {
    const tabela = tabelas.find((t) => barra.compareDocumentPosition(t) & Node.DOCUMENT_POSITION_FOLLOWING);
    if (!tabela) return;
    const linhas = linhasDe(tabela);
    const cabecalhos = [...tabela.tHead.rows[0].cells];
    // Colunas que servem de filtro: ficam de fora "#", "Ações" e as marcadas com data-sem-filtro
    // (título, nome, e-mail: cada linha tem o seu, não agrupam nada).
    const colunas = cabecalhos
      .map((th, indice) => ({ th, indice, nome: th.textContent.trim() }))
      .filter(({ th, nome }) => nome !== '#' && nome !== 'Ações' && th.dataset.semFiltro === undefined);
    if (!linhas.length || !colunas.length) return;

    const selecao = barra.querySelector('[data-filtro-coluna]');
    const abas = barra.querySelector('.filtro-abas');
    for (const { nome } of colunas) selecao.add(new Option(nome, nome));

    // Escolha guardada que não existe mais volta ao padrão: a coluna da tela e a aba "Todos".
    let filtro = estado.filtros[numero] ?? {};
    if (!colunas.some((c) => c.nome === filtro.coluna)) {
      filtro = { coluna: colunas.find((c) => c.nome === barra.dataset.colunaPadrao)?.nome ?? colunas[0].nome, valor: null };
    }

    const colunaAtual = () => colunas.find((c) => c.nome === filtro.coluna);

    // Busca: procura o que foi digitado em todas as colunas da linha (menos "Ações"), sem
    // diferenciar maiúsculas nem acentos. Cada palavra digitada precisa aparecer em algum lugar.
    const simples = (texto) => texto.normalize('NFD').replace(/[\u0300-\u036f]/g, '').toLowerCase();
    const indiceAcoes = cabecalhos.findIndex((th) => th.textContent.trim() === 'Ações');
    const textoDaLinha = new Map(linhas.map((linha) => [linha, simples(
      [...linha.cells].filter((_, i) => i !== indiceAcoes)
        .map((celula) => `${textoDe(celula)} ${celula.dataset.valores ?? ''}`).join(' '),
    )]));
    const busca = barra.querySelector('[data-filtro-busca]');
    filtro.busca ??= '';
    const passaNaBusca = (linha) => simples(filtro.busca).split(/\s+/).filter(Boolean)
      .every((palavra) => textoDaLinha.get(linha).includes(palavra));

    // Valores da coluna escolhida, na ordem pedida pelo cabeçalho (data-abas) e depois em ordem alfabética.
    const valoresDaColuna = () => {
      const { th, indice } = colunaAtual();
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

    const aplicar = () => {
      const { indice } = colunaAtual();
      let visiveis = 0;
      for (const linha of linhas) {
        const passaNaAba = filtro.valor === null || valoresDe(linha.cells[indice]).includes(filtro.valor);
        linha.hidden = !(passaNaAba && passaNaBusca(linha));
        if (!linha.hidden) visiveis++;
      }
      for (const aba of abas.children) {
        aba.setAttribute('aria-pressed', String((aba.dataset.valor ?? null) === filtro.valor));
      }

      // Nada passou no filtro: uma linha de aviso no lugar.
      let aviso = tabela.tBodies[0].querySelector('tr[data-sem-resultado]');
      if (!aviso) {
        aviso = tabela.tBodies[0].insertRow();
        aviso.dataset.semResultado = '1';
        const celula = aviso.insertCell();
        celula.className = 'vazio';
        celula.colSpan = cabecalhos.length;
        celula.textContent = 'Nada encontrado com esse filtro';
      }
      aviso.hidden = visiveis > 0;

      // O rodapé da tabela ("4 tarefas") avisa quantas estão aparecendo.
      const rodape = tabela.closest('.rolagem')?.nextElementSibling;
      if (rodape?.classList.contains('rodape')) {
        rodape.dataset.total ??= rodape.textContent.trim().replace(/\s+/g, ' ');
        rodape.textContent = filtro.valor !== null || filtro.busca.trim() !== '' ? `${rodape.dataset.total} · mostrando ${visiveis}` : rodape.dataset.total;
      }

      estado.filtros[numero] = filtro;
      guardar();
    };

    const montarAbas = () => {
      const valores = valoresDaColuna();
      if (filtro.valor !== null && !valores.includes(filtro.valor)) filtro.valor = null;
      abas.replaceChildren();
      const criar = (rotulo, valor) => {
        const aba = document.createElement('button');
        aba.type = 'button';
        aba.textContent = rotulo;
        if (valor !== null) aba.dataset.valor = valor;
        aba.addEventListener('click', () => { filtro.valor = valor; aplicar(); });
        abas.append(aba);
      };
      criar('Todos', null); // sempre a primeira: nenhum valor escolhido, todas as linhas
      valores.forEach((valor) => criar(valor, valor));
      aplicar();
    };

    selecao.value = filtro.coluna;
    selecao.addEventListener('change', () => { filtro = { coluna: selecao.value, valor: null, busca: filtro.busca }; montarAbas(); });
    busca.value = filtro.busca;
    busca.addEventListener('input', () => { filtro.busca = busca.value; aplicar(); });
    barra.hidden = false;
    montarAbas();
  });
})();
