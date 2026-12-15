using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PjesSeap.Api.Servicos;
using Seap.Compartilhado.Web;

namespace PjesSeap.Api.Controllers;

[ApiController]
[Route("api/cadastros")]
[Authorize(Policy = PoliticasPjes.Central)]
public class CadastrosController : ControllerBase
{
    private readonly CadastrosService _svc;

    public CadastrosController(CadastrosService svc) => _svc = svc;

    [HttpGet("regioes")]
    public async Task<IActionResult> Regioes() => this.Sucesso(await _svc.RegioesAsync());

    [HttpPost("regioes")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> CriarRegiao([FromBody] RegiaoRequest req) => this.Sucesso(await _svc.SalvarRegiaoAsync(null, req), "Região cadastrada.");

    [HttpPut("regioes/{id:int}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> EditarRegiao(int id, [FromBody] RegiaoRequest req) => this.Sucesso(await _svc.SalvarRegiaoAsync(id, req), "Região atualizada.");

    [HttpDelete("regioes/{id:int}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> ExcluirRegiao(int id)
    {
        await _svc.ExcluirRegiaoAsync(id);
        return this.Sucesso(true, "Região excluída.");
    }

    [HttpGet("locais")]
    public async Task<IActionResult> Locais([FromQuery] string? tipo, [FromQuery] string? busca, [FromQuery] bool somenteAtivos = false)
        => this.Sucesso(await _svc.LocaisAsync(tipo, busca, somenteAtivos));

    [HttpPost("locais")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> CriarLocal([FromBody] LocalRequest req) => this.Sucesso(await _svc.SalvarLocalAsync(null, req), "Local cadastrado.");

    [HttpPut("locais/{id:int}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> EditarLocal(int id, [FromBody] LocalRequest req) => this.Sucesso(await _svc.SalvarLocalAsync(id, req), "Local atualizado.");

    [HttpDelete("locais/{id:int}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> ExcluirLocal(int id)
    {
        await _svc.ExcluirLocalAsync(id);
        return this.Sucesso(true, "Local excluído.");
    }
}
