<?php

namespace Tests\Feature;

use App\Models\Pessoa;
use App\Models\Tarefa;
use App\Services\LeitorDeEml;
use App\Services\SugestorDeTarefa;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Http\UploadedFile;
use Mockery\MockInterface;
use Tests\TestCase;

class ImportacaoTest extends TestCase
{
    use RefreshDatabase;

    private const EML = "From: =?UTF-8?Q?Jo=C3=A3o_Cliente?= <joao@cliente.com>\r\n"
        ."To: Fulano <fulano@exemplo.com>\r\n"
        ."Subject: =?UTF-8?Q?Impressora_do_3=C2=BA_andar_parou?=\r\n"
        ."Date: Thu, 12 Nov 2026 12:30:00 +0000\r\n"
        ."MIME-Version: 1.0\r\n"
        ."Content-Type: multipart/mixed; boundary=\"limite\"\r\n"
        ."\r\n"
        ."--limite\r\n"
        ."Content-Type: text/plain; charset=UTF-8\r\n"
        ."Content-Transfer-Encoding: 8bit\r\n"
        ."\r\n"
        ."Bom dia, a impressora não liga desde ontem.\r\n"
        ."--limite\r\n"
        ."Content-Type: image/png; name=\"foto.png\"\r\n"
        ."Content-Disposition: attachment; filename=\"foto.png\"\r\n"
        ."Content-Transfer-Encoding: base64\r\n"
        ."\r\n"
        ."iVBORw0KGgo=\r\n"
        ."--limite--\r\n";

    protected function setUp(): void
    {
        parent::setUp();
        $this->entrarComo();
    }

    private function arquivoEml(): UploadedFile
    {
        return UploadedFile::fake()->createWithContent('pedido.eml', self::EML);
    }

    private function pessoa(): Pessoa
    {
        return Pessoa::create(['nome' => 'Fulano', 'email' => 'fulano@exemplo.com', 'senha' => 'senha1234', 'time' => 'Time A', 'papel' => 'Gestor']);
    }

    public function test_leitor_extrai_cabecalhos_corpo_e_nome_dos_anexos(): void
    {
        $caminho = tempnam(sys_get_temp_dir(), 'eml');
        file_put_contents($caminho, self::EML);

        $email = (new LeitorDeEml)->ler($caminho);
        unlink($caminho);

        $this->assertSame('Impressora do 3º andar parou', $email['assunto']);
        $this->assertSame('João Cliente <joao@cliente.com>', $email['de']);
        $this->assertSame('Fulano <fulano@exemplo.com>', $email['para']);
        $this->assertSame('2026-11-12T09:30', $email['data']); // convertido para o fuso do app
        $this->assertSame('Bom dia, a impressora não liga desde ontem.', $email['corpo']);
        $this->assertSame(['foto.png'], $email['anexos']);
    }

    public function test_importar_devolve_a_sugestao_conferida(): void
    {
        config(['services.anthropic.key' => 'chave-de-teste']);
        $pessoa = $this->pessoa();

        $this->mock(SugestorDeTarefa::class, function (MockInterface $mock) use ($pessoa) {
            $mock->shouldReceive('sugerir')->once()
                ->withArgs(fn (array $email) => $email['assunto'] === 'Impressora do 3º andar parou')
                ->andReturn([
                    'titulo' => 'Impressora do 3º andar não liga',
                    'status' => 'Inventado',     // fora da lista: vira "Aberta"
                    'responsavel_id' => 999,      // pessoa inexistente: vira null
                    'mensagens' => [
                        ['autor_id' => 999, 'autor_nome' => 'João Cliente', 'quando' => '2026-11-12T09:30', 'texto' => 'A impressora não liga desde ontem.'],
                        ['autor_id' => $pessoa->id, 'autor_nome' => 'Fulano', 'quando' => 'sei lá', 'texto' => 'Vou olhar.'],
                        ['autor_id' => null, 'autor_nome' => 'Vazio', 'quando' => null, 'texto' => '   '],
                    ],
                ]);
        });

        $this->postJson('/tarefas/importar', ['arquivo' => $this->arquivoEml()])
            ->assertOk()
            ->assertExactJson([
                'titulo' => 'Impressora do 3º andar não liga',
                'status' => 'Aberta',
                'responsavel_id' => null,
                'mensagens' => [
                    ['autor_id' => null, 'autor_nome' => 'João Cliente', 'quando' => '2026-11-12T09:30', 'texto' => 'A impressora não liga desde ontem.'],
                    ['autor_id' => $pessoa->id, 'autor_nome' => 'Fulano', 'quando' => null, 'texto' => 'Vou olhar.'],
                ],
            ]);
    }

    public function test_importar_recusa_arquivo_que_nao_e_eml_e_avisa_quando_falta_a_chave(): void
    {
        $this->postJson('/tarefas/importar', ['arquivo' => UploadedFile::fake()->create('planilha.xlsx', 10)])
            ->assertUnprocessable()
            ->assertJsonValidationErrors('arquivo');

        config(['services.anthropic.key' => null]);
        $this->postJson('/tarefas/importar', ['arquivo' => $this->arquivoEml()])
            ->assertStatus(503)
            ->assertJsonFragment(['message' => 'A importação por IA não está configurada: defina ANTHROPIC_API_KEY no arquivo .env.']);
    }

    public function test_falha_da_ia_vira_mensagem_de_erro(): void
    {
        config(['services.anthropic.key' => 'chave-de-teste']);
        $this->mock(SugestorDeTarefa::class, fn (MockInterface $mock) => $mock->shouldReceive('sugerir')->andThrow(new \RuntimeException('fora do ar')));

        $this->postJson('/tarefas/importar', ['arquivo' => $this->arquivoEml()])
            ->assertStatus(502)
            ->assertJsonPath('message', 'A IA não conseguiu processar o e-mail: fora do ar');
    }

    public function test_criar_tarefa_grava_a_conversa_importada(): void
    {
        $pessoa = $this->pessoa();
        $importadas = json_encode([
            ['autor_id' => null, 'autor_nome' => 'João Cliente', 'quando' => '2026-11-10T09:30', 'texto' => 'A impressora não liga.'],
            ['autor_id' => $pessoa->id, 'autor_nome' => 'Fulano', 'quando' => null, 'texto' => 'Vou olhar.'],
        ]);

        $this->post('/tarefas', ['titulo' => 'Impressora', 'status' => 'Aberta', 'responsavel_id' => '', 'mensagens_importadas' => $importadas])
            ->assertRedirect('/tarefas')
            ->assertSessionHasNoErrors();

        $tarefa = Tarefa::sole();
        $this->getJson("/tarefas/{$tarefa->id}/mensagens")
            ->assertOk()
            ->assertJsonCount(3)
            ->assertJsonPath('0.autor', 'João Cliente')
            ->assertJsonPath('0.autor_id', null)
            ->assertJsonPath('0.quando', '10/11/2026 09:30')
            ->assertJsonPath('1.autor', 'Fulano')
            ->assertJsonPath('1.autor_id', $pessoa->id)
            ->assertJsonPath('2.tipo', 'evento')
            ->assertJsonPath('2.texto', 'Tarefa aberta a partir de um e-mail importado.');
    }

    public function test_conversa_importada_invalida_nao_cria_a_tarefa(): void
    {
        foreach (['isso não é json', json_encode([['autor_id' => 999, 'texto' => 'x']]), json_encode([['texto' => '']])] as $invalida) {
            $this->from('/tarefas')
                ->post('/tarefas', ['titulo' => 'Impressora', 'status' => 'Aberta', 'mensagens_importadas' => $invalida])
                ->assertRedirect('/tarefas')
                ->assertSessionHasErrors();
        }

        $this->assertSame(0, Tarefa::count());
    }
}
