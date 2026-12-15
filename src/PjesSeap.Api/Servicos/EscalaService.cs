using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record EscalaItemDto(int Id, DateOnly Data, string Turno, string Tipo, int? CustodiaId, int? LocalId, string? Local, string? LocalSigla,
    int? UnidadeId, string? Unidade, int? ServidorId, string? Policial, string? Matricula, string? LotacaoPolicial, string? Plantao,
    bool Emergencial, bool VagaAtiva, DateTime? AssumidaEm, string Situacao, bool Excedente, string? TipoReforco, string? Motivo,
    int? SubstitutoDeId, string? Detento, string? Prontuario, DateTime CriadoEm, string? CriadoPor, DateTime? AlteradoEm, string? AlteradoPor,
    string? Modalidade = null);
public record EventoDiaDto(string Tipo, int? CustodiaId, int LocalId, string Local, string? LocalSigla, string? Regiao, string? Detento,
    string? Prontuario, string? UnidadeDetento, string? Setor, string? SituacaoCustodia, List<EscalaItemDto> Dia, List<EscalaItemDto> Noite);
public record PublicacaoDto(string Tipo, bool Publicada, DateTime? PublicadaEm, string? PublicadaPor);
public record DiaEscalaDto(DateOnly Data, List<EventoDiaDto> Custodias, List<EventoDiaDto> Apresentacoes, List<PublicacaoDto> Publicacoes,
    int VagasAbertas, int VagasAtivas, int PorTurnoCustodia);

public record CandidatoDto(int ServidorId, string Nome, string? Matricula, string? Unidade, string? Plantao, string? Telefone, int Ranking,
    bool AcimaDoTeto, DateOnly? BloqueadoAte, List<string> Regioes, List<string> Foruns, DateTime DisponivelDesde);
public record CandidatosFiltro(DateOnly Data, string Turno, string Tipo, int? CustodiaId, int? LocalId, string[]? Plantoes, int[]? RegiaoIds,
    bool IncluirBloqueados = false);

public record EscalarRequest(DateOnly Data, string Turno, string Tipo, int? CustodiaId, int? LocalId, int[] ServidorIds, bool AutorizarExcedente, string? Motivo);
public record VagasRequest(DateOnly Data, string Turno, string Tipo, int? CustodiaId, int? LocalId, int Quantidade, bool AutorizarExcedente, string? Motivo);
public record AtivarVagasRequest(DateOnly Data, bool Ativa);
public record OcorrenciaRequest(string Acao, int? NovoServidorId, bool AbrirVaga, string Motivo);
public record PublicarRequest(DateOnly Data, string[] Tipos);
public record DisponibilidadeConsultaDto(int Id, int ServidorId, string Policial, string? Matricula, DateOnly Data, string Turno, string Tipo,
    List<string> Regioes, List<string> Foruns, DateTime CriadoEm, DateTime? CanceladoEm, bool Escalado);
public record DisponibilidadeFiltro(string? Busca, DateOnly? De, DateOnly? Ate, string? Tipo, bool IncluirCanceladas = false, int Page = 1, int PageSize = 50);

/// <summary>
/// Escala da Central: montagem do dia, candidatos (disponibilidade + ranking do mês), escalar, vagas emergenciais,
/// substituição, falta (bloqueio automático) e publicação. Nada é apagado: só ESCALADO conta para ranking e pagamento.
/// </summary>
public class EscalaService
{
    private readonly PjesContext _db;
    private readonly IUsuarioAtual _usuario;
    private readonly ParametrosPjes _p;

    public EscalaService(PjesContext db, IUsuarioAtual usuario, IOptions<ParametrosPjes> parametros)
    {
        _db = db;
        _usuario = usuario;
        _p = parametros.Value;
    }

    public ParametrosPjes Parametros => _p;

    // ------------------------------------------------------------------ consultas

    internal IQueryable<EscalaItemDto> Projetar(IQueryable<Escala> q) => q.Select(e => new EscalaItemDto(
        e.Id, e.Data, e.Turno, e.Tipo, e.CustodiaId, e.LocalId, e.Local != null ? e.Local.Nome : null, e.Local != null ? e.Local.Sigla : null,
        e.UnidadeId, e.Unidade != null ? e.Unidade.Sigla ?? e.Unidade.Nome : e.Tipo == TiposEvento.Reforco && e.Local != null ? e.Local.Sigla ?? e.Local.Nome : null,
        e.ServidorId, e.Servidor != null ? e.Servidor.Nome : null, e.Servidor != null ? e.Servidor.Matricula : null,
        e.Servidor != null && e.Servidor.Unidade != null ? e.Servidor.Unidade.Sigla ?? e.Servidor.Unidade.Nome : null,
        _db.Policiais.Where(p => p.ServidorId == e.ServidorId).Select(p => p.Plantao).FirstOrDefault(),
        e.Emergencial, e.VagaAtiva, e.AssumidaEm, e.Situacao, e.Excedente, e.TipoReforco, e.Motivo, e.SubstitutoDeId,
        e.Custodia != null ? e.Custodia.Detento.Nome : null, e.Custodia != null ? e.Custodia.Detento.Prontuario : null,
        e.CriadoEm, e.CriadoPor, e.AlteradoEm, e.AlteradoPor, _db.Modalidades.Where(m => m.Codigo == e.Tipo).Select(m => m.Nome).FirstOrDefault()));

    private static int OrdemTurno(string t) => t == Turnos.Dia ? 0 : 1;

    /// <summary>Montagem do dia: custódias internadas na data e fóruns, com quem está em cada turno.</summary>
    public async Task<DiaEscalaDto> DiaAsync(DateOnly data, bool somentePublicada = false)
    {
        var publicacoes = await _db.Publicacoes.AsNoTracking().Where(p => p.Data == data && p.DespublicadaEm == null).ToListAsync();
        var tiposVisiveis = somentePublicada ? publicacoes.Select(p => p.Tipo).ToHashSet() : TiposEvento.Publicaveis.ToHashSet();

        var linhas = await Projetar(_db.Escalas.AsNoTracking()
                .Where(e => e.Data == data && e.Tipo != TiposEvento.Reforco && tiposVisiveis.Contains(e.Tipo)
                            && (!somentePublicada || e.Situacao == SituacoesEscala.Escalado)))
            .ToListAsync();

        var custodias = new List<EventoDiaDto>();
        if (tiposVisiveis.Contains(TiposEvento.Custodia))
        {
            // Custódia fora da internação só aparece se ainda houver alguém escalado (as dispensadas na saída não contam).
            var comEscala = linhas.Where(l => l.CustodiaId != null && l.Situacao == SituacoesEscala.Escalado).Select(l => l.CustodiaId!.Value).Distinct().ToList();
            var lista = await _db.Custodias.AsNoTracking()
                .Where(c => (c.DataEntrada <= data && (c.DataSaida == null || c.DataSaida >= data)) || comEscala.Contains(c.Id))
                .Select(c => new
                {
                    c.Id, c.LocalId, Local = c.Local.Nome, c.Local.Sigla, Regiao = c.Local.Regiao != null ? c.Local.Regiao.Nome : null,
                    Detento = c.Detento.Nome, c.Detento.Prontuario,
                    Unidade = c.Detento.Unidade != null ? c.Detento.Unidade.Sigla ?? c.Detento.Unidade.Nome : c.Detento.UnidadeTexto,
                    c.Setor, c.Situacao, c.PelaUnidade
                })
                .ToListAsync();
            // Custódia acompanhada pela própria unidade não tem escala da Central; aparece só se ainda houver alguém
            // escalado de antes. As do interior são da Central (mapa de custódias de 26/11/2026: 4 cotas, "Central").
            custodias = lista.Where(c => !c.PelaUnidade || comEscala.Contains(c.Id))
                .OrderBy(c => c.Sigla ?? c.Local).ThenBy(c => c.Detento)
                .Select(c =>
                {
                    var dele = linhas.Where(l => l.CustodiaId == c.Id).ToList();
                    return new EventoDiaDto(TiposEvento.Custodia, c.Id, c.LocalId, c.Local, c.Sigla, c.Regiao, c.Detento, c.Prontuario, c.Unidade,
                        c.Setor, c.Situacao, dele.Where(l => l.Turno == Turnos.Dia).ToList(), dele.Where(l => l.Turno == Turnos.Noite).ToList());
                }).ToList();
        }

        var apresentacoes = new List<EventoDiaDto>();
        if (tiposVisiveis.Contains(TiposEvento.Apresentacao))
        {
            var comEscala = linhas.Where(l => l.Tipo == TiposEvento.Apresentacao).Select(l => l.LocalId!.Value).Distinct().ToList();
            var foruns = await _db.Locais.AsNoTracking()
                .Where(l => l.Tipo == TiposLocal.Forum && (l.Ativo || comEscala.Contains(l.Id)))
                .OrderBy(l => l.Nome).Select(l => new { l.Id, l.Nome, l.Sigla, Regiao = l.Regiao != null ? l.Regiao.Nome : null }).ToListAsync();
            apresentacoes = foruns.Where(f => !somentePublicada || comEscala.Contains(f.Id)).Select(f =>
            {
                var dele = linhas.Where(l => l.Tipo == TiposEvento.Apresentacao && l.LocalId == f.Id).ToList();
                return new EventoDiaDto(TiposEvento.Apresentacao, null, f.Id, f.Nome, f.Sigla, f.Regiao, null, null, null, null, null,
                    dele.Where(l => l.Turno == Turnos.Dia).ToList(), dele.Where(l => l.Turno == Turnos.Noite).ToList());
            }).ToList();
        }

        var vagas = linhas.Where(l => l.ServidorId == null && l.Situacao == SituacoesEscala.Escalado).ToList();
        return new DiaEscalaDto(data, custodias, apresentacoes,
            TiposEvento.Publicaveis.Select(t =>
            {
                var p = publicacoes.FirstOrDefault(x => x.Tipo == t);
                return new PublicacaoDto(t, p != null, p?.PublicadaEm, p?.PublicadaPor);
            }).ToList(),
            vagas.Count(v => !v.VagaAtiva), vagas.Count(v => v.VagaAtiva), _p.PoliciaisPorTurnoCustodia);
    }

    /// <summary>PJES do mês por policial (ranking): só escalas vigentes.</summary>
    internal async Task<Dictionary<int, int>> RankingAsync(IEnumerable<int> servidorIds, DateOnly data)
    {
        var ids = servidorIds.Distinct().ToList();
        var ini = new DateOnly(data.Year, data.Month, 1);
        var fim = ini.AddMonths(1).AddDays(-1);
        var q = _db.Escalas.Where(e => e.ServidorId != null && ids.Contains(e.ServidorId.Value) && e.Situacao == SituacoesEscala.Escalado
                                       && e.Data >= ini && e.Data <= fim);
        if (!_p.RankingContaReforco) q = q.Where(e => e.Tipo != TiposEvento.Reforco);
        return await q.GroupBy(e => e.ServidorId!.Value).Select(g => new { g.Key, N = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.N);
    }

    internal Task<Dictionary<int, DateOnly>> BloqueadosAsync(IEnumerable<int> servidorIds, DateOnly data)
    {
        var ids = servidorIds.Distinct().ToList();
        return _db.Bloqueios.Where(b => ids.Contains(b.ServidorId) && b.LiberadoEm == null && b.Inicio <= data && b.Fim >= data)
            .GroupBy(b => b.ServidorId).Select(g => new { g.Key, Fim = g.Max(b => b.Fim) }).ToDictionaryAsync(x => x.Key, x => x.Fim);
    }

    public async Task<List<CandidatoDto>> CandidatosAsync(CandidatosFiltro f)
    {
        ValidarTurnoTipo(f.Turno, f.Tipo);
        var local = await LocalDoEventoAsync(f.Tipo, f.CustodiaId, f.LocalId, f.Data);

        var disponiveis = await _db.Disponibilidades.AsNoTracking()
            .Where(d => d.Data == f.Data && d.Turno == f.Turno && d.Tipo == f.Tipo && d.CanceladoEm == null)
            .Where(d => !_db.Escalas.Any(e => e.ServidorId == d.ServidorId && e.Data == f.Data && e.Turno == f.Turno && e.Situacao == SituacoesEscala.Escalado))
            .Select(d => new
            {
                d.ServidorId, d.Servidor.Nome, d.Servidor.Matricula,
                Unidade = d.Servidor.Unidade != null ? d.Servidor.Unidade.Sigla ?? d.Servidor.Unidade.Nome : null,
                Celular = d.Servidor.Celular, d.RegiaoIds, d.ForumIds, d.CriadoEm,
                Pjes = _db.Policiais.FirstOrDefault(p => p.ServidorId == d.ServidorId)
            }).ToListAsync();

        // Filtros em memória: o conjunto de uma data e turno é pequeno (centenas).
        if (f.Tipo == TiposEvento.Custodia)
        {
            var regioes = f.RegiaoIds is { Length: > 0 } ? f.RegiaoIds : local.RegiaoId != null ? new[] { local.RegiaoId.Value } : Array.Empty<int>();
            if (regioes.Length > 0) disponiveis = disponiveis.Where(d => d.RegiaoIds.Count == 0 || d.RegiaoIds.Any(regioes.Contains)).ToList();
        }
        else disponiveis = disponiveis.Where(d => d.ForumIds.Count == 0 || d.ForumIds.Contains(local.Id)).ToList();
        if (f.Plantoes is { Length: > 0 })
            disponiveis = disponiveis.Where(d => f.Plantoes.Contains(d.Pjes?.Plantao ?? "SEM")).ToList();

        var ids = disponiveis.Select(d => d.ServidorId).ToList();
        var ranking = await RankingAsync(ids, f.Data);
        var bloqueados = await BloqueadosAsync(ids, f.Data);
        if (!f.IncluirBloqueados) disponiveis = disponiveis.Where(d => !bloqueados.ContainsKey(d.ServidorId)).ToList();

        var nomesRegioes = await _db.Regioes.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Nome);
        var nomesForuns = await _db.Locais.AsNoTracking().Where(l => l.Tipo == TiposLocal.Forum).ToDictionaryAsync(l => l.Id, l => l.Sigla ?? l.Nome);
        return disponiveis
            .Select(d =>
            {
                var n = ranking.GetValueOrDefault(d.ServidorId);
                return new CandidatoDto(d.ServidorId, d.Nome, d.Matricula, d.Unidade, d.Pjes?.Plantao, d.Pjes?.Telefone ?? d.Celular, n,
                    n >= _p.TetoPolicialMes, bloqueados.TryGetValue(d.ServidorId, out var ate) ? ate : null,
                    d.RegiaoIds.Select(r => nomesRegioes.GetValueOrDefault(r) ?? "?").ToList(),
                    d.ForumIds.Select(x => nomesForuns.GetValueOrDefault(x) ?? "?").ToList(), d.CriadoEm);
            })
            .OrderBy(c => c.BloqueadoAte != null).ThenBy(c => c.Ranking).ThenBy(c => c.DisponivelDesde)
            .ToList();
    }

    public async Task<List<EscalaItemDto>> HistoricoCustodiaAsync(int custodiaId) =>
        (await Projetar(_db.Escalas.AsNoTracking().Where(e => e.CustodiaId == custodiaId)).ToListAsync())
        .OrderByDescending(e => e.Data).ThenBy(e => OrdemTurno(e.Turno)).ThenBy(e => e.Policial).ToList();

    public async Task<List<EscalaItemDto>> ExtratoAsync(int servidorId, DateOnly de, DateOnly ate) =>
        (await Projetar(_db.Escalas.AsNoTracking().Where(e => e.ServidorId == servidorId && e.Data >= de && e.Data <= ate)).ToListAsync())
        .OrderBy(e => e.Data).ThenBy(e => OrdemTurno(e.Turno)).ToList();

    public async Task<PagedResult<DisponibilidadeConsultaDto>> DisponibilidadesAsync(DisponibilidadeFiltro f)
    {
        var (page, pageSize) = PagedResult<DisponibilidadeConsultaDto>.Normalizar(f.Page, f.PageSize);
        var q = _db.Disponibilidades.AsNoTracking().AsQueryable();
        if (!f.IncluirCanceladas) q = q.Where(d => d.CanceladoEm == null);
        if (f.De.HasValue) q = q.Where(d => d.Data >= f.De);
        if (f.Ate.HasValue) q = q.Where(d => d.Data <= f.Ate);
        if (!string.IsNullOrWhiteSpace(f.Tipo)) q = q.Where(d => d.Tipo == f.Tipo);
        if (!string.IsNullOrWhiteSpace(f.Busca))
        {
            var termo = $"%{f.Busca.Trim()}%";
            var digitos = Seap.Compartilhado.Seguranca.CifraDelphi.SomenteDigitos(f.Busca);
            q = q.Where(d => EF.Functions.ILike(EF.Functions.Unaccent(d.Servidor.Nome), EF.Functions.Unaccent(termo))
                             || (digitos.Length >= 3 && (d.Servidor.Matricula ?? "").Replace("/", "").Contains(digitos)));
        }
        var total = await q.CountAsync();
        var itens = await q.OrderBy(d => d.Data).ThenBy(d => d.Servidor.Nome).ThenBy(d => d.Turno).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(d => new
            {
                d.Id, d.ServidorId, d.Servidor.Nome, d.Servidor.Matricula, d.Data, d.Turno, d.Tipo, d.RegiaoIds, d.ForumIds, d.CriadoEm, d.CanceladoEm,
                Escalado = _db.Escalas.Any(e => e.ServidorId == d.ServidorId && e.Data == d.Data && e.Turno == d.Turno && e.Situacao == SituacoesEscala.Escalado)
            }).ToListAsync();
        var regioes = await _db.Regioes.AsNoTracking().ToDictionaryAsync(r => r.Id, r => r.Nome);
        var foruns = await _db.Locais.AsNoTracking().Where(l => l.Tipo == TiposLocal.Forum).ToDictionaryAsync(l => l.Id, l => l.Sigla ?? l.Nome);
        return new PagedResult<DisponibilidadeConsultaDto>(itens.Select(d => new DisponibilidadeConsultaDto(d.Id, d.ServidorId, d.Nome, d.Matricula,
            d.Data, d.Turno, d.Tipo, d.RegiaoIds.Select(r => regioes.GetValueOrDefault(r) ?? "?").ToList(),
            d.ForumIds.Select(x => foruns.GetValueOrDefault(x) ?? "?").ToList(), d.CriadoEm, d.CanceladoEm, d.Escalado)).ToList(), page, pageSize, total);
    }

    // ------------------------------------------------------------------ operações

    private static void ValidarTurnoTipo(string turno, string tipo)
    {
        if (!Turnos.Todos.Contains(turno)) throw new RegraNegocioException("Turno inválido.");
        if (!TiposEvento.Publicaveis.Contains(tipo)) throw new RegraNegocioException("Tipo de evento inválido.");
    }

    private record LocalEvento(int Id, int? RegiaoId, int? CustodiaId, string Descricao);

    private async Task<LocalEvento> LocalDoEventoAsync(string tipo, int? custodiaId, int? localId, DateOnly data)
    {
        if (tipo == TiposEvento.Custodia)
        {
            var c = await _db.Custodias.AsNoTracking().Where(x => x.Id == custodiaId)
                        .Select(x => new { x.Id, x.LocalId, x.Local.RegiaoId, x.DataEntrada, x.DataSaida, x.Detento.Nome, Local = x.Local.Sigla ?? x.Local.Nome, x.PelaUnidade })
                        .FirstOrDefaultAsync() ?? throw new RegraNegocioException("Custódia não encontrada.");
            if (c.PelaUnidade) throw new RegraNegocioException($"A custódia de {c.Nome} é acompanhada pela própria unidade: não tem escala da Central.");
            if (data < c.DataEntrada || (c.DataSaida != null && data > c.DataSaida))
                throw new RegraNegocioException($"{c.Nome} não está internado em {data:dd/MM/yyyy}.");
            return new LocalEvento(c.LocalId, c.RegiaoId, c.Id, $"custódia de {c.Nome} ({c.Local})");
        }
        var l = await _db.Locais.AsNoTracking().FirstOrDefaultAsync(x => x.Id == localId && x.Tipo == TiposLocal.Forum)
                ?? throw new RegraNegocioException("Fórum não encontrado.");
        if (!l.Ativo) throw new RegraNegocioException("Este fórum está inativo.");
        return new LocalEvento(l.Id, l.RegiaoId, null, $"apresentação no {l.Sigla ?? l.Nome}");
    }

    /// <summary>Modalidade desativada pela administração não recebe novos lançamentos (o histórico continua).</summary>
    private async Task ExigirModalidadeAtivaAsync(string tipo)
    {
        var m = await _db.Modalidades.AsNoTracking().FirstOrDefaultAsync(x => x.Codigo == tipo);
        if (m is { Ativa: false }) throw new RegraNegocioException($"A modalidade {m.Nome} está desativada. Fale com o administrador do PJES.");
    }

    /// <summary>Confere o limite de policiais por turno da custódia (escalados + vagas abertas).</summary>
    private async Task<int> ExcedentesAsync(string tipo, int? custodiaId, DateOnly data, string turno, int novos, bool autorizar, string? motivo)
    {
        if (tipo != TiposEvento.Custodia) return 0;
        var ocupados = await _db.Escalas.CountAsync(e => e.CustodiaId == custodiaId && e.Data == data && e.Turno == turno && e.Situacao == SituacoesEscala.Escalado);
        var excedentes = Math.Max(0, ocupados + novos - _p.PoliciaisPorTurnoCustodia);
        if (excedentes > 0 && !autorizar)
            throw new RegraNegocioException($"A custódia já tem {ocupados} de {_p.PoliciaisPorTurnoCustodia} policiais neste turno. Para escalar além disso, autorize o excedente com o motivo.");
        if (excedentes > 0 && string.IsNullOrWhiteSpace(motivo))
            throw new RegraNegocioException("Informe o motivo do policial excedente (ex.: preso de alta periculosidade).");
        return excedentes;
    }

    /// <summary>Policial que pode ser escalado na data e turno: é policial, não está bloqueado nem em outro evento.</summary>
    private async Task ValidarPolicialAsync(int servidorId, DateOnly data, string turno, bool exigirDisponibilidade, string? tipo)
    {
        var nome = await _db.PoliciaisAtivos().Where(s => s.Id == servidorId).Select(s => s.Nome).FirstOrDefaultAsync()
                   ?? throw new RegraNegocioException("Policial não encontrado.");
        if (await _db.Bloqueios.AnyAsync(b => b.ServidorId == servidorId && b.LiberadoEm == null && b.Inicio <= data && b.Fim >= data))
            throw new RegraNegocioException($"{nome} está bloqueado em {data:dd/MM/yyyy}.");
        if (await _db.Escalas.AnyAsync(e => e.ServidorId == servidorId && e.Data == data && e.Turno == turno && e.Situacao == SituacoesEscala.Escalado))
            throw new RegraNegocioException($"{nome} já está escalado em {data:dd/MM/yyyy} ({turno.ToLower()}).");
        if (exigirDisponibilidade && !await _db.Disponibilidades.AnyAsync(d => d.ServidorId == servidorId && d.Data == data && d.Turno == turno
                                                                              && d.Tipo == tipo && d.CanceladoEm == null))
            throw new RegraNegocioException($"{nome} não lançou disponibilidade para {data:dd/MM/yyyy} ({turno.ToLower()}).");
    }

    public async Task<List<int>> EscalarAsync(EscalarRequest req)
    {
        ValidarTurnoTipo(req.Turno, req.Tipo);
        await ExigirModalidadeAtivaAsync(req.Tipo);
        var ids = (req.ServidorIds ?? Array.Empty<int>()).Distinct().ToList();
        if (ids.Count == 0) throw new RegraNegocioException("Escolha ao menos um policial.");
        var local = await LocalDoEventoAsync(req.Tipo, req.CustodiaId, req.LocalId, req.Data);
        var excedentes = await ExcedentesAsync(req.Tipo, local.CustodiaId, req.Data, req.Turno, ids.Count, req.AutorizarExcedente, req.Motivo);
        foreach (var id in ids) await ValidarPolicialAsync(id, req.Data, req.Turno, true, req.Tipo);

        var novas = ids.Select((id, i) => new Escala
        {
            Data = req.Data, Turno = req.Turno, Tipo = req.Tipo, CustodiaId = local.CustodiaId, LocalId = local.Id, ServidorId = id,
            Excedente = i >= ids.Count - excedentes, Motivo = i >= ids.Count - excedentes ? req.Motivo?.Trim() : null, CriadoPor = _usuario.Nome
        }).ToList();
        _db.Escalas.AddRange(novas);
        await _db.SaveChangesAsync();
        return novas.Select(e => e.Id).ToList();
    }

    public async Task<List<int>> AbrirVagasAsync(VagasRequest req)
    {
        ValidarTurnoTipo(req.Turno, req.Tipo);
        await ExigirModalidadeAtivaAsync(req.Tipo);
        if (req.Quantidade < 1 || req.Quantidade > 20) throw new RegraNegocioException("Informe de 1 a 20 vagas.");
        var local = await LocalDoEventoAsync(req.Tipo, req.CustodiaId, req.LocalId, req.Data);
        var excedentes = await ExcedentesAsync(req.Tipo, local.CustodiaId, req.Data, req.Turno, req.Quantidade, req.AutorizarExcedente, req.Motivo);
        var novas = Enumerable.Range(0, req.Quantidade).Select(i => new Escala
        {
            Data = req.Data, Turno = req.Turno, Tipo = req.Tipo, CustodiaId = local.CustodiaId, LocalId = local.Id, Emergencial = true,
            Excedente = i >= req.Quantidade - excedentes, Motivo = i >= req.Quantidade - excedentes ? req.Motivo?.Trim() : null, CriadoPor = _usuario.Nome
        }).ToList();
        _db.Escalas.AddRange(novas);
        await _db.SaveChangesAsync();
        return novas.Select(e => e.Id).ToList();
    }

    /// <summary>Ativa (mostra aos policiais) ou oculta as vagas emergenciais abertas da data.</summary>
    public async Task<int> AtivarVagasAsync(AtivarVagasRequest req)
    {
        var vagas = await _db.Escalas.Where(e => e.Data == req.Data && e.ServidorId == null && e.Situacao == SituacoesEscala.Escalado && e.VagaAtiva != req.Ativa).ToListAsync();
        foreach (var v in vagas) { v.VagaAtiva = req.Ativa; v.AlteradoEm = DateTime.UtcNow; v.AlteradoPor = _usuario.Nome; }
        await _db.SaveChangesAsync();
        return vagas.Count;
    }

    /// <summary>
    /// Substituição, falta (com bloqueio automático), falta justificada ou cancelamento. O registro original fica na
    /// escala com a nova situação (fora do pagamento) e o substituto entra numa linha nova ligada a ele.
    /// </summary>
    public async Task<int?> OcorrenciaAsync(int id, OcorrenciaRequest req)
    {
        var e = await _db.Escalas.Include(x => x.Local).Include(x => x.Unidade).Include(x => x.Servidor).FirstOrDefaultAsync(x => x.Id == id)
                ?? throw new NaoEncontradoException("Escala não encontrada.");
        if (e.Situacao != SituacoesEscala.Escalado) throw new RegraNegocioException("Esta escala já foi substituída ou cancelada.");
        if (string.IsNullOrWhiteSpace(req.Motivo)) throw new RegraNegocioException("Informe o motivo.");
        var acao = req.Acao?.ToUpperInvariant();
        var temSubstituto = req.NovoServidorId.HasValue || req.AbrirVaga;
        if (req.NovoServidorId.HasValue && req.NovoServidorId == e.ServidorId) throw new RegraNegocioException("O substituto deve ser outro policial.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        switch (acao)
        {
            case "CANCELAR":
                e.Situacao = SituacoesEscala.Cancelado;
                break;
            case "SUBSTITUIR":
                if (e.ServidorId == null) throw new RegraNegocioException("Vaga aberta não tem policial para substituir: cancele a vaga.");
                if (!temSubstituto) throw new RegraNegocioException("Escolha o substituto ou abra uma vaga emergencial.");
                e.Situacao = SituacoesEscala.Substituido;
                break;
            case "FALTA":
            case "FALTA_JUSTIFICADA":
                if (e.ServidorId == null) throw new RegraNegocioException("Vaga aberta não tem policial.");
                e.Situacao = SituacoesEscala.Falta;
                break;
            default:
                throw new RegraNegocioException("Ação inválida.");
        }
        e.Motivo = string.IsNullOrEmpty(e.Motivo) ? req.Motivo.Trim() : $"{e.Motivo} | {req.Motivo.Trim()}";
        e.AlteradoEm = DateTime.UtcNow;
        e.AlteradoPor = _usuario.Nome;
        await _db.SaveChangesAsync();

        if (acao == "FALTA")
        {
            var evento = e.Tipo switch
            {
                TiposEvento.Reforco => $"reforço na {e.Unidade?.Sigla ?? e.Unidade?.Nome}",
                TiposEvento.Fiscalizacao => "fiscalização das custódias",
                _ => $"{(e.Tipo == TiposEvento.Custodia ? "custódia" : "apresentação")} no {e.Local?.Sigla ?? e.Local?.Nome}"
            };
            _db.Bloqueios.Add(new Bloqueio
            {
                ServidorId = e.ServidorId!.Value, Origem = OrigensBloqueio.Falta, Inicio = e.Data.AddDays(1), Fim = e.Data.AddDays(_p.DiasBloqueioFalta),
                Motivo = $"Falta sem justificativa: {evento} em {e.Data:dd/MM/yyyy} ({e.Turno.ToLower()}). {req.Motivo.Trim()}", CriadoPor = _usuario.Nome
            });
        }

        int? novoId = null;
        if (acao != "CANCELAR" && temSubstituto)
        {
            if (req.NovoServidorId.HasValue) await ValidarPolicialAsync(req.NovoServidorId.Value, e.Data, e.Turno, false, e.Tipo);
            var nova = new Escala
            {
                Data = e.Data, Turno = e.Turno, Tipo = e.Tipo, CustodiaId = e.CustodiaId, LocalId = e.LocalId, UnidadeId = e.UnidadeId,
                TipoReforco = e.TipoReforco, ServidorId = req.NovoServidorId, Emergencial = !req.NovoServidorId.HasValue,
                VagaAtiva = !req.NovoServidorId.HasValue, SubstitutoDeId = e.Id, Excedente = e.Excedente, CriadoPor = _usuario.Nome,
                Motivo = $"Substitui {e.Servidor?.Nome}: {req.Motivo.Trim()}"
            };
            _db.Escalas.Add(nova);
            await _db.SaveChangesAsync();
            novoId = nova.Id;
        }
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return novoId;
    }

    public async Task PublicarAsync(PublicarRequest req)
    {
        var tipos = (req.Tipos ?? Array.Empty<string>()).Distinct().ToList();
        if (tipos.Count == 0 || tipos.Any(t => !TiposEvento.Publicaveis.Contains(t))) throw new RegraNegocioException("Escolha custódia, apresentação ou ambas.");
        foreach (var t in tipos)
            if (!await _db.Publicacoes.AnyAsync(p => p.Data == req.Data && p.Tipo == t && p.DespublicadaEm == null))
                _db.Publicacoes.Add(new Publicacao { Data = req.Data, Tipo = t, PublicadaPor = _usuario.Nome });
        await _db.SaveChangesAsync();
    }

    public async Task DespublicarAsync(DateOnly data, string tipo)
    {
        var p = await _db.Publicacoes.FirstOrDefaultAsync(x => x.Data == data && x.Tipo == tipo && x.DespublicadaEm == null)
                ?? throw new RegraNegocioException("Esta escala não está publicada.");
        p.DespublicadaEm = DateTime.UtcNow;
        p.DespublicadaPor = _usuario.Nome;
        await _db.SaveChangesAsync();
    }
}
