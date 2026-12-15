using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;
using NpgsqlTypes;

namespace PjesSeap.Migracao;

/// <summary>
/// Migra o PJES legado para o schema pjes numa transação só (ensaio desfaz no final). Ids de custódia e de escala são
/// os do legado (estáveis entre recargas). Ver Program.cs para o que é substituído e o que é preservado.
/// </summary>
public partial class Migrador
{
    private const string Autor = "Migração do sistema antigo";
    private static readonly TimeZoneInfo Recife = TimeZoneInfo.FindSystemTimeZoneById("America/Recife");
    private readonly string _conexao, _dados, _relatorios;
    private readonly Action<string> _log;
    private readonly Dictionary<string, List<string[]>> _relatos = new();
    private NpgsqlConnection _cn = null!;
    private NpgsqlTransaction _tx = null!;
    private readonly DateOnly _hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, Recife));
    /// <summary>Custódias (id do legado) que a Central marcou como acompanhadas pela própria unidade: o legado não tem
    /// essa informação, então a marcação sobrevive à recarga.</summary>
    private List<int> _pelaUnidade = new();

    public Migrador(string conexao, string dados, string relatorios, Action<string> log)
    {
        _conexao = conexao;
        _dados = dados;
        _relatorios = relatorios;
        _log = log;
    }

    // ------------------------------------------------------------------ utilidades

    private void Relatar(string arquivo, params object?[] campos) =>
        (_relatos.TryGetValue(arquivo, out var l) ? l : _relatos[arquivo] = new()).Add(campos.Select(c => c?.ToString() ?? "").ToArray());

    private List<Dictionary<string, string>> Ler(params string[] tabelas)
    {
        var saida = new List<Dictionary<string, string>>();
        foreach (var t in tabelas)
        {
            var p = Path.Combine(_dados, t + ".jsonl");
            // A recarga substitui o movimento: sem a tabela, ela apagaria dados sem repor. Aborta antes de gravar.
            if (!File.Exists(p)) throw new InvalidOperationException($"Falta {t}.jsonl em {_dados}: confira a pasta --dados (é a pasta dados da extração). Nada foi gravado.");
            if (new FileInfo(p).Length == 0 && t is "controle" or "login" or "custodia")
                throw new InvalidOperationException($"{t}.jsonl está vazio em {_dados}: extração incompleta. Nada foi gravado.");
            foreach (var linha in File.ReadLines(p))
            {
                using var doc = JsonDocument.Parse(linha);
                var d = new Dictionary<string, string>();
                foreach (var pr in doc.RootElement.EnumerateObject())
                    d[pr.Name] = pr.Value.ValueKind == JsonValueKind.Null ? "" : pr.Value.ToString();
                saida.Add(d);
            }
        }
        return saida;
    }

    private static readonly Encoding Cp1252 = CriarCp1252();
    private static Encoding CriarCp1252()
    {
        // O cp1252 não vem registrado no .NET: precisa do provedor de code pages antes de pedir a codificação.
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback);
    }
    private static readonly Encoding Utf8Estrito = new UTF8Encoding(false, true);
    [GeneratedRegex(@"[^\u0000-\u007F]+")] private static partial Regex TrechoNaoAscii();
    // Bytes que o cp1252 não define: quando o legado os leu, viraram "�".
    private static readonly byte[] Perdidos = { 0x81, 0x8D, 0x8F, 0x90, 0x9D };

    /// <summary>
    /// Texto em UTF-8 que o legado leu como cp1252 ("CustÃ³dia" -> "Custódia", "âš ï¸�" -> "⚠️"). Cada trecho não ASCII só
    /// é trocado se os bytes formarem UTF-8 válido, então texto correto ("JOÃO", "Ação") não muda. Um "�" é um byte
    /// perdido: tenta os que o cp1252 não define, começando pelo mais provável no contexto (0x81 depois de 0xC3 = "Á").
    /// </summary>
    internal static string? Texto(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = TrechoNaoAscii().Replace(s.Trim(), m => Reparar(m.Value));
        return s.Length == 0 ? null : s;
    }

    private static string Reparar(string trecho)
    {
        var bytes = new List<byte>();
        var perdidos = new List<int>();
        foreach (var c in trecho)
        {
            if (c == '\uFFFD') { perdidos.Add(bytes.Count); bytes.Add(0); continue; }
            try { bytes.AddRange(Cp1252.GetBytes(c.ToString())); }
            catch (EncoderFallbackException) { return trecho; }
        }
        if (perdidos.Count > 3) return trecho;
        var opcoes = perdidos.Select(i => i > 0 && bytes[i - 1] == 0xC3 ? Perdidos : Perdidos.OrderBy(b => b == 0x8F ? 0 : 1).ToArray()).ToList();
        IEnumerable<byte[]> Combinacoes(int k) => k == perdidos.Count ? new[] { Array.Empty<byte>() }
            : opcoes[k].SelectMany(b => Combinacoes(k + 1).Select(r => r.Prepend(b).ToArray()));
        foreach (var comb in Combinacoes(0))
        {
            var tentativa = bytes.ToArray();
            for (var k = 0; k < perdidos.Count; k++) tentativa[perdidos[k]] = comb[k];
            try { return Utf8Estrito.GetString(tentativa); }
            catch (DecoderFallbackException) { }
        }
        return trecho;
    }

    internal static string? Cortar(string? s, int max) => s == null ? null : s.Length <= max ? s : s[..max];

    internal static string Digitos(string? s) => string.IsNullOrEmpty(s) ? "" : NaoDigito().Replace(s, "");
    [GeneratedRegex(@"\D")] private static partial Regex NaoDigito();
    [GeneratedRegex(@"\(\s*SERVI[CÇ]O\s+ORDIN[AÁ]RIO\s*\)", RegexOptions.IgnoreCase)] private static partial Regex SemSufixo();

    /// <summary>Nome em maiúsculas e sem acento, como upper(unaccent()) do Postgres.</summary>
    private static string Normal2(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToUpperInvariant().Trim();

    private static readonly string[] FormatosData = { "dd/MM/yyyy", "dd-MM-yyyy", "dd.MM.yyyy", "yyyy-MM-dd", "d/M/yyyy", "dd/MM/yy" };

    internal static DateOnly? Data(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        var t = s.Trim();
        if (t.Length > 10) t = t[..10];
        return DateOnly.TryParseExact(t, FormatosData, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) && d.Year > 1900 && d.Year < 2100 ? d : null;
    }

    private static DateTime? Instante(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        string[] f = { "dd/MM/yyyy HH:mm", "dd/MM/yyyy HH:mm:ss", "yyyy-MM-dd HH:mm:ss", "yyyy-MM-dd HH:mm:ss.f", "dd/MM/yyyy" };
        if (!DateTime.TryParseExact(s.Trim(), f, CultureInfo.InvariantCulture, DateTimeStyles.None, out var local) || local.Year < 1990) return null;
        return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local, DateTimeKind.Unspecified), Recife);
    }

    private static string Normal(string s) => new string(s.Normalize(NormalizationForm.FormD)
        .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()).ToLowerInvariant().Replace(" ", "").Replace("/", "");

    private async Task<int> Executar(string sql, params (string, object?)[] p)
    {
        await using var c = new NpgsqlCommand(sql, _cn, _tx);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        return await c.ExecuteNonQueryAsync();
    }

    private async Task<T?> Escalar<T>(string sql, params (string, object?)[] p)
    {
        await using var c = new NpgsqlCommand(sql, _cn, _tx);
        foreach (var (n, v) in p) c.Parameters.AddWithValue(n, v ?? DBNull.Value);
        var r = await c.ExecuteScalarAsync();
        return r is null or DBNull ? default : (T)Convert.ChangeType(r, Nullable.GetUnderlyingType(typeof(T)) ?? typeof(T));
    }

    private async Task<List<object?[]>> Consultar(string sql)
    {
        await using var c = new NpgsqlCommand(sql, _cn, _tx);
        await using var r = await c.ExecuteReaderAsync();
        var l = new List<object?[]>();
        while (await r.ReadAsync())
        {
            var v = new object?[r.FieldCount];
            for (var i = 0; i < r.FieldCount; i++) v[i] = r.IsDBNull(i) ? null : r.GetValue(i);
            l.Add(v);
        }
        return l;
    }

    private async Task Copiar(string tabela, string colunas, IEnumerable<object?[]> linhas, NpgsqlDbType[] tipos)
    {
        await using var w = await _cn.BeginBinaryImportAsync($"COPY {tabela} ({colunas}) FROM STDIN (FORMAT BINARY)");
        w.Timeout = TimeSpan.FromMinutes(15);
        foreach (var l in linhas)
        {
            await w.StartRowAsync();
            for (var i = 0; i < l.Length; i++)
                if (l[i] == null) await w.WriteNullAsync(); else await w.WriteAsync(l[i], tipos[i]);
        }
        await w.CompleteAsync();
    }

    // ------------------------------------------------------------------ principal

    public async Task<int> ExecutarAsync(bool confirmar)
    {
        var controle = Ler("controle", "controle_copy").GroupBy(r => r["id"]).Select(g => g.First()).ToList();
        var custodiasL = Ler("custodia", "custodia_old");
        var login = Ler("login");
        var disp = Ler("datas_disp", "datas_disp_2025", "datas_disp_antes_2025", "datas_disp_07_01_2025", "datas_disp_11_204");
        var bloqueiosL = Ler("bloqueios");
        var cotasL = Ler("cotas");
        var avisosL = Ler("aviso");
        var sobreavisoL = Ler("sobreaviso");
        var fiscalL = Ler("fiscalizacao");
        _log($"Legado lido: {controle.Count:N0} escalas, {custodiasL.Count:N0} custódias, {login.Count:N0} policiais, {disp.Count:N0} disponibilidades (com cópias).");

        _cn = new NpgsqlConnection(_conexao);
        await _cn.OpenAsync();
        _tx = await _cn.BeginTransactionAsync();
        if (await Escalar<long>("SELECT count(*) FROM comum.schema_versao WHERE modulo = 'PJES' AND script = '009_gerencias_mapa.sql'") == 0)
            throw new InvalidOperationException("O banco ainda não tem o schema do PJES desta versão (009_gerencias_mapa.sql). Publique a API do PJES antes.");

        var policiais = await PoliciaisAsync(login, controle, disp, bloqueiosL, fiscalL);
        var locais = await LocaisAsync(controle, custodiasL, cotasL, policiais);
        await LimparMovimentoAsync();
        var detentos = await DetentosAsync(custodiasL);
        var custodias = await CustodiasAsync(custodiasL, detentos, locais, controle);
        var esperado = await EscalaAsync(controle, custodias, locais, policiais);
        await DisponibilidadesAsync(disp, policiais);
        await BloqueiosAsync(bloqueiosL, policiais);
        await CotasAsync(cotasL, locais);
        await ComunicacaoAsync(avisosL, sobreavisoL, fiscalL, policiais);
        await ConferirAsync(esperado, custodias);

        Directory.CreateDirectory(_relatorios);
        foreach (var (arquivo, linhas) in _relatos)
            await File.WriteAllLinesAsync(Path.Combine(_relatorios, arquivo), linhas.Select(l => string.Join('\t', l.Select(c => c.Replace('\t', ' ').Replace('\n', ' ')))));
        _log($"Relatórios em {_relatorios}");

        if (confirmar)
        {
            await _tx.CommitAsync();
            _log("MIGRAÇÃO CONFIRMADA (commit).");
        }
        else
        {
            await _tx.RollbackAsync();
            _log("Ensaio concluído: nada foi gravado (use --confirmar para efetivar).");
        }
        return 0;
    }

    // ------------------------------------------------------------------ policiais

    /// <summary>Matrícula do legado (só dígitos) -> id do servidor; cria o servidor e o cadastro do PJES quando falta.</summary>
    private async Task<Dictionary<string, int>> PoliciaisAsync(List<Dictionary<string, string>> login, List<Dictionary<string, string>> controle,
        List<Dictionary<string, string>> disp, List<Dictionary<string, string>> bloqueios, List<Dictionary<string, string>> fiscal)
    {
        var porMatricula = new Dictionary<string, int>();
        var ambiguas = new HashSet<string>();
        var porCpf = new Dictionary<string, int>();
        void Chave(string k, int id)
        {
            if (k.Length < 4) return;
            if (porMatricula.TryGetValue(k, out var outro) && outro != id) ambiguas.Add(k); else porMatricula[k] = id;
        }
        // Ativos primeiro: uma matrícula ou CPF que também esteja num servidor inativo fica com o ativo.
        var inativosLigados = 0;
        foreach (var r in await Consultar("SELECT id, coalesce(matricula,''), coalesce(matricula_antiga,''), coalesce(cpf,''), ativo FROM comum.servidor ORDER BY ativo DESC, id"))
        {
            var id = (int)r[0]!;
            if (!(bool)r[4]! && (porCpf.ContainsKey((string)r[3]!) || porMatricula.ContainsKey(Digitos((string)r[1]!)))) continue;
            if (!(bool)r[4]!) inativosLigados++;
            foreach (var m in new[] { Digitos((string)r[1]!), Digitos((string)r[2]!) }.Where(x => x.Length > 0))
            {
                Chave(m, id);
                if (m.Length > 7) Chave(m[..^2], id);
            }
            if (((string)r[3]!).Length == 11) porCpf.TryAdd((string)r[3]!, id);
        }
        foreach (var k in ambiguas) porMatricula.Remove(k);
        // Nome único -> servidor ativo (para os códigos do serviço ordinário, que no legado não têm CPF).
        var porNome = (await Consultar("SELECT id, upper(unaccent(nome)) FROM comum.servidor WHERE ativo")).GroupBy(r => (string)r[1]!)
            .Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => (int)g.First()[0]!);

        var loginPor = new Dictionary<string, Dictionary<string, string>>();
        foreach (var l in login)
            foreach (var m in new[] { Digitos(l["login"]), Digitos(l["login3"]) }.Where(x => x.Trim('0').Length > 0))
                loginPor.TryAdd(m, l);

        // Códigos curtos (501, 502...) são as matrículas fictícias que a Central criou para o serviço ordinário: só valem
        // pelo login do legado, que leva ao policial real (CPF).
        var usadas = controle.Select(r => r["matricula"]).Concat(disp.Select(r => r["matricula"])).Concat(bloqueios.Select(r => r["matricula"]))
            .Concat(fiscal.Select(r => r["fiscal_id"])).Select(Digitos).Where(m => m.Trim('0').Length > 0 && (m.Length >= 4 || loginPor.ContainsKey(m))).Distinct().ToList();

        var mapa = new Dictionary<string, int>();
        var policialPjes = (await Consultar("SELECT servidor_id FROM pjes.policial")).Select(r => (int)r[0]!).ToHashSet();
        // Recarga: quem já foi migrado é reencontrado pelo login do legado (inclui os sem matrícula nem CPF).
        var porLogin = (await Consultar("SELECT legado_id, servidor_id FROM pjes.policial WHERE legado_id IS NOT NULL"))
            .GroupBy(r => (int)r[0]!).ToDictionary(g => g.Key, g => (int)g.First()[1]!);
        var acessos = (await Consultar("SELECT servidor_id FROM pjes.acesso_policial")).Select(r => (int)r[0]!).ToHashSet();
        int criados = 0, ligadosCpf = 0, cadastrosPjes = 0, supervisores = 0;

        int? Achar(string m) => m.Length < 4 ? null : porMatricula.TryGetValue(m, out var a) ? a
            : m.Length > 7 && porMatricula.TryGetValue(m[..^2], out var b) ? b
            : porMatricula.TryGetValue(m + "01", out var c) ? c : null;

        foreach (var m in usadas)
        {
            var codigoFicticio = m.Length < 5;
            var id = Achar(m);
            loginPor.TryGetValue(m, out var l);
            if (l == null && m.Length > 7) loginPor.TryGetValue(m[..^2], out l);
            if (l != null && porLogin.TryGetValue(int.Parse(l["id"]), out var jaMigrado)) id = jaMigrado;
            if (id == null && l != null)
            {
                id = Achar(Digitos(l["login"])) ?? Achar(Digitos(l["login3"]));
                var cpf = Digitos(l["cpf"]);
                if (id == null && cpf.Length == 11 && porCpf.TryGetValue(cpf, out var pc)) { id = pc; ligadosCpf++; }
                var nomeLimpo = SemSufixo().Replace(Texto(l["nome"]) ?? "", "").Trim();
                if (id == null && codigoFicticio && porNome.TryGetValue(Normal2(nomeLimpo), out var pn)) { id = pn; Relatar("servico_ordinario_por_nome.tsv", m, nomeLimpo, pn); }
                if (id == null && codigoFicticio)
                {
                    id = await Escalar<int>(@"INSERT INTO comum.servidor (nome, vinculo, ativo, origem) VALUES (@n, 1, true, 'LEGADO') RETURNING id",
                        ("n", Cortar($"{nomeLimpo.ToUpperInvariant()} (SERVIÇO ORDINÁRIO, A IDENTIFICAR)", 255)));
                    criados++;
                    Relatar("policiais_criados.tsv", id, m, nomeLimpo, "serviço ordinário: identificar o policial real");
                }
                if (id == null)
                {
                    // Não existe no cadastro novo: cria o servidor (origem LEGADO) a partir do login do legado.
                    var mat = m.Length == 9 ? $"{m[..7]}/{m[7..]}" : m;
                    id = await Escalar<int>(@"INSERT INTO comum.servidor (nome, cpf, matricula, vinculo, ativo, origem)
                        VALUES (@n, @c, @m, 1, true, 'LEGADO') RETURNING id",
                        ("n", Cortar((nomeLimpo.Length > 0 ? nomeLimpo : "SEM NOME").ToUpperInvariant(), 255)), ("c", cpf.Length == 11 && !porCpf.ContainsKey(cpf) ? cpf : null), ("m", mat));
                    if (cpf.Length == 11) porCpf.TryAdd(cpf, id.Value);
                    Chave(m, id.Value);
                    criados++;
                    Relatar("policiais_criados.tsv", id, m, Texto(l["nome"]), cpf);
                }
            }
            if (id == null) { Relatar("matriculas_nao_encontradas.tsv", m); continue; }
            mapa[m] = id.Value;
            if (l == null)
            {
                // Tem escala no legado mas não tem login: entra no PJES sem dados de plantão.
                if (policialPjes.Add(id.Value)) { await Executar("INSERT INTO pjes.policial (servidor_id) VALUES (@s)", ("s", id.Value)); cadastrosPjes++; }
                continue;
            }

            if (codigoFicticio && !policialPjes.Add(id.Value))
            {
                // Já tinha cadastro no PJES (pela matrícula real): só marca o serviço ordinário.
                await Executar("UPDATE pjes.policial SET servico_ordinario = true WHERE servidor_id = @s", ("s", id.Value));
            }
            else if (policialPjes.Add(id.Value) || codigoFicticio)
            {
                var nome = Texto(l["nome"]) ?? "";
                var ordinario = codigoFicticio || nome.Contains("ORDINARIO", StringComparison.OrdinalIgnoreCase) || nome.Contains("ORDINÁRIO", StringComparison.OrdinalIgnoreCase);
                // login.escala: 0 = diarista, 1 a 4 = plantões A a D (a confirmar com a Central).
                var plantao = l["escala"] switch { "1" => "A", "2" => "B", "3" => "C", "4" => "D", "0" => "DIARISTA", _ => null };
                await Executar(@"INSERT INTO pjes.policial (servidor_id, plantao, servico_ordinario, telefone, data_nascimento, legado_id)
                    VALUES (@s, @p, @o, @t, @n, @l)", ("s", id.Value), ("p", plantao), ("o", ordinario),
                    ("t", Cortar(Texto(l["celular"]), 20)), ("n", Data(l["nascimento"])), ("l", int.Parse(l["id"])));
                cadastrosPjes++;
            }
            if (l["funcao"] is "2" or "3" && acessos.Add(id.Value))
            {
                await Executar(@"INSERT INTO pjes.acesso_policial (servidor_id, perfil, unidade_id)
                    SELECT id, 'SUPERVISOR', unidade_id FROM comum.servidor WHERE id = @s", ("s", id.Value));
                supervisores++;
            }
        }
        _log($"Policiais: {mapa.Count:N0} matrículas ligadas ({criados} servidores criados, {ligadosCpf} pelo CPF); {cadastrosPjes} cadastros do PJES novos; " +
             $"{supervisores} supervisores; {usadas.Count - mapa.Count} matrículas sem cadastro (relatório matriculas_nao_encontradas.tsv).");
        return mapa;
    }

    // ------------------------------------------------------------------ locais

    private record LocalMap(int Id, string Tipo, int? UnidadeId);

    /// <summary>
    /// unidade_id do legado -> pjes.local. Hospitais e unidades com nome provisório (a tabela de locais do legado não
    /// está acessível); fóruns 76/77 ligados aos já cadastrados. Unidade ligada à Carteira quando 60% ou mais dos
    /// policiais que fazem reforço nela são lotados numa mesma unidade.
    /// </summary>
    private async Task<Dictionary<string, LocalMap>> LocaisAsync(List<Dictionary<string, string>> controle, List<Dictionary<string, string>> custodias,
        List<Dictionary<string, string>> cotas, Dictionary<string, int> policiais)
    {
        var hospitais = custodias.Select(c => c["unidade_id"]).Concat(controle.Where(r => r["tipo_id"] == "2").Select(r => r["unidade_id"]))
            .Where(i => i != "").ToHashSet();
        var foruns = new Dictionary<string, string> { ["76"] = "joana", ["77"] = "thomaz" };
        var unidades = controle.Where(r => r["tipo_id"] == "1").Select(r => r["unidade_id"]).Concat(cotas.Select(c => c["unidade_id"]))
            .Where(i => i != "0" && i != "" && !hospitais.Contains(i) && !foruns.ContainsKey(i)).ToHashSet();

        var existentes = (await Consultar("SELECT id, tipo, legado_local_id, unidade_id, nome FROM pjes.local")).ToList();
        var mapa = new Dictionary<string, LocalMap>();
        foreach (var e in existentes.Where(e => e[2] != null)) mapa[e[2]!.ToString()!] = new((int)e[0]!, (string)e[1]!, (int?)e[3]);

        // Fóruns: 77 aparece quase só com quem se ofereceu no Thomaz de Aquino; 76 fica com o Joana Bezerra (a confirmar).
        foreach (var (legado, nome) in foruns)
        {
            if (mapa.ContainsKey(legado)) continue;
            var f = existentes.FirstOrDefault(e => (string)e[1]! == "FORUM" && Normal((string)e[4]!).Contains(nome));
            if (f == null) continue;
            await Executar("UPDATE pjes.local SET legado_local_id = @l WHERE id = @i", ("l", int.Parse(legado)), ("i", (int)f[0]!));
            mapa[legado] = new((int)f[0]!, "FORUM", null);
            Relatar("locais.tsv", legado, "FORUM", f[4], "fórum já cadastrado (correspondência a confirmar)");
        }

        // Interior: maioria das custódias do hospital com local = 1.
        var interior = custodias.GroupBy(c => c["unidade_id"]).ToDictionary(g => g.Key, g => g.Count(c => c["local"] == "1") * 2 > g.Count());
        // Lotação dominante de quem faz reforço em cada unidade do legado.
        var lotacao = (await Consultar("SELECT id, unidade_id FROM comum.servidor WHERE unidade_id IS NOT NULL")).ToDictionary(r => (int)r[0]!, r => (int)r[1]!);
        var dominante = controle.Where(r => r["tipo_id"] == "1" && r["ativo"] == "0")
            .Select(r => (r["unidade_id"], policiais.TryGetValue(Digitos(r["matricula"]), out var s) && lotacao.TryGetValue(s, out var u) ? u : (int?)null))
            .Where(x => x.Item2 != null).GroupBy(x => x.Item1)
            .ToDictionary(g => g.Key, g =>
            {
                var top = g.GroupBy(x => x.Item2!.Value).OrderByDescending(x => x.Count()).First();
                return g.Count() >= 5 && top.Count() * 10 >= g.Count() * 6 ? top.Key : (int?)null;
            });
        var siglas = (await Consultar("SELECT id, coalesce(sigla, nome) FROM public.unidade")).ToDictionary(r => (int)r[0]!, r => (string)r[1]!);

        int novos = 0;
        foreach (var (legado, tipo) in hospitais.Select(h => (h, "HOSPITAL")).Concat(unidades.Select(u => (u, "UNIDADE"))).OrderBy(x => int.Parse(x.Item1)))
        {
            var unidade = tipo == "UNIDADE" ? dominante.GetValueOrDefault(legado) : null;
            if (mapa.TryGetValue(legado, out var ja))
            {
                // Já existe (recarga): só completa a ligação com a Carteira se ainda não houver.
                if (unidade != null && ja.UnidadeId == null)
                {
                    await Executar("UPDATE pjes.local SET unidade_id = @u WHERE id = @i", ("u", unidade), ("i", ja.Id));
                    mapa[legado] = ja with { UnidadeId = unidade };
                }
                continue;
            }
            var nome = tipo == "HOSPITAL" && legado == "0" ? "Hospital não informado no sistema antigo"
                : tipo == "HOSPITAL" ? $"Hospital legado nº {legado} (nome a confirmar)"
                : unidade != null ? $"Unidade legado nº {legado} ({siglas[unidade.Value]}, a confirmar)" : $"Unidade legado nº {legado} (nome a confirmar)";
            var id = await Escalar<int>(@"INSERT INTO pjes.local (tipo, sigla, nome, interior, ativo, legado_local_id, unidade_id)
                VALUES (@t, @s, @n, @i, true, @l, @u) RETURNING id",
                ("t", tipo), ("s", (tipo == "HOSPITAL" ? "H" : "U") + legado), ("n", nome), ("i", interior.GetValueOrDefault(legado)),
                ("l", int.Parse(legado)), ("u", unidade));
            mapa[legado] = new(id, tipo, unidade);
            novos++;
            Relatar("locais.tsv", legado, tipo, nome, unidade != null ? $"ligada a {siglas[unidade.Value]} pela lotação dos policiais" : "");
        }
        _log($"Locais do legado: {hospitais.Count} hospitais, {unidades.Count} unidades, 2 fóruns; {novos} criados com nome provisório; " +
             $"{mapa.Values.Count(m => m.UnidadeId != null)} unidades ligadas à Carteira (relatório locais.tsv).");
        return mapa;
    }

    // ------------------------------------------------------------------ movimento

    private async Task LimparMovimentoAsync()
    {
        var antes = await Consultar(@"SELECT (SELECT count(*) FROM pjes.escala), (SELECT count(*) FROM pjes.escala WHERE legado_id IS NULL),
            (SELECT count(*) FROM pjes.custodia), (SELECT count(*) FROM pjes.custodia WHERE legado_id IS NULL)");
        _pelaUnidade = (await Consultar("SELECT legado_id FROM pjes.custodia WHERE pela_unidade AND legado_id IS NOT NULL")).Select(r => Convert.ToInt32(r[0])).ToList();
        // TRUNCATE: instantâneo e transacional (o ensaio desfaz). Bloqueia essas tabelas para o PJES em uso até o fim.
        await Executar(@"TRUNCATE pjes.publicacao, pjes.escala, pjes.disponibilidade, pjes.custodia_evento, pjes.custodia, pjes.detento,
            pjes.bloqueio, pjes.cota, pjes.aviso");
        // O sobreaviso do legado parou em 2022: o lançado no sistema novo (escala de plantonistas, ocorrências) fica;
        // só o que veio do legado é trocado.
        await Executar("DELETE FROM pjes.sobreaviso WHERE legado_id IS NOT NULL");
        var a = antes[0];
        _log($"Movimento anterior removido: {a[0]:N0} escalas ({a[1]:N0} lançadas no sistema novo), {a[2]:N0} custódias ({a[3]:N0} do sistema novo).");
    }

    [GeneratedRegex(@"^\s*(\d+)\s*-\s*(.+?)\s*\((.+?)\)\s*$")] private static partial Regex Detento();
    [GeneratedRegex(@"^\s*(\d+)\s*-\s*(.+?)\s*-\s*([A-Z0-9 ]+)\s*$")] private static partial Regex DetentoTraco();

    internal static (string Prontuario, string Nome, string? Unidade)? LerDetento(string? texto)
    {
        var t = Texto(texto);
        if (t == null) return null;
        var m = Detento().Match(t);
        if (!m.Success) m = DetentoTraco().Match(t);
        if (!m.Success) return null;
        var p = m.Groups[1].Value.TrimStart('0');
        return (p.Length > 0 ? p : m.Groups[1].Value, m.Groups[2].Value.Trim().ToUpperInvariant(), m.Groups[3].Value.Trim().ToUpperInvariant());
    }

    private async Task<Dictionary<string, int>> DetentosAsync(List<Dictionary<string, string>> custodias)
    {
        var siglas = new Dictionary<string, int>();
        foreach (var r in await Consultar("SELECT id, upper(sigla) FROM public.unidade WHERE sigla IS NOT NULL AND sigla <> ''"))
            siglas.TryAdd((string)r[1]!, (int)r[0]!);
        // O mais recente de cada prontuário define nome e unidade.
        var porProntuario = custodias.Select(c => (c, d: LerDetento(c["detento"]))).Where(x => x.d != null)
            .GroupBy(x => x.d!.Value.Prontuario).Select(g => g.OrderByDescending(x => int.Parse(x.c["id"])).First().d!.Value).ToList();
        var mapa = new Dictionary<string, int>();
        foreach (var d in porProntuario)
        {
            var uid = d.Unidade != null && siglas.TryGetValue(d.Unidade, out var u) ? u : (int?)null;
            mapa[d.Prontuario] = await Escalar<int>(@"INSERT INTO pjes.detento (prontuario, nome, unidade_id, unidade_texto, origem)
                VALUES (@p, @n, @u, @t, 'LEGADO') RETURNING id", ("p", Cortar(d.Prontuario, 20)), ("n", Cortar(d.Nome, 255)), ("u", uid), ("t", uid == null ? Cortar(d.Unidade, 50) : null));
        }
        foreach (var c in custodias.Where(c => LerDetento(c["detento"]) == null))
        {
            // Sem preso identificado no legado: detento provisório para não perder a custódia e a escala dela.
            var p = $"L{c["id"]}";
            mapa[p] = await Escalar<int>(@"INSERT INTO pjes.detento (prontuario, nome, unidade_texto, origem) VALUES (@p, @n, @t, 'LEGADO') RETURNING id",
                ("p", p), ("n", Cortar(Texto(c["detento"]) is { } t ? $"{t.ToUpperInvariant()} (não identificado)" : $"DETENTO NÃO IDENTIFICADO (CUSTÓDIA Nº {c["id"]})", 255)), ("t", "?"));
            Relatar("detentos_sem_prontuario.tsv", c["id"], Texto(c["detento"]), p);
        }
        _log($"Detentos: {mapa.Count:N0} ({mapa.Count - porProntuario.Count(d => d.Unidade == null || !siglas.ContainsKey(d.Unidade))} com unidade da Carteira).");
        return mapa;
    }

    private static readonly Dictionary<string, string> SituacaoCustodia = new()
    {
        ["0"] = "INTERNADO", ["8"] = "ALTA", ["2"] = "OBITO", ["4"] = "ALVARA", ["5"] = "DOMICILIAR", ["1"] = "ALTA"
    };
    private static readonly Dictionary<string, string> RotuloSituacao = new()
    {
        ["ALTA"] = "Alta médica", ["OBITO"] = "Óbito", ["ALVARA"] = "Alvará de soltura", ["DOMICILIAR"] = "Prisão domiciliar"
    };
    [GeneratedRegex(@"^\s*(\d{2}/\d{2}/\d{4})\s+(\d{2}:\d{2})\s*:\s*(\d*)\s*-?\s*(.*)$")] private static partial Regex Info();

    private record CustodiaMap(int Id, int LocalId, DateOnly Entrada, DateOnly? Saida, string Situacao);

    private async Task<Dictionary<int, CustodiaMap>> CustodiasAsync(List<Dictionary<string, string>> custodias, Dictionary<string, int> detentos,
        Dictionary<string, LocalMap> locais, List<Dictionary<string, string>> controle)
    {
        var ultimaEscala = controle.Where(r => r["tipo_id"] == "2").Select(r => (r["id_custodia"], Data(r["data"])))
            .Where(x => x.Item2 != null).GroupBy(x => x.Item1).ToDictionary(g => g.Key, g => g.Max(x => x.Item2!.Value));
        var linhas = new List<object?[]>();
        var eventos = new List<object?[]>();
        var mapa = new Dictionary<int, CustodiaMap>();
        var internadoPorDetento = new Dictionary<int, int>();
        var agora = DateTime.UtcNow;
        int ajustadas = 0;

        foreach (var c in custodias.OrderBy(c => int.Parse(c["id"])))
        {
            var id = int.Parse(c["id"]);
            var d = LerDetento(c["detento"]) ?? ($"L{c["id"]}", $"DETENTO NÃO IDENTIFICADO (CUSTÓDIA Nº {c["id"]})", null);
            var entrada = Data(c["data"]);
            if (!detentos.TryGetValue(d.Prontuario, out var detentoId) || entrada == null || !locais.TryGetValue(c["unidade_id"], out var local))
            {
                Relatar("custodias_nao_migradas.tsv", id, Texto(c["detento"]), c["data"], c["unidade_id"]);
                continue;
            }
            var situacao = SituacaoCustodia.GetValueOrDefault(c["situacao"], "ALTA");
            DateOnly? saida = situacao == "INTERNADO" ? null : Data(c["datasaida"]);
            if (situacao != "INTERNADO" && saida == null)
            {
                // Encerrada sem data de saída no legado: última escala da custódia, ou a entrada.
                saida = ultimaEscala.TryGetValue(c["id"], out var u) && u >= entrada ? u : entrada;
                ajustadas++;
                Relatar("custodias_saida_estimada.tsv", id, d.Nome, situacao, saida);
            }
            if (saida < entrada) saida = entrada;
            if (situacao == "INTERNADO")
            {
                // Só uma internação aberta por detento: a mais antiga é encerrada na entrada da seguinte.
                if (internadoPorDetento.TryGetValue(detentoId, out var anterior))
                {
                    var a = mapa[anterior];
                    var fim = entrada.Value >= a.Entrada ? entrada.Value : a.Entrada;
                    var idx = linhas.FindIndex(l => (int)l[0]! == anterior);
                    linhas[idx][6] = "ALTA";
                    linhas[idx][7] = fim;
                    mapa[anterior] = a with { Saida = fim, Situacao = "ALTA" };
                    Relatar("custodias_internacao_duplicada.tsv", anterior, id, d.Nome);
                }
                internadoPorDetento[detentoId] = id;
            }
            mapa[id] = new(id, local.Id, entrada.Value, saida, situacao);
            linhas.Add(new object?[] { id, detentoId, local.Id, Cortar(Texto(c["setor"])?.Trim('.'), 255), entrada.Value, c["local"] == "1", situacao, saida,
                Cortar(Texto(c["motivo"]), 1000), agora, agora, id });
            eventos.Add(new object?[] { id, "INTERNACAO", entrada.Value, "Internação registrada no sistema antigo.", null, Autor, agora });
            var info = Info().Match(Texto(c["infosetor"]) ?? "");
            if (info.Success && Texto(c["setor"]) != null)
                eventos.Add(new object?[] { id, "SETOR", Data(info.Groups[1].Value) ?? entrada.Value, Cortar($"Setor: {Texto(c["setor"])} (informado no sistema antigo).", 1000), null,
                    Cortar(info.Groups[4].Value.Trim() is { Length: > 0 } nomeSetor ? nomeSetor : Autor, 255), Instante($"{info.Groups[1].Value} {info.Groups[2].Value}") ?? agora });
        }
        // Os encerramentos (inclusive os ajustados acima) entram depois, com a situação final.
        foreach (var l in linhas.Where(l => (string)l[6]! != "INTERNADO"))
            eventos.Add(new object?[] { l[0], "SAIDA", l[7], $"{RotuloSituacao[(string)l[6]!]} (registrada no sistema antigo).", null, Autor, agora });

        await Copiar("pjes.custodia", "id, detento_id, local_id, setor, data_entrada, interior, situacao, data_saida, observacao, criado_em, atualizado_em, legado_id",
            linhas, new[] { NpgsqlDbType.Integer, NpgsqlDbType.Integer, NpgsqlDbType.Integer, NpgsqlDbType.Varchar, NpgsqlDbType.Date, NpgsqlDbType.Boolean,
                NpgsqlDbType.Varchar, NpgsqlDbType.Date, NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz, NpgsqlDbType.TimestampTz, NpgsqlDbType.Integer });
        await Copiar("pjes.custodia_evento", "custodia_id, tipo, data, descricao, usuario_id, usuario_nome, registrado_em", eventos,
            new[] { NpgsqlDbType.Integer, NpgsqlDbType.Varchar, NpgsqlDbType.Date, NpgsqlDbType.Varchar, NpgsqlDbType.Integer, NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz });
        await Executar("SELECT setval(pg_get_serial_sequence('pjes.custodia', 'id'), GREATEST((SELECT coalesce(max(id), 0) FROM pjes.custodia), 1))");
        if (_pelaUnidade.Count > 0)
        {
            var n = await Executar("UPDATE pjes.custodia SET pela_unidade = TRUE WHERE legado_id = ANY(@ids)", ("ids", _pelaUnidade.ToArray()));
            _log($"Custódias acompanhadas pela unidade (marcadas no sistema novo): {n} de {_pelaUnidade.Count} mantidas.");
        }
        _log($"Custódias: {linhas.Count:N0} ({linhas.Count(l => (string)l[6]! == "INTERNADO")} internados), {eventos.Count:N0} eventos na linha do tempo; " +
             $"{ajustadas} saídas sem data no legado (estimadas, relatório custodias_saida_estimada.tsv).");
        return mapa;
    }

    /// <param name="Legado">Vigentes no legado (ativo = 0, data válida, com policial) por mês.</param>
    /// <param name="Descartadas">Vigentes do legado que não viraram escala vigente (repetidas ou não migradas) por mês.</param>
    private record Esperado(Dictionary<string, int> PorMes, int Total, Dictionary<string, int> Legado, Dictionary<string, int> Descartadas);

    private async Task<Esperado> EscalaAsync(List<Dictionary<string, string>> controle, Dictionary<int, CustodiaMap> custodias,
        Dictionary<string, LocalMap> locais, Dictionary<string, int> policiais)
    {
        var linhas = new List<object?[]>();
        var ocupado = new HashSet<(int, DateOnly, string)>();
        var publicar = new HashSet<(DateOnly, string)>();
        var porMes = new Dictionary<string, int>();
        var legado = new Dictionary<string, int>();
        var descartadas = new Dictionary<string, int>();
        void Somar(Dictionary<string, int> d, DateOnly? data) { if (data != null) { var k = data.Value.ToString("yyyy-MM"); d[k] = d.GetValueOrDefault(k) + 1; } }
        var agora = DateTime.UtcNow;
        int ignoradas = 0, repetidas = 0, vagas = 0;
        foreach (var r in controle.OrderBy(r => int.Parse(r["id"])))
        {
            var id = int.Parse(r["id"]);
            var data = Data(r["data"]);
            var tipo = r["tipo_id"] switch { "1" => "REFORCO", "2" => "CUSTODIA", "3" => "APRESENTACAO", _ => null };
            var turno = r["turno_id"] == "2" ? "NOITE" : "DIA";
            var mat = Digitos(r["matricula"]);
            int? servidor = mat.Trim('0').Length > 0 && policiais.TryGetValue(mat, out var s) ? s : null;
            var vigenteComPolicial = r["ativo"] == "0" && mat.Trim('0').Length > 0;
            if (vigenteComPolicial) Somar(legado, data);
            // Toda saída antecipada abaixo de uma vigente com policial conta como descartada.
            bool Descartar() { if (vigenteComPolicial) Somar(descartadas, data); return true; }
            if (data == null || tipo == null || (mat.Trim('0').Length > 0 && servidor == null))
            {
                ignoradas++;
                Descartar();
                Relatar("escala_nao_migrada.tsv", id, r["data"], r["tipo_id"], r["matricula"], data == null ? "data inválida" : tipo == null ? "tipo" : "policial sem cadastro");
                continue;
            }
            int? custodiaId = null, localId = null, unidadeId = null;
            if (tipo == "CUSTODIA")
            {
                if (!custodias.TryGetValue(int.Parse(r["id_custodia"]), out var c)) { ignoradas++; Descartar(); Relatar("escala_nao_migrada.tsv", id, r["data"], "2", r["matricula"], "custódia não migrada"); continue; }
                custodiaId = c.Id;
                localId = locais.TryGetValue(r["unidade_id"], out var lc) && lc.Tipo == "HOSPITAL" ? lc.Id : c.LocalId;
            }
            else if (tipo == "APRESENTACAO")
            {
                if (!locais.TryGetValue(r["unidade_id"], out var f) || f.Tipo != "FORUM") { ignoradas++; Descartar(); Relatar("escala_nao_migrada.tsv", id, r["data"], "3", r["matricula"], "fórum desconhecido"); continue; }
                localId = f.Id;
            }
            else
            {
                if (!locais.TryGetValue(r["unidade_id"], out var u)) { ignoradas++; Descartar(); Relatar("escala_nao_migrada.tsv", id, r["data"], "1", r["matricula"], "unidade desconhecida"); continue; }
                localId = u.Id;
                unidadeId = u.UnidadeId;
            }
            var situacao = r["ativo"] == "0" ? "ESCALADO" : "CANCELADO";
            var motivo = Texto(r["motivo"]);
            if (servidor == null && situacao == "ESCALADO") vagas++;
            if (servidor != null && situacao == "ESCALADO" && !ocupado.Add((servidor.Value, data.Value, turno)))
            {
                situacao = "CANCELADO";
                motivo = "Repetida no sistema antigo (mesmo policial, data e turno). " + motivo;
                repetidas++;
                Descartar();
                Relatar("escala_repetida.tsv", id, r["data"], turno, r["matricula"]);
            }
            if (situacao == "ESCALADO" && servidor != null)
            {
                var k = data.Value.ToString("yyyy-MM");
                porMes[k] = porMes.GetValueOrDefault(k) + 1;
            }
            if (tipo != "REFORCO" && data.Value <= _hoje) publicar.Add((data.Value, tipo));
            var tipoReforco = tipo == "REFORCO" ? r["tipo_reforco"] switch { "1" => "APRESENTACAO", "2" => "SAUDE", _ => "OUTROS" } : null;
            linhas.Add(new object?[] { id, data.Value, turno, tipo, custodiaId, localId, unidadeId, servidor, servidor == null || r["emergencial"] == "1",
                servidor == null && situacao == "ESCALADO" && data.Value >= _hoje, situacao, tipoReforco, Cortar(motivo, 1000), agora, Autor, id });
        }
        await Copiar("pjes.escala", "id, data, turno, tipo, custodia_id, local_id, unidade_id, servidor_id, emergencial, vaga_ativa, situacao, tipo_reforco, motivo, criado_em, criado_por, legado_id",
            linhas, new[] { NpgsqlDbType.Integer, NpgsqlDbType.Date, NpgsqlDbType.Varchar, NpgsqlDbType.Varchar, NpgsqlDbType.Integer, NpgsqlDbType.Integer,
                NpgsqlDbType.Integer, NpgsqlDbType.Integer, NpgsqlDbType.Boolean, NpgsqlDbType.Boolean, NpgsqlDbType.Varchar, NpgsqlDbType.Varchar,
                NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz, NpgsqlDbType.Varchar, NpgsqlDbType.Integer });
        await Executar("SELECT setval(pg_get_serial_sequence('pjes.escala', 'id'), GREATEST((SELECT coalesce(max(id), 0) FROM pjes.escala), 1))");
        await Copiar("pjes.publicacao", "data, tipo, publicada_em, publicada_por", publicar.Select(p => new object?[] { p.Item1, p.Item2, agora, Autor }),
            new[] { NpgsqlDbType.Date, NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz, NpgsqlDbType.Varchar });
        _log($"Escala: {linhas.Count:N0} linhas ({linhas.Count(l => (string)l[10]! == "ESCALADO"):N0} vigentes, {vagas:N0} vagas emergenciais abertas); " +
             $"{repetidas} repetições canceladas; {ignoradas:N0} não migradas (relatório escala_nao_migrada.tsv); {publicar.Count:N0} dias/tipos publicados.");
        return new Esperado(porMes, porMes.Values.Sum(), legado, descartadas);
    }

    private async Task DisponibilidadesAsync(List<Dictionary<string, string>> disp, Dictionary<string, int> policiais)
    {
        var regioes = (await Consultar("SELECT id, nome FROM pjes.regiao")).ToDictionary(r => Normal((string)r[1]!), r => (int)r[0]!);
        var foruns = (await Consultar("SELECT id, nome FROM pjes.local WHERE tipo = 'FORUM'")).Select(r => ((int)r[0]!, Normal((string)r[1]!))).ToList();
        int? Forum(string t) { var n = Normal(t).Replace("forum", ""); return foruns.Where(f => f.Item2.Contains(n) && n.Length > 3).Select(f => (int?)f.Item1).FirstOrDefault(); }
        var linhas = new List<object?[]>();
        int sem = 0;
        // As cópias anuais repetem lançamentos: fica o mais antigo de cada policial, data, turno e tipo (é a prova).
        var validas = disp.Select(d => (d, servidor: policiais.TryGetValue(Digitos(d["matricula"]), out var s) ? s : (int?)null, data: Data(d["data"]),
                turno: d["turno"].ToUpperInvariant(), tipo: d["tipo"].ToUpperInvariant()))
            .Where(x => x.servidor != null && x.data != null && x.turno is "DIA" or "NOITE" && x.tipo is "CUSTODIA" or "APRESENTACAO").ToList();
        sem = disp.Count - validas.Count;
        foreach (var gg in validas.GroupBy(x => (x.servidor!.Value, x.data!.Value, x.turno, x.tipo)))
        {
            var (servidor, dataValor, turno, tipo) = gg.Key;
            DateOnly? data = dataValor;
            var g = gg.Select(x => x.d).ToList();
            var primeiro = g.OrderBy(d => Instante(d["datahoracadastro"]) ?? DateTime.MaxValue).First();
            var partes = g.SelectMany(d => d["regiao"].Split(',')).Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
            var regiaoIds = tipo == "CUSTODIA" ? partes.Select(p => regioes.TryGetValue(Normal(p), out var i) ? i : 0).Where(i => i > 0).Distinct().ToArray() : Array.Empty<int>();
            var forumIds = tipo == "APRESENTACAO" ? partes.Select(Forum).Where(i => i != null).Select(i => i!.Value).Distinct().ToArray() : Array.Empty<int>();
            var criado = Instante(primeiro["datahoracadastro"]) ?? data.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            // ativo = 1: retirada pelo policial (o legado não guarda quando).
            var cancelado = g.All(d => d["ativo"] == "1") ? criado : (DateTime?)null;
            linhas.Add(new object?[] { servidor, data.Value, turno, tipo, regiaoIds, forumIds, criado, cancelado, int.Parse(primeiro["id"]) });
        }
        await Copiar("pjes.disponibilidade", "servidor_id, data, turno, tipo, regiao_ids, forum_ids, criado_em, cancelado_em, legado_id", linhas,
            new[] { NpgsqlDbType.Integer, NpgsqlDbType.Date, NpgsqlDbType.Varchar, NpgsqlDbType.Varchar, NpgsqlDbType.Array | NpgsqlDbType.Integer,
                NpgsqlDbType.Array | NpgsqlDbType.Integer, NpgsqlDbType.TimestampTz, NpgsqlDbType.TimestampTz, NpgsqlDbType.Integer });
        _log($"Disponibilidades: {linhas.Count:N0} lançamentos distintos ({linhas.Count(l => l[7] != null):N0} retirados); {sem:N0} sem policial ou com data inválida.");
    }

    private async Task BloqueiosAsync(List<Dictionary<string, string>> bloqueios, Dictionary<string, int> policiais)
    {
        var limite = new DateOnly(2099, 12, 31);
        var linhas = new List<object?[]>();
        foreach (var b in bloqueios)
        {
            var inicio = Data(b["data"]);
            if (inicio == null || !policiais.TryGetValue(Digitos(b["matricula"]), out var s)) { Relatar("bloqueios_nao_migrados.tsv", b["id"], b["matricula"], b["data"]); continue; }
            var dias = long.TryParse(b["dias"], out var d) && d > 0 ? d : 1;
            var fim = dias > (limite.DayNumber - inicio.Value.DayNumber) ? limite : inicio.Value.AddDays((int)dias - 1);
            if (fim == limite) Relatar("bloqueios_longos.tsv", b["id"], b["matricula"], b["dias"], Texto(b["descricao"]));
            var criado = inicio.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            // ativo = 1: liberado no legado.
            linhas.Add(new object?[] { s, Cortar(Texto(b["descricao"]), 1000) ?? "Bloqueio do sistema antigo", inicio.Value, fim, "LEGADO",
                b["ativo"] == "1" ? criado : null, b["ativo"] == "1" ? Autor : null, b["ativo"] == "1" ? "Liberado no sistema antigo" : null, criado, Autor, int.Parse(b["id"]) });
        }
        await Copiar("pjes.bloqueio", "servidor_id, motivo, inicio, fim, origem, liberado_em, liberado_por, motivo_liberacao, criado_em, criado_por, legado_id", linhas,
            new[] { NpgsqlDbType.Integer, NpgsqlDbType.Varchar, NpgsqlDbType.Date, NpgsqlDbType.Date, NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz, NpgsqlDbType.Varchar,
                NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz, NpgsqlDbType.Varchar, NpgsqlDbType.Integer });
        _log($"Bloqueios: {linhas.Count:N0} ({linhas.Count(l => l[5] == null && (DateOnly)l[3]! >= _hoje)} vigentes hoje).");
    }

    private async Task CotasAsync(List<Dictionary<string, string>> cotas, Dictionary<string, LocalMap> locais)
    {
        var linhas = new Dictionary<(DateOnly, int?, int?), object?[]>();
        foreach (var c in cotas)
        {
            var mes = Data("01/" + c["mesano"]);
            if (mes == null || !locais.TryGetValue(c["unidade_id"], out var l)) { Relatar("cotas_nao_migradas.tsv", c["id"], c["mesano"], c["unidade_id"]); continue; }
            var chave = (mes.Value, l.UnidadeId, l.UnidadeId == null ? l.Id : (int?)null);
            var reforco = int.TryParse(c["reforco"], out var n) ? Math.Max(n, 0) : 0;
            // Mais de uma cota para a mesma unidade no mês (ou duas unidades do legado na mesma da Carteira): soma.
            if (linhas.TryGetValue(chave, out var ja)) ja[3] = (int)ja[3]! + reforco;
            else linhas[chave] = new object?[] { mes.Value, chave.Item2, chave.Item3, reforco, int.Parse(c["id"]) };
        }
        await Copiar("pjes.cota", "mes, unidade_id, local_id, reforco, legado_id", linhas.Values,
            new[] { NpgsqlDbType.Date, NpgsqlDbType.Integer, NpgsqlDbType.Integer, NpgsqlDbType.Integer, NpgsqlDbType.Integer });
        _log($"Cotas: {linhas.Count:N0} (unidade × mês).");
    }

    private async Task ComunicacaoAsync(List<Dictionary<string, string>> avisos, List<Dictionary<string, string>> sobreaviso,
        List<Dictionary<string, string>> fiscal, Dictionary<string, int> policiais)
    {
        var av = avisos.Where(a => Texto(a["aviso"]) != null).Select(a =>
        {
            var quando = Instante(a["data"]) ?? DateTime.UtcNow;
            return new object?[] { Texto(a["aviso"])![..Math.Min(4000, Texto(a["aviso"])!.Length)], quando, "Central (sistema antigo)",
                a["ativo"] == "1" ? quando : null, a["ativo"] == "1" ? Autor : null, int.Parse(a["id"]) };
        }).ToList();
        await Copiar("pjes.aviso", "texto, publicado_em, publicado_por, excluido_em, excluido_por, legado_id", av,
            new[] { NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz, NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz, NpgsqlDbType.Varchar, NpgsqlDbType.Integer });

        var so = sobreaviso.Select(s => (s, d: Data(s["data"]))).Where(x => x.d != null && Texto(x.s["nome"]) != null)
            .GroupBy(x => x.d!.Value).Select(g => new object?[] { g.Key, string.Join(" / ", g.Select(x => Texto(x.s["nome"])).Distinct())[..Math.Min(255, string.Join(" / ", g.Select(x => Texto(x.s["nome"])).Distinct()).Length)],
                Cortar(string.Join("\n", g.Select(x => Texto(x.s["relatorio"])).Where(t => t != null)) is { Length: > 0 } t ? t : null, 8000), Autor, DateTime.UtcNow, int.Parse(g.First().s["id"]) }).ToList();
        var lancados = (await Consultar("SELECT data FROM pjes.sobreaviso")).Select(r => r[0] is DateOnly d ? d : DateOnly.FromDateTime((DateTime)r[0]!)).ToHashSet();
        var mantidos = so.RemoveAll(x => lancados.Contains((DateOnly)x[0]!));
        if (lancados.Count > 0) _log($"Sobreaviso lançado no sistema novo mantido: {lancados.Count} dia(s) ({mantidos} do legado na mesma data descartado(s)).");
        await Copiar("pjes.sobreaviso", "data, responsavel, ocorrencias, registrado_por, atualizado_em, legado_id", so,
            new[] { NpgsqlDbType.Date, NpgsqlDbType.Varchar, NpgsqlDbType.Varchar, NpgsqlDbType.Varchar, NpgsqlDbType.TimestampTz, NpgsqlDbType.Integer });

        int fisc = 0;
        foreach (var f in fiscal)
        {
            var d = Data(f["data"]);
            if (d == null || !policiais.TryGetValue(Digitos(f["fiscal_id"]), out var s)) continue;
            fisc += await Executar(@"INSERT INTO pjes.escala (data, turno, tipo, servidor_id, situacao, motivo, criado_por, legado_id)
                SELECT @d, 'DIA', 'FISCALIZACAO', @s, 'ESCALADO', 'Fiscalização registrada no sistema antigo', @a, @l
                WHERE NOT EXISTS (SELECT 1 FROM pjes.escala WHERE servidor_id = @s AND data = @d AND turno = 'DIA' AND situacao = 'ESCALADO')",
                ("d", d.Value), ("s", s), ("a", Autor), ("l", -int.Parse(f["id"])));
        }
        _log($"Avisos: {av.Count:N0} ({av.Count(a => a[3] != null)} excluídos) · sobreaviso: {so.Count} dias · fiscalizações: {fisc}.");
    }

    private async Task ConferirAsync(Esperado esperado, Dictionary<int, CustodiaMap> custodias)
    {
        var gravado = (await Consultar(@"SELECT to_char(data, 'YYYY-MM'), count(*) FROM pjes.escala
                WHERE situacao = 'ESCALADO' AND servidor_id IS NOT NULL AND legado_id > 0 GROUP BY 1"))
            .ToDictionary(r => (string)r[0]!, r => Convert.ToInt32(r[1]));
        // Legado (vigentes com policial) = gravado + descartadas (repetidas e não migradas), mês a mês.
        var meses = esperado.Legado.Keys.Union(gravado.Keys).ToList();
        var diferencas = meses.Where(m => esperado.Legado.GetValueOrDefault(m) != gravado.GetValueOrDefault(m) + esperado.Descartadas.GetValueOrDefault(m)).ToList();
        var totalLegado = esperado.Legado.Values.Sum();
        var totalDescartado = esperado.Descartadas.Values.Sum();
        var internados = await Escalar<long>("SELECT count(*) FROM pjes.custodia WHERE situacao = 'INTERNADO'");
        var esperadoInternados = custodias.Values.Count(c => c.Situacao == "INTERNADO");
        var ultimos = esperado.Legado.OrderBy(kv => kv.Key).TakeLast(6)
            .Select(kv => $"{kv.Key}: {kv.Value:N0}{(esperado.Descartadas.GetValueOrDefault(kv.Key) is > 0 and var x ? $" (-{x})" : "")}");
        if (diferencas.Count > 0 || internados != esperadoInternados)
            throw new InvalidOperationException($"CONFERÊNCIA FALHOU: {diferencas.Count} mês(es) com diferença na escala; internados {internados} x {esperadoInternados}.");
        _log($"CONFERÊNCIA OK: legado {totalLegado:N0} PJES vigentes = {esperado.Total:N0} gravados + {totalDescartado:N0} repetidos/não migrados " +
             $"({totalDescartado * 100.0 / Math.Max(1, totalLegado):N2}%), mês a mês ({string.Join(", ", ultimos)}); {internados} presos internados hoje.");
    }
}
