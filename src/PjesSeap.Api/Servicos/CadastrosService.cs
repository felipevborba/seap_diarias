using Microsoft.EntityFrameworkCore;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record RegiaoDto(int Id, string Nome, bool Ativo, int Locais);
public record RegiaoRequest(string Nome, bool Ativo);
public record LocalDto(int Id, string Tipo, string? Sigla, string Nome, int? RegiaoId, string? Regiao, int? MunicipioId, string? Municipio, bool Interior, bool Ativo);
public record LocalRequest(string Tipo, string? Sigla, string Nome, int? RegiaoId, int? MunicipioId, bool Interior, bool Ativo);

/// <summary>Cadastros de apoio do PJES: regiões de atuação e locais (hospitais e fóruns).</summary>
public class CadastrosService
{
    private readonly PjesContext _db;

    public CadastrosService(PjesContext db) => _db = db;

    // ------------------------------------------------------------------ regiões

    public Task<List<RegiaoDto>> RegioesAsync() => _db.Regioes.AsNoTracking().OrderBy(r => r.Nome)
        .Select(r => new RegiaoDto(r.Id, r.Nome, r.Ativo, _db.Locais.Count(l => l.RegiaoId == r.Id)))
        .ToListAsync();

    public async Task<int> SalvarRegiaoAsync(int? id, RegiaoRequest req)
    {
        var nome = req.Nome?.Trim();
        if (string.IsNullOrEmpty(nome)) throw new RegraNegocioException("Informe o nome da região.");
        if (await _db.Regioes.AnyAsync(r => r.Nome.ToLower() == nome.ToLower() && r.Id != id))
            throw new RegraNegocioException("Já existe uma região com esse nome.");
        var regiao = id.HasValue
            ? await _db.Regioes.FindAsync(id.Value) ?? throw new NaoEncontradoException("Região não encontrada.")
            : _db.Regioes.Add(new RegiaoAtuacao()).Entity;
        regiao.Nome = nome;
        regiao.Ativo = req.Ativo;
        await _db.SaveChangesAsync();
        return regiao.Id;
    }

    public async Task ExcluirRegiaoAsync(int id)
    {
        var regiao = await _db.Regioes.FindAsync(id) ?? throw new NaoEncontradoException("Região não encontrada.");
        if (await _db.Locais.AnyAsync(l => l.RegiaoId == id))
            throw new RegraNegocioException("A região tem locais vinculados. Desative-a em vez de excluir.");
        _db.Regioes.Remove(regiao);
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ locais

    public async Task<List<LocalDto>> LocaisAsync(string? tipo, string? busca, bool somenteAtivos)
    {
        var q = _db.Locais.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(tipo)) q = q.Where(l => l.Tipo == tipo);
        if (somenteAtivos) q = q.Where(l => l.Ativo);
        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = $"%{busca.Trim()}%";
            q = q.Where(l => EF.Functions.ILike(EF.Functions.Unaccent(l.Nome), EF.Functions.Unaccent(termo))
                             || EF.Functions.ILike(l.Sigla ?? "", termo));
        }
        return await q.OrderBy(l => l.Tipo).ThenBy(l => l.Nome)
            .Select(l => new LocalDto(l.Id, l.Tipo, l.Sigla, l.Nome, l.RegiaoId, l.Regiao != null ? l.Regiao.Nome : null,
                l.MunicipioId, l.Municipio != null ? l.Municipio.Nome + "/" + l.Municipio.Uf.Sigla : null, l.Interior, l.Ativo))
            .ToListAsync();
    }

    public async Task<int> SalvarLocalAsync(int? id, LocalRequest req)
    {
        if (!TiposLocal.Todos.Contains(req.Tipo)) throw new RegraNegocioException("Tipo de local inválido.");
        var nome = req.Nome?.Trim();
        if (string.IsNullOrEmpty(nome)) throw new RegraNegocioException("Informe o nome do local.");
        if (await _db.Locais.AnyAsync(l => l.Tipo == req.Tipo && l.Nome.ToLower() == nome.ToLower() && l.Id != id))
            throw new RegraNegocioException("Já existe um local desse tipo com esse nome.");
        if (req.RegiaoId.HasValue && !await _db.Regioes.AnyAsync(r => r.Id == req.RegiaoId))
            throw new RegraNegocioException("Região não encontrada.");

        var local = id.HasValue
            ? await _db.Locais.FindAsync(id.Value) ?? throw new NaoEncontradoException("Local não encontrado.")
            : _db.Locais.Add(new Local()).Entity;
        local.Tipo = req.Tipo;
        local.Sigla = string.IsNullOrWhiteSpace(req.Sigla) ? null : req.Sigla.Trim().ToUpperInvariant();
        local.Nome = nome;
        local.RegiaoId = req.RegiaoId;
        local.MunicipioId = req.MunicipioId;
        local.Interior = req.Interior;
        local.Ativo = req.Ativo;
        await _db.SaveChangesAsync();
        return local.Id;
    }

    public async Task ExcluirLocalAsync(int id)
    {
        var local = await _db.Locais.FindAsync(id) ?? throw new NaoEncontradoException("Local não encontrado.");
        _db.Locais.Remove(local);
        await _db.SaveChangesAsync();
    }
}
