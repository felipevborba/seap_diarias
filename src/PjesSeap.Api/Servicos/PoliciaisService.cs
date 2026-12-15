using Microsoft.EntityFrameworkCore;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Modelos;
using Seap.Compartilhado.Respostas;
using Seap.Compartilhado.Seguranca;

namespace PjesSeap.Api.Servicos;

public record PolicialResumoDto(int Id, string Nome, string? Matricula, string? Unidade, string? Plantao, bool Bloqueado);
public record PolicialListaDto(int Id, string Nome, string? Matricula, string? Cpf, string? Unidade, string? Plantao,
    bool ServicoOrdinario, string? Telefone, DateOnly? BloqueadoAte);
public record PolicialDto(int Id, string Nome, string? Matricula, string? Cpf, string? Unidade, string? Celular, string? Plantao,
    bool ServicoOrdinario, string? Telefone, string? Observacao, DateOnly? BloqueadoAte, List<BloqueioDto> Bloqueios,
    bool NaCarteira, DateOnly? DataNascimento);
public record PolicialRequest(string? Plantao, bool ServicoOrdinario, string? Telefone, string? Observacao, DateOnly? DataNascimento = null);
public record ServidorCandidatoDto(int Id, string Nome, string? Cpf, string? Matricula, string? Unidade);
public record PolicialFiltro(string? Busca, string? Plantao, int? UnidadeId, bool SomenteBloqueados = false, int Page = 1, int PageSize = 20);

public record BloqueioDto(int Id, int ServidorId, string Policial, string? Matricula, string Motivo, DateOnly Inicio, DateOnly Fim, int Dias,
    string Origem, bool Vigente, DateTime CriadoEm, string? CriadoPor, DateTime? LiberadoEm, string? LiberadoPor, string? MotivoLiberacao);
public record BloqueioRequest(int ServidorId, string Motivo, DateOnly Inicio, int Dias);
public record LiberarBloqueioRequest(string Motivo);
public record BloqueioFiltro(string? Busca, bool SomenteVigentes = false, DateOnly? De = null, DateOnly? Ate = null, int Page = 1, int PageSize = 20);

/// <summary>
/// Policiais no PJES: servidores ligados ao cadastro de policiais da Carteira (sincronizado pelas Diárias),
/// com os dados próprios do PJES (plantão, serviço ordinário) e os bloqueios.
/// </summary>
public class PoliciaisService
{
    private readonly PjesContext _db;
    private readonly IUsuarioAtual _usuario;

    public PoliciaisService(PjesContext db, IUsuarioAtual usuario)
    {
        _db = db;
        _usuario = usuario;
    }

    private IQueryable<Servidor> Policiais() => _db.PoliciaisAtivos();

    private static IQueryable<Servidor> Filtrar(IQueryable<Servidor> q, string? busca)
    {
        if (string.IsNullOrWhiteSpace(busca)) return q;
        var termo = $"%{busca.Trim()}%";
        var digitos = CifraDelphi.SomenteDigitos(busca);
        return q.Where(s => EF.Functions.ILike(EF.Functions.Unaccent(s.Nome), EF.Functions.Unaccent(termo))
                            || EF.Functions.ILike(s.Matricula ?? "", termo)
                            || EF.Functions.ILike(s.MatriculaAntiga ?? "", termo)
                            || (digitos.Length >= 3 && ((s.Cpf ?? "").Contains(digitos) || (s.Matricula ?? "").Replace("/", "").Contains(digitos))));
    }

    public async Task<List<PolicialResumoDto>> BuscarAsync(string termo)
    {
        var hoje = Datas.Hoje();
        return await Filtrar(Policiais().AsNoTracking(), termo).OrderBy(s => s.Nome).Take(20)
            .Select(s => new PolicialResumoDto(s.Id, s.Nome, s.Matricula, s.Unidade != null ? s.Unidade.Sigla ?? s.Unidade.Nome : null,
                _db.Policiais.Where(p => p.ServidorId == s.Id).Select(p => p.Plantao).FirstOrDefault(),
                _db.Bloqueios.Any(b => b.ServidorId == s.Id && b.LiberadoEm == null && b.Inicio <= hoje && b.Fim >= hoje)))
            .ToListAsync();
    }

    public async Task<PagedResult<PolicialListaDto>> ListarAsync(PolicialFiltro f)
    {
        var (page, pageSize) = PagedResult<PolicialListaDto>.Normalizar(f.Page, f.PageSize);
        var hoje = Datas.Hoje();
        var q = Filtrar(Policiais().AsNoTracking(), f.Busca);
        if (f.UnidadeId.HasValue) q = q.Where(s => s.UnidadeId == f.UnidadeId);
        if (!string.IsNullOrWhiteSpace(f.Plantao))
            q = f.Plantao == "SEM"
                ? q.Where(s => !_db.Policiais.Any(p => p.ServidorId == s.Id && p.Plantao != null))
                : q.Where(s => _db.Policiais.Any(p => p.ServidorId == s.Id && p.Plantao == f.Plantao));
        if (f.SomenteBloqueados)
            q = q.Where(s => _db.Bloqueios.Any(b => b.ServidorId == s.Id && b.LiberadoEm == null && b.Inicio <= hoje && b.Fim >= hoje));

        var total = await q.CountAsync();
        var itens = await q.OrderBy(s => s.Nome).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(s => new
            {
                s.Id, s.Nome, s.Matricula, s.Cpf,
                Unidade = s.Unidade != null ? s.Unidade.Sigla ?? s.Unidade.Nome : null,
                Pjes = _db.Policiais.FirstOrDefault(p => p.ServidorId == s.Id),
                Ate = _db.Bloqueios.Where(b => b.ServidorId == s.Id && b.LiberadoEm == null && b.Inicio <= hoje && b.Fim >= hoje)
                    .Max(b => (DateOnly?)b.Fim)
            }).ToListAsync();
        return new PagedResult<PolicialListaDto>(itens.Select(x => new PolicialListaDto(x.Id, x.Nome, x.Matricula, x.Cpf, x.Unidade,
            x.Pjes?.Plantao, x.Pjes?.ServicoOrdinario ?? false, x.Pjes?.Telefone, x.Ate)).ToList(), page, pageSize, total);
    }

    public async Task<PolicialDto> ObterAsync(int id)
    {
        var s = await Policiais().AsNoTracking().Include(x => x.Unidade).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new NaoEncontradoException("Policial não encontrado.");
        var pjes = await _db.Policiais.AsNoTracking().FirstOrDefaultAsync(p => p.ServidorId == id);
        var hoje = Datas.Hoje();
        var bloqueios = await ConsultarBloqueios(_db.Bloqueios.Where(b => b.ServidorId == id), hoje).ToListAsync();
        return new PolicialDto(s.Id, s.Nome, s.Matricula, s.Cpf, s.Unidade != null ? s.Unidade.Sigla ?? s.Unidade.Nome : null, s.Celular,
            pjes?.Plantao, pjes?.ServicoOrdinario ?? false, pjes?.Telefone, pjes?.Observacao,
            bloqueios.Where(b => b.Vigente && b.Inicio <= hoje).Max(b => (DateOnly?)b.Fim), bloqueios,
            s.PoliciaPenalId != null, pjes?.DataNascimento);
    }

    /// <summary>Servidores ativos que ainda não são policiais no PJES (para a Central incluir quem não está na Carteira).</summary>
    public async Task<List<ServidorCandidatoDto>> ServidoresForaAsync(string termo) =>
        await Filtrar(_db.Servidores.AsNoTracking().Where(s => s.Ativo && s.PoliciaPenalId == null && !_db.Policiais.Any(p => p.ServidorId == s.Id)), termo)
            .OrderBy(s => s.Nome).Take(20)
            .Select(s => new ServidorCandidatoDto(s.Id, s.Nome, s.Cpf, s.Matricula, s.Unidade != null ? s.Unidade.Sigla ?? s.Unidade.Nome : null))
            .ToListAsync();

    /// <summary>Grava os dados do PJES. Para servidor fora da Carteira, é isto que o inclui no PJES.</summary>
    public async Task SalvarAsync(int id, PolicialRequest req)
    {
        var servidor = await _db.Servidores.AsNoTracking().Where(s => s.Id == id && s.Ativo).Select(s => new { s.PoliciaPenalId, s.Cpf }).FirstOrDefaultAsync()
                       ?? throw new NaoEncontradoException("Servidor não encontrado.");
        if (servidor.PoliciaPenalId == null && string.IsNullOrEmpty(servidor.Cpf))
            throw new RegraNegocioException("O servidor precisa ter CPF cadastrado para entrar no PJES (é o login do portal).");
        var plantao = string.IsNullOrWhiteSpace(req.Plantao) ? null : req.Plantao.Trim().ToUpperInvariant();
        if (plantao != null && !Plantoes.Todos.Contains(plantao)) throw new RegraNegocioException("Plantão inválido.");

        var p = await _db.Policiais.FindAsync(id);
        if (p == null) p = _db.Policiais.Add(new PolicialPjes { ServidorId = id }).Entity;
        p.Plantao = plantao;
        p.ServicoOrdinario = req.ServicoOrdinario;
        p.Telefone = string.IsNullOrWhiteSpace(req.Telefone) ? null : req.Telefone.Trim();
        p.Observacao = string.IsNullOrWhiteSpace(req.Observacao) ? null : req.Observacao.Trim();
        // Quem está na Carteira usa a data de nascimento de lá.
        if (servidor.PoliciaPenalId == null) p.DataNascimento = req.DataNascimento;
        p.AtualizadoEm = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ bloqueios

    private static IQueryable<BloqueioDto> ConsultarBloqueios(IQueryable<Bloqueio> q, DateOnly hoje) => q.AsNoTracking()
        .OrderByDescending(b => b.Inicio).ThenByDescending(b => b.Id)
        .Select(b => new BloqueioDto(b.Id, b.ServidorId, b.Servidor.Nome, b.Servidor.Matricula, b.Motivo, b.Inicio, b.Fim,
            b.Fim.DayNumber - b.Inicio.DayNumber + 1, b.Origem, b.LiberadoEm == null && b.Fim >= hoje,
            b.CriadoEm, b.CriadoPor, b.LiberadoEm, b.LiberadoPor, b.MotivoLiberacao));

    public async Task<PagedResult<BloqueioDto>> ListarBloqueiosAsync(BloqueioFiltro f)
    {
        var (page, pageSize) = PagedResult<BloqueioDto>.Normalizar(f.Page, f.PageSize);
        var hoje = Datas.Hoje();
        var q = _db.Bloqueios.AsQueryable();
        if (!string.IsNullOrWhiteSpace(f.Busca))
        {
            var ids = Filtrar(_db.Servidores, f.Busca).Select(s => s.Id);
            q = q.Where(b => ids.Contains(b.ServidorId));
        }
        if (f.SomenteVigentes) q = q.Where(b => b.LiberadoEm == null && b.Fim >= hoje);
        // Período: bloqueios que alcançam o intervalo.
        if (f.De.HasValue) q = q.Where(b => b.Fim >= f.De.Value);
        if (f.Ate.HasValue) q = q.Where(b => b.Inicio <= f.Ate.Value);
        var total = await q.CountAsync();
        var itens = await ConsultarBloqueios(q, hoje).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new PagedResult<BloqueioDto>(itens, page, pageSize, total);
    }

    public async Task<int> BloquearAsync(BloqueioRequest req, string origem = OrigensBloqueio.Manual)
    {
        if (!await Policiais().AnyAsync(s => s.Id == req.ServidorId)) throw new RegraNegocioException("Policial não encontrado.");
        if (string.IsNullOrWhiteSpace(req.Motivo)) throw new RegraNegocioException("Informe o motivo do bloqueio.");
        if (req.Dias < 1 || req.Dias > 3650) throw new RegraNegocioException("Informe de 1 a 3.650 dias de bloqueio.");
        var b = new Bloqueio
        {
            ServidorId = req.ServidorId, Motivo = req.Motivo.Trim(), Inicio = req.Inicio, Fim = req.Inicio.AddDays(req.Dias - 1),
            Origem = origem, CriadoPor = _usuario.Nome
        };
        _db.Bloqueios.Add(b);
        await _db.SaveChangesAsync();
        return b.Id;
    }

    public async Task LiberarAsync(int id, LiberarBloqueioRequest req)
    {
        var b = await _db.Bloqueios.FindAsync(id) ?? throw new NaoEncontradoException("Bloqueio não encontrado.");
        if (b.LiberadoEm != null) throw new RegraNegocioException("Este bloqueio já foi liberado.");
        if (b.Fim < Datas.Hoje()) throw new RegraNegocioException("Este bloqueio já terminou.");
        if (string.IsNullOrWhiteSpace(req.Motivo)) throw new RegraNegocioException("Informe o motivo da liberação.");
        b.LiberadoEm = DateTime.UtcNow;
        b.LiberadoPor = _usuario.Nome;
        b.MotivoLiberacao = req.Motivo.Trim();
        await _db.SaveChangesAsync();
    }
}

public static class Datas
{
    private static readonly TimeZoneInfo Recife = TimeZoneInfo.FindSystemTimeZoneById("America/Recife");

    /// <summary>Data de hoje no fuso de Pernambuco (o servidor roda em UTC).</summary>
    public static DateOnly Hoje() => DateOnly.FromDateTime(Agora());

    /// <summary>Data e hora de agora no fuso de Pernambuco (para "gerado em" de relatórios).</summary>
    public static DateTime Agora() => ParaRecife(DateTime.UtcNow);

    /// <summary>Converte um instante gravado em UTC (timestamptz) para a hora de Pernambuco.</summary>
    public static DateTime ParaRecife(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Recife);
}
