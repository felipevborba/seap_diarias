using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Seap.Compartilhado.Seguranca;
using Seap.Compartilhado.Web;

namespace Seap.Compartilhado.Acesso;

// Controllers comuns a todos os módulos (descobertos pelo MVC porque o projeto do módulo referencia esta biblioteca).
// Exigem, no Program do módulo: AddAcessoSeap<TContexto>(...), políticas de Politicas.Registrar e as políticas
// de rate limiting "login" e "senha".

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _auth;
    private readonly UsuariosService _usuarios;

    public AuthController(AuthService auth, UsuariosService usuarios)
    {
        _auth = auth;
        _usuarios = usuarios;
    }

    /// <summary>Área pública: único endpoint de negócio acessível sem token.</summary>
    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest req)
        => this.Sucesso(await _auth.EntrarAsync(req), "Login realizado com sucesso.");

    /// <summary>Qualquer perfil troca a própria senha; exige a atual, com limite de tentativas próprio.</summary>
    [HttpPost("senha")]
    [Authorize]
    [EnableRateLimiting("senha")]
    public async Task<IActionResult> AlterarSenha([FromBody] AlterarSenhaRequest req)
    {
        // Sessões que não são usuários da Carteira (ex.: policial no portal do PJES) têm troca de senha própria.
        var id = this.UsuarioLogadoId() ?? throw new Seap.Compartilhado.Respostas.RegraNegocioException("Use a troca de senha do seu sistema.");
        await _usuarios.AlterarPropriaSenhaAsync(id, req);
        return this.Sucesso("Senha alterada.", "Senha alterada. Ela também vale para a Carteira Funcional.");
    }

    [HttpGet("sessao")]
    [Authorize]
    public IActionResult Sessao() => this.Sucesso(new
    {
        UsuarioId = this.UsuarioLogadoId(),
        Nome = User.FindFirstValue(ClaimTypes.Name),
        Matricula = User.FindFirstValue(ClaimsSeap.Matricula),
        Perfil = User.FindFirstValue(ClaimTypes.Role)
    });
}

[ApiController]
[Route("api/usuarios")]
[Authorize(Policy = Politicas.Gestao)]
public class UsuariosController : ControllerBase
{
    private readonly UsuariosService _svc;

    public UsuariosController(UsuariosService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? busca, [FromQuery] bool somenteComAcesso = true,
        [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        => this.Sucesso(await _svc.ListarAsync(busca, somenteComAcesso, page, pageSize));

    [HttpGet("configuracao")]
    public IActionResult Configuracao() => this.Sucesso(new { _svc.CriacaoPermitida });

    [HttpPut("{id:int}/perfil")]
    public async Task<IActionResult> DefinirPerfil(int id, [FromBody] DefinirPerfilRequest req)
    {
        await _svc.DefinirPerfilAsync(id, req.Perfil, this.UsuarioLogadoId());
        return this.Sucesso(true, req.Perfil == null ? "Acesso revogado." : "Perfil atualizado.");
    }

    [HttpPost]
    public async Task<IActionResult> Criar([FromBody] CriarUsuarioRequest req)
        => this.Sucesso(await _svc.CriarAsync(req), "Usuário criado.");

    [HttpPut("{id:int}")]
    public async Task<IActionResult> Editar(int id, [FromBody] EditarUsuarioRequest req)
    {
        await _svc.EditarAsync(id, req, this.UsuarioLogadoId());
        return this.Sucesso(true, "Usuário atualizado.");
    }

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Excluir(int id)
    {
        var r = await _svc.ExcluirAsync(id, this.UsuarioLogadoId());
        return this.Sucesso(r, r.Mensagem);
    }
}

[ApiController]
[Route("api/localidades")]
[Authorize]
public class LocalidadesController : ControllerBase
{
    private readonly LocalidadesService _svc;

    public LocalidadesController(LocalidadesService svc) => _svc = svc;

    [HttpGet("ufs")]
    public async Task<IActionResult> Ufs() => this.Sucesso(await _svc.UfsAsync());

    [HttpGet("unidades")]
    public async Task<IActionResult> Unidades() => this.Sucesso(await _svc.UnidadesAsync());

    [HttpGet("municipios")]
    public async Task<IActionResult> Municipios([FromQuery] string? busca, [FromQuery] int? ufId)
        => this.Sucesso(await _svc.MunicipiosAsync(busca, ufId));
}

[ApiController]
[Route("api/relatorios/auditoria")]
[Authorize(Policy = Politicas.Gestao)]
public class AuditoriaController : ControllerBase
{
    private readonly AuditoriaService _svc;

    public AuditoriaController(AuditoriaService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Consultar([FromQuery] AuditoriaFiltro f) => this.Sucesso(await _svc.ConsultarAsync(f));
}
