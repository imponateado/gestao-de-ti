<?php

// Só as regras usadas hoje nos controllers. Ao usar uma regra nova, adicione a mensagem aqui.
return [
    'required' => 'O campo :attribute é obrigatório.',
    'string' => 'O campo :attribute deve ser um texto.',
    'integer' => 'O campo :attribute deve ser um número inteiro.',
    'email' => 'O campo :attribute deve ser um e-mail válido.',
    'date_format' => 'O campo :attribute deve ser uma data válida.',
    'in' => 'O valor escolhido para :attribute é inválido.',
    'exists' => 'O valor escolhido para :attribute não existe mais.',
    'unique' => 'Já existe um registro com esse :attribute.',
    'min' => [
        'string' => 'O campo :attribute deve ter pelo menos :min caracteres.',
    ],
    'boolean' => 'O campo :attribute deve ser sim ou não.',
    'max' => [
        'string' => 'O campo :attribute não pode ter mais de :max caracteres.',
        'file' => 'O arquivo não pode ter mais de :max KB.',
        'array' => 'O campo :attribute não pode ter mais de :max itens.',
    ],
    'file' => 'O campo :attribute deve ser um arquivo.',
    'uploaded' => 'O envio do arquivo falhou. Ele pode ser grande demais.',
    'extensions' => 'O arquivo deve ter a extensão :values.',
    'array' => 'O campo :attribute está em formato inválido.',
    'list' => 'O campo :attribute está em formato inválido.',
    'date' => 'O campo :attribute deve ser uma data válida.',

    'attributes' => [
        'titulo' => 'título',
        'status' => 'status',
        'responsavel_id' => 'responsável',
        'abertura' => 'abertura',
        'prazo' => 'prazo',
        'nome' => 'nome',
        'email' => 'e-mail',
        'times' => 'times',
        'times.*' => 'time',
        'projetos' => 'projetos',
        'projetos.*' => 'projeto',
        'papel' => 'papel',
        'texto' => 'mensagem',
        'autor_id' => 'autor',
        'arquivo' => 'arquivo',
        'admin' => 'administrador',
        'paleta' => 'paleta',
    ],
];
