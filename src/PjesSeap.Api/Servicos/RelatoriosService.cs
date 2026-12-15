using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Respostas;

namespace PjesSeap.Api.Servicos;

public record ConsultaFiltro(string? Prontuario, string? Policial, DateOnly De, DateOnly Ate, string? Tipo, bool IncluirNaoRealizadas = false);
public record SerieDiaDto(DateOnly Data, int Custodia, int Apresentacao, int Reforco, int Fiscalizacao);
public record ItemContagemDto(string Rotulo, int Quantidade);
/// <param name="Fiscalizacao">Fiscalização e demais modalidades avulsas (lançadas pela Central).</param>
/// <param name="ValorTotal">Valor dos PJES pagos no mês, pela tabela de valores vigente em cada data.</param>
public record PainelDto(DateOnly Mes, int Teto, int Total, int Saldo, int Custodia, int Apresentacao, int Reforco, int Fiscalizacao,
    int ServicoOrdinario, int Policiais, List<SerieDiaDto> PorDia, List<ItemContagemDto> PorLotacao, List<ItemContagemDto> PorLocal,
    AmanhaDto Amanha, List<ItemContagemDto> PorModalidade, decimal ValorTotal);
public record AmanhaDto(DateOnly Data, bool CustodiaPublicada, bool ApresentacaoPublicada, int PostosLivres, int VagasAbertas, int VagasAtivas, int Escalados);

/// <summary>
/// Relatórios do PJES. Contam só escalas vigentes (ESCALADO) com policial; o serviço ordinário da Central sai do
/// pagamento e vai para uma aba própria. Férias e licenças ainda são conferidas à parte (integração com a GGP fora do escopo).
/// </summary>
/// <param name="GeradoEm">Em UTC (a tela mostra na hora de Pernambuco).</param>
public record RelatorioReforcosDto(DateOnly De, DateOnly Ate, string Unidade, DateTime GeradoEm, string? GeradoPor, int Lancados, int Cancelados,
    List<EscalaItemDto> Reforcos);

public record GerencialFiltro(DateOnly De, DateOnly Ate, int[]? UnidadeIds, int[]? GerenciaIds, string[]? Modalidades, string? Base, bool Detalhe = false);
public record ModalidadeColunaDto(string Codigo, string Nome);
public record GerencialGrupoDto(string Rotulo, Dictionary<string, int> PorModalidade, int Total, decimal Valor);
public record GerencialLinhaDto(DateOnly Data, string Turno, string Modalidade, string? Unidade, string? Gerencia, string Policial, string? Matricula,
    string? Local, string? Detento, string? Motivo, decimal? Valor);
/// <param name="Linhas">Detalhe (só quando pedido e até <see cref="RelatoriosService.MaxLinhasTela"/> linhas; o Excel traz sempre).</param>
public record GerencialDto(DateOnly De, DateOnly Ate, string Base, string Filtros, DateTime GeradoEm, string? GeradoPor, List<ModalidadeColunaDto> Modalidades,
    int Total, decimal Valor, int Policiais, List<GerencialGrupoDto> PorModalidade, List<GerencialGrupoDto> PorUnidade, List<GerencialGrupoDto> PorGerencia,
    List<GerencialGrupoDto> PorMes, List<GerencialLinhaDto>? Linhas, int TotalLinhas);

public static class BasesUnidade
{
    /// <summary>Unidade do evento: reforço = unidade reforçada; custódia = unidade do preso; demais = lotação do policial.</summary>
    public const string Evento = "EVENTO";
    /// <summary>Lotação do policial que trabalhou.</summary>
    public const string Lotacao = "LOTACAO";
}

public class RelatoriosService
{
    private readonly PjesContext _db;
    private readonly EscalaService _escala;
    private readonly CotasService _cotas;
    private readonly ParametrosPjes _p;
    private readonly IUsuarioAtual _usuario;
    private readonly ModalidadesService _modalidades;
    private readonly GerenciasService _gerencias;

    public RelatoriosService(PjesContext db, EscalaService escala, CotasService cotas, IOptions<ParametrosPjes> p, IUsuarioAtual usuario,
        ModalidadesService modalidades, GerenciasService gerencias)
    {
        _modalidades = modalidades;
        _gerencias = gerencias;
        _db = db;
        _escala = escala;
        _cotas = cotas;
        _p = p.Value;
        _usuario = usuario;
    }

    /// <summary>Modalidades que entram como colunas: as ativas e as desativadas que ainda têm PJES no período.</summary>
    private async Task<List<Modalidade>> ModalidadesDoPeriodoAsync(IEnumerable<Linha> linhas)
    {
        var usadas = linhas.Select(l => l.Tipo).ToHashSet();
        return (await _modalidades.TodasAsync()).Where(m => m.Ativa || usadas.Contains(m.Codigo)).ToList();
    }

    /// <summary>Modalidades com regra própria; as demais são lançamentos avulsos da Central.</summary>
    private static readonly string[] Tradicionais = { TiposEvento.Custodia, TiposEvento.Apresentacao, TiposEvento.Reforco };

    private static void Moeda(IXLCell c) => c.Style.NumberFormat.Format = "#,##0.00";

    private record Linha(int Id, DateOnly Data, string Turno, string Tipo, int ServidorId, string Nome, string? Matricula, string? Cpf,
        string? Lotacao, string? Banco, string? Agencia, string? Conta, bool Ordinario, bool Emergencial, string? Local, string? Unidade, string? Detento, string? Prontuario);

    private async Task<List<Linha>> RealizadasAsync(DateOnly ini, DateOnly fim) => await _db.Escalas.AsNoTracking()
        .Where(e => e.Data >= ini && e.Data <= fim && e.ServidorId != null && e.Situacao == SituacoesEscala.Escalado)
        .Select(e => new Linha(e.Id, e.Data, e.Turno, e.Tipo, e.ServidorId!.Value, e.Servidor!.Nome, e.Servidor.Matricula, e.Servidor.Cpf,
            e.Servidor.Unidade != null ? e.Servidor.Unidade.Sigla ?? e.Servidor.Unidade.Nome : null, e.Servidor.Banco, e.Servidor.Agencia, e.Servidor.Conta,
            _db.Policiais.Any(p => p.ServidorId == e.ServidorId && p.ServicoOrdinario), e.Emergencial,
            e.Local != null ? e.Local.Sigla ?? e.Local.Nome : null, e.Unidade != null ? e.Unidade.Sigla ?? e.Unidade.Nome : null,
            e.Custodia != null ? e.Custodia.Detento.Nome : null, e.Custodia != null ? e.Custodia.Detento.Prontuario : null))
        .ToListAsync();

    private static (DateOnly Ini, DateOnly Fim) Mes(DateOnly qualquer)
    {
        var ini = new DateOnly(qualquer.Year, qualquer.Month, 1);
        return (ini, ini.AddMonths(1).AddDays(-1));
    }

    private static string DiasTrabalhados(IEnumerable<Linha> ls) => string.Join(", ", ls.OrderBy(l => l.Data).ThenBy(l => l.Turno == Turnos.Dia ? 0 : 1)
        .Select(l => $"{l.Data:dd} {(l.Turno == Turnos.Dia ? "D" : "N")}"));

    private static void Cabecalho(IXLWorksheet ws, int linha, params string[] titulos)
    {
        for (var i = 0; i < titulos.Length; i++) ws.Cell(linha, i + 1).Value = titulos[i];
        var r = ws.Range(linha, 1, linha, titulos.Length);
        r.Style.Font.Bold = true;
        r.Style.Fill.BackgroundColor = XLColor.FromHtml("#DDE3EE");
        ws.SheetView.FreezeRows(linha);
    }

    private static void Titulo(IXLWorksheet ws, string titulo, string subtitulo)
    {
        ws.Cell(1, 1).Value = titulo;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;
        ws.Cell(2, 1).Value = subtitulo;
    }

    private static byte[] Salvar(XLWorkbook wb)
    {
        foreach (var ws in wb.Worksheets) ws.Columns().AdjustToContents(1, 400, 10, 80);
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    // ------------------------------------------------------------------ reforços por período

    /// <summary>
    /// Relatório de reforços de um período: do supervisor (só a sua unidade) ou da Central (uma unidade ou todas).
    /// Leva a data e hora em que foi gerado e quem gerou (pedido da Central, 02/12/2026).
    /// </summary>
    public async Task<RelatorioReforcosDto> RelatorioReforcosAsync(DateOnly de, DateOnly ate, int? unidadeId)
    {
        var lista = await _cotas.ReforcosPeriodoAsync(de, ate, unidadeId);
        var unidade = unidadeId == null ? "Todas as unidades"
            : await _db.Unidades.AsNoTracking().Where(u => u.Id == unidadeId).Select(u => u.Sigla != null ? u.Sigla + " · " + u.Nome : u.Nome).FirstOrDefaultAsync() ?? "Unidade";
        var lancados = lista.Count(r => r.Situacao == SituacoesEscala.Escalado);
        return new RelatorioReforcosDto(de, ate, unidade, DateTime.UtcNow, _usuario.Nome, lancados, lista.Count - lancados,
            lista.OrderBy(r => r.Data).ThenBy(r => r.Turno == Turnos.Dia ? 0 : 1).ThenBy(r => r.Policial).ToList());
    }

    public async Task<byte[]> ReforcosExcelAsync(DateOnly de, DateOnly ate, int? unidadeId)
    {
        var r = await RelatorioReforcosAsync(de, ate, unidadeId);
        var todas = unidadeId == null;
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Reforços");
        Titulo(ws, $"PJES · reforços · {r.Unidade} · {de:dd/MM/yyyy} a {ate:dd/MM/yyyy}",
            $"Gerado em {Datas.ParaRecife(r.GeradoEm):dd/MM/yyyy HH:mm}{(string.IsNullOrEmpty(r.GeradoPor) ? "" : $" por {r.GeradoPor}")} · {r.Lancados} lançado(s), {r.Cancelados} cancelado(s)");
        var colunas = new List<string> { "Data", "Turno" };
        if (todas) colunas.Add("Unidade");
        colunas.AddRange(new[] { "Nome", "Matrícula", "Tipo", "Motivo", "Situação", "Lançado por", "Lançado em" });
        Cabecalho(ws, 4, colunas.ToArray());
        var l = 5;
        foreach (var x in r.Reforcos)
        {
            var c = 1;
            ws.Cell(l, c++).Value = x.Data.ToDateTime(TimeOnly.MinValue);
            ws.Cell(l, c - 1).Style.DateFormat.Format = "dd/mm/yyyy";
            ws.Cell(l, c++).Value = x.Turno == Turnos.Dia ? "Dia" : "Noite";
            if (todas) ws.Cell(l, c++).Value = x.Unidade ?? "";
            ws.Cell(l, c++).Value = x.Policial ?? "";
            ws.Cell(l, c++).Value = x.Matricula ?? "";
            ws.Cell(l, c++).Value = RotuloTipoReforco(x.TipoReforco);
            ws.Cell(l, c++).Value = x.Motivo ?? "";
            ws.Cell(l, c++).Value = x.Situacao == SituacoesEscala.Escalado ? "Lançado" : "Cancelado";
            ws.Cell(l, c++).Value = x.CriadoPor ?? "";
            ws.Cell(l, c).Value = Datas.ParaRecife(x.CriadoEm);
            ws.Cell(l, c).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
            l++;
        }
        return Salvar(wb);
    }

    private static string RotuloTipoReforco(string? t) => t switch
    {
        "APRESENTACAO" => "Reforço de apresentação", "SAUDE" => "Reforço de saúde", _ => "Outros"
    };

    // ------------------------------------------------------------------ relatório gerencial (fase 3)

    public const int MaxLinhasTela = 5000;

    private record LinhaG(int Id, DateOnly Data, string Turno, string Tipo, int ServidorId, string Nome, string? Matricula, int? UnidadeReforco,
        int? UnidadeDetento, int? Lotacao, string? Local, string? Detento, string? Motivo);

    /// <summary>
    /// PJES realizados num período (semana, mês, semestre, ano ou livre), filtrando por unidades, gerências e
    /// modalidades (vazio = todas), com resumo por modalidade, unidade, gerência e mês. Sem serviço ordinário.
    /// </summary>
    public Task<GerencialDto> GerencialAsync(GerencialFiltro f) => GerarGerencialAsync(f, MaxLinhasTela);

    private async Task<GerencialDto> GerarGerencialAsync(GerencialFiltro f, int limiteLinhas)
    {
        if (f.Ate < f.De || f.Ate.DayNumber - f.De.DayNumber > 400) throw new RegraNegocioException("Período inválido (até 400 dias).");
        var baseUnidade = f.Base == BasesUnidade.Lotacao ? BasesUnidade.Lotacao : BasesUnidade.Evento;
        var todas = await _modalidades.TodasAsync();
        var filtroMods = (f.Modalidades ?? Array.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).ToList();
        var q = _db.Escalas.AsNoTracking().Where(e => e.Data >= f.De && e.Data <= f.Ate && e.ServidorId != null && e.Situacao == SituacoesEscala.Escalado
                                                      && !_db.Policiais.Any(p => p.ServidorId == e.ServidorId && p.ServicoOrdinario));
        if (filtroMods.Count > 0) q = q.Where(e => filtroMods.Contains(e.Tipo));
        var brutas = await q.Select(e => new LinhaG(e.Id, e.Data, e.Turno, e.Tipo, e.ServidorId!.Value, e.Servidor!.Nome, e.Servidor.Matricula,
                // Reforço do legado pode trazer só o local do tipo UNIDADE (006_locais_legado), ligado à unidade da Carteira.
                e.UnidadeId ?? (e.Tipo == TiposEvento.Reforco && e.Local != null ? e.Local.UnidadeId : null),
                e.Custodia != null ? e.Custodia.Detento.UnidadeId : null, e.Servidor.UnidadeId,
                e.Local != null ? e.Local.Sigla ?? e.Local.Nome : null, e.Custodia != null ? e.Custodia.Detento.Nome : null, e.Motivo))
            .ToListAsync();

        int? UnidadeDe(LinhaG l) => baseUnidade == BasesUnidade.Lotacao ? l.Lotacao : l.UnidadeReforco ?? l.UnidadeDetento ?? l.Lotacao;
        var gerencias = await _gerencias.PorUnidadeAsync();
        var unidadesFiltro = (f.UnidadeIds ?? Array.Empty<int>()).ToHashSet();
        var gerenciasFiltro = (f.GerenciaIds ?? Array.Empty<int>()).ToHashSet();
        var linhas = brutas.Where(l =>
        {
            var u = UnidadeDe(l);
            if (unidadesFiltro.Count > 0 && (u == null || !unidadesFiltro.Contains(u.Value))) return false;
            if (gerenciasFiltro.Count > 0 && (u == null || !gerencias.TryGetValue(u.Value, out var g) || !gerenciasFiltro.Contains(g.Id))) return false;
            return true;
        }).ToList();

        var ids = linhas.Select(UnidadeDe).Where(x => x != null).Select(x => x!.Value).Distinct().ToList();
        var nomesUnidade = await _db.Unidades.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Sigla ?? u.Nome);
        var valores = await _modalidades.TabelaAsync();
        var nomes = todas.ToDictionary(m => m.Codigo, m => m.Nome);
        var mods = todas.Where(m => linhas.Any(l => l.Tipo == m.Codigo) || (filtroMods.Count == 0 ? m.Ativa : filtroMods.Contains(m.Codigo)))
            .Select(m => new ModalidadeColunaDto(m.Codigo, m.NomePlural)).ToList();
        string? NomeUnidade(LinhaG l) => UnidadeDe(l) is { } u ? nomesUnidade.GetValueOrDefault(u, $"Unidade {u}") : null;
        string? NomeGerencia(LinhaG l) => UnidadeDe(l) is { } u && gerencias.TryGetValue(u, out var g) ? g.Sigla ?? g.Nome : null;
        decimal Valor(LinhaG l) => valores.Valor(l.Tipo, l.Data) ?? 0m;

        List<GerencialGrupoDto> Agrupar(Func<LinhaG, string> chave, bool porTotal = true)
        {
            var grupos = linhas.GroupBy(chave).Select(g => new GerencialGrupoDto(g.Key,
                mods.ToDictionary(m => m.Codigo, m => g.Count(l => l.Tipo == m.Codigo)), g.Count(), g.Sum(Valor)));
            return (porTotal ? grupos.OrderByDescending(g => g.Total).ThenBy(g => g.Rotulo) : grupos.OrderBy(g => g.Rotulo)).ToList();
        }

        var filtros = new List<string> { baseUnidade == BasesUnidade.Lotacao ? "Unidade = lotação do policial" : "Unidade = unidade do evento (reforço: unidade reforçada; custódia: unidade do preso; demais: lotação)" };
        filtros.Add(unidadesFiltro.Count == 0 ? "Unidades: todas" : "Unidades: " + string.Join(", ",
            await _db.Unidades.AsNoTracking().Where(u => unidadesFiltro.Contains(u.Id)).Select(u => u.Sigla ?? u.Nome).ToListAsync()));
        if (gerenciasFiltro.Count > 0)
            filtros.Add("Gerências: " + string.Join(", ", await _db.Gerencias.AsNoTracking().Where(g => gerenciasFiltro.Contains(g.Id)).Select(g => g.Sigla ?? g.Nome).ToListAsync()));
        filtros.Add(filtroMods.Count == 0 ? "Modalidades: todas" : "Modalidades: " + string.Join(", ", filtroMods.Select(m => nomes.GetValueOrDefault(m, m))));

        var detalhe = linhas.OrderBy(l => l.Data).ThenBy(l => l.Turno == Turnos.Dia ? 0 : 1).ThenBy(l => l.Tipo).ThenBy(l => l.Nome)
            .Select(l => new GerencialLinhaDto(l.Data, l.Turno, nomes.GetValueOrDefault(l.Tipo, l.Tipo), NomeUnidade(l), NomeGerencia(l), l.Nome, l.Matricula,
                l.Local, l.Detento, l.Motivo, valores.Valor(l.Tipo, l.Data)));
        return new GerencialDto(f.De, f.Ate, baseUnidade, string.Join(" · ", filtros), DateTime.UtcNow, _usuario.Nome, mods,
            linhas.Count, linhas.Sum(Valor), linhas.Select(l => l.ServidorId).Distinct().Count(),
            Agrupar(l => nomes.GetValueOrDefault(l.Tipo, l.Tipo)),
            Agrupar(l => NomeUnidade(l) ?? "Sem unidade"),
            Agrupar(l => NomeGerencia(l) ?? "Sem gerência"),
            Agrupar(l => $"{l.Data:yyyy-MM}", porTotal: false),
            f.Detalhe && linhas.Count <= limiteLinhas ? detalhe.ToList() : null, linhas.Count);
    }

    public async Task<byte[]> GerencialExcelAsync(GerencialFiltro f)
    {
        var r = await GerarGerencialAsync(f with { Detalhe = true }, int.MaxValue);
        using var wb = new XLWorkbook();
        var sub = $"{r.Filtros} · Gerado em {Datas.ParaRecife(r.GeradoEm):dd/MM/yyyy HH:mm}{(r.GeradoPor != null ? $" por {r.GeradoPor}" : "")}";

        void Resumo(string aba, string coluna, List<GerencialGrupoDto> grupos)
        {
            var ws = wb.Worksheets.Add(aba);
            Titulo(ws, $"PJES · {aba.ToLower()} · {r.De:dd/MM/yyyy} a {r.Ate:dd/MM/yyyy}", sub);
            Cabecalho(ws, 4, new[] { coluna }.Concat(r.Modalidades.Select(m => m.Nome)).Append("Total de PJES").Append("Valor (R$)").ToArray());
            var l = 5;
            foreach (var g in grupos)
            {
                ws.Cell(l, 1).Value = g.Rotulo;
                for (var i = 0; i < r.Modalidades.Count; i++) ws.Cell(l, 2 + i).Value = g.PorModalidade.GetValueOrDefault(r.Modalidades[i].Codigo);
                ws.Cell(l, 2 + r.Modalidades.Count).Value = g.Total;
                ws.Cell(l, 3 + r.Modalidades.Count).Value = g.Valor;
                Moeda(ws.Cell(l, 3 + r.Modalidades.Count));
                l++;
            }
            ws.Cell(l, 1).Value = "Total";
            for (var c = 1; c <= 3 + r.Modalidades.Count; c++) ws.Cell(l, c).Style.Font.Bold = true;
            for (var c = 2; c <= 3 + r.Modalidades.Count; c++) ws.Cell(l, c).FormulaA1 = $"SUM({ws.Cell(5, c).Address}:{ws.Cell(Math.Max(5, l - 1), c).Address})";
            Moeda(ws.Cell(l, 3 + r.Modalidades.Count));
        }
        Resumo("Por unidade", "Unidade", r.PorUnidade);
        Resumo("Por gerência", "Gerência", r.PorGerencia);
        Resumo("Por mês", "Mês", r.PorMes);

        var wd = wb.Worksheets.Add("Detalhe");
        Titulo(wd, $"PJES · detalhe · {r.De:dd/MM/yyyy} a {r.Ate:dd/MM/yyyy}", sub);
        Cabecalho(wd, 4, "Data", "Turno", "Modalidade", "Unidade", "Gerência", "Nome", "Matrícula", "Local", "Detento", "Motivo", "Valor (R$)");
        var d = 5;
        foreach (var x in r.Linhas!)
        {
            wd.Cell(d, 1).Value = x.Data.ToDateTime(TimeOnly.MinValue);
            wd.Cell(d, 1).Style.DateFormat.Format = "dd/mm/yyyy";
            wd.Cell(d, 2).Value = x.Turno == Turnos.Dia ? "Dia" : "Noite";
            wd.Cell(d, 3).Value = x.Modalidade;
            wd.Cell(d, 4).Value = x.Unidade ?? "";
            wd.Cell(d, 5).Value = x.Gerencia ?? "";
            wd.Cell(d, 6).Value = x.Policial;
            wd.Cell(d, 7).Value = x.Matricula ?? "";
            wd.Cell(d, 8).Value = x.Local ?? "";
            wd.Cell(d, 9).Value = x.Detento ?? "";
            wd.Cell(d, 10).Value = x.Motivo ?? "";
            if (x.Valor is { } v) { wd.Cell(d, 11).Value = v; Moeda(wd.Cell(d, 11)); }
            d++;
        }
        return Salvar(wb);
    }

    // ------------------------------------------------------------------ fechamento SAD (fase 3)

    /// <summary>
    /// Matrícula "18424740/01" → (18424740, 1). Conferido no modelo da SAD de 10/11/2026: as 1.113 matrículas do
    /// arquivo batem com o login do legado (matrícula sem o vínculo + número do vínculo).
    /// </summary>
    public static (long Matricula, int Vinculo)? MatriculaSad(string? matricula)
    {
        if (string.IsNullOrWhiteSpace(matricula)) return null;
        var partes = matricula.Split('/', 2);
        if (partes.Length != 2) return null;
        var m = Seap.Compartilhado.Seguranca.CifraDelphi.SomenteDigitos(partes[0]);
        var v = Seap.Compartilhado.Seguranca.CifraDelphi.SomenteDigitos(partes[1]);
        return m.Length is >= 3 and <= 12 && v.Length is >= 1 and <= 3 ? (long.Parse(m), int.Parse(v)) : null;
    }

    /// <summary>
    /// Arquivo de frequências do mês no layout da SAD (aba tabela_final, sem cabeçalho): FREQUENCIAS, matrícula,
    /// vínculo, data início, data fim, quantidade, PJES, rubrica. Uma linha por policial e data (dia e noite na mesma
    /// data somam 2 na quantidade). Sem serviço ordinário. Quem não tem matrícula no formato vai para a aba Pendências.
    /// </summary>
    public async Task<byte[]> SadAsync(DateOnly mesQualquer)
    {
        var (ini, fim) = Mes(mesQualquer);
        var linhas = (await RealizadasAsync(ini, fim)).Where(l => !l.Ordinario).ToList();
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("tabela_final");
        var r = 1;
        var pendentes = new List<(string Nome, string? Matricula, int Quantidade)>();
        foreach (var g in linhas.GroupBy(l => l.ServidorId))
        {
            var f = g.First();
            if (MatriculaSad(f.Matricula) is not { } mv) { pendentes.Add((f.Nome, f.Matricula, g.Count())); continue; }
            foreach (var dia in g.GroupBy(l => l.Data).OrderBy(x => x.Key))
            {
                var data = dia.Key.ToDateTime(TimeOnly.MinValue);
                ws.Cell(r, 1).Value = "FREQUENCIAS";
                ws.Cell(r, 2).Value = mv.Matricula;
                ws.Cell(r, 3).Value = mv.Vinculo;
                ws.Cell(r, 4).Value = data;
                ws.Cell(r, 5).Value = data;
                ws.Cell(r, 6).Value = dia.Count();
                ws.Cell(r, 7).Value = "PJES";
                ws.Cell(r, 8).Value = _p.RubricaSad;
                r++;
            }
        }
        ws.Range(1, 4, Math.Max(1, r - 1), 5).Style.DateFormat.Format = "dd/mm/yyyy";
        if (pendentes.Count > 0)
        {
            var wp = wb.Worksheets.Add("Pendências");
            Titulo(wp, $"PJES · pendências do arquivo da SAD · {ini:MM/yyyy}", "Policiais sem matrícula no formato 1234567/01: corrigir o cadastro e gerar de novo. Não estão na aba tabela_final.");
            Cabecalho(wp, 4, "Nome", "Matrícula no cadastro", "PJES no mês");
            var p = 5;
            foreach (var x in pendentes.OrderBy(x => x.Nome))
            {
                wp.Cell(p, 1).Value = x.Nome;
                wp.Cell(p, 2).Value = x.Matricula ?? "";
                wp.Cell(p, 3).Value = x.Quantidade;
                p++;
            }
            wp.Columns().AdjustToContents(1, 400, 10, 80);
        }
        ws.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    /// <summary>Relatório completo do mês (base do pagamento): um policial por linha, com as datas de cada tipo.</summary>
    public async Task<byte[]> CompletoAsync(DateOnly mesQualquer)
    {
        var (ini, fim) = Mes(mesQualquer);
        var linhas = await RealizadasAsync(ini, fim);
        var mods = await ModalidadesDoPeriodoAsync(linhas);
        var nomes = (await _modalidades.TodasAsync()).ToDictionary(m => m.Codigo, m => m.Nome);
        var valores = await _modalidades.TabelaAsync();
        using var wb = new XLWorkbook();

        void AbaPorPolicial(string nome, IEnumerable<Linha> fonte, string subtitulo)
        {
            var ws = wb.Worksheets.Add(nome);
            Titulo(ws, $"PJES · {nome} · {ini:MM/yyyy}", subtitulo);
            Cabecalho(ws, 4, new[] { "Nome", "Matrícula", "CPF", "Lotação" }.Concat(mods.Select(m => $"{m.NomePlural} (dias)"))
                .Concat(mods.Select(m => m.NomePlural)).Append("Total de PJES").ToArray());
            var r = 5;
            foreach (var g in fonte.GroupBy(l => l.ServidorId).OrderBy(g => g.First().Nome))
            {
                var f = g.First();
                ws.Cell(r, 1).Value = f.Nome;
                ws.Cell(r, 2).Value = f.Matricula ?? "";
                ws.Cell(r, 3).Value = f.Cpf ?? "";
                ws.Cell(r, 4).Value = f.Lotacao ?? "";
                for (var i = 0; i < mods.Count; i++) ws.Cell(r, 5 + i).Value = DiasTrabalhados(g.Where(l => l.Tipo == mods[i].Codigo));
                for (var i = 0; i < mods.Count; i++) ws.Cell(r, 5 + mods.Count + i).Value = g.Count(l => l.Tipo == mods[i].Codigo);
                ws.Cell(r, 5 + 2 * mods.Count).Value = g.Count();
                r++;
            }
            ws.Cell(r, 4).Value = "Total";
            ws.Cell(r, 4).Style.Font.Bold = true;
            for (var c = 5 + mods.Count; c <= 5 + 2 * mods.Count; c++)
            {
                ws.Cell(r, c).FormulaA1 = $"SUM({ws.Cell(5, c).Address}:{ws.Cell(Math.Max(5, r - 1), c).Address})";
                ws.Cell(r, c).Style.Font.Bold = true;
            }
        }

        AbaPorPolicial("Pagamento", linhas.Where(l => !l.Ordinario),
            "Escalas realizadas (não inclui substituídos, faltas, retirados nem serviço ordinário). Conferir férias e licenças com a GGP. D = dia, N = noite.");
        AbaPorPolicial("Serviço ordinário", linhas.Where(l => l.Ordinario),
            "Policiais lotados na Central em serviço ordinário nos hospitais: não geram pagamento de PJES.");

        var det = wb.Worksheets.Add("Escalas");
        Titulo(det, $"PJES · escalas realizadas · {ini:MM/yyyy}", "Uma linha por escala. Emergencial = vaga assumida pelo próprio policial.");
        Cabecalho(det, 4, "Data", "Turno", "Modalidade", "Local / unidade", "Detento", "Prontuário", "Nome", "Matrícula", "Lotação", "Emergencial", "Serviço ordinário", "Valor (R$)");
        var d = 5;
        foreach (var l in linhas.OrderBy(l => l.Data).ThenBy(l => l.Turno == Turnos.Dia ? 0 : 1).ThenBy(l => l.Tipo).ThenBy(l => l.Nome))
        {
            det.Cell(d, 1).Value = l.Data.ToDateTime(TimeOnly.MinValue);
            det.Cell(d, 1).Style.DateFormat.Format = "dd/mm/yyyy";
            det.Cell(d, 2).Value = l.Turno == Turnos.Dia ? "Dia" : "Noite";
            det.Cell(d, 3).Value = nomes.GetValueOrDefault(l.Tipo, l.Tipo);
            det.Cell(d, 4).Value = l.Local ?? l.Unidade ?? "";
            det.Cell(d, 5).Value = l.Detento ?? "";
            det.Cell(d, 6).Value = l.Prontuario ?? "";
            det.Cell(d, 7).Value = l.Nome;
            det.Cell(d, 8).Value = l.Matricula ?? "";
            det.Cell(d, 9).Value = l.Lotacao ?? "";
            det.Cell(d, 10).Value = l.Emergencial ? "Sim" : "";
            det.Cell(d, 11).Value = l.Ordinario ? "Sim" : "";
            if (!l.Ordinario && valores.Valor(l.Tipo, l.Data) is { } vl) { det.Cell(d, 12).Value = vl; Moeda(det.Cell(d, 12)); }
            d++;
        }
        return Salvar(wb);
    }

    /// <summary>
    /// Relatório financeiro: PJES por policial com os dados bancários, valor unitário e total (sem o serviço ordinário).
    /// O valor de cada PJES é o vigente na data dele (tabela de valores por vigência).
    /// </summary>
    public async Task<byte[]> FinanceiroAsync(DateOnly mesQualquer)
    {
        var (ini, fim) = Mes(mesQualquer);
        var linhas = (await RealizadasAsync(ini, fim)).Where(l => !l.Ordinario).ToList();
        var mods = await ModalidadesDoPeriodoAsync(linhas);
        var valores = await _modalidades.TabelaAsync();
        var semValor = linhas.Count(l => valores.Valor(l.Tipo, l.Data) == null);
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Financeiro");
        Titulo(ws, $"PJES · financeiro · {ini:MM/yyyy}", "PJES por policial (sem serviço ordinário), com o valor vigente na data de cada PJES. Conferir férias e licenças com a GGP antes do envio."
            + (semValor > 0 ? $" ATENÇÃO: {semValor} PJES sem valor cadastrado na data." : ""));
        var cab = new[] { "Nome", "Matrícula", "CPF", "Lotação", "Banco", "Agência", "Conta" }.Concat(mods.Select(m => m.NomePlural))
            .Concat(new[] { "Total de PJES", "Valor unitário (R$)", "Valor total (R$)" }).ToArray();
        Cabecalho(ws, 4, cab);
        var cTotal = 8 + mods.Count;
        var r = 5;
        foreach (var g in linhas.GroupBy(l => l.ServidorId).OrderBy(g => g.First().Nome))
        {
            var f = g.First();
            object[] v = { f.Nome, f.Matricula ?? "", f.Cpf ?? "", f.Lotacao ?? "", f.Banco ?? "", f.Agencia ?? "", f.Conta ?? "" };
            for (var i = 0; i < v.Length; i++) ws.Cell(r, i + 1).Value = v[i].ToString();
            for (var i = 0; i < mods.Count; i++) ws.Cell(r, 8 + i).Value = g.Count(l => l.Tipo == mods[i].Codigo);
            ws.Cell(r, cTotal).Value = g.Count();
            var vals = g.Select(l => valores.Valor(l.Tipo, l.Data) ?? 0m).ToList();
            if (vals.Distinct().Count() == 1) { ws.Cell(r, cTotal + 1).Value = vals[0]; Moeda(ws.Cell(r, cTotal + 1)); }
            else ws.Cell(r, cTotal + 1).Value = "variável";
            ws.Cell(r, cTotal + 2).Value = vals.Sum();
            Moeda(ws.Cell(r, cTotal + 2));
            r++;
        }
        ws.Cell(r, 7).Value = "Total";
        ws.Cell(r, 7).Style.Font.Bold = true;
        foreach (var c in Enumerable.Range(8, mods.Count + 1).Append(cTotal + 2))
        {
            ws.Cell(r, c).FormulaA1 = $"SUM({ws.Cell(5, c).Address}:{ws.Cell(Math.Max(5, r - 1), c).Address})";
            ws.Cell(r, c).Style.Font.Bold = true;
        }
        Moeda(ws.Cell(r, cTotal + 2));
        return Salvar(wb);
    }

    /// <summary>Total de cotas: por unidade, a cota e o uso de reforços e os PJES dos policiais lotados nela.</summary>
    public async Task<byte[]> CotasAsync(DateOnly mesQualquer)
    {
        var (ini, fim) = Mes(mesQualquer);
        var resumo = await _cotas.ResumoAsync(ini);
        var linhas = (await RealizadasAsync(ini, fim)).Where(l => !l.Ordinario).ToList();
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add("Cotas");
        Titulo(ws, $"PJES · total de cotas · {ini:MM/yyyy}", $"Teto da SEAP: {resumo.Teto} · usados: {resumo.Total} · saldo: {resumo.Saldo}");
        Cabecalho(ws, 4, "Unidade", "Cota de reforço", "Reforços usados", "Saldo de reforço",
            "Custódias (lotados)", "Apresentações (lotados)", "Outras modalidades (lotados)", "Total de PJES (lotados)");
        var unidades = resumo.Unidades.Select(u => u.Unidade).Union(linhas.Select(l => l.Lotacao ?? "Sem lotação")).Distinct().OrderBy(x => x).ToList();
        var r = 5;
        foreach (var u in unidades)
        {
            var c = resumo.Unidades.FirstOrDefault(x => x.Unidade == u || x.Unidade.StartsWith(u + " - "));
            var lot = linhas.Where(l => (l.Lotacao ?? "Sem lotação") == u || (c != null && c.Unidade.StartsWith((l.Lotacao ?? "") + " - "))).ToList();
            ws.Cell(r, 1).Value = u;
            ws.Cell(r, 2).Value = c?.Cota ?? 0;
            ws.Cell(r, 3).Value = c?.Usadas ?? 0;
            ws.Cell(r, 4).Value = c?.Saldo ?? 0;
            ws.Cell(r, 5).Value = lot.Count(l => l.Tipo == TiposEvento.Custodia);
            ws.Cell(r, 6).Value = lot.Count(l => l.Tipo == TiposEvento.Apresentacao);
            ws.Cell(r, 7).Value = lot.Count(l => l.Tipo != TiposEvento.Custodia && l.Tipo != TiposEvento.Apresentacao && l.Tipo != TiposEvento.Reforco);
            ws.Cell(r, 8).Value = lot.Count;
            r++;
        }
        ws.Cell(r, 1).Value = "Total";
        ws.Cell(r, 1).Style.Font.Bold = true;
        for (var c = 2; c <= 8; c++) { ws.Cell(r, c).FormulaA1 = $"SUM({ws.Cell(5, c).Address}:{ws.Cell(Math.Max(5, r - 1), c).Address})"; ws.Cell(r, c).Style.Font.Bold = true; }
        return Salvar(wb);
    }

    /// <summary>Consulta por prontuário e/ou policial no período (data, evento, turno, local, policial, situação).</summary>
    public async Task<List<EscalaItemDto>> ConsultarAsync(ConsultaFiltro f)
    {
        if (f.Ate < f.De || f.Ate.DayNumber - f.De.DayNumber > 400) throw new RegraNegocioException("Período inválido (até 400 dias).");
        if (string.IsNullOrWhiteSpace(f.Prontuario) && string.IsNullOrWhiteSpace(f.Policial))
            throw new RegraNegocioException("Informe o prontuário do detento ou o policial.");
        var q = _db.Escalas.AsNoTracking().Where(e => e.Data >= f.De && e.Data <= f.Ate);
        if (!f.IncluirNaoRealizadas) q = q.Where(e => e.Situacao == SituacoesEscala.Escalado && e.ServidorId != null);
        if (!string.IsNullOrWhiteSpace(f.Tipo)) q = q.Where(e => e.Tipo == f.Tipo);
        if (!string.IsNullOrWhiteSpace(f.Prontuario))
        {
            var p = CustodiasService.NormalizarProntuario(f.Prontuario);
            q = q.Where(e => e.Custodia != null && e.Custodia.Detento.Prontuario == p);
        }
        if (!string.IsNullOrWhiteSpace(f.Policial))
        {
            var termo = $"%{f.Policial.Trim()}%";
            var digitos = Seap.Compartilhado.Seguranca.CifraDelphi.SomenteDigitos(f.Policial);
            q = q.Where(e => e.Servidor != null && (EF.Functions.ILike(EF.Functions.Unaccent(e.Servidor.Nome), EF.Functions.Unaccent(termo))
                                                    || (digitos.Length >= 3 && (e.Servidor.Matricula ?? "").Replace("/", "").Contains(digitos))));
        }
        return (await _escala.Projetar(q).Take(5001).ToListAsync())
            .OrderBy(e => e.Data).ThenBy(e => e.Turno == Turnos.Dia ? 0 : 1).ThenBy(e => e.Policial).ToList();
    }

    public async Task<PainelDto> PainelAsync(DateOnly mesQualquer)
    {
        var (ini, fim) = Mes(mesQualquer);
        var linhas = await RealizadasAsync(ini, fim);
        var pagas = linhas.Where(l => !l.Ordinario).ToList();
        var teto = await _db.TetosMensais.Where(t => t.Mes == ini).Select(t => (int?)t.Quantidade).FirstOrDefaultAsync() ?? _p.TetoSeapPadrao;
        var porDia = Enumerable.Range(0, fim.Day).Select(i => ini.AddDays(i)).Select(dia =>
        {
            var doDia = pagas.Where(l => l.Data == dia).ToList();
            return new SerieDiaDto(dia, doDia.Count(l => l.Tipo == TiposEvento.Custodia), doDia.Count(l => l.Tipo == TiposEvento.Apresentacao),
                doDia.Count(l => l.Tipo == TiposEvento.Reforco), doDia.Count(l => !Tradicionais.Contains(l.Tipo)));
        }).ToList();

        var amanha = Datas.Hoje().AddDays(1);
        var dia = await _escala.DiaAsync(amanha);
        var postosLivres = dia.Custodias.Where(c => c.SituacaoCustodia == SituacoesCustodia.Internado)
            .Sum(c => Math.Max(0, dia.PorTurnoCustodia - c.Dia.Count(x => x.Situacao == SituacoesEscala.Escalado))
                      + Math.Max(0, dia.PorTurnoCustodia - c.Noite.Count(x => x.Situacao == SituacoesEscala.Escalado)));
        var escalados = dia.Custodias.Concat(dia.Apresentacoes).Sum(c => c.Dia.Concat(c.Noite).Count(x => x.Situacao == SituacoesEscala.Escalado && x.ServidorId != null));

        var mods = await ModalidadesDoPeriodoAsync(pagas);
        var valores = await _modalidades.TabelaAsync();
        return new PainelDto(ini, teto, pagas.Count, teto - pagas.Count,
            pagas.Count(l => l.Tipo == TiposEvento.Custodia), pagas.Count(l => l.Tipo == TiposEvento.Apresentacao),
            pagas.Count(l => l.Tipo == TiposEvento.Reforco), pagas.Count(l => !Tradicionais.Contains(l.Tipo)),
            linhas.Count(l => l.Ordinario), pagas.Select(l => l.ServidorId).Distinct().Count(), porDia,
            pagas.GroupBy(l => l.Lotacao ?? "Sem lotação").Select(g => new ItemContagemDto(g.Key, g.Count())).OrderByDescending(x => x.Quantidade).Take(10).ToList(),
            pagas.Where(l => l.Local != null && l.Tipo != TiposEvento.Reforco).GroupBy(l => l.Local!).Select(g => new ItemContagemDto(g.Key, g.Count()))
                .OrderByDescending(x => x.Quantidade).Take(10).ToList(),
            new AmanhaDto(amanha, dia.Publicacoes.Any(p => p.Tipo == TiposEvento.Custodia && p.Publicada),
                dia.Publicacoes.Any(p => p.Tipo == TiposEvento.Apresentacao && p.Publicada), postosLivres, dia.VagasAbertas, dia.VagasAtivas, escalados),
            mods.Select(m => new ItemContagemDto(m.NomePlural, pagas.Count(l => l.Tipo == m.Codigo))).ToList(),
            pagas.Sum(l => valores.Valor(l.Tipo, l.Data) ?? 0m));
    }
}
