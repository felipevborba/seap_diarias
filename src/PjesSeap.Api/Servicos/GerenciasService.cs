using Microsoft.EntityFrameworkCore;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record UnidadeResumoDto(int Id, string Nome);
public record GerenciaDto(int Id, string Nome, string? Sigla, bool Ativa, List<UnidadeResumoDto> Unidades);
public record GerenciaRequest(string Nome, string? Sigla, bool Ativa, int[]? UnidadeIds);

/// <summary>
/// Gerências da SEAP e suas unidades, para filtrar e agrupar os relatórios do PJES (pedido da Central, 02/12/2026).
/// Uma unidade pertence a uma gerência só: ao ser incluída numa, sai da anterior.
/// </summary>
public class GerenciasService
{
    private readonly PjesContext _db;

    public GerenciasService(PjesContext db) => _db = db;

    private static string NomeUnidade(Seap.Compartilhado.Modelos.Unidade u) => u.Sigla != null ? $"{u.Sigla} · {u.Nome}" : u.Nome;

    public async Task<List<GerenciaDto>> ListarAsync()
    {
        var gerencias = await _db.Gerencias.AsNoTracking().OrderBy(g => g.Nome).ToListAsync();
        var ligacoes = await (from ug in _db.UnidadesGerencias.AsNoTracking()
                              join u in _db.Unidades.AsNoTracking() on ug.UnidadeId equals u.Id
                              select new { ug.GerenciaId, u }).ToListAsync();
        return gerencias.Select(g => new GerenciaDto(g.Id, g.Nome, g.Sigla, g.Ativa,
            ligacoes.Where(l => l.GerenciaId == g.Id).Select(l => new UnidadeResumoDto(l.u.Id, NomeUnidade(l.u))).OrderBy(u => u.Nome).ToList())).ToList();
    }

    /// <summary>Gerência de cada unidade (para os relatórios).</summary>
    public async Task<Dictionary<int, Gerencia>> PorUnidadeAsync() =>
        await (from ug in _db.UnidadesGerencias.AsNoTracking()
               join g in _db.Gerencias.AsNoTracking() on ug.GerenciaId equals g.Id
               select new { ug.UnidadeId, g }).ToDictionaryAsync(x => x.UnidadeId, x => x.g);

    public async Task<int> SalvarAsync(int? id, GerenciaRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Nome) || req.Nome.Trim().Length > 120) throw new RegraNegocioException("Informe o nome da gerência (até 120 caracteres).");
        var nome = req.Nome.Trim();
        if (await _db.Gerencias.AnyAsync(g => g.Nome.ToLower() == nome.ToLower() && g.Id != id)) throw new RegraNegocioException("Já existe uma gerência com esse nome.");
        var unidades = (req.UnidadeIds ?? Array.Empty<int>()).Distinct().ToList();
        if (unidades.Count > 0 && await _db.Unidades.CountAsync(u => unidades.Contains(u.Id)) != unidades.Count)
            throw new RegraNegocioException("Unidade não encontrada.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var g = id == null ? _db.Gerencias.Add(new Gerencia()).Entity
            : await _db.Gerencias.FindAsync(id.Value) ?? throw new NaoEncontradoException("Gerência não encontrada.");
        g.Nome = nome;
        g.Sigla = string.IsNullOrWhiteSpace(req.Sigla) ? null : req.Sigla.Trim();
        g.Ativa = req.Ativa;
        await _db.SaveChangesAsync();

        var atuais = await _db.UnidadesGerencias.Where(x => x.GerenciaId == g.Id || unidades.Contains(x.UnidadeId)).ToListAsync();
        _db.UnidadesGerencias.RemoveRange(atuais.Where(x => !unidades.Contains(x.UnidadeId) || x.GerenciaId != g.Id));
        await _db.SaveChangesAsync();
        var mantidas = atuais.Where(x => unidades.Contains(x.UnidadeId) && x.GerenciaId == g.Id).Select(x => x.UnidadeId).ToHashSet();
        _db.UnidadesGerencias.AddRange(unidades.Where(u => !mantidas.Contains(u)).Select(u => new UnidadeGerencia { UnidadeId = u, GerenciaId = g.Id }));
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return g.Id;
    }

    public async Task ExcluirAsync(int id)
    {
        var g = await _db.Gerencias.FindAsync(id) ?? throw new NaoEncontradoException("Gerência não encontrada.");
        _db.UnidadesGerencias.RemoveRange(await _db.UnidadesGerencias.Where(x => x.GerenciaId == id).ToListAsync());
        _db.Gerencias.Remove(g);
        await _db.SaveChangesAsync();
    }
}
