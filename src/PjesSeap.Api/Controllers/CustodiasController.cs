using PjesSeap.Api.Modelos;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PjesSeap.Api.Servicos;
using Seap.Compartilhado.Web;

namespace PjesSeap.Api.Controllers;

[ApiController]
[Route("api/custodias")]
[Authorize(Policy = PoliticasPjes.Central)]
public class CustodiasController : ControllerBase
{
    private readonly CustodiasService _svc;
    private readonly ParametrosPjes _p;

    public CustodiasController(CustodiasService svc, IOptions<ParametrosPjes> p)
    {
        _svc = svc;
        _p = p.Value;
    }

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] CustodiaFiltro f) => this.Sucesso(await _svc.ListarAsync(f));

    /// <summary>Mapa de custódias do dia (capital, interior e acompanhadas pela unidade).</summary>
    [HttpGet("mapa")]
    public async Task<IActionResult> Mapa([FromQuery] DateOnly? data) => this.Sucesso(await _svc.MapaAsync(data ?? Datas.Hoje(), _p.PoliciaisPorTurnoCustodia));

    [HttpGet("resumo")]
    public async Task<IActionResult> Resumo() => this.Sucesso(await _svc.ResumoAsync());

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Obter(int id) => this.Sucesso(await _svc.ObterAsync(id));

    [HttpPost]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Internar([FromBody] InternarRequest req) => this.Sucesso(await _svc.InternarAsync(req), "Custodiado cadastrado.");

    [HttpPut("{id:int}/setor")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Setor(int id, [FromBody] SetorRequest req)
    {
        await _svc.InformarSetorAsync(id, req);
        return this.Sucesso(true, "Setor atualizado.");
    }

    [HttpPost("{id:int}/transferencia")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Transferir(int id, [FromBody] TransferirRequest req)
    {
        await _svc.TransferirAsync(id, req);
        return this.Sucesso(true, "Transferência registrada.");
    }

    [HttpPost("{id:int}/saida")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Encerrar(int id, [FromBody] EncerrarRequest req)
    {
        await _svc.EncerrarAsync(id, req);
        return this.Sucesso(true, "Saída registrada.");
    }

    [HttpPost("{id:int}/reabertura")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Reabrir(int id, [FromBody] ReabrirRequest req)
    {
        await _svc.ReabrirAsync(id, req);
        return this.Sucesso(true, "Custódia reaberta.");
    }

    [HttpPut("{id:int}/correcao")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Corrigir(int id, [FromBody] CorrigirRequest req)
    {
        await _svc.CorrigirAsync(id, req);
        return this.Sucesso(true, "Correção registrada.");
    }

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Excluir(int id)
    {
        await _svc.ExcluirAsync(id);
        return this.Sucesso(true, "Custódia excluída.");
    }
}

[ApiController]
[Route("api/detentos")]
[Authorize(Policy = PoliticasPjes.Central)]
public class DetentosController : ControllerBase
{
    private readonly CustodiasService _svc;

    public DetentosController(CustodiasService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] string? busca, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
        => this.Sucesso(await _svc.ListarDetentosAsync(busca, page, pageSize));

    /// <summary>Busca pelo prontuário (cadastro do PJES; a consulta ao CIAB entra quando houver acesso). Nulo se não achar.</summary>
    [HttpGet("prontuario/{prontuario}")]
    public async Task<IActionResult> PorProntuario(string prontuario) => this.Sucesso(await _svc.DetentoPorProntuarioAsync(prontuario));

    [HttpPut("{id:int}")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Editar(int id, [FromBody] DetentoRequest req)
    {
        await _svc.EditarDetentoAsync(id, req);
        return this.Sucesso(true, "Detento atualizado.");
    }
}

[ApiController]
[Route("api/policiais")]
[Authorize(Policy = PoliticasPjes.Central)]
public class PoliciaisController : ControllerBase
{
    private readonly PoliciaisService _svc;

    public PoliciaisController(PoliciaisService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] PolicialFiltro f) => this.Sucesso(await _svc.ListarAsync(f));

    [HttpGet("buscar")]
    public async Task<IActionResult> Buscar([FromQuery] string? termo) => this.Sucesso(await _svc.BuscarAsync(termo ?? ""));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Obter(int id) => this.Sucesso(await _svc.ObterAsync(id));

    /// <summary>Servidores fora da Carteira que ainda não estão no PJES.</summary>
    [HttpGet("servidores")]
    public async Task<IActionResult> ServidoresFora([FromQuery] string? termo) => this.Sucesso(await _svc.ServidoresForaAsync(termo ?? ""));

    [HttpPut("{id:int}")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Salvar(int id, [FromBody] PolicialRequest req)
    {
        await _svc.SalvarAsync(id, req);
        return this.Sucesso(true, "Dados do policial atualizados.");
    }

    [HttpGet("{id:int}/acesso")]
    public async Task<IActionResult> Acesso(int id, [FromServices] AcessoPolicialService acesso) => this.Sucesso(await acesso.ObterAsync(id));

    [HttpPut("{id:int}/acesso")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> SalvarAcesso(int id, [FromBody] AcessoPolicialRequest req, [FromServices] AcessoPolicialService acesso)
    {
        await acesso.SalvarAsync(id, req);
        return this.Sucesso(true, "Acesso ao portal atualizado.");
    }

    [HttpPost("{id:int}/acesso/redefinir")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> RedefinirAcesso(int id, [FromServices] AcessoPolicialService acesso)
    {
        await acesso.RedefinirAsync(id);
        return this.Sucesso(true, "Senha apagada: o policial deve refazer o primeiro acesso.");
    }

    [HttpGet("bloqueios")]
    public async Task<IActionResult> Bloqueios([FromQuery] BloqueioFiltro f) => this.Sucesso(await _svc.ListarBloqueiosAsync(f));

    [HttpPost("bloqueios")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Bloquear([FromBody] BloqueioRequest req) => this.Sucesso(await _svc.BloquearAsync(req), "Bloqueio registrado.");

    [HttpPost("bloqueios/{id:int}/liberacao")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Liberar(int id, [FromBody] LiberarBloqueioRequest req)
    {
        await _svc.LiberarAsync(id, req);
        return this.Sucesso(true, "Bloqueio liberado.");
    }
}
