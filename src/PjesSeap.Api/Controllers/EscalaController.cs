using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PjesSeap.Api.Servicos;
using Seap.Compartilhado.Respostas;
using Seap.Compartilhado.Web;

namespace PjesSeap.Api.Controllers;

/// <summary>Políticas do PJES: Central (usuários da Carteira com perfil no PJES) e Portal (policiais com acesso próprio).</summary>
public static class PoliticasPjes
{
    public const string Central = "Central";
    public const string Portal = "Portal";
    public const string Supervisor = "Supervisor";

    public static void Registrar(AuthorizationOptions o)
    {
        Politicas.Registrar(o);
        o.AddPolicy(Central, p => p.RequireAuthenticatedUser().RequireRole("ADMIN", "OPERADOR", "CONSULTA"));
        o.AddPolicy(Portal, p => p.RequireAuthenticatedUser().RequireRole("POLICIAL", "SUPERVISOR").RequireClaim(ClaimsPjes.ServidorId));
        o.AddPolicy(Supervisor, p => p.RequireAuthenticatedUser().RequireRole("SUPERVISOR").RequireClaim(ClaimsPjes.ServidorId));
    }
}

[ApiController]
[Route("api/escala")]
[Authorize(Policy = PoliticasPjes.Central)]
public class EscalaController : ControllerBase
{
    private readonly EscalaService _svc;

    public EscalaController(EscalaService svc) => _svc = svc;

    [HttpGet("dia")]
    public async Task<IActionResult> Dia([FromQuery] DateOnly data) => this.Sucesso(await _svc.DiaAsync(data));

    [HttpGet("parametros")]
    public IActionResult Parametros() => this.Sucesso(_svc.Parametros);

    [HttpGet("candidatos")]
    public async Task<IActionResult> Candidatos([FromQuery] CandidatosFiltro f) => this.Sucesso(await _svc.CandidatosAsync(f));

    [HttpPost]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Escalar([FromBody] EscalarRequest req)
    {
        var ids = await _svc.EscalarAsync(req);
        return this.Sucesso(ids, ids.Count == 1 ? "Policial escalado." : $"{ids.Count} policiais escalados.");
    }

    [HttpPost("vagas")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Vagas([FromBody] VagasRequest req)
    {
        var ids = await _svc.AbrirVagasAsync(req);
        return this.Sucesso(ids, ids.Count == 1 ? "Vaga emergencial aberta." : $"{ids.Count} vagas emergenciais abertas.");
    }

    [HttpPut("vagas/ativacao")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> AtivarVagas([FromBody] AtivarVagasRequest req)
    {
        var n = await _svc.AtivarVagasAsync(req);
        return this.Sucesso(n, req.Ativa ? $"{n} vaga(s) emergencial(is) visível(is) para os policiais." : $"{n} vaga(s) emergencial(is) ocultada(s).");
    }

    [HttpPost("{id:int}/ocorrencia")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Ocorrencia(int id, [FromBody] OcorrenciaRequest req)
        => this.Sucesso(await _svc.OcorrenciaAsync(id, req), "Escala atualizada. O registro anterior continua no histórico.");

    [HttpPost("publicacoes")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Publicar([FromBody] PublicarRequest req)
    {
        await _svc.PublicarAsync(req);
        return this.Sucesso(true, "Escala publicada para os policiais.");
    }

    [HttpDelete("publicacoes")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Despublicar([FromQuery] DateOnly data, [FromQuery] string tipo)
    {
        await _svc.DespublicarAsync(data, tipo);
        return this.Sucesso(true, "Publicação desfeita: os policiais deixam de ver esta escala.");
    }

    [HttpGet("disponibilidades")]
    public async Task<IActionResult> Disponibilidades([FromQuery] DisponibilidadeFiltro f) => this.Sucesso(await _svc.DisponibilidadesAsync(f));

    [HttpGet("policial/{servidorId:int}")]
    public async Task<IActionResult> Extrato(int servidorId, [FromQuery] DateOnly de, [FromQuery] DateOnly ate)
        => this.Sucesso(await _svc.ExtratoAsync(servidorId, de, ate));

    [HttpGet("custodia/{custodiaId:int}")]
    public async Task<IActionResult> Custodia(int custodiaId) => this.Sucesso(await _svc.HistoricoCustodiaAsync(custodiaId));
}

[ApiController]
[Route("api/cotas")]
[Authorize(Policy = PoliticasPjes.Central)]
public class CotasController : ControllerBase
{
    private readonly CotasService _svc;

    public CotasController(CotasService svc) => _svc = svc;

    [HttpGet]
    public async Task<IActionResult> Resumo([FromQuery] DateOnly mes) => this.Sucesso(await _svc.ResumoAsync(mes));

    [HttpPut]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Salvar([FromBody] CotaRequest req)
    {
        await _svc.SalvarCotaAsync(req);
        return this.Sucesso(true, "Cota atualizada.");
    }

    [HttpPost("copiar")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Copiar([FromBody] CopiarCotasRequest req)
    {
        var n = await _svc.CopiarAsync(req);
        return this.Sucesso(n, $"{n} cota(s) copiada(s).");
    }

    [HttpPut("teto")]
    [Authorize(Policy = Politicas.Gestao)]
    public async Task<IActionResult> Teto([FromBody] TetoRequest req)
    {
        await _svc.SalvarTetoAsync(req);
        return this.Sucesso(true, "Teto do mês atualizado.");
    }
}

[ApiController]
[Route("api/reforcos")]
[Authorize(Policy = PoliticasPjes.Central)]
public class ReforcosController : ControllerBase
{
    private readonly CotasService _svc;

    private readonly RelatoriosService _relatorios;

    public ReforcosController(CotasService svc, RelatoriosService relatorios)
    {
        _svc = svc;
        _relatorios = relatorios;
    }

    [HttpGet]
    public async Task<IActionResult> Listar([FromQuery] DateOnly mes, [FromQuery] int? unidadeId) => this.Sucesso(await _svc.ReforcosAsync(mes, unidadeId));

    [HttpGet("relatorio")]
    public async Task<IActionResult> Relatorio([FromQuery] DateOnly de, [FromQuery] DateOnly ate, [FromQuery] int? unidadeId)
        => this.Sucesso(await _relatorios.RelatorioReforcosAsync(de, ate, unidadeId));

    [HttpGet("exportar")]
    public async Task<IActionResult> Exportar([FromQuery] DateOnly de, [FromQuery] DateOnly ate, [FromQuery] int? unidadeId)
        => File(await _relatorios.ReforcosExcelAsync(de, ate, unidadeId), ArquivosRelatorio.Xlsx, ArquivosRelatorio.NomeReforcos(de, ate));

    [HttpPost]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Lancar([FromBody] ReforcoRequest req) => this.Sucesso(await _svc.LancarReforcoAsync(req, null), "Reforço lançado.");

    [HttpPost("{id:int}/cancelamento")]
    [Authorize(Policy = Politicas.Lancamento)]
    public async Task<IActionResult> Cancelar(int id, [FromBody] CancelarReforcoRequest req)
    {
        await _svc.CancelarReforcoAsync(id, req, null);
        return this.Sucesso(true, "Reforço cancelado. O registro continua no histórico.");
    }
}

[ApiController]
[Route("api/portal")]
[Authorize(Policy = PoliticasPjes.Portal)]
public class PortalController : ControllerBase
{
    private readonly PortalService _svc;
    private readonly AcessoPolicialService _acesso;
    private readonly CotasService _cotas;
    private readonly PoliciaisService _policiais;
    private readonly RelatoriosService _relatorios;

    public PortalController(PortalService svc, AcessoPolicialService acesso, CotasService cotas, PoliciaisService policiais, RelatoriosService relatorios)
    {
        _svc = svc;
        _acesso = acesso;
        _cotas = cotas;
        _policiais = policiais;
        _relatorios = relatorios;
    }

    private int Eu => User.ServidorLogado() ?? throw new Seap.Compartilhado.Acesso.AcessoNegadoException("Sessão inválida.");

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("login-portal")]
    public async Task<IActionResult> Login([FromBody] LoginPolicialRequest req) => this.Sucesso(await _acesso.EntrarAsync(req), "Login realizado com sucesso.");

    [HttpPost("primeiro-acesso")]
    [AllowAnonymous]
    [EnableRateLimiting("primeiro-acesso")]
    public async Task<IActionResult> PrimeiroAcesso([FromBody] PrimeiroAcessoRequest req)
        => this.Sucesso(await _acesso.PrimeiroAcessoAsync(req), "Senha criada. Bem-vindo ao PJES.");

    [HttpPost("senha")]
    [EnableRateLimiting("senha")]
    public async Task<IActionResult> Senha([FromBody] SenhaPolicialRequest req)
    {
        await _acesso.AlterarSenhaAsync(Eu, req);
        return this.Sucesso(true, "Senha alterada.");
    }

    [HttpGet("inicio")]
    public async Task<IActionResult> Inicio() => this.Sucesso(await _svc.InicioAsync(Eu));

    [HttpGet("opcoes")]
    public async Task<IActionResult> Opcoes() => this.Sucesso(await _svc.OpcoesAsync());

    [HttpGet("disponibilidades")]
    public async Task<IActionResult> Disponibilidades() => this.Sucesso(await _svc.DisponibilidadesAsync(Eu));

    [HttpPut("disponibilidades")]
    public async Task<IActionResult> SalvarDisponibilidades([FromBody] SalvarDisponibilidadesRequest req)
    {
        var r = await _svc.SalvarDisponibilidadesAsync(Eu, req);
        return this.Sucesso(r, "Datas salvas.");
    }

    [HttpGet("escalas")]
    public async Task<IActionResult> Escalas([FromQuery] DateOnly de, [FromQuery] DateOnly ate) => this.Sucesso(await _svc.MinhasEscalasAsync(Eu, de, ate));

    [HttpGet("escala-publicada")]
    public async Task<IActionResult> EscalaPublicada([FromQuery] DateOnly data) => this.Sucesso(await _svc.EscalaPublicadaAsync(Eu, data));

    [HttpGet("vagas")]
    public async Task<IActionResult> Vagas() => this.Sucesso(await _svc.VagasAsync(Eu));

    [HttpGet("avisos")]
    public async Task<IActionResult> Avisos([FromQuery] AvisoFiltro f, [FromServices] ComunicacaoService com)
        => this.Sucesso(await com.AvisosAsync(f with { IncluirExcluidos = false }));

    [HttpGet("sobreaviso")]
    public async Task<IActionResult> Sobreaviso([FromServices] ComunicacaoService com) => this.Sucesso(await com.SobreavisoHojeAsync());

    [HttpGet("informativo")]
    public async Task<IActionResult> Informativo([FromQuery] DateOnly mes, [FromServices] ComunicacaoService com) => this.Sucesso(await com.InformativoAsync(mes));

    [HttpPost("vagas/{id:int}/assumir")]
    public async Task<IActionResult> Assumir(int id)
    {
        await _svc.AssumirVagaAsync(Eu, id);
        return this.Sucesso(true, "Vaga assumida: você está na escala.");
    }

    [HttpPut("custodias/{custodiaId:int}/setor")]
    public async Task<IActionResult> Setor(int custodiaId, [FromBody] SetorRequest req)
    {
        await _svc.InformarSetorAsync(Eu, custodiaId, req);
        return this.Sucesso(true, "Setor atualizado. A Central já vê a mudança.");
    }

    // ---- supervisor da unidade: reforços

    private async Task<int> UnidadeSupervisorAsync() => await _acesso.UnidadeSupervisorAsync(Eu)
        ?? throw new RegraNegocioException("Você não é supervisor de nenhuma unidade.");

    [HttpGet("reforcos")]
    [Authorize(Policy = PoliticasPjes.Supervisor)]
    public async Task<IActionResult> Reforcos([FromQuery] DateOnly mes)
    {
        var unidade = await UnidadeSupervisorAsync();
        var resumo = await _cotas.ResumoAsync(mes);
        var cota = resumo.Unidades.FirstOrDefault(u => u.UnidadeId == unidade);
        return this.Sucesso(new { Unidade = unidade, Cota = cota?.Cota ?? 0, Usadas = cota?.Usadas ?? 0, Saldo = cota?.Saldo ?? 0,
            Reforcos = await _cotas.ReforcosAsync(mes, unidade) });
    }

    [HttpGet("reforcos/relatorio")]
    [Authorize(Policy = PoliticasPjes.Supervisor)]
    public async Task<IActionResult> RelatorioReforcos([FromQuery] DateOnly de, [FromQuery] DateOnly ate)
        => this.Sucesso(await _relatorios.RelatorioReforcosAsync(de, ate, await UnidadeSupervisorAsync()));

    [HttpGet("reforcos/exportar")]
    [Authorize(Policy = PoliticasPjes.Supervisor)]
    public async Task<IActionResult> ExportarReforcos([FromQuery] DateOnly de, [FromQuery] DateOnly ate)
        => File(await _relatorios.ReforcosExcelAsync(de, ate, await UnidadeSupervisorAsync()), ArquivosRelatorio.Xlsx, ArquivosRelatorio.NomeReforcos(de, ate));

    [HttpGet("policiais")]
    [Authorize(Policy = PoliticasPjes.Supervisor)]
    public async Task<IActionResult> Policiais([FromQuery] string? termo) => this.Sucesso(await _policiais.BuscarAsync(termo ?? ""));

    [HttpPost("reforcos")]
    [Authorize(Policy = PoliticasPjes.Supervisor)]
    public async Task<IActionResult> LancarReforco([FromBody] ReforcoRequest req)
        => this.Sucesso(await _cotas.LancarReforcoAsync(req, await UnidadeSupervisorAsync()), "Reforço lançado.");

    [HttpPost("reforcos/{id:int}/cancelamento")]
    [Authorize(Policy = PoliticasPjes.Supervisor)]
    public async Task<IActionResult> CancelarReforco(int id, [FromBody] CancelarReforcoRequest req)
    {
        await _cotas.CancelarReforcoAsync(id, req, await UnidadeSupervisorAsync());
        return this.Sucesso(true, "Reforço cancelado. O registro continua no histórico.");
    }
}

/// <summary>Tipo e nome dos arquivos de relatório baixados.</summary>
public static class ArquivosRelatorio
{
    public const string Xlsx = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    /// <summary>O nome leva o período e a data e hora do download.</summary>
    public static string NomeReforcos(DateOnly de, DateOnly ate) => $"pjes_reforcos_{de:yyyy-MM-dd}_a_{ate:yyyy-MM-dd}_gerado_{Datas.Agora():yyyyMMdd_HHmm}.xlsx";
}
