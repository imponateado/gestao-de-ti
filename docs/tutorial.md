# Tutorial: usando a Gestão de Serviços de TI

Este guia é para quem **usa** o sistema no dia a dia. Para instalar e configurar, veja o [README](../README.md).

O que cada pessoa vê no menu depende do **perfil** dela (Analista, Gestor ou outro criado pelos administradores). Se uma tela ou um botão citado aqui não aparece para você, falta a permissão: peça a um administrador.

---

## 1. Primeiro acesso

Você entra com uma **passkey** (a digital, o rosto ou o PIN do seu aparelho) ou, se o seu aparelho não tem passkey, com **e-mail e senha**.

### Se alguém já cadastrou você

1. Um administrador (ou quem tem a permissão de gerar link) abre **Pessoas**, gera o seu **link de acesso** e manda para você. O link vale 48 horas e funciona uma vez só.
2. Abra o link no aparelho que você vai usar no dia a dia.
3. Dê um nome à passkey (ex.: "Notebook") e clique em **Cadastrar passkey**. O navegador pede a digital, o rosto ou o PIN.
4. Pronto: você já entra no sistema.

> Aparelho sem passkey? Na mesma tela, em **Ou crie uma senha**, escolha uma senha (pelo menos 8 caracteres) e clique em **Criar senha e entrar**. Daí em diante você entra com o seu e-mail e essa senha.

### Se ninguém cadastrou você ainda

1. Na tela de entrada, clique em **Pedir acesso**.
2. Preencha nome, e-mail, times, projetos e perfil, e clique em **Continuar**.
3. Cadastre a passkey (ou crie uma senha) no passo seguinte.
4. O pedido fica pendente até alguém aprovar em **Pessoas → Solicitações de adição**. Só depois disso você consegue entrar.

### Entrar nas próximas vezes

Na tela de entrada, clique em **Entrar com passkey**, ou preencha e-mail e senha e clique em **Entrar com senha**. Marque **Manter conectado neste navegador** se o computador for só seu.

### Perdeu o aparelho ou esqueceu a senha?

Peça a um administrador um novo link de acesso: por ele você cadastra outra passkey ou cria uma senha nova. Para não depender disso, cadastre **uma passkey em cada aparelho** que você usa (veja a seção 11).

---

## 2. Início: o dia e a semana

Ao entrar, você cai no **Início** (primeiro item do menu). Ele resume as tarefas que **você** vê. Quem não vê todas as tarefas só conta as suas.

### O card Hoje

No topo fica o card **Hoje**, com os indicadores do dia:

| Indicador | O que conta |
| --- | --- |
| **Abertas hoje** | Tarefas criadas desde 00:00. |
| **Concluídas hoje** | Tarefas que passaram para Concluída hoje. |
| **Vencem hoje** | Tarefas não concluídas com prazo para hoje. |
| **Atrasadas** | Tarefas não concluídas com o prazo já passado. |
| **E-mails para revisar** | E-mails das suas contas esperando aprovação (só para quem usa E-mails). |

Os indicadores que pedem atenção ficam destacados quando não estão zerados. Clicar num indicador leva à lista que explica o número: o Kanban, o calendário, a tabela ou os e-mails.

Abaixo vem **O que mudou hoje**: uma linha por tarefa mexida no dia, com o saldo (ex.: "A fazer → Concluída"), se foi aberta hoje e quantas mensagens recebeu. Uma tarefa que foi e voltou de status sem nenhuma conversa não aparece.

### O resumo da semana

Abaixo do card Hoje, o Início olha a semana inteira. Use ‹ › para trocar de semana.

- **Concluídos**: quantas tarefas foram concluídas na semana, comparado com a semana anterior.
- **Entregas no prazo**: das concluídas que tinham prazo, quantas terminaram até o prazo (o próprio dia do prazo conta).
- **Lead time médio**: dias, em média, da abertura à conclusão.
- **Plano cumprido**: quantos blocos do **seu** Planner foram marcados como feitos.
- **WIP / parados**: tarefas em andamento e quantas estão sem movimento há 7 dias ou mais. Mais de 5 em andamento, ou alguma parada, fica em alerta.

Abaixo vêm dois gráficos (horas planejadas por dia e entregas nas últimas 8 semanas) e **O que pede atenção**: tarefas atrasadas, WIP alto, tarefas paradas e feriados da semana.

---

## 3. Tarefas

As tarefas ficam no **Kanban** (seção 5). A aba **Tabela** do Kanban é a lista completa, inclusive as concluídas há mais tempo. Sem a permissão "Ver as de todos", você vê só as tarefas em que é responsável ou em que já escreveu algo.

### Criar uma tarefa

1. No Kanban, clique em **+ Nova tarefa** (ou no **+ Criar tarefa** de uma coluna).
2. Preencha:
   - **Título** (obrigatório).
   - **Status**: Backlog, A fazer, Em andamento, Em revisão, Pausada ou Concluída.
   - **Importante**: marque se a tarefa é importante (vale para a Matriz de Eisenhower).
   - **Responsável**, **Triagem**, **Projeto** e **Sprint** (todos opcionais).
   - **Abertura** (vem com a data de hoje) e **Prazo** (opcional). Passado o prazo sem concluir, a tarefa aparece como **Atrasada**.
   - **Tags**: etiquetas livres, separadas por vírgula (ex.: "rede, servidor"). As já usadas aparecem como sugestão.
   - **Checklist**: escreva um item e tecle **Enter**; marque a caixa do que já foi feito e use **×** para tirar um item.
3. Salve.

No cartão do Kanban aparecem as tags e o progresso da checklist (ex.: ☑ 2/5).

### Abrir uma tarefa: informações e conversa

Clique no título de uma tarefa. A janela mostra lado a lado (no celular, em abas):

- **Informações**: os mesmos campos da criação. Toda alteração que você salva fica registrada na conversa como um evento automático (ex.: "Status: A fazer → Em andamento", "Checklist: 1 de 3 feitos → 2 de 3 feitos").
- **Conversa**: o histórico da tarefa.

### Escrever na conversa

- Digite no campo de baixo. **Enter** envia; **Shift+Enter** quebra a linha.
- Aceita texto puro, Markdown (`**negrito**`, listas, links…) ou HTML simples.
- **Anexos**: até 5 arquivos por mensagem. Dá para **colar um print** direto no campo.
- O botão de download no alto da conversa **exporta a conversa inteira** em JSON.

### Relacionar tarefas

- Em **Tarefas relacionadas**, digite o número ou o título da outra tarefa e escolha na lista.
- Ou escreva **`#0012`** numa mensagem: a tarefa 12 fica relacionada.
- A relação vale nos dois sentidos e aparece na conversa das duas tarefas.

### Diretrizes

Se o projeto da tarefa tem **diretrizes** (regras de trabalho), elas aparecem no topo da tarefa. Leia antes de começar.

### Excluir

Abra a tarefa e use o botão da lixeira, ao lado de Salvar (ou o da linha, na aba **Tabela** do Kanban). A tarefa sai do quadro, mas **nada se perde**: a conversa e os anexos continuam guardados no banco.

### Ordenar e filtrar listas

Vale para todas as tabelas do sistema:

- Clique no cabeçalho de uma coluna para ordenar.
- Use a barra de filtros acima da tabela para filtrar por valores de uma coluna ou buscar texto.
- No celular, as linhas viram cartões.

---

## 4. E-mails que viram tarefas

### Conectar a sua caixa (uma vez)

1. Vá em **Configurações → Conexões**.
2. Clique em **Entrar com a conta Google** (ou **Microsoft**) e autorize. Isso permite que o sistema leia e envie e-mails por essa conta; o login no sistema continua sendo por passkey ou senha.
3. Escolha a **pasta** (no Gmail, o **marcador**) cujos e-mails devem virar tarefa. Dica: crie um marcador "GSTI" no Gmail e mova para ele o que deve entrar.
4. Se quiser, marque **Responder por e-mail**: o que for escrito na conversa de uma tarefa que veio dessa caixa sai como resposta a todos no e-mail original.

> Se o botão aparece como "não configurado", o administrador ainda não criou o aplicativo OAuth daquele provedor.

### Revisar os e-mails

A cada 5 minutos o sistema traz os e-mails novos para a aba **Recebidos** do Kanban (ao lado de Quadro, Lista, Tabela…) (ou clique em **Buscar agora**). Na primeira busca vem tudo o que já está na pasta.

- Os e-mails aparecem **agrupados por conversa**.
- Abra uma conversa pendente para **revisar**: ajuste o título, o status, o responsável, o projeto etc. e **aprove**. A conversa vira tarefa, com os anexos. Participantes que o sistema não conhece viram pessoas pendentes de aprovação.
- Ou **reprove**. Mudou de ideia? Clique em **Voltar para revisão**.
- **Respostas** de uma conversa que já virou tarefa entram direto na tarefa, sem passar pela revisão.

---

## 5. Kanban

O **Kanban** mostra as tarefas numa coluna por status.

- **Mover**: arraste o cartão para outra coluna. No celular, use **Mover para…** e role as colunas de lado (os chips no alto levam a cada coluna).
- **Abrir**: clique no título do cartão.
- **Criar**: **+ Nova tarefa** ou o **+** de uma coluna.
- **Filtros**: projeto, responsável, sprint, **tag** e **Só importantes**. Clique em **Filtrar**; **Limpar** volta a mostrar tudo.
- A coluna **Concluída** mostra só o que foi concluído nos **últimos 14 dias** (a aba Tabela mostra todas).
- A cor de cada cartão é a da triagem; a legenda abaixo dos filtros explica as cores.
- Dentro de cada coluna, as urgentes (pela triagem ou pelo prazo vencendo) vêm primeiro.

### Enviar uma tarefa por e-mail

No rodapé de cada cartão, o ícone de envelope abre **Enviar por e-mail**. Escreva os endereços (separados por vírgula, até 10) e clique em **Enviar**. Vão os dados da tarefa e todo o histórico dela (mensagens e mudanças). O e-mail sai pela **sua** conta conectada em **Configurações → Conexões** (sem conta conectada, o sistema avisa) e a conversa da tarefa registra para quem foi enviado.

### Avisar por e-mail ao mover um card que veio de e-mail

Se a tarefa nasceu de um e-mail, mover o card também pode avisar quem estava na conversa:

- **Mover para…**: marque **Avisar por e-mail na conversa** antes de escolher a coluna.
- **Arrastando**: depois de soltar, o aviso no alto da tela traz o botão **Avisar por e-mail** (fica 12 segundos; passar o mouse ou o teclado nele segura o aviso).

O sistema responde na mesma conversa do e-mail de origem, para todos dela, com o status novo, os dados da tarefa e todas as mensagens, pela caixa que trouxe o e-mail. A conversa da tarefa registra o aviso.

### Outras visões das mesmas tarefas

As abas acima dos filtros mostram as **mesmas tarefas filtradas** de outros jeitos. Os filtros acompanham a troca de aba.

| Aba | O que mostra |
| --- | --- |
| **Quadro** | As colunas por status (padrão). |
| **Lista** | As tarefas agrupadas por status, uma por linha, com responsável e prazo. |
| **Tabela** | A lista completa de tarefas (inclusive as concluídas antigas), com ordenação, filtro por coluna e o botão de excluir. |
| **Calendário** | Cada tarefa no dia do prazo. Use ‹ › para trocar de mês e **Hoje** para voltar. Tarefas sem prazo ficam de fora. |
| **Gantt** | Uma barra por tarefa, da abertura ao prazo (até 120 dias). Tarefas sem prazo ficam de fora. |
| **Atividade** | Os 50 eventos mais recentes das tarefas filtradas (quem mudou o quê e quando). |
| **Recebidos** | Os e-mails que chegaram no marcador escolhido e esperam aprovação para virar card (seção 4). Só para quem usa e-mails. |

Em todas as visões, clicar no título abre a tarefa.

### Relatórios

**Relatórios**, no menu lateral, é só a tela de exportar:

- **Quadro Kanban**: **CSV** baixa as tarefas do quadro (com tags e checklist), que abre direto no Excel ou no Google Planilhas; **PDF** abre a tabela do Kanban em outra aba já com a janela de impressão: escolha "Salvar como PDF".
- **Sprint atual**: **CSV** ou **PDF** da sprint em andamento hoje (as duas colunas, com as tarefas e os itens de cada pessoa). Para outra sprint, abra a página dela em **Sprints**.

Cada bloco aparece para quem pode ver a tela correspondente. Menu e botões não saem no papel.

---

## 6. Matriz de Eisenhower

A **Matriz Eisenhower** é uma aba do Kanban (para gestores). Ela separa as tarefas filtradas em quatro quadrantes, por importância e urgência:

| | Urgente | Não urgente |
| --- | --- | --- |
| **Importante** | **Fazer agora**: faça você mesmo, hoje | **Agendar**: reserve um horário |
| **Não importante** | **Delegar**: passe para quem possa fazer | **Eliminar**: corte ou deixe para depois |

- **Importante** e **Urgente** são as duas caixas de mesmo nome na tarefa.
- Arrastar um cartão para outro quadrante marca ou desmarca as caixas (a triagem não muda).

---

## 7. Planner semanal

Cada pessoa planeja a **própria** semana em blocos.

1. Clique em **+ Novo bloco** (ou no **+ Bloco** de um dia).
2. Preencha título, dia, hora (opcional) e duração. Se quiser, ligue o bloco a uma **tarefa** e escreva uma observação.
3. Marque **Repetir toda semana** para blocos fixos (ex.: reunião de segunda). Editar, mover ou excluir um bloco repetido vale para a série toda.

No dia a dia:

- **Arraste** um bloco para outro dia para remarcar.
- Clique no **✓** do bloco para marcar como feito (em blocos repetidos, vale só para aquele dia).
- Use **Esta semana** e as setas para navegar entre semanas.
- No topo de cada dia aparecem os **feriados**.

Quem tem a permissão "Ver o de todos" escolhe outra pessoa em **Planner de** e vê (só lê) o planner dela.

---

## 8. Lembretes

Lembretes são **pessoais**: ninguém mais vê os seus, nem os administradores.

1. Clique em **+ Novo lembrete**.
2. Dê um título, escolha **Quando** e se repete (**Não repete**, **Todo dia**, **Dias úteis** ou **Toda semana**). Os detalhes são opcionais.
3. Na hora marcada, o navegador avisa com um alarme. Você pode **dispensar** (a série segue para a próxima vez) ou **adiar**.

> O alarme só toca com o sistema aberto em alguma aba do navegador.

---

## 9. Post-its

Os **Post-its** são o seu mural de anotações, sem data nem alarme. Também são **pessoais**: ninguém mais vê os seus.

1. Clique em **+ Novo post-it**.
2. Escreva a anotação e escolha a cor (amarelo, rosa, verde ou azul).
3. Use o lápis para editar e a lixeira para excluir.

---

## 10. Sprints

Em **Sprints** fica a lista das sprints: nome, objetivo, início, fim, situação (Planejada, Em andamento ou Encerrada, pelas datas) e quantas tarefas estão concluídas. **+ Adicionar sprint** cria uma nova (as datas são livres: uma semana, duas, um mês). **Sprint atual** abre a sprint cujas datas incluem hoje.

As tarefas entram na sprint pelo campo **Sprint** da própria tarefa, no Kanban.

### A página da sprint

Clique no nome de uma sprint para abrir a página dela, feita para **apresentar**: uma linha por pessoa, com duas colunas, **Esta sprint** e **Próxima sprint** (a seguinte pelas datas).

- Em cada célula aparecem as **tarefas do Kanban** da pessoa naquela sprint, com o status da tarefa (que muda no Kanban). Tarefas sem responsável ficam numa linha **Sem responsável**, no fim.
- O que não é tarefa entra como **item**: clique em **+ Adicionar à sprint** (ou no **+** da célula), escolha a pessoa, a sprint (esta ou a próxima) e descreva. Use o lápis para editar e a lixeira para tirar.
- Cada item tem um **status**: **Parado** (o padrão), **Pausado**, **Em andamento** ou **Feito**. Escolher no seletor já salva. Para outro status, escolha **Outro…**, escreva e tecle **Enter**. Quem monta a sprint troca o status de qualquer item; a própria pessoa troca o dos itens dela.
- Use ‹ › para ir à sprint anterior ou à próxima.

**Quem vê**: as tarefas seguem a regra de sempre (sem "ver todas", só as suas). Os itens aparecem para quem monta a sprint (permissão "Editar e montar") e para quem foi incluído em alguma das duas colunas.

**CSV** e **Imprimir / salvar PDF** levam as duas colunas: cada pessoa, as tarefas e os itens, com o status.

---

## 11. Configurações

### Aparência

- **Estilo**: **DevBoard** (menu lateral, cores do DevBoard) ou **Clássico** (abas no alto, monocromático).
- **Aparência**: as fixas (claras e escuras), a **Automática** (segue o tema do seu sistema) ou uma das **aparências dos usuários**. Qualquer pessoa pode criar uma com **+ Adicionar aparência**, escolhendo duas cores, e todos podem usar.
- O botão de sol/lua no alto alterna entre claro e escuro.

### Passkeys

Cadastre uma passkey **em cada aparelho** que você usa: dê um nome (ex.: "Celular") e clique em **+ Adicionar passkey**. Exclua as de aparelhos que você não usa mais. Cuidado: se excluir a única (e não tiver senha), você só volta a entrar com um novo link de acesso.

### Senha

Crie, troque ou remova a sua senha de entrada. Para trocar, é preciso digitar a atual.

### IA

Para usar uma IA de terceiros no sistema, dê um nome e clique em **+ Criar chave**. O prompt inicial aparece já com a chave, **uma vez só**: copie, cole na IA e escreva a tarefa no fim. A ferramenta precisa alcançar o endereço do sistema e fazer requisições HTTP com cabeçalho. Ela age em seu nome, com as suas permissões, e as alterações valem na hora. **Revogar** corta o acesso.

### Conexões

As contas de e-mail conectadas (seção 4). **Desconectar** remove o acesso; **Entrar de novo** renova a autorização.

### Perfis e Triagem

Ficam aqui também, para quem tem permissão (veja a seção 12).

---

## 12. Para gestores e administradores

### Pessoas e times

A aba **Pessoas** tem duas subabas: **Pessoas** e **Times**.

- **+ Nova pessoa** cadastra alguém diretamente; **Solicitar adição de pessoa** cria um pedido para outra pessoa aprovar.
- Em **Solicitações de adição**, aprove ou recuse quem pediu acesso (e quem veio dos e-mails).
- O botão de link gera o **link de acesso** de uma pessoa. Ele aparece **uma vez só**: copie e envie na hora.
- Ao excluir uma pessoa, as tarefas dela ficam sem responsável e as mensagens continuam com o nome dela.

### Perfis e permissões

Em **Configurações → Perfis**, cada perfil marca o que pode fazer em cada parte do sistema (ver, criar, editar, excluir…).

- Administradores podem tudo e são os únicos que criam ou excluem perfis e tornam alguém administrador.
- Quem não é administrador só pode dar a outra pessoa um perfil que não tenha mais poder que o seu.

### Cadastros

- **Times** e **Projetos**: agrupam pessoas e tarefas.
- **Triagem** (em Configurações): classificações com cor; as marcadas como urgentes alimentam a Matriz de Eisenhower.
- **Diretrizes**: regras de trabalho que aparecem no topo das tarefas do projeto.
- **Wiki**: páginas em Markdown para a documentação da equipe.

### Backup

Em **Configurações → Backup** (só administradores):

- **Exportar backup** baixa um arquivo `.tar.zst` com o banco de dados, os anexos e as configurações (`.env`). Guarde-o em lugar seguro: ele dá acesso a tudo.
- **Importar backup** troca **todos** os dados atuais pelos do arquivo. O que havia antes fica guardado em outro backup, na pasta do banco. Quem não existe no backup importado sai do sistema.
- Todo dia, à meia-noite, o sistema também faz um **backup automático** na pasta `BkpGTI` do servidor, ao lado da pasta do sistema.

### Nada é apagado de verdade

Excluir tira o registro das telas, mas ele fica no banco com a data e quem excluiu.

### Saída de emergência

Se o único administrador perder o acesso, quem tem acesso ao servidor roda `dotnet run -- gsti:admin email@exemplo.com` dentro de `src/Gsti` e recebe um novo link de acesso.
