// Aba E-mails → "Revisar": mostra no modal a conversa que entra na tarefa ao aprovar, em ordem
// cronológica. Os campos do formulário (título, status...) são preenchidos pelo app.js.
(() => {
  const modal = document.getElementById('modal');
  if (!modal) return;

  const cabecalho = modal.querySelector('[data-email-cabecalho]');
  const lista = modal.querySelector('.previa .mensagens');

  modal.addEventListener('modal:aberto', (evento) => {
    const { mensagens = [], anexos = [] } = evento.detail.registro;

    cabecalho.textContent = [
      `Entra na conversa da tarefa (${mensagens.length} ${mensagens.length === 1 ? 'mensagem' : 'mensagens'})`,
      anexos.length ? `anexos (não entram na tarefa): ${anexos.join(', ')}` : null,
    ].filter(Boolean).join(' · ');

    lista.replaceChildren(...mensagens.map((mensagem) => {
      const li = document.createElement('li');
      li.className = 'mensagem';
      const meta = document.createElement('span');
      meta.className = 'meta';
      meta.textContent = [mensagem.autor, mensagem.quando].filter(Boolean).join(' · ');
      li.append(meta, mensagem.texto);
      return li;
    }));
  });
})();
