// Aba E-mails → "Revisar": mostra no modal a conversa que entra na tarefa ao aprovar, em ordem
// cronológica. Os campos do formulário (título, status...) são preenchidos pelo app.js.
(() => {
  const modal = document.getElementById('modal');
  if (!modal) return;

  const cabecalho = modal.querySelector('[data-email-cabecalho]');
  const lista = modal.querySelector('.previa .mensagens');
  const reprovar = document.getElementById('reprovar-conversa');

  modal.addEventListener('modal:aberto', (evento) => {
    const { id, registro } = evento.detail;
    const { mensagens = [], anexos = [], assunto = '' } = registro;

    // O botão "Reprovar" do modal envia este formulário, que passa pela confirmação (data-confirmar).
    reprovar.action = `${modal.dataset.url}/${id}/reprovar`;
    reprovar.dataset.confirmar = `Reprovar a conversa «${assunto}»? As próximas mensagens dela também ficam de fora.`;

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
