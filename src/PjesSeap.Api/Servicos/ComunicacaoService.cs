using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record AvisoDto(int Id, string Texto, DateTime PublicadoEm, string? PublicadoPor, DateTime? ExcluidoEm, string? ExcluidoPor);
public record AvisoRequest(string Texto);
public record AvisoFiltro(string? Busca, DateOnly? De, DateOnly? Ate, bool IncluirExcluidos = false, int Page = 1, int PageSize = 30);
public record SobreavisoDto(int Id, DateOnly Data, string Responsavel, string? Telefone, string? Ocorrencias, string? RegistradoPor, DateTime AtualizadoEm);
public record SobreavisoRequest(DateOnly Data, string Responsavel, string? Telefone, string? Ocorrencias);
public record SobreavisoDiaRequest(DateOnly Data, string? Responsavel, string? Telefone);
/// <summary>Escala de plantonistas do mês inteiro; dia sem responsável fica sem plantonista.</summary>
public record SobreavisoMesRequest(DateOnly Mes, List<SobreavisoDiaRequest> Dias);
public record InformativoDiaDto(DateOnly Data, string? Equipe, string? Responsavel, string? Telefone, bool FimDeSemana);
public record PlantonistaDto(string Responsavel, string? Telefone, int Dias);
/// <summary>Informativo dos plantonistas da Central: calendário do mês com equipe e plantonista de cada dia.</summary>
public record InformativoDto(DateOnly Mes, List<InformativoDiaDto> Dias, List<PlantonistaDto> Plantonistas, DateTime GeradoEm);
/// <param name="Modalidade">Modalidade de lançamento avulso; vazia = fiscalização.</param>
public record FiscalizacaoRequest(DateOnly Data, string Turno, int ServidorId, string Motivo, string? Modalidade = null);

/// <summary>Mural de avisos, sobreaviso da Central e fiscalizações (que geram PJES para os fiscais).</summary>
public class ComunicacaoService
{
    private readonly PjesContext _db;
    private readonly IUsuarioAtual _usuario;
    private readonly EscalaService _escala;
    private readonly ModalidadesService _modalidades;
    private readonly ParametrosPjes _p;

    public ComunicacaoService(PjesContext db, IUsuarioAtual usuario, EscalaService escala, ModalidadesService modalidades, IOptions<ParametrosPjes> p)
    {
        _p = p.Value;
        _db = db;
        _usuario = usuario;
        _escala = escala;
        _modalidades = modalidades;
    }

    // ------------------------------------------------------------------ avisos

    public async Task<PagedResult<AvisoDto>> AvisosAsync(AvisoFiltro f)
    {
        var (page, pageSize) = PagedResult<AvisoDto>.Normalizar(f.Page, f.PageSize);
        var q = _db.Avisos.AsNoTracking().AsQueryable();
        if (!f.IncluirExcluidos) q = q.Where(a => a.ExcluidoEm == null);
        if (!string.IsNullOrWhiteSpace(f.Busca)) q = q.Where(a => EF.Functions.ILike(EF.Functions.Unaccent(a.Texto), EF.Functions.Unaccent($"%{f.Busca.Trim()}%")));
        if (f.De.HasValue) { var ini = f.De.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime(); q = q.Where(a => a.PublicadoEm >= ini); }
        if (f.Ate.HasValue) { var fim = f.Ate.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime(); q = q.Where(a => a.PublicadoEm < fim); }
        var total = await q.CountAsync();
        var itens = await q.OrderByDescending(a => a.PublicadoEm).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(a => new AvisoDto(a.Id, a.Texto, a.PublicadoEm, a.PublicadoPor, a.ExcluidoEm, a.ExcluidoPor)).ToListAsync();
        return new PagedResult<AvisoDto>(itens, page, pageSize, total);
    }

    public async Task<int> PublicarAvisoAsync(AvisoRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Texto)) throw new RegraNegocioException("Escreva o aviso.");
        var a = new Aviso { Texto = req.Texto.Trim(), PublicadoPor = _usuario.Nome };
        _db.Avisos.Add(a);
        await _db.SaveChangesAsync();
        return a.Id;
    }

    public async Task ExcluirAvisoAsync(int id)
    {
        var a = await _db.Avisos.FindAsync(id) ?? throw new NaoEncontradoException("Aviso não encontrado.");
        if (a.ExcluidoEm != null) throw new RegraNegocioException("Este aviso já foi excluído.");
        a.ExcluidoEm = DateTime.UtcNow;
        a.ExcluidoPor = _usuario.Nome;
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ sobreaviso

    public Task<List<SobreavisoDto>> SobreavisosAsync(DateOnly de, DateOnly ate) => _db.Sobreavisos.AsNoTracking()
        .Where(s => s.Data >= de && s.Data <= ate).OrderByDescending(s => s.Data)
        .Select(s => new SobreavisoDto(s.Id, s.Data, s.Responsavel, s.Telefone, s.Ocorrencias, s.RegistradoPor, s.AtualizadoEm)).ToListAsync();

    /// <summary>Quem responde pela Central hoje (portal e início).</summary>
    public Task<SobreavisoDto?> SobreavisoHojeAsync()
    {
        var hoje = Datas.Hoje();
        return _db.Sobreavisos.AsNoTracking().Where(s => s.Data == hoje)
            .Select(s => new SobreavisoDto(s.Id, s.Data, s.Responsavel, s.Telefone, null, null, s.AtualizadoEm)).FirstOrDefaultAsync();
    }

    public async Task SalvarSobreavisoAsync(SobreavisoRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Responsavel)) throw new RegraNegocioException("Informe o responsável pelo sobreaviso.");
        var s = await _db.Sobreavisos.FirstOrDefaultAsync(x => x.Data == req.Data) ?? _db.Sobreavisos.Add(new Sobreaviso { Data = req.Data }).Entity;
        s.Responsavel = req.Responsavel.Trim();
        s.Telefone = string.IsNullOrWhiteSpace(req.Telefone) ? null : req.Telefone.Trim();
        s.Ocorrencias = string.IsNullOrWhiteSpace(req.Ocorrencias) ? null : req.Ocorrencias.Trim();
        s.RegistradoPor = _usuario.Nome;
        s.AtualizadoEm = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    /// <summary>Grava a escala de plantonistas do mês de uma vez. Ocorrências já registradas são mantidas;
    /// um dia só fica sem plantonista se ainda não tiver ocorrências.</summary>
    public async Task<int> SalvarSobreavisoMesAsync(SobreavisoMesRequest req)
    {
        var ini = new DateOnly(req.Mes.Year, req.Mes.Month, 1);
        var fim = ini.AddMonths(1).AddDays(-1);
        if (req.Dias is null || req.Dias.Count == 0) throw new RegraNegocioException("Informe os dias do mês.");
        if (req.Dias.Any(d => d.Data < ini || d.Data > fim)) throw new RegraNegocioException($"Todos os dias devem ser de {ini:MM/yyyy}.");
        if (req.Dias.GroupBy(d => d.Data).Any(g => g.Count() > 1)) throw new RegraNegocioException("Há dias repetidos na escala.");
        if (req.Dias.Any(d => (d.Responsavel?.Trim().Length ?? 0) > 255 || (d.Telefone?.Trim().Length ?? 0) > 30))
            throw new RegraNegocioException("Responsável tem no máximo 255 caracteres e telefone, 30.");

        var existentes = await _db.Sobreavisos.Where(s => s.Data >= ini && s.Data <= fim).ToDictionaryAsync(s => s.Data);
        var alterados = 0;
        foreach (var d in req.Dias)
        {
            var nome = string.IsNullOrWhiteSpace(d.Responsavel) ? null : d.Responsavel.Trim();
            var tel = string.IsNullOrWhiteSpace(d.Telefone) ? null : d.Telefone.Trim();
            existentes.TryGetValue(d.Data, out var s);
            if (nome is null)
            {
                if (s is null) continue;
                if (s.Ocorrencias is not null)
                    throw new RegraNegocioException($"O dia {d.Data:dd/MM} já tem ocorrências do plantão: informe o responsável.");
                _db.Sobreavisos.Remove(s);
                alterados++;
                continue;
            }
            if (s is not null && s.Responsavel == nome && s.Telefone == tel) continue;
            s ??= _db.Sobreavisos.Add(new Sobreaviso { Data = d.Data }).Entity;
            s.Responsavel = nome;
            s.Telefone = tel;
            s.RegistradoPor = _usuario.Nome;
            s.AtualizadoEm = DateTime.UtcNow;
            alterados++;
        }
        await _db.SaveChangesAsync();
        return alterados;
    }

    /// <summary>Equipe do plantão da Central na data, pelo rodízio diário a partir da data de referência.</summary>
    public string? EquipeDoPlantao(DateOnly data)
    {
        var equipes = (_p.PlantaoEquipes ?? "").Trim();
        var pos = equipes.IndexOf((_p.PlantaoReferenciaEquipe ?? "").Trim(), StringComparison.OrdinalIgnoreCase);
        if (equipes.Length == 0 || pos < 0) return null;
        var n = equipes.Length;
        var i = ((pos + (data.DayNumber - _p.PlantaoReferenciaData.DayNumber)) % n + n) % n;
        return equipes[i].ToString();
    }

    public async Task<InformativoDto> InformativoAsync(DateOnly mes)
    {
        var ini = new DateOnly(mes.Year, mes.Month, 1);
        var fim = ini.AddMonths(1).AddDays(-1);
        var regs = await _db.Sobreavisos.AsNoTracking().Where(s => s.Data >= ini && s.Data <= fim)
            .Select(s => new { s.Data, s.Responsavel, s.Telefone }).ToDictionaryAsync(s => s.Data);
        var dias = new List<InformativoDiaDto>();
        for (var d = ini; d <= fim; d = d.AddDays(1))
        {
            regs.TryGetValue(d, out var r);
            dias.Add(new InformativoDiaDto(d, EquipeDoPlantao(d), r?.Responsavel, r?.Telefone,
                d.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday));
        }
        // Plantonistas na ordem em que aparecem no mês; o telefone é o mais recente informado.
        var plantonistas = regs.Values.OrderBy(r => r.Data)
            .GroupBy(r => r.Responsavel, StringComparer.OrdinalIgnoreCase)
            .Select(g => new PlantonistaDto(g.First().Responsavel, g.LastOrDefault(x => x.Telefone != null)?.Telefone, g.Count()))
            .ToList();
        return new InformativoDto(ini, dias, plantonistas, DateTime.UtcNow);
    }

    public async Task<byte[]> SobreavisoExcelAsync(DateOnly de, DateOnly ate)
    {
        using var wb = new ClosedXML.Excel.XLWorkbook();
        var ws = wb.Worksheets.Add("Sobreaviso");
        ws.Cell(1, 1).Value = $"Sobreaviso da Central de Custódia · {de:dd/MM/yyyy} a {ate:dd/MM/yyyy}";
        ws.Cell(1, 1).Style.Font.Bold = true;
        string[] cab = { "Data", "Responsável", "Telefone", "Ocorrências", "Registrado por" };
        for (var i = 0; i < cab.Length; i++) { ws.Cell(3, i + 1).Value = cab[i]; ws.Cell(3, i + 1).Style.Font.Bold = true; }
        var r = 4;
        foreach (var s in (await SobreavisosAsync(de, ate)).OrderBy(s => s.Data))
        {
            ws.Cell(r, 1).Value = s.Data.ToString("dd/MM/yyyy");
            ws.Cell(r, 2).Value = s.Responsavel;
            ws.Cell(r, 3).Value = s.Telefone ?? "";
            ws.Cell(r, 4).Value = s.Ocorrencias ?? "";
            ws.Cell(r, 4).Style.Alignment.WrapText = true;
            ws.Cell(r, 5).Value = s.RegistradoPor ?? "";
            r++;
        }
        ws.Column(4).Width = 90;
        ws.Columns(1, 3).AdjustToContents();
        ws.Column(5).AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ fiscalização e outras modalidades avulsas

    /// <summary>Lançamentos avulsos do mês (fiscalização e modalidades criadas pela Central); modalidade vazia = todas.</summary>
    public async Task<List<EscalaItemDto>> FiscalizacoesAsync(DateOnly mesQualquer, string? modalidade = null)
    {
        var ini = new DateOnly(mesQualquer.Year, mesQualquer.Month, 1);
        var fim = ini.AddMonths(1).AddDays(-1);
        var q = _db.Escalas.AsNoTracking().Where(e => e.Data >= ini && e.Data <= fim
            && _db.Modalidades.Any(m => m.Codigo == e.Tipo && m.Comportamento == Comportamentos.Avulso));
        if (!string.IsNullOrWhiteSpace(modalidade)) q = q.Where(e => e.Tipo == modalidade);
        return (await _escala.Projetar(q).ToListAsync()).OrderByDescending(e => e.Data).ThenBy(e => e.Turno).ThenBy(e => e.Policial).ToList();
    }

    /// <summary>
    /// Lançamento direto pela Central (fiscal de custódia ou modalidade nova): entra na escala como PJES e conta no
    /// ranking, no teto e no pagamento.
    /// </summary>
    public async Task<int> LancarFiscalizacaoAsync(FiscalizacaoRequest req)
    {
        var modalidade = await _modalidades.ExigirAtivaAsync(string.IsNullOrWhiteSpace(req.Modalidade) ? TiposEvento.Fiscalizacao : req.Modalidade, Comportamentos.Avulso);
        if (!Turnos.Todos.Contains(req.Turno)) throw new RegraNegocioException("Turno inválido.");
        if (string.IsNullOrWhiteSpace(req.Motivo))
            throw new RegraNegocioException(modalidade.Codigo == TiposEvento.Fiscalizacao ? "Informe os locais fiscalizados e o resultado." : "Informe o motivo.");
        var nome = await _db.PoliciaisAtivos().Where(s => s.Id == req.ServidorId).Select(s => s.Nome).FirstOrDefaultAsync()
                   ?? throw new RegraNegocioException("Policial não encontrado.");
        if (await _db.Escalas.AnyAsync(e => e.ServidorId == req.ServidorId && e.Data == req.Data && e.Turno == req.Turno && e.Situacao == SituacoesEscala.Escalado))
            throw new RegraNegocioException($"{nome} já está escalado em {req.Data:dd/MM/yyyy} ({req.Turno.ToLower()}).");
        var e = new Escala { Data = req.Data, Turno = req.Turno, Tipo = modalidade.Codigo, ServidorId = req.ServidorId, Motivo = req.Motivo.Trim(), CriadoPor = _usuario.Nome };
        _db.Escalas.Add(e);
        await _db.SaveChangesAsync();
        return e.Id;
    }
}
