using Microsoft.EntityFrameworkCore;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record DetentoDto(int Id, string Prontuario, string Nome, int? UnidadeId, string? Unidade, string Origem, int? CustodiaAtivaId);
public record DetentoRequest(string Prontuario, string Nome, int? UnidadeId);

public record CustodiaListaDto(int Id, int DetentoId, string Prontuario, string Detento, string? Unidade, int LocalId, string Local,
    string? LocalSigla, string? Regiao, string? Setor, DateOnly DataEntrada, bool Interior, string Situacao, DateOnly? DataSaida, int Dias,
    bool PelaUnidade = false);
public record CustodiaEventoDto(int Id, string Tipo, DateOnly Data, string Descricao, string? UsuarioNome, DateTime RegistradoEm);
public record CustodiaDto(CustodiaListaDto Custodia, string? Observacao, List<CustodiaEventoDto> Eventos, List<CustodiaListaDto> OutrasInternacoes);
public record CustodiaFiltro(string? Situacao, string? Busca, int? LocalId, int? UnidadeId, DateOnly? De, DateOnly? Ate, int Page = 1, int PageSize = 20);

public record InternarRequest(string Prontuario, string? Nome, int? UnidadeId, int LocalId, string? Setor, DateOnly DataEntrada, bool? Interior, string? Observacao,
    bool PelaUnidade = false);
public record SetorRequest(string? Setor);
public record TransferirRequest(DateOnly Data, int LocalId, string? Setor);
public record EncerrarRequest(string Situacao, DateOnly Data, string? Observacao);
public record ReabrirRequest(string Motivo);
public record CorrigirRequest(DateOnly DataEntrada, DateOnly? DataSaida, bool Interior, string Motivo, bool? PelaUnidade = null);
public record ResumoCustodiasDto(int Internados, int Capital, int Interior, int EntradasHoje, int SaidasMes, List<SerieLocalDto> PorHospital);
public record SerieLocalDto(string Local, int Quantidade);
public record MapaItemDto(int CustodiaId, string? Unidade, string Prontuario, string Detento, string Hospital, string? Cidade, int Cotas, DateOnly DataEntrada,
    string GerenciadoPor, string? Setor);
/// <summary>Mapa de custódias de um dia, nos 3 blocos do mapa da Central (26/11/2026).</summary>
public record MapaCustodiasDto(DateOnly Data, List<MapaItemDto> Capital, List<MapaItemDto> Interior, List<MapaItemDto> PelaUnidade, DateTime GeradoEm);

/// <summary>
/// Custódias hospitalares: internação, setor, transferência e saída (alta, óbito, alvará, domiciliar), com a linha do
/// tempo preservada. A escala de policiais de cada custódia entra com o motor de escala (Entrega 2).
/// </summary>
public class CustodiasService
{
    private readonly PjesContext _db;
    private readonly IUsuarioAtual _usuario;

    public CustodiasService(PjesContext db, IUsuarioAtual usuario)
    {
        _db = db;
        _usuario = usuario;
    }

    // ------------------------------------------------------------------ detentos

    public static string NormalizarProntuario(string? p) => (p ?? "").Trim().TrimStart('0') is { Length: > 0 } t ? t : (p ?? "").Trim();

    public async Task<DetentoDto?> DetentoPorProntuarioAsync(string prontuario)
    {
        var p = NormalizarProntuario(prontuario);
        return await _db.Detentos.AsNoTracking().Where(d => d.Prontuario == p)
            .Select(d => new DetentoDto(d.Id, d.Prontuario, d.Nome, d.UnidadeId, d.Unidade != null ? d.Unidade.Sigla ?? d.Unidade.Nome : d.UnidadeTexto,
                d.Origem, _db.Custodias.Where(c => c.DetentoId == d.Id && c.Situacao == SituacoesCustodia.Internado).Select(c => (int?)c.Id).FirstOrDefault()))
            .FirstOrDefaultAsync();
    }

    public async Task<PagedResult<DetentoDto>> ListarDetentosAsync(string? busca, int page, int pageSize)
    {
        (page, pageSize) = PagedResult<DetentoDto>.Normalizar(page, pageSize);
        var q = _db.Detentos.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = $"%{busca.Trim()}%";
            q = q.Where(d => EF.Functions.ILike(EF.Functions.Unaccent(d.Nome), EF.Functions.Unaccent(termo)) || d.Prontuario == NormalizarProntuario(busca));
        }
        var total = await q.CountAsync();
        var itens = await q.OrderBy(d => d.Nome).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(d => new DetentoDto(d.Id, d.Prontuario, d.Nome, d.UnidadeId, d.Unidade != null ? d.Unidade.Sigla ?? d.Unidade.Nome : d.UnidadeTexto,
                d.Origem, _db.Custodias.Where(c => c.DetentoId == d.Id && c.Situacao == SituacoesCustodia.Internado).Select(c => (int?)c.Id).FirstOrDefault()))
            .ToListAsync();
        return new PagedResult<DetentoDto>(itens, page, pageSize, total);
    }

    public async Task EditarDetentoAsync(int id, DetentoRequest req)
    {
        var d = await _db.Detentos.FindAsync(id) ?? throw new NaoEncontradoException("Detento não encontrado.");
        var prontuario = NormalizarProntuario(req.Prontuario);
        if (string.IsNullOrEmpty(prontuario)) throw new RegraNegocioException("Informe o prontuário.");
        if (string.IsNullOrWhiteSpace(req.Nome)) throw new RegraNegocioException("Informe o nome do detento.");
        if (await _db.Detentos.AnyAsync(x => x.Prontuario == prontuario && x.Id != id))
            throw new RegraNegocioException("Já existe outro detento com este prontuário.");
        d.Prontuario = prontuario;
        d.Nome = req.Nome.Trim().ToUpperInvariant();
        d.UnidadeId = req.UnidadeId;
        if (req.UnidadeId.HasValue) d.UnidadeTexto = null;
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ consultas

    private IQueryable<CustodiaListaDto> Projetar(IQueryable<Custodia> q, DateOnly hoje) => q.Select(c => new CustodiaListaDto(
        c.Id, c.DetentoId, c.Detento.Prontuario, c.Detento.Nome,
        c.Detento.Unidade != null ? c.Detento.Unidade.Sigla ?? c.Detento.Unidade.Nome : c.Detento.UnidadeTexto,
        c.LocalId, c.Local.Nome, c.Local.Sigla, c.Local.Regiao != null ? c.Local.Regiao.Nome : null, c.Setor, c.DataEntrada, c.Interior,
        c.Situacao, c.DataSaida, (c.DataSaida ?? hoje).DayNumber - c.DataEntrada.DayNumber + 1, c.PelaUnidade));

    public async Task<PagedResult<CustodiaListaDto>> ListarAsync(CustodiaFiltro f)
    {
        var (page, pageSize) = PagedResult<CustodiaListaDto>.Normalizar(f.Page, f.PageSize);
        var hoje = Datas.Hoje();
        var q = _db.Custodias.AsNoTracking().AsQueryable();
        var internados = f.Situacao is null or "" or SituacoesCustodia.Internado;
        if (internados) q = q.Where(c => c.Situacao == SituacoesCustodia.Internado);
        else if (f.Situacao == "ENCERRADAS") q = q.Where(c => c.Situacao != SituacoesCustodia.Internado);
        else if (f.Situacao != "TODAS") q = q.Where(c => c.Situacao == f.Situacao);
        if (!string.IsNullOrWhiteSpace(f.Busca))
        {
            var termo = $"%{f.Busca.Trim()}%";
            var prontuario = NormalizarProntuario(f.Busca);
            q = q.Where(c => EF.Functions.ILike(EF.Functions.Unaccent(c.Detento.Nome), EF.Functions.Unaccent(termo)) || c.Detento.Prontuario == prontuario);
        }
        if (f.LocalId.HasValue) q = q.Where(c => c.LocalId == f.LocalId);
        if (f.UnidadeId.HasValue) q = q.Where(c => c.Detento.UnidadeId == f.UnidadeId);
        // Internados: período da entrada. Encerradas: período da saída (ex.: altas de maio).
        if (f.De.HasValue) q = internados ? q.Where(c => c.DataEntrada >= f.De) : q.Where(c => c.DataSaida >= f.De);
        if (f.Ate.HasValue) q = internados ? q.Where(c => c.DataEntrada <= f.Ate) : q.Where(c => c.DataSaida <= f.Ate);

        var total = await q.CountAsync();
        var ordenada = internados
            ? q.OrderBy(c => c.Local.Nome).ThenBy(c => c.Detento.Nome)
            : q.OrderByDescending(c => c.DataSaida).ThenBy(c => c.Detento.Nome);
        var itens = await Projetar(ordenada, hoje).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        return new PagedResult<CustodiaListaDto>(itens, page, pageSize, total);
    }

    public async Task<CustodiaDto> ObterAsync(int id)
    {
        var hoje = Datas.Hoje();
        var c = await Projetar(_db.Custodias.AsNoTracking().Where(x => x.Id == id), hoje).FirstOrDefaultAsync()
                ?? throw new NaoEncontradoException("Custódia não encontrada.");
        var obs = await _db.Custodias.Where(x => x.Id == id).Select(x => x.Observacao).FirstAsync();
        var eventos = await _db.CustodiasEventos.AsNoTracking().Where(e => e.CustodiaId == id)
            .OrderBy(e => e.RegistradoEm).ThenBy(e => e.Id)
            .Select(e => new CustodiaEventoDto(e.Id, e.Tipo, e.Data, e.Descricao, e.UsuarioNome, e.RegistradoEm)).ToListAsync();
        var outras = await Projetar(_db.Custodias.AsNoTracking().Where(x => x.DetentoId == c.DetentoId && x.Id != id)
            .OrderByDescending(x => x.DataEntrada), hoje).ToListAsync();
        return new CustodiaDto(c, obs, eventos, outras);
    }

    public async Task<ResumoCustodiasDto> ResumoAsync()
    {
        var hoje = Datas.Hoje();
        var inicioMes = new DateOnly(hoje.Year, hoje.Month, 1);
        var internados = _db.Custodias.AsNoTracking().Where(c => c.Situacao == SituacoesCustodia.Internado);
        var porHospital = (await internados.GroupBy(c => new { c.Local.Sigla, c.Local.Nome })
                .Select(g => new { g.Key.Sigla, g.Key.Nome, Quantidade = g.Count() }).ToListAsync())
            .Select(x => new SerieLocalDto(x.Sigla ?? x.Nome, x.Quantidade)).OrderByDescending(x => x.Quantidade).ToList();
        return new ResumoCustodiasDto(
            await internados.CountAsync(), await internados.CountAsync(c => !c.Interior), await internados.CountAsync(c => c.Interior),
            await _db.Custodias.CountAsync(c => c.DataEntrada == hoje),
            await _db.Custodias.CountAsync(c => c.DataSaida >= inicioMes && c.DataSaida <= hoje),
            porHospital);
    }

    // ------------------------------------------------------------------ operações

    private void Registrar(Custodia c, string tipo, DateOnly data, string descricao)
    {
        c.AtualizadoEm = DateTime.UtcNow;
        c.Eventos.Add(new CustodiaEvento
        {
            Tipo = tipo, Data = data, Descricao = descricao, UsuarioId = _usuario.Id, UsuarioNome = _usuario.Nome
        });
    }

    private async Task<Local> HospitalAsync(int localId)
    {
        var local = await _db.Locais.FindAsync(localId) ?? throw new RegraNegocioException("Hospital não encontrado.");
        if (local.Tipo != TiposLocal.Hospital) throw new RegraNegocioException("Escolha um hospital (fóruns são das apresentações).");
        if (!local.Ativo) throw new RegraNegocioException("Este hospital está inativo.");
        return local;
    }

    private static string? Limpo(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    private static string NomeLocal(Local l) => l.Sigla != null ? $"{l.Sigla} - {l.Nome}" : l.Nome;

    private async Task<Custodia> CarregarAsync(int id) =>
        await _db.Custodias.Include(c => c.Local).Include(c => c.Detento).FirstOrDefaultAsync(c => c.Id == id)
        ?? throw new NaoEncontradoException("Custódia não encontrada.");

    /// <summary>
    /// Custódias ativas na data: capital e interior acompanhadas pela Central (cotas = policiais por turno × 2) e as
    /// acompanhadas pela própria unidade (0 cotas).
    /// </summary>
    public async Task<MapaCustodiasDto> MapaAsync(DateOnly data, int policiaisPorTurno)
    {
        var itens = await _db.Custodias.AsNoTracking()
            .Where(c => c.DataEntrada <= data && (c.DataSaida == null || c.DataSaida > data))
            .Select(c => new
            {
                c.Id, c.Interior, c.PelaUnidade, c.DataEntrada, c.Setor, c.Detento.Prontuario, Detento = c.Detento.Nome,
                Unidade = c.Detento.Unidade != null ? c.Detento.Unidade.Sigla ?? c.Detento.Unidade.Nome : c.Detento.UnidadeTexto,
                Hospital = c.Local.Sigla ?? c.Local.Nome, Cidade = c.Local.Municipio != null ? c.Local.Municipio.Nome : null
            })
            .ToListAsync();
        var lista = itens.OrderBy(x => x.DataEntrada).ThenBy(x => x.Detento).Select(x => new
        {
            x.Interior, x.PelaUnidade,
            Dto = new MapaItemDto(x.Id, x.Unidade, x.Prontuario, x.Detento, x.Hospital, x.Cidade?.ToUpperInvariant(), x.PelaUnidade ? 0 : policiaisPorTurno * 2,
                x.DataEntrada, x.PelaUnidade ? "UNIDADE" : "CENTRAL DE CUSTÓDIA", x.Setor)
        }).ToList();
        return new MapaCustodiasDto(data,
            lista.Where(x => !x.PelaUnidade && !x.Interior).Select(x => x.Dto).ToList(),
            lista.Where(x => !x.PelaUnidade && x.Interior).Select(x => x.Dto).ToList(),
            lista.Where(x => x.PelaUnidade).Select(x => x.Dto).ToList(), DateTime.UtcNow);
    }

    public async Task<int> InternarAsync(InternarRequest req)
    {
        var hoje = Datas.Hoje();
        var prontuario = NormalizarProntuario(req.Prontuario);
        if (string.IsNullOrEmpty(prontuario)) throw new RegraNegocioException("Informe o prontuário do detento.");
        if (req.DataEntrada > hoje) throw new RegraNegocioException("A data de entrada não pode ser futura.");
        var local = await HospitalAsync(req.LocalId);

        await using var tx = await _db.Database.BeginTransactionAsync();
        var detento = await _db.Detentos.FirstOrDefaultAsync(d => d.Prontuario == prontuario);
        if (detento == null)
        {
            // Não está no cadastro (nem veio do CIAB): cadastro manual, como no sistema antigo.
            if (string.IsNullOrWhiteSpace(req.Nome)) throw new RegraNegocioException("Detento não encontrado: informe o nome para cadastrá-lo.");
            detento = _db.Detentos.Add(new Detento { Prontuario = prontuario, Nome = req.Nome.Trim().ToUpperInvariant(), UnidadeId = req.UnidadeId }).Entity;
            await _db.SaveChangesAsync();
        }
        else if (await _db.Custodias.AnyAsync(c => c.DetentoId == detento.Id && c.Situacao == SituacoesCustodia.Internado))
            throw new RegraNegocioException($"{detento.Nome} já está internado. Use a transferência para mudar de hospital.");
        else if (req.UnidadeId.HasValue && detento.UnidadeId != req.UnidadeId)
        {
            // Unidade de origem informada agora prevalece (o preso pode ter sido transferido de unidade).
            detento.UnidadeId = req.UnidadeId;
            detento.UnidadeTexto = null;
        }

        var c = new Custodia
        {
            DetentoId = detento.Id, LocalId = local.Id, Setor = Limpo(req.Setor), DataEntrada = req.DataEntrada,
            Interior = req.Interior ?? local.Interior, Observacao = Limpo(req.Observacao), PelaUnidade = req.PelaUnidade
        };
        Registrar(c, TiposEventoCustodia.Internacao, req.DataEntrada,
            $"Internado em {NomeLocal(local)}{(c.Setor != null ? $", setor {c.Setor}" : "")}{(c.PelaUnidade ? ", custodiado pela própria unidade" : "")}.");
        _db.Custodias.Add(c);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return c.Id;
    }

    public async Task InformarSetorAsync(int id, SetorRequest req)
    {
        var c = await CarregarAsync(id);
        if (c.Situacao != SituacoesCustodia.Internado) throw new RegraNegocioException("A custódia já foi encerrada.");
        var setor = Limpo(req.Setor);
        if (setor == c.Setor) return;
        Registrar(c, TiposEventoCustodia.Setor, Datas.Hoje(), $"Setor: {c.Setor ?? "não informado"} → {setor ?? "não informado"}.");
        c.Setor = setor;
        await _db.SaveChangesAsync();
    }

    public async Task TransferirAsync(int id, TransferirRequest req)
    {
        var c = await CarregarAsync(id);
        if (c.Situacao != SituacoesCustodia.Internado) throw new RegraNegocioException("A custódia já foi encerrada.");
        if (req.LocalId == c.LocalId) throw new RegraNegocioException("Escolha um hospital diferente do atual.");
        if (req.Data < c.DataEntrada || req.Data > Datas.Hoje())
            throw new RegraNegocioException("A data da transferência deve estar entre a entrada e hoje.");
        var destino = await HospitalAsync(req.LocalId);
        Registrar(c, TiposEventoCustodia.Transferencia, req.Data,
            $"Transferido de {NomeLocal(c.Local)} para {NomeLocal(destino)}{(Limpo(req.Setor) != null ? $", setor {Limpo(req.Setor)}" : "")}.");
        c.LocalId = destino.Id;
        c.Setor = Limpo(req.Setor);
        c.Interior = destino.Interior;
        // A escala a partir do dia da transferência passa a ser no novo hospital.
        await _db.Escalas.Where(e => e.CustodiaId == id && e.Data >= req.Data && e.Situacao == SituacoesEscala.Escalado)
            .ForEachAsync(e => e.LocalId = destino.Id);
        await _db.SaveChangesAsync();
    }

    public async Task EncerrarAsync(int id, EncerrarRequest req)
    {
        var c = await CarregarAsync(id);
        if (c.Situacao != SituacoesCustodia.Internado) throw new RegraNegocioException("A custódia já foi encerrada.");
        if (!SituacoesCustodia.Saidas.Contains(req.Situacao)) throw new RegraNegocioException("Situação de saída inválida.");
        if (req.Data < c.DataEntrada || req.Data > Datas.Hoje())
            throw new RegraNegocioException("A data de saída deve estar entre a entrada e hoje.");
        c.Situacao = req.Situacao;
        c.DataSaida = req.Data;
        // Policiais escalados para depois da saída ficam dispensados (a escala do próprio dia continua).
        var dispensadas = await _db.Escalas.Where(e => e.CustodiaId == id && e.Data > req.Data && e.Situacao == SituacoesEscala.Escalado).ToListAsync();
        foreach (var e in dispensadas)
        {
            e.Situacao = SituacoesEscala.Cancelado;
            e.Motivo = $"Dispensado: {SituacoesCustodia.Rotulo(req.Situacao).ToLower()} em {req.Data:dd/MM/yyyy}";
            e.AlteradoEm = DateTime.UtcNow;
            e.AlteradoPor = _usuario.Nome;
        }
        Registrar(c, TiposEventoCustodia.Saida, req.Data,
            $"{SituacoesCustodia.Rotulo(req.Situacao)}{(Limpo(req.Observacao) is { } o ? $": {o}" : ".")}"
            + (dispensadas.Count > 0 ? $" {dispensadas.Count} escala(s) posteriores dispensada(s)." : ""));
        await _db.SaveChangesAsync();
    }

    /// <summary>Saída registrada por engano: o detento volta a constar como internado, sem perder o histórico.</summary>
    public async Task ReabrirAsync(int id, ReabrirRequest req)
    {
        var c = await CarregarAsync(id);
        if (c.Situacao == SituacoesCustodia.Internado) throw new RegraNegocioException("A custódia já está em andamento.");
        if (string.IsNullOrWhiteSpace(req.Motivo)) throw new RegraNegocioException("Informe o motivo da reabertura.");
        if (await _db.Custodias.AnyAsync(x => x.DetentoId == c.DetentoId && x.Situacao == SituacoesCustodia.Internado))
            throw new RegraNegocioException("O detento tem outra internação em andamento.");
        Registrar(c, TiposEventoCustodia.Reabertura, Datas.Hoje(),
            $"Reaberta (antes: {SituacoesCustodia.Rotulo(c.Situacao)} em {c.DataSaida:dd/MM/yyyy}). Motivo: {req.Motivo.Trim()}");
        c.Situacao = SituacoesCustodia.Internado;
        c.DataSaida = null;
        await _db.SaveChangesAsync();
    }

    /// <summary>Corrige datas e o custodiante local (capital/interior), com motivo na linha do tempo.</summary>
    public async Task CorrigirAsync(int id, CorrigirRequest req)
    {
        var c = await CarregarAsync(id);
        if (string.IsNullOrWhiteSpace(req.Motivo)) throw new RegraNegocioException("Informe o motivo da correção.");
        var hoje = Datas.Hoje();
        if (req.DataEntrada > hoje) throw new RegraNegocioException("A data de entrada não pode ser futura.");
        if (c.Situacao == SituacoesCustodia.Internado && req.DataSaida != null)
            throw new RegraNegocioException("Para registrar a saída, use a opção de saída (alta, óbito, alvará ou domiciliar).");
        if (c.Situacao != SituacoesCustodia.Internado && (req.DataSaida == null || req.DataSaida < req.DataEntrada || req.DataSaida > hoje))
            throw new RegraNegocioException("A data de saída deve estar entre a entrada e hoje.");
        var mudancas = new List<string>();
        if (req.DataEntrada != c.DataEntrada) mudancas.Add($"entrada {c.DataEntrada:dd/MM/yyyy} → {req.DataEntrada:dd/MM/yyyy}");
        if (req.DataSaida != c.DataSaida) mudancas.Add($"saída {c.DataSaida:dd/MM/yyyy} → {req.DataSaida:dd/MM/yyyy}");
        if (req.Interior != c.Interior) mudancas.Add(req.Interior ? "custodiante: interior" : "custodiante: capital");
        var pelaUnidade = req.PelaUnidade ?? c.PelaUnidade;
        if (pelaUnidade != c.PelaUnidade)
        {
            if (pelaUnidade && await _db.Escalas.AnyAsync(e => e.CustodiaId == c.Id && e.Data >= hoje && e.Situacao == SituacoesEscala.Escalado))
                throw new RegraNegocioException("Há policiais escalados da Central de hoje em diante nesta custódia. Retire-os da escala antes de passá-la para a unidade.");
            mudancas.Add(pelaUnidade ? "acompanhamento: pela unidade" : "acompanhamento: pela Central");
        }
        if (mudancas.Count == 0) return;
        c.PelaUnidade = pelaUnidade;
        c.DataEntrada = req.DataEntrada;
        c.DataSaida = req.DataSaida;
        c.Interior = req.Interior;
        Registrar(c, TiposEventoCustodia.Correcao, hoje, $"Correção ({string.Join("; ", mudancas)}). Motivo: {req.Motivo.Trim()}");
        await _db.SaveChangesAsync();
    }

    /// <summary>Só para lançamento feito por engano: sem movimentação além da internação (a auditoria guarda o registro).</summary>
    public async Task ExcluirAsync(int id)
    {
        var c = await _db.Custodias.Include(x => x.Eventos).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new NaoEncontradoException("Custódia não encontrada.");
        if (c.Eventos.Any(e => e.Tipo != TiposEventoCustodia.Internacao) || await _db.Escalas.AnyAsync(e => e.CustodiaId == id))
            throw new RegraNegocioException("A custódia já tem movimentações ou escala e não pode ser excluída. Use a correção ou a reabertura.");
        _db.Custodias.Remove(c);
        await _db.SaveChangesAsync();
    }
}
