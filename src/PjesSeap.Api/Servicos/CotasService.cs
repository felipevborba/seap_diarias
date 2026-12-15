using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record CotaUnidadeDto(int UnidadeId, string Unidade, int Cota, int Usadas, int Saldo);
public record ResumoMesDto(DateOnly Mes, int Teto, bool TetoPadrao, int Custodia, int Apresentacao, int Reforco, int Total, int Saldo,
    int ServicoOrdinario, List<CotaUnidadeDto> Unidades);
public record CotaRequest(DateOnly Mes, int UnidadeId, int Reforco);
public record CopiarCotasRequest(DateOnly De, DateOnly Para);
public record TetoRequest(DateOnly Mes, int Quantidade);

public record ReforcoRequest(DateOnly Data, string Turno, int UnidadeId, string TipoReforco, string Motivo, int ServidorId);
public record CancelarReforcoRequest(string Motivo);

/// <summary>
/// Cotas mensais de reforço por unidade, teto de PJES da SEAP no mês e lançamento de reforços (supervisor da unidade
/// ou Central). Conta só o que está ESCALADO; o serviço ordinário da Central não entra no teto (não gera pagamento).
/// </summary>
public class CotasService
{
    private readonly PjesContext _db;
    private readonly IUsuarioAtual _usuario;
    private readonly ParametrosPjes _p;
    private readonly EscalaService _escala;

    public CotasService(PjesContext db, IUsuarioAtual usuario, IOptions<ParametrosPjes> p, EscalaService escala)
    {
        _db = db;
        _usuario = usuario;
        _p = p.Value;
        _escala = escala;
    }

    public static DateOnly InicioMes(DateOnly d) => new(d.Year, d.Month, 1);

    private IQueryable<Escala> PagasNoMes(DateOnly mes)
    {
        var fim = mes.AddMonths(1).AddDays(-1);
        return _db.Escalas.Where(e => e.Data >= mes && e.Data <= fim && e.ServidorId != null && e.Situacao == SituacoesEscala.Escalado
                                      && !_db.Policiais.Any(p => p.ServidorId == e.ServidorId && p.ServicoOrdinario));
    }

    private Task<int> UsadasAsync(int unidadeId, DateOnly mes) =>
        PagasNoMes(mes).CountAsync(e => e.Tipo == TiposEvento.Reforco && e.UnidadeId == unidadeId);

    public async Task<ResumoMesDto> ResumoAsync(DateOnly mesQualquer)
    {
        var mes = InicioMes(mesQualquer);
        var fim = mes.AddMonths(1).AddDays(-1);
        var teto = await _db.TetosMensais.AsNoTracking().FirstOrDefaultAsync(t => t.Mes == mes);
        var porTipo = await PagasNoMes(mes).GroupBy(e => e.Tipo).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
        var ordinario = await _db.Escalas.CountAsync(e => e.Data >= mes && e.Data <= fim && e.Situacao == SituacoesEscala.Escalado
                                                          && _db.Policiais.Any(p => p.ServidorId == e.ServidorId && p.ServicoOrdinario));
        // Unidade da Carteira (id positivo) ou unidade do legado ainda sem correspondência (pjes.local, id negativo).
        var usadas = (await PagasNoMes(mes).Where(e => e.Tipo == TiposEvento.Reforco)
                .GroupBy(e => new { e.UnidadeId, e.LocalId }).Select(g => new { g.Key.UnidadeId, g.Key.LocalId, N = g.Count() }).ToListAsync())
            .GroupBy(x => x.UnidadeId ?? -x.LocalId!.Value).ToDictionary(g => g.Key, g => g.Sum(x => x.N));
        var cotas = (await _db.Cotas.AsNoTracking().Where(c => c.Mes == mes).ToListAsync())
            .ToDictionary(c => c.UnidadeId ?? -c.LocalId!.Value, c => c.Reforco);
        var ids = cotas.Keys.Union(usadas.Keys).ToList();
        var nomes = await _db.Unidades.AsNoTracking().Where(u => ids.Contains(u.Id))
            .Select(u => new { u.Id, Nome = u.Sigla != null && u.Sigla != "" ? u.Sigla + " - " + u.Nome : u.Nome }).ToDictionaryAsync(u => u.Id, u => u.Nome);
        var locais = ids.Where(i => i < 0).Select(i => -i).ToList();
        foreach (var l in await _db.Locais.AsNoTracking().Where(l => locais.Contains(l.Id)).Select(l => new { l.Id, l.Nome }).ToListAsync())
            nomes[-l.Id] = l.Nome;
        var unidades = ids.Select(id =>
        {
            var cota = cotas.GetValueOrDefault(id);
            var n = usadas.GetValueOrDefault(id);
            return new CotaUnidadeDto(id, nomes.GetValueOrDefault(id) ?? "?", cota, n, cota - n);
        }).OrderBy(u => u.Unidade).ToList();

        var total = porTipo.Values.Sum();
        var valorTeto = teto?.Quantidade ?? _p.TetoSeapPadrao;
        return new ResumoMesDto(mes, valorTeto, teto == null, porTipo.GetValueOrDefault(TiposEvento.Custodia),
            porTipo.GetValueOrDefault(TiposEvento.Apresentacao), porTipo.GetValueOrDefault(TiposEvento.Reforco), total, valorTeto - total, ordinario, unidades);
    }

    public async Task SalvarCotaAsync(CotaRequest req)
    {
        var mes = InicioMes(req.Mes);
        if (req.Reforco < 0) throw new RegraNegocioException("A cota não pode ser negativa.");
        if (!await _db.Unidades.AnyAsync(u => u.Id == req.UnidadeId)) throw new RegraNegocioException("Unidade não encontrada.");
        var usadas = await UsadasAsync(req.UnidadeId, mes);
        if (req.Reforco < usadas) throw new RegraNegocioException($"A unidade já usou {usadas} reforços neste mês: a cota não pode ser menor.");
        var c = await _db.Cotas.FirstOrDefaultAsync(x => x.Mes == mes && x.UnidadeId == req.UnidadeId);
        if (c == null) _db.Cotas.Add(new Cota { Mes = mes, UnidadeId = req.UnidadeId, Reforco = req.Reforco });
        else c.Reforco = req.Reforco;
        await _db.SaveChangesAsync();
    }

    /// <summary>Copia as cotas de um mês para outro (só as unidades que ainda não têm cota no destino).</summary>
    public async Task<int> CopiarAsync(CopiarCotasRequest req)
    {
        var de = InicioMes(req.De);
        var para = InicioMes(req.Para);
        if (de == para) throw new RegraNegocioException("Escolha meses diferentes.");
        var existentes = await _db.Cotas.Where(c => c.Mes == para).Select(c => c.UnidadeId).ToListAsync();
        var novas = await _db.Cotas.AsNoTracking().Where(c => c.Mes == de && !existentes.Contains(c.UnidadeId))
            .Select(c => new Cota { Mes = para, UnidadeId = c.UnidadeId, Reforco = c.Reforco }).ToListAsync();
        _db.Cotas.AddRange(novas);
        await _db.SaveChangesAsync();
        return novas.Count;
    }

    public async Task SalvarTetoAsync(TetoRequest req)
    {
        if (req.Quantidade < 0) throw new RegraNegocioException("O teto não pode ser negativo.");
        var mes = InicioMes(req.Mes);
        var t = await _db.TetosMensais.FindAsync(mes);
        if (t == null) _db.TetosMensais.Add(new TetoMensal { Mes = mes, Quantidade = req.Quantidade });
        else t.Quantidade = req.Quantidade;
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ reforços

    public Task<List<EscalaItemDto>> ReforcosAsync(DateOnly mesQualquer, int? unidadeId)
    {
        var mes = InicioMes(mesQualquer);
        return ReforcosPeriodoAsync(mes, mes.AddMonths(1).AddDays(-1), unidadeId);
    }

    /// <summary>Período máximo dos relatórios de reforço (um ano, com folga para um mês a mais).</summary>
    public const int DiasMaximoRelatorio = 400;

    /// <summary>Reforços (inclusive cancelados) de um período, da unidade ou de todas (Central).</summary>
    public async Task<List<EscalaItemDto>> ReforcosPeriodoAsync(DateOnly de, DateOnly ate, int? unidadeId)
    {
        if (ate < de || ate.DayNumber - de.DayNumber > DiasMaximoRelatorio)
            throw new RegraNegocioException($"Período inválido: a data final deve ser igual ou posterior à inicial, em até {DiasMaximoRelatorio} dias.");
        var q = _db.Escalas.AsNoTracking().Where(e => e.Tipo == TiposEvento.Reforco && e.Data >= de && e.Data <= ate);
        if (unidadeId.HasValue) q = q.Where(e => e.UnidadeId == unidadeId);
        return (await _escala.Projetar(q).ToListAsync()).OrderByDescending(e => e.Data).ThenBy(e => e.Turno).ThenBy(e => e.Policial).ToList();
    }

    /// <param name="unidadePermitida">Supervisor: só a própria unidade. Central: nulo (qualquer unidade).</param>
    public async Task<int> LancarReforcoAsync(ReforcoRequest req, int? unidadePermitida)
    {
        if (unidadePermitida.HasValue && req.UnidadeId != unidadePermitida) throw new RegraNegocioException("Você só lança reforços da sua unidade.");
        if (!Turnos.Todos.Contains(req.Turno)) throw new RegraNegocioException("Turno inválido.");
        if (!TiposReforco.Todos.Contains(req.TipoReforco)) throw new RegraNegocioException("Tipo de reforço inválido.");
        var modalidade = await _db.Modalidades.AsNoTracking().FirstOrDefaultAsync(m => m.Codigo == TiposEvento.Reforco);
        if (modalidade is { Ativa: false }) throw new RegraNegocioException($"A modalidade {modalidade.Nome} está desativada. Fale com o administrador do PJES.");
        if (string.IsNullOrWhiteSpace(req.Motivo)) throw new RegraNegocioException("Informe o motivo do reforço.");
        // Supervisor só lança de hoje em diante (pedido da Central, 02/12/2026); a Central pode lançar datas passadas
        // para corrigir. Cancelar continua livre em qualquer data.
        if (unidadePermitida.HasValue && req.Data < Datas.Hoje())
            throw new RegraNegocioException("O supervisor lança reforços de hoje em diante. Para uma data passada, procure a Central de Custódia.");
        var mes = InicioMes(req.Data);
        var cota = await _db.Cotas.Where(c => c.Mes == mes && c.UnidadeId == req.UnidadeId).Select(c => (int?)c.Reforco).FirstOrDefaultAsync() ?? 0;
        var usadas = await UsadasAsync(req.UnidadeId, mes);
        if (usadas >= cota)
            throw new RegraNegocioException(cota == 0 ? $"A unidade não tem cota de reforço em {req.Data:MM/yyyy}. Procure a Central." : $"A cota de {cota} reforços da unidade em {req.Data:MM/yyyy} já foi usada.");

        var policial = await _db.PoliciaisAtivos().Where(s => s.Id == req.ServidorId).Select(s => s.Nome).FirstOrDefaultAsync()
                       ?? throw new RegraNegocioException("Policial não encontrado.");
        if (await _db.Bloqueios.AnyAsync(b => b.ServidorId == req.ServidorId && b.LiberadoEm == null && b.Inicio <= req.Data && b.Fim >= req.Data))
            throw new RegraNegocioException($"{policial} está bloqueado em {req.Data:dd/MM/yyyy}.");
        if (await _db.Escalas.AnyAsync(e => e.ServidorId == req.ServidorId && e.Data == req.Data && e.Turno == req.Turno && e.Situacao == SituacoesEscala.Escalado))
            throw new RegraNegocioException($"{policial} já está escalado em {req.Data:dd/MM/yyyy} ({req.Turno.ToLower()}).");

        var e = new Escala
        {
            Data = req.Data, Turno = req.Turno, Tipo = TiposEvento.Reforco, UnidadeId = req.UnidadeId, ServidorId = req.ServidorId,
            TipoReforco = req.TipoReforco, Motivo = req.Motivo.Trim(), CriadoPor = _usuario.Nome
        };
        _db.Escalas.Add(e);
        await _db.SaveChangesAsync();
        return e.Id;
    }

    public async Task CancelarReforcoAsync(int id, CancelarReforcoRequest req, int? unidadePermitida)
    {
        var e = await _db.Escalas.FirstOrDefaultAsync(x => x.Id == id && x.Tipo == TiposEvento.Reforco)
                ?? throw new NaoEncontradoException("Reforço não encontrado.");
        if (unidadePermitida.HasValue && e.UnidadeId != unidadePermitida) throw new RegraNegocioException("Você só cancela reforços da sua unidade.");
        if (e.Situacao != SituacoesEscala.Escalado) throw new RegraNegocioException("Este reforço já foi cancelado.");
        if (string.IsNullOrWhiteSpace(req.Motivo)) throw new RegraNegocioException("Informe o motivo do cancelamento.");
        e.Situacao = SituacoesEscala.Cancelado;
        e.Motivo = $"{e.Motivo} | Cancelado: {req.Motivo.Trim()}";
        e.AlteradoEm = DateTime.UtcNow;
        e.AlteradoPor = _usuario.Nome;
        await _db.SaveChangesAsync();
    }
}
