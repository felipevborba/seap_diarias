using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Acesso;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record OpcaoPortalDto(int Id, string Nome);
public record OpcoesPortalDto(DateOnly Hoje, DateOnly Ate, List<OpcaoPortalDto> Regioes, List<OpcaoPortalDto> Foruns);
public record DisponibilidadeItem(DateOnly Data, string Turno, string Tipo, int[]? RegiaoIds, int[]? ForumIds);
public record DisponibilidadePortalDto(DateOnly Data, string Turno, string Tipo, List<int> RegiaoIds, List<int> ForumIds, DateTime CriadoEm, bool Escalado);
public record SalvarDisponibilidadesRequest(List<DisponibilidadeItem> Itens);
public record ResultadoDisponibilidadesDto(int Incluidas, int Alteradas, int Retiradas);
public record InicioPortalDto(string Nome, string? Matricula, string? Unidade, string? Plantao, string Perfil, DateOnly? BloqueadoAte,
    int PjesNoMes, int TetoMes, List<EscalaItemDto> Proximas, int VagasAbertas, List<EscalaItemDto> CustodiasAgora, int? UnidadeSupervisor,
    string? UnidadeSupervisorNome);

/// <summary>
/// Portal do policial: o que ele vê e faz sobre si mesmo. A escala de custódia e apresentação só aparece depois de
/// publicada pela Central; reforços aparecem sempre (são lançados pelo supervisor da unidade).
/// </summary>
public class PortalService
{
    private readonly PjesContext _db;
    private readonly EscalaService _escala;
    private readonly CustodiasService _custodias;
    private readonly ParametrosPjes _p;
    private readonly CacheEscala _cache;

    public PortalService(PjesContext db, EscalaService escala, CustodiasService custodias, IOptions<ParametrosPjes> p, CacheEscala cache)
    {
        _cache = cache;
        _db = db;
        _escala = escala;
        _custodias = custodias;
        _p = p.Value;
    }

    /// <summary>Confere a cada chamada que o acesso continua ativo (a Central pode suspender durante a sessão).</summary>
    private async Task<AcessoPolicial> AcessoAsync(int servidorId) =>
        await _db.AcessosPoliciais.AsNoTracking().Include(a => a.Unidade).FirstOrDefaultAsync(a => a.ServidorId == servidorId && a.Ativo && a.SenhaHash != null)
        ?? throw new AcessoNegadoException("Seu acesso ao PJES não está ativo. Procure a Central de Custódia.");

    /// <summary>
    /// Escalas que o policial pode ver: reforços e lançamentos avulsos da Central (fiscalização e modalidades novas),
    /// que não passam por publicação, e eventos de datas publicadas.
    /// </summary>
    private IQueryable<Escala> Visiveis() => _db.Escalas.Where(e => e.Tipo == TiposEvento.Reforco
        || _db.Modalidades.Any(m => m.Codigo == e.Tipo && m.Comportamento == Comportamentos.Avulso)
        || _db.Publicacoes.Any(p => p.Data == e.Data && p.Tipo == e.Tipo && p.DespublicadaEm == null));

    private IQueryable<Escala> VagasAbertas(DateOnly hoje) => _db.Escalas.Where(e => e.ServidorId == null && e.Emergencial && e.VagaAtiva
        && e.Situacao == SituacoesEscala.Escalado && e.Data >= hoje);

    public async Task<InicioPortalDto> InicioAsync(int servidorId)
    {
        var a = await AcessoAsync(servidorId);
        var hoje = Datas.Hoje();
        var s = await _db.Servidores.AsNoTracking().Where(x => x.Id == servidorId)
            .Select(x => new { x.Nome, x.Matricula, Unidade = x.Unidade != null ? x.Unidade.Sigla ?? x.Unidade.Nome : null }).FirstAsync();
        var plantao = await _db.Policiais.Where(p => p.ServidorId == servidorId).Select(p => p.Plantao).FirstOrDefaultAsync();
        var bloqueio = (await _escala.BloqueadosAsync(new[] { servidorId }, hoje)).TryGetValue(servidorId, out var ate) ? ate : (DateOnly?)null;
        var noMes = (await _escala.RankingAsync(new[] { servidorId }, hoje)).GetValueOrDefault(servidorId);
        var proximas = (await _escala.Projetar(Visiveis().Where(e => e.ServidorId == servidorId && e.Data >= hoje && e.Situacao == SituacoesEscala.Escalado)).ToListAsync())
            .OrderBy(e => e.Data).ThenBy(e => e.Turno == Turnos.Dia ? 0 : 1).Take(10).ToList();
        return new InicioPortalDto(s.Nome, s.Matricula, s.Unidade, plantao, a.Perfil, bloqueio, noMes, _p.TetoPolicialMes, proximas,
            await VagasAbertas(hoje).CountAsync(), await CustodiasAgoraAsync(servidorId),
            a.Perfil == PerfisPortal.Supervisor ? a.UnidadeId : null, a.Perfil == PerfisPortal.Supervisor ? a.Unidade?.Sigla ?? a.Unidade?.Nome : null);
    }

    // ------------------------------------------------------------------ disponibilidade

    public async Task<OpcoesPortalDto> OpcoesAsync()
    {
        var hoje = Datas.Hoje();
        return new OpcoesPortalDto(hoje, hoje.AddDays(_p.DiasDisponibilidade),
            await _db.Regioes.AsNoTracking().Where(r => r.Ativo).OrderBy(r => r.Nome).Select(r => new OpcaoPortalDto(r.Id, r.Nome)).ToListAsync(),
            await _db.Locais.AsNoTracking().Where(l => l.Tipo == TiposLocal.Forum && l.Ativo).OrderBy(l => l.Nome).Select(l => new OpcaoPortalDto(l.Id, l.Nome)).ToListAsync());
    }

    public async Task<List<DisponibilidadePortalDto>> DisponibilidadesAsync(int servidorId)
    {
        await AcessoAsync(servidorId);
        var hoje = Datas.Hoje();
        return await _db.Disponibilidades.AsNoTracking().Where(d => d.ServidorId == servidorId && d.CanceladoEm == null && d.Data >= hoje)
            .OrderBy(d => d.Data).ThenBy(d => d.Turno)
            .Select(d => new DisponibilidadePortalDto(d.Data, d.Turno, d.Tipo, d.RegiaoIds, d.ForumIds, d.CriadoEm,
                _db.Escalas.Any(e => e.ServidorId == servidorId && e.Data == d.Data && e.Turno == d.Turno && e.Situacao == SituacoesEscala.Escalado)))
            .ToListAsync();
    }

    /// <summary>
    /// Grava a agenda de hoje até o limite: inclui o que é novo, altera regiões/fóruns e retira o que saiu da lista.
    /// O que não mudou mantém a data e hora do lançamento original (prova de que o policial se ofereceu).
    /// </summary>
    public async Task<ResultadoDisponibilidadesDto> SalvarDisponibilidadesAsync(int servidorId, SalvarDisponibilidadesRequest req)
    {
        await AcessoAsync(servidorId);
        var hoje = Datas.Hoje();
        var limite = hoje.AddDays(_p.DiasDisponibilidade);
        var regioesAtivas = await _db.Regioes.Where(r => r.Ativo).Select(r => r.Id).ToListAsync();
        var forunsAtivos = await _db.Locais.Where(l => l.Tipo == TiposLocal.Forum && l.Ativo).Select(l => l.Id).ToListAsync();

        var novos = new Dictionary<(DateOnly, string, string), (List<int> Regioes, List<int> Foruns)>();
        foreach (var i in req.Itens ?? new())
        {
            if (i.Data < hoje || i.Data > limite) throw new RegraNegocioException($"Lance datas de {hoje:dd/MM} a {limite:dd/MM/yyyy}.");
            if (!Turnos.Todos.Contains(i.Turno) || !TiposEvento.Publicaveis.Contains(i.Tipo)) throw new RegraNegocioException("Turno ou tipo inválido.");
            var regioes = i.Tipo == TiposEvento.Custodia ? (i.RegiaoIds ?? Array.Empty<int>()).Distinct().OrderBy(x => x).ToList() : new();
            var foruns = i.Tipo == TiposEvento.Apresentacao ? (i.ForumIds ?? Array.Empty<int>()).Distinct().OrderBy(x => x).ToList() : new();
            if (i.Tipo == TiposEvento.Custodia && (regioes.Count == 0 || regioes.Any(r => !regioesAtivas.Contains(r))))
                throw new RegraNegocioException($"Escolha ao menos uma região válida para a custódia de {i.Data:dd/MM}.");
            if (i.Tipo == TiposEvento.Apresentacao && (foruns.Count == 0 || foruns.Any(f => !forunsAtivos.Contains(f))))
                throw new RegraNegocioException($"Escolha ao menos um fórum para a apresentação de {i.Data:dd/MM}.");
            if (!novos.TryAdd((i.Data, i.Turno, i.Tipo), (regioes, foruns))) throw new RegraNegocioException($"Data repetida: {i.Data:dd/MM} ({i.Turno.ToLower()}).");
        }

        var atuais = await _db.Disponibilidades.Where(d => d.ServidorId == servidorId && d.CanceladoEm == null && d.Data >= hoje).ToListAsync();
        var escalados = await _db.Escalas.Where(e => e.ServidorId == servidorId && e.Data >= hoje && e.Situacao == SituacoesEscala.Escalado)
            .Select(e => new { e.Data, e.Turno }).ToListAsync();
        int incluidas = 0, alteradas = 0, retiradas = 0;
        foreach (var d in atuais)
        {
            if (novos.Remove((d.Data, d.Turno, d.Tipo), out var n))
            {
                if (!n.Regioes.SequenceEqual(d.RegiaoIds.OrderBy(x => x)) || !n.Foruns.SequenceEqual(d.ForumIds.OrderBy(x => x)))
                {
                    d.RegiaoIds = n.Regioes;
                    d.ForumIds = n.Foruns;
                    alteradas++;
                }
                continue;
            }
            if (escalados.Any(e => e.Data == d.Data && e.Turno == d.Turno))
                throw new RegraNegocioException($"Você já está escalado em {d.Data:dd/MM} ({d.Turno.ToLower()}): essa data não pode ser retirada. Procure a Central.");
            d.CanceladoEm = DateTime.UtcNow;
            retiradas++;
        }
        foreach (var ((data, turno, tipo), n) in novos)
        {
            _db.Disponibilidades.Add(new Disponibilidade { ServidorId = servidorId, Data = data, Turno = turno, Tipo = tipo, RegiaoIds = n.Regioes, ForumIds = n.Foruns });
            incluidas++;
        }
        await _db.SaveChangesAsync();
        return new ResultadoDisponibilidadesDto(incluidas, alteradas, retiradas);
    }

    // ------------------------------------------------------------------ escalas

    public async Task<List<EscalaItemDto>> MinhasEscalasAsync(int servidorId, DateOnly de, DateOnly ate)
    {
        await AcessoAsync(servidorId);
        if (ate < de || ate.DayNumber - de.DayNumber > 400) throw new RegraNegocioException("Período inválido (até 400 dias).");
        return (await _escala.Projetar(Visiveis().Where(e => e.ServidorId == servidorId && e.Data >= de && e.Data <= ate)).ToListAsync())
            .OrderBy(e => e.Data).ThenBy(e => e.Turno == Turnos.Dia ? 0 : 1).ToList();
    }

    public async Task<DiaEscalaDto> EscalaPublicadaAsync(int servidorId, DateOnly data)
    {
        await AcessoAsync(servidorId);
        // Igual para todos os policiais: às 16h centenas pedem a mesma data (ver CacheEscala).
        return await _cache.ObterAsync($"escala-publicada:{data:yyyy-MM-dd}", () => _escala.DiaAsync(data, somentePublicada: true));
    }

    public async Task<List<EscalaItemDto>> VagasAsync(int servidorId)
    {
        await AcessoAsync(servidorId);
        return (await _escala.Projetar(VagasAbertas(Datas.Hoje())).ToListAsync())
            .OrderBy(e => e.Data).ThenBy(e => e.Turno == Turnos.Dia ? 0 : 1).ThenBy(e => e.LocalSigla ?? e.Local).ToList();
    }

    /// <summary>Assume a vaga emergencial (o primeiro que pegar fica com ela). Bloqueado pode assumir.</summary>
    public async Task AssumirVagaAsync(int servidorId, int escalaId)
    {
        await AcessoAsync(servidorId);
        var hoje = Datas.Hoje();
        var vaga = await VagasAbertas(hoje).Where(e => e.Id == escalaId).Select(e => new { e.Data, e.Turno }).FirstOrDefaultAsync()
                   ?? throw new RegraNegocioException("Esta vaga não está mais disponível.");
        if (await _db.Escalas.AnyAsync(e => e.ServidorId == servidorId && e.Data == vaga.Data && e.Turno == vaga.Turno && e.Situacao == SituacoesEscala.Escalado))
            throw new RegraNegocioException($"Você já está escalado em {vaga.Data:dd/MM} ({vaga.Turno.ToLower()}).");
        // Atualização condicional: se outro policial assumiu no mesmo instante, nada é alterado.
        var nome = await _db.Servidores.Where(s => s.Id == servidorId).Select(s => s.Nome).FirstAsync();
        var n = await _db.Escalas.Where(e => e.Id == escalaId && e.ServidorId == null && e.Situacao == SituacoesEscala.Escalado && e.VagaAtiva)
            .ExecuteUpdateAsync(u => u.SetProperty(e => e.ServidorId, servidorId).SetProperty(e => e.AssumidaEm, DateTime.UtcNow)
                .SetProperty(e => e.AlteradoEm, DateTime.UtcNow).SetProperty(e => e.AlteradoPor, nome));
        if (n == 0) throw new RegraNegocioException("Outro policial assumiu esta vaga antes de você.");
        _cache.Invalidar(); // atualização direta no banco: não passa pelo interceptor

    }

    // ------------------------------------------------------------------ custódia em andamento

    /// <summary>Custódias em que o policial está escalado agora (hoje, ou a noite de ontem que entra pela madrugada).</summary>
    public async Task<List<EscalaItemDto>> CustodiasAgoraAsync(int servidorId)
    {
        var hoje = Datas.Hoje();
        var ontem = hoje.AddDays(-1);
        return (await _escala.Projetar(_db.Escalas.Where(e => e.ServidorId == servidorId && e.Tipo == TiposEvento.Custodia
                    && e.Situacao == SituacoesEscala.Escalado
                    && (e.Data == hoje || (e.Data == ontem && e.Turno == Turnos.Noite))
                    && e.Custodia!.Situacao == SituacoesCustodia.Internado)).ToListAsync())
            .ToList();
    }

    /// <summary>O policial escalado atualiza o setor (a Central não acompanha as mudanças ao longo do dia).</summary>
    public async Task InformarSetorAsync(int servidorId, int custodiaId, SetorRequest req)
    {
        await AcessoAsync(servidorId);
        if (!(await CustodiasAgoraAsync(servidorId)).Any(e => e.CustodiaId == custodiaId))
            throw new RegraNegocioException("Você só pode informar o setor da custódia em que está escalado agora.");
        await _custodias.InformarSetorAsync(custodiaId, req);
    }
}
