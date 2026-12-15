using Microsoft.Extensions.Logging.Abstractions;
using PjesSeap.Api.Dados;
using PjesSeap.Migracao;
using Seap.Compartilhado.Dados;

// Migração do PJES legado -> schema pjes.
//
//   ConnectionStrings__DefaultConnection="Host=...;Database=carteira;..." \
//   dotnet run --project src/PjesSeap.Migracao -- --dados <extração>/dados [--relatorios <pasta>] [--confirmar]
//
// Sem --confirmar é um ENSAIO: executa tudo (inclusive a conferência) e desfaz.
// Recarga: o movimento (escala, disponibilidade, custódias, detentos, bloqueios, cotas, avisos, sobreaviso, publicações)
// é SUBSTITUÍDO pelo do legado, que segue em uso até o corte; o que foi lançado no sistema novo nessas tabelas é
// descartado. Cadastros (locais, policiais, acessos ao portal) só recebem o que falta: correções feitas na homologação
// (nome real de hospital, plantão, senha criada no primeiro acesso) são preservadas.
// --aplicar-schema: só em banco local (em produção quem aplica é o deploy da API).

string? Arg(string nome) => args.SkipWhile(a => a != nome).Skip(1).FirstOrDefault();

var conexao = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
if (!string.IsNullOrWhiteSpace(conexao))
    conexao = new Npgsql.NpgsqlConnectionStringBuilder(conexao) { KeepAlive = 15, TcpKeepAlive = true, Timeout = 30, CommandTimeout = 900 }.ConnectionString;
var dados = Arg("--dados");
var confirmar = args.Contains("--confirmar");
var relatorios = Arg("--relatorios") ?? Path.Combine(Directory.GetCurrentDirectory(), $"relatorio_migracao_pjes_{DateTime.Now:yyyyMMdd_HHmmss}");
if (string.IsNullOrWhiteSpace(conexao) || dados == null || !Directory.Exists(dados))
{
    Console.Error.WriteLine("Uso: ConnectionStrings__DefaultConnection=... PjesSeap.Migracao --dados <pasta JSONL> [--relatorios <pasta>] [--confirmar]");
    return 2;
}
System.Globalization.CultureInfo.DefaultThreadCurrentCulture = System.Globalization.CultureInfo.CurrentCulture = new("pt-BR");
void Log(string m) => Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {m}");
var csb = new Npgsql.NpgsqlConnectionStringBuilder(conexao);
Log($"Destino: {csb.Username}@{csb.Host}/{csb.Database} | modo: {(confirmar ? "CONFIRMAR (grava)" : "ENSAIO (desfaz no final)")}");

if (args.Contains("--aplicar-schema"))
{
    var v = new VersionadorSchema(conexao, NullLogger.Instance);
    await v.AplicarAsync("COMUM", typeof(VersionadorSchema).Assembly);
    await v.AplicarAsync(PjesContext.Modulo, typeof(PjesContext).Assembly);
}
try
{
    var n = await new Migrador(conexao, dados, relatorios, Log).ExecutarAsync(confirmar);
    return n;
}
catch (Exception e)
{
    Log("ERRO — nada foi gravado: " + e.Message);
    Console.Error.WriteLine(e);
    return 1;
}
