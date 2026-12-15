using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record ModalidadeDto(string Codigo, string Nome, string NomePlural, string Comportamento, bool Ativa, int Ordem, decimal? ValorVigente);
public record ModalidadeRequest(string Nome, string NomePlural, bool Ativa, int Ordem);
public record ValorDto(int Id, string? Modalidade, string? ModalidadeNome, decimal Valor, DateOnly VigenteDesde, DateOnly? VigenteAte,
    string? Fundamento, DateTime CriadoEm, string? CriadoPor, bool Excluivel);
public record ValorRequest(string? Modalidade, decimal Valor, DateOnly VigenteDesde, string? Fundamento);

/// <summary>
/// Tabela de valores carregada de uma vez para calcular o valor de muitos PJES (relatórios do mês). Regra: o valor da
/// modalidade vigente na data, se houver; senão o valor geral vigente na data.
/// </summary>
public class TabelaValores
{
    private readonly List<ValorPjes> _valores;

    public TabelaValores(IEnumerable<ValorPjes> valores) => _valores = valores.OrderByDescending(v => v.VigenteDesde).ToList();

    public decimal? Valor(string modalidade, DateOnly data) =>
        _valores.FirstOrDefault(v => v.Modalidade == modalidade && v.VigenteDesde <= data)?.Valor
        ?? _valores.FirstOrDefault(v => v.Modalidade == null && v.VigenteDesde <= data)?.Valor;
}

/// <summary>
/// Modalidades do PJES e valores por vigência (pedido da Central, 02/12/2026), para acompanhar mudanças da legislação
/// sem nova versão do sistema. As 4 modalidades de origem têm regras próprias; uma modalidade nova é lançada
/// diretamente pela Central (comportamento AVULSO, como a fiscalização).
/// </summary>
public class ModalidadesService
{
    private readonly PjesContext _db;
    private readonly IUsuarioAtual _usuario;

    public ModalidadesService(PjesContext db, IUsuarioAtual usuario)
    {
        _db = db;
        _usuario = usuario;
    }

    public async Task<TabelaValores> TabelaAsync() => new(await _db.Valores.AsNoTracking().ToListAsync());

    public async Task<List<Modalidade>> TodasAsync() => await _db.Modalidades.AsNoTracking().OrderBy(m => m.Ordem).ThenBy(m => m.Nome).ToListAsync();

    public async Task<List<ModalidadeDto>> ListarAsync(bool somenteAtivas = false)
    {
        var tabela = await TabelaAsync();
        var hoje = Datas.Hoje();
        return (await TodasAsync()).Where(m => !somenteAtivas || m.Ativa)
            .Select(m => new ModalidadeDto(m.Codigo, m.Nome, m.NomePlural, m.Comportamento, m.Ativa, m.Ordem, tabela.Valor(m.Codigo, hoje))).ToList();
    }

    /// <summary>Confere que a modalidade existe, está ativa e tem o comportamento esperado; devolve o nome.</summary>
    public async Task<Modalidade> ExigirAtivaAsync(string codigo, string? comportamento = null)
    {
        var m = await _db.Modalidades.AsNoTracking().FirstOrDefaultAsync(x => x.Codigo == codigo)
                ?? throw new RegraNegocioException("Modalidade de PJES inválida.");
        if (comportamento != null && m.Comportamento != comportamento) throw new RegraNegocioException($"{m.Nome} não é lançada por aqui.");
        if (!m.Ativa) throw new RegraNegocioException($"A modalidade {m.Nome} está desativada. Fale com o administrador do PJES.");
        return m;
    }

    private static void Validar(ModalidadeRequest req)
    {
        if (string.IsNullOrWhiteSpace(req.Nome) || req.Nome.Trim().Length > 80) throw new RegraNegocioException("Informe o nome da modalidade (até 80 caracteres).");
        if (string.IsNullOrWhiteSpace(req.NomePlural) || req.NomePlural.Trim().Length > 80) throw new RegraNegocioException("Informe o nome no plural (até 80 caracteres).");
    }

    private async Task NomeLivreAsync(string nome, string? codigoAtual)
    {
        var n = nome.Trim().ToLower();
        if (await _db.Modalidades.AnyAsync(m => m.Nome.ToLower() == n && m.Codigo != codigoAtual))
            throw new RegraNegocioException("Já existe uma modalidade com esse nome.");
    }

    /// <summary>Código a partir do nome: maiúsculas sem acento, até 12 caracteres, sem repetir.</summary>
    private async Task<string> GerarCodigoAsync(string nome)
    {
        var sb = new StringBuilder();
        foreach (var c in nome.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(c)) sb.Append(char.ToUpperInvariant(c));
            else if (sb.Length > 0 && sb[^1] != '_') sb.Append('_');
        }
        var baseCodigo = sb.ToString().Trim('_');
        if (baseCodigo.Length < 2) baseCodigo = "MODALIDADE";
        baseCodigo = baseCodigo[..Math.Min(12, baseCodigo.Length)].TrimEnd('_');
        var codigo = baseCodigo;
        for (var i = 2; await _db.Modalidades.AnyAsync(m => m.Codigo == codigo); i++)
            codigo = $"{baseCodigo[..Math.Min(baseCodigo.Length, 12 - i.ToString().Length)]}{i}";
        return codigo;
    }

    public async Task<string> CriarAsync(ModalidadeRequest req)
    {
        Validar(req);
        await NomeLivreAsync(req.Nome, null);
        var m = new Modalidade
        {
            Codigo = await GerarCodigoAsync(req.Nome), Nome = req.Nome.Trim(), NomePlural = req.NomePlural.Trim(),
            Comportamento = Comportamentos.Avulso, Ativa = req.Ativa,
            Ordem = req.Ordem > 0 ? req.Ordem : (await _db.Modalidades.MaxAsync(x => (int?)x.Ordem) ?? 0) + 1
        };
        _db.Modalidades.Add(m);
        await _db.SaveChangesAsync();
        return m.Codigo;
    }

    /// <summary>Renomeia, reordena e ativa/desativa. O comportamento nunca muda. Desativar não mexe no histórico.</summary>
    public async Task SalvarAsync(string codigo, ModalidadeRequest req)
    {
        Validar(req);
        var m = await _db.Modalidades.FindAsync(codigo) ?? throw new NaoEncontradoException("Modalidade não encontrada.");
        await NomeLivreAsync(req.Nome, codigo);
        m.Nome = req.Nome.Trim();
        m.NomePlural = req.NomePlural.Trim();
        m.Ativa = req.Ativa;
        m.Ordem = req.Ordem;
        m.AlteradoEm = DateTime.UtcNow;
        m.AlteradoPor = _usuario.Nome;
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ valores

    /// <summary>Vigências do mais recente para o mais antigo, com a data em que cada uma deixou de valer.</summary>
    public async Task<List<ValorDto>> ValoresAsync()
    {
        var nomes = await _db.Modalidades.AsNoTracking().ToDictionaryAsync(m => m.Codigo, m => m.Nome);
        var valores = await _db.Valores.AsNoTracking().OrderByDescending(v => v.VigenteDesde).ToListAsync();
        var hoje = Datas.Hoje();
        return valores.Select(v =>
        {
            var proxima = valores.Where(o => o.Modalidade == v.Modalidade && o.VigenteDesde > v.VigenteDesde).MinBy(o => o.VigenteDesde);
            return new ValorDto(v.Id, v.Modalidade, v.Modalidade == null ? null : nomes.GetValueOrDefault(v.Modalidade), v.Valor, v.VigenteDesde,
                proxima?.VigenteDesde.AddDays(-1), v.Fundamento, v.CriadoEm, v.CriadoPor, v.VigenteDesde > hoje);
        }).ToList();
    }

    /// <summary>
    /// Nova vigência. Começa no máximo no 1º dia do mês corrente: meses anteriores já foram (ou estão sendo) pagos e
    /// não podem ter o valor trocado pelo sistema.
    /// </summary>
    public async Task<int> CriarValorAsync(ValorRequest req)
    {
        if (req.Valor <= 0 || req.Valor > 100_000) throw new RegraNegocioException("Informe um valor maior que zero.");
        if (decimal.Round(req.Valor, 2) != req.Valor) throw new RegraNegocioException("Use no máximo 2 casas decimais.");
        var hoje = Datas.Hoje();
        var inicioMes = new DateOnly(hoje.Year, hoje.Month, 1);
        if (req.VigenteDesde < inicioMes)
            throw new RegraNegocioException($"A vigência começa no máximo em {inicioMes:dd/MM/yyyy}: meses anteriores já foram fechados.");
        var modalidade = string.IsNullOrWhiteSpace(req.Modalidade) ? null : req.Modalidade;
        if (modalidade != null && !await _db.Modalidades.AnyAsync(m => m.Codigo == modalidade)) throw new RegraNegocioException("Modalidade inválida.");
        if (await _db.Valores.AnyAsync(v => v.Modalidade == modalidade && v.VigenteDesde == req.VigenteDesde))
            throw new RegraNegocioException("Já existe um valor com esse início para essa modalidade. Exclua-o antes, se ainda não começou.");
        var v = new ValorPjes
        {
            Modalidade = modalidade, Valor = req.Valor, VigenteDesde = req.VigenteDesde,
            Fundamento = string.IsNullOrWhiteSpace(req.Fundamento) ? null : req.Fundamento.Trim(), CriadoPor = _usuario.Nome
        };
        _db.Valores.Add(v);
        await _db.SaveChangesAsync();
        return v.Id;
    }

    /// <summary>Só se exclui vigência que ainda não começou (lançada por engano). As demais ficam como histórico.</summary>
    public async Task ExcluirValorAsync(int id)
    {
        var v = await _db.Valores.FindAsync(id) ?? throw new NaoEncontradoException("Valor não encontrado.");
        if (v.VigenteDesde <= Datas.Hoje()) throw new RegraNegocioException("Este valor já está em vigor e faz parte do histórico. Para mudar, cadastre uma nova vigência.");
        _db.Valores.Remove(v);
        await _db.SaveChangesAsync();
    }
}
