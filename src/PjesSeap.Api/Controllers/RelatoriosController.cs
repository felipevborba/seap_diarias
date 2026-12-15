using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PjesSeap.Api.Servicos;
using Seap.Compartilhado.Web;

namespace PjesSeap.Api.Controllers;

[ApiController]
[Route("api/relatorios")]
[Authorize(Policy = PoliticasPjes.Central)]
public class RelatoriosPjesController : ControllerBase
{
    private const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private readonly RelatoriosService _svc;

    public RelatoriosPjesController(RelatoriosService svc) => _svc = svc;

    [HttpGet("painel")]
    public async Task<IActionResult> Painel([FromQuery] DateOnly mes) => this.Sucesso(await _svc.PainelAsync(mes));

    [HttpGet("consulta")]
    public async Task<IActionResult> Consulta([FromQuery] ConsultaFiltro f) => this.Sucesso(await _svc.ConsultarAsync(f));

    [HttpGet("completo")]
    public async Task<IActionResult> Completo([FromQuery] DateOnly mes) => File(await _svc.CompletoAsync(mes), Xlsx, $"pjes_completo_{mes:yyyy_MM}.xlsx");

    [HttpGet("financeiro")]
    public async Task<IActionResult> Financeiro([FromQuery] DateOnly mes) => File(await _svc.FinanceiroAsync(mes), Xlsx, $"pjes_financeiro_{mes:yyyy_MM}.xlsx");

    [HttpGet("cotas")]
    public async Task<IActionResult> Cotas([FromQuery] DateOnly mes) => File(await _svc.CotasAsync(mes), Xlsx, $"pjes_cotas_{mes:yyyy_MM}.xlsx");
}

[ApiController]
[Route("api/avisos")]
[Authorize(Policy = PoliticasPjes.Central)]
public class AvisosController : ControllerBase
{
    private readonly ComunicacaoService _svc;

    public AvisosController(ComunicacaoService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] AvisoFiltro f) => this.Sucesso(await _svc.AvisosAsync(f));

    [HttpPost]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Publicar([FromBody] AvisoRequest req) => this.Sucesso(await _svc.PublicarAvisoAsync(req), "Aviso publicado no mural.");

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Excluir(int id)
    {
        await _svc.ExcluirAvisoAsync(id);
        return this.Sucesso(true, "Aviso excluído do mural (continua no histórico).");
    }
}

[ApiController]
[Route("api/sobreaviso")]
[Authorize(Policy = PoliticasPjes.Central)]
public class SobreavisoController : ControllerBase
{
    private readonly ComunicacaoService _svc;

    public SobreavisoController(ComunicacaoService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] DateOnly de, [FromQuery] DateOnly ate) => this.Sucesso(await _svc.SobreavisosAsync(de, ate));

    [HttpGet("hoje")]
    public async Task<IActionResult> Hoje() => this.Sucesso(await _svc.SobreavisoHojeAsync());

    [HttpPut]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Salvar([FromBody] SobreavisoRequest req)
    {
        await _svc.SalvarSobreavisoAsync(req);
        return this.Sucesso(true, "Sobreaviso registrado.");
    }

    [HttpGet("exportar")]
    public async Task<IActionResult> Exportar([FromQuery] DateOnly de, [FromQuery] DateOnly ate)
        => File(await _svc.SobreavisoExcelAsync(de, ate), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"sobreaviso_{de:yyyyMMdd}_{ate:yyyyMMdd}.xlsx");
}

[ApiController]
[Route("api/fiscalizacoes")]
[Authorize(Policy = PoliticasPjes.Central)]
public class FiscalizacoesController : ControllerBase
{
    private readonly ComunicacaoService _svc;

    public FiscalizacoesController(ComunicacaoService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] DateOnly mes) => this.Sucesso(await _svc.FiscalizacoesAsync(mes));

    [HttpPost]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Lancar([FromBody] FiscalizacaoRequest req) => this.Sucesso(await _svc.LancarFiscalizacaoAsync(req), "Fiscalização lançada.");
}
