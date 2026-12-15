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

    [HttpGet("gerencial")]
    public async Task<IActionResult> Gerencial([FromQuery] GerencialFiltro f) => this.Sucesso(await _svc.GerencialAsync(f));

    [HttpGet("gerencial/exportar")]
    public async Task<IActionResult> GerencialExportar([FromQuery] GerencialFiltro f)
        => File(await _svc.GerencialExcelAsync(f), Xlsx, $"pjes_gerencial_{f.De:yyyy-MM-dd}_a_{f.Ate:yyyy-MM-dd}_gerado_{Datas.Agora():yyyyMMdd_HHmm}.xlsx");

    /// <summary>Arquivo de frequências para a SAD (layout do modelo de 10/11/2026).</summary>
    [HttpGet("sad")]
    public async Task<IActionResult> Sad([FromQuery] DateOnly mes) => File(await _svc.SadAsync(mes), Xlsx, $"pjes_frequencias_sad_{mes:yyyy_MM}.xlsx");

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

    [HttpGet("informativo")]
    public async Task<IActionResult> Informativo([FromQuery] DateOnly mes) => this.Sucesso(await _svc.InformativoAsync(mes));

    [HttpPut("mes")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> SalvarMes([FromBody] SobreavisoMesRequest req)
    {
        var n = await _svc.SalvarSobreavisoMesAsync(req);
        return this.Sucesso(n, n == 0 ? "Nenhuma alteração na escala de plantonistas." : $"Escala de plantonistas salva ({n} dia(s) alterado(s)).");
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
    public async Task<IActionResult> Listar([FromQuery] DateOnly mes, [FromQuery] string? modalidade) => this.Sucesso(await _svc.FiscalizacoesAsync(mes, modalidade));

    [HttpPost]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Lancar([FromBody] FiscalizacaoRequest req) => this.Sucesso(await _svc.LancarFiscalizacaoAsync(req), "PJES lançado.");
}

[ApiController]
[Route("api/gerencias")]
[Authorize(Policy = PoliticasPjes.Central)]
public class GerenciasController : ControllerBase
{
    private readonly GerenciasService _svc;

    public GerenciasController(GerenciasService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Listar() => this.Sucesso(await _svc.ListarAsync());

    [HttpPost]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Criar([FromBody] GerenciaRequest req) => this.Sucesso(await _svc.SalvarAsync(null, req), "Gerência cadastrada.");

    [HttpPut("{id:int}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Salvar(int id, [FromBody] GerenciaRequest req) => this.Sucesso(await _svc.SalvarAsync(id, req), "Gerência atualizada.");

    [HttpDelete("{id:int}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Excluir(int id)
    {
        await _svc.ExcluirAsync(id);
        return this.Sucesso(true, "Gerência excluída.");
    }
}

[ApiController]
[Route("api/modalidades")]
[Authorize]
public class ModalidadesController : ControllerBase
{
    private readonly ModalidadesService _svc;

    public ModalidadesController(ModalidadesService svc) => _svc = svc;

    /// <summary>Lista para rótulos e filtros: Central e portal.</summary>
    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] bool somenteAtivas = false) => this.Sucesso(await _svc.ListarAsync(somenteAtivas));

    [HttpPost]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Criar([FromBody] ModalidadeRequest req) => this.Sucesso(await _svc.CriarAsync(req), "Modalidade criada.");

    [HttpPut("{codigo}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Salvar(string codigo, [FromBody] ModalidadeRequest req)
    {
        await _svc.SalvarAsync(codigo, req);
        return this.Sucesso(true, "Modalidade atualizada.");
    }

    [HttpGet("valores")]
    [Authorize(Policy = PoliticasPjes.Central)]
    public async Task<IActionResult> Valores() => this.Sucesso(await _svc.ValoresAsync());

    [HttpPost("valores")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> CriarValor([FromBody] ValorRequest req) => this.Sucesso(await _svc.CriarValorAsync(req), "Valor cadastrado.");

    [HttpDelete("valores/{id:int}")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> ExcluirValor(int id)
    {
        await _svc.ExcluirValorAsync(id);
        return this.Sucesso(true, "Valor excluído.");
    }
}
