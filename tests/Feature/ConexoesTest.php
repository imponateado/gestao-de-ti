<?php

namespace Tests\Feature;

use App\Models\Conexao;
use App\Models\Pessoa;
use Illuminate\Foundation\Testing\RefreshDatabase;
use Illuminate\Support\Facades\DB;
use Laravel\Socialite\Facades\Socialite;
use Laravel\Socialite\Two\Token;
use Laravel\Socialite\Two\User as ContaExterna;
use Mockery;
use Tests\TestCase;

class ConexoesTest extends TestCase
{
    use RefreshDatabase;

    private const ESCOPOS_MICROSOFT = ['openid', 'profile', 'email', 'User.Read', 'Mail.Read', 'Mail.Send'];

    protected function setUp(): void
    {
        parent::setUp();
        config(['services.microsoft.client_id' => 'id', 'services.microsoft.client_secret' => 'segredo']);
    }

    private function conta(string $id, string $email, array $escopos = self::ESCOPOS_MICROSOFT): ContaExterna
    {
        $conta = (new ContaExterna)->map(['id' => $id, 'name' => 'Fulano', 'email' => $email]);
        $conta->token = 'token-de-acesso';
        $conta->refreshToken = 'token-de-renovacao';
        $conta->expiresIn = 3600;
        $conta->approvedScopes = $escopos;

        return $conta;
    }

    public function test_tela_lista_os_provedores_de_email_e_so_oferece_os_configurados(): void
    {
        $this->entrarComo();

        $this->get('/configuracoes/conexoes')->assertOk()
            ->assertSeeInOrder(['Google', 'Microsoft'])
            ->assertSee('Entrar com a conta Microsoft')
            ->assertDontSee('Entrar com a conta Google')
            // Administrador vê o endereço de retorno dos que faltam configurar.
            ->assertSee('Provedores não configurados')
            ->assertSee('/configuracoes/conexoes/google/retorno');

        $this->followingRedirects()->get('/configuracoes/conexoes/google/conectar')->assertSee('Google ainda não está configurado');
        $this->get('/configuracoes/conexoes/github/conectar')->assertNotFound();

        auth()->logout();
        $this->get('/configuracoes/conexoes')->assertRedirect('/entrar');
        $this->get('/configuracoes/conexoes/microsoft/retorno?code=x')->assertRedirect('/entrar');
    }

    public function test_entrar_manda_para_o_provedor_pedindo_as_permissoes_de_email(): void
    {
        $this->entrarComo();
        config(['services.google.client_id' => 'id', 'services.google.client_secret' => 's']);

        $microsoft = urldecode($this->get('/configuracoes/conexoes/microsoft/conectar')->assertRedirect()->headers->get('Location'));
        $this->assertStringStartsWith('https://login.microsoftonline.com/common/oauth2/v2.0/authorize?', $microsoft);
        $this->assertStringContainsString('/configuracoes/conexoes/microsoft/retorno', $microsoft);
        foreach (['Mail.Read', 'Mail.Send', 'offline_access', 'state='] as $trecho) {
            $this->assertStringContainsString($trecho, $microsoft);
        }

        $google = urldecode($this->get('/configuracoes/conexoes/google/conectar')->assertRedirect()->headers->get('Location'));
        $this->assertStringStartsWith('https://accounts.google.com/o/oauth2/auth?', $google);
        $this->assertStringContainsString('/configuracoes/conexoes/google/retorno', $google);
        foreach (['gmail.readonly', 'gmail.send', 'access_type=offline', 'prompt=consent', 'state='] as $trecho) {
            $this->assertStringContainsString($trecho, $google);
        }
    }

    public function test_conectar_guarda_a_conta_com_os_tokens_cifrados(): void
    {
        $pessoa = $this->entrarComo();
        Socialite::fake('microsoft', $this->conta('123', 'fulano@outlook.test'));

        $this->get('/configuracoes/conexoes/microsoft/conectar')->assertRedirect();
        $this->followingRedirects()->get('/configuracoes/conexoes/microsoft/retorno?code=abc&state=xyz')
            ->assertSee('Conta Microsoft conectada.')->assertSee('fulano@outlook.test')
            ->assertSee('Desconectar')->assertDontSee('Sem permissão de e-mail');

        $conexao = $pessoa->conexoes()->sole();
        $this->assertSame(['microsoft', '123', 'token-de-acesso', 'token-de-renovacao'], [$conexao->provedor, $conexao->id_externo, $conexao->token, $conexao->token_de_renovacao]);
        $this->assertTrue($conexao->expira_em->isFuture());
        $this->assertTrue($conexao->podeUsarEmail());
        // No banco os tokens não ficam legíveis, e não saem quando o registro vira JSON.
        $this->assertStringNotContainsString('token-de-acesso', DB::table('conexoes')->value('token'));
        $this->assertArrayNotHasKey('token', $conexao->toArray());

        // Entrar de novo troca a conta daquele provedor, sem duplicar.
        Socialite::fake('microsoft', $this->conta('456', 'outra@outlook.test'));
        $this->get('/configuracoes/conexoes/microsoft/retorno?code=abc');
        $this->assertSame('456', $pessoa->conexoes()->sole()->id_externo);

        // O login continua sendo só por passkey: a conexão não mudou nada na pessoa.
        $this->assertSame(0, $pessoa->passkeys()->count());

        $this->delete('/configuracoes/conexoes/microsoft')->assertRedirect('/configuracoes/conexoes');
        $this->assertSame(0, Conexao::count());
    }

    public function test_conexao_sem_a_permissao_de_email_fica_marcada(): void
    {
        $pessoa = $this->entrarComo();
        Socialite::fake('microsoft', $this->conta('123', 'fulano@outlook.test', ['openid', 'profile', 'User.Read']));

        $this->followingRedirects()->get('/configuracoes/conexoes/microsoft/retorno?code=abc')
            ->assertSee('sem a permissão de ler e enviar e-mails')
            ->assertSee('Sem permissão de e-mail')->assertSee('Entrar de novo');
        $this->assertFalse($pessoa->conexoes()->sole()->podeUsarEmail());
    }

    public function test_conta_ja_ligada_a_outra_pessoa_e_cancelamento_sao_recusados(): void
    {
        $outra = Pessoa::create(['nome' => 'Outra', 'email' => 'outra@exemplo.com', 'papel' => 'Analista']);
        $outra->conexoes()->create(['provedor' => 'microsoft', 'id_externo' => '123']);

        $this->entrarComo();
        Socialite::fake('microsoft', $this->conta('123', 'fulano@outlook.test'));

        $this->followingRedirects()->get('/configuracoes/conexoes/microsoft/retorno?code=abc')
            ->assertSee('já está conectada a outra pessoa');
        $this->followingRedirects()->get('/configuracoes/conexoes/microsoft/retorno?error=access_denied')
            ->assertSee('A conexão com Microsoft foi cancelada.');
        $this->assertSame(1, Conexao::count());

        // Desconectar só mexe na conexão de quem está logado.
        $this->delete('/configuracoes/conexoes/microsoft');
        $this->assertSame(1, $outra->conexoes()->count());
    }

    public function test_token_vencido_e_renovado_sem_a_pessoa_presente(): void
    {
        $conexao = $this->entrarComo()->conexoes()->create([
            'provedor' => 'microsoft', 'id_externo' => '123',
            'token' => 'velho', 'token_de_renovacao' => 'renova-1', 'expira_em' => now()->addHour(),
        ]);

        // Ainda válido: usa o que tem, sem falar com o provedor.
        $this->assertSame('velho', $conexao->tokenDeAcesso());

        $conexao->update(['expira_em' => now()->subMinute()]);
        $driver = Mockery::mock();
        $driver->shouldReceive('refreshToken')->once()->with('renova-1')->andReturn(new Token('novo', 'renova-2', 3600, []));
        Socialite::shouldReceive('driver')->with('microsoft')->andReturn($driver);

        $this->assertSame('novo', $conexao->tokenDeAcesso());
        $conexao->refresh();
        $this->assertSame(['novo', 'renova-2'], [$conexao->token, $conexao->token_de_renovacao]);
        $this->assertTrue($conexao->expira_em->isFuture());

        // Sem token de renovação não há o que fazer: a pessoa precisa entrar de novo.
        $conexao->update(['expira_em' => now()->subMinute(), 'token_de_renovacao' => null]);
        $this->assertNull($conexao->tokenDeAcesso());
    }
}
