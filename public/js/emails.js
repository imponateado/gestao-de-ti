// Aba E-mails → "Revisar": mostra no modal a conversa que entra na tarefa ao aprovar, em ordem
// cronológica. Os campos do formulário (título, status...) são preenchidos pelo app.js.
(() => {
  const modal = document.getElementById('modal');
  if (!modal) return;

  const cabecalho = modal.querySelector('[data-email-cabecalho]');
  const lista = modal.querySelector('.previa .mensagens');
  const reprovar = document.getElementById('reprovar-conversa');
  lista.dataset.chat = modal.dataset.chat || 'baloes'; // modo escolhido em Configurações → Aparência
  const usuarioId = modal.dataset.usuario;

  modal.addEventListener('modal:aberto', (evento) => {
    const { id, registro } = evento.detail;
    const { mensagens = [], assunto = '' } = registro;

    // O botão "Reprovar" do modal envia este formulário, que passa pela confirmação (data-confirmar).
    reprovar.action = `${modal.dataset.url}/${id}/reprovar`;
    reprovar.dataset.confirmar = `Reprovar a conversa «${assunto}»? As próximas mensagens dela também ficam de fora.`;

    cabecalho.textContent = `Entra na conversa da tarefa (${mensagens.length} ${mensagens.length === 1 ? 'mensagem' : 'mensagens'})`;

    // Desenhado como a conversa das tarefas (chat.js): o mesmo modo, e as suas mensagens como "minhas".
    lista.replaceChildren(...mensagens.map((mensagem) => {
      const li = document.createElement('li');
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
      meta.append([mensagem.autor, mensagem.quando].filter(Boolean).join(' · '));
      const corpo = document.createElement('span');
      corpo.className = 'texto';
      corpo.append(comLinks(mensagem.texto));
      li.append(meta, corpo);
      // Os anexos entram junto, presos a esta mensagem (repetidos na tarefa entram uma vez só).
      if (mensagem.anexos?.length) {
        const anexos = document.createElement('span');
        anexos.className = 'meta';
        anexos.textContent = `Anexos: ${mensagem.anexos.join(', ')}`;
        li.append(anexos);
      }
      return li;
    }));
  });
})();
