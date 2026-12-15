using Microsoft.EntityFrameworkCore;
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
/// <param name="Modalidade">Modalidade de lançamento avulso; vazia = fiscalização.</param>
public record FiscalizacaoRequest(DateOnly Data, string Turno, int ServidorId, string Motivo, string? Modalidade = null);

/// <summary>Mural de avisos, sobreaviso da Central e fiscalizações (que geram PJES para os fiscais).</summary>
public class ComunicacaoService
{
    private readonly PjesContext _db;
    private readonly IUsuarioAtual _usuario;
    private readonly EscalaService _escala;
    private readonly ModalidadesService _modalidades;

    public ComunicacaoService(PjesContext db, IUsuarioAtual usuario, EscalaService escala, ModalidadesService modalidades)
    {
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
