// PJES SEAP (Central de Custódia): mesmo banco, usuários, auditoria e telas comuns das Diárias (Seap.Compartilhado
// e src/Seap.Web). Publicado em pjes.seap.pe.gov.br -> servidor:4445.
using System.Diagnostics;
using System.IO.Compression;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Servicos;
using Seap.Compartilhado.Acesso;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Modelos;
using Seap.Compartilhado.Seguranca;
using Seap.Compartilhado.Web;

var builder = WebApplication.CreateBuilder(args);

// ---- Configuração obrigatória (sem valores padrão embutidos no código) ----
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection não configurada.");
var jwt = builder.Configuration.GetSection("JwtSettings").Get<JwtOptions>() ?? new JwtOptions();
jwt.Validar();
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("JwtSettings"));

// ---- Dados + auditoria transversal ----
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUsuarioAtual, UsuarioAtualHttp>();
builder.Services.AddScoped(sp => new AuditoriaInterceptor(sp.GetRequiredService<IUsuarioAtual>(), PjesContext.Modulo));
// Cache curto da escala publicada (pico das 16h), invalidado a cada gravação que muda a escala.
builder.Services.AddMemoryCache(o => o.SizeLimit = 1000);
builder.Services.AddSingleton<CacheEscala>();
builder.Services.AddScoped<CacheEscalaInterceptor>();
builder.Services.AddDbContext<PjesContext>((sp, o) => o
    .UseNpgsql(connectionString)
    .AddInterceptors(sp.GetRequiredService<AuditoriaInterceptor>(), sp.GetRequiredService<CacheEscalaInterceptor>()));

// ---- Serviços ----
builder.Services.AddSingleton<TokenService>();
builder.Services.AddAcessoSeap<PjesContext>(new ModuloSeap(PjesContext.Modulo, "PJES", Perfis.Todos));
builder.Services.AddScoped<CadastrosService>();
builder.Services.AddScoped<PoliciaisService>();
builder.Services.AddScoped<CustodiasService>();
builder.Services.AddScoped<EscalaService>();
builder.Services.AddScoped<CotasService>();
builder.Services.AddScoped<AcessoPolicialService>();
builder.Services.AddScoped<PortalService>();
builder.Services.AddScoped<RelatoriosService>();
builder.Services.AddScoped<ComunicacaoService>();
builder.Services.AddScoped<ModalidadesService>();
builder.Services.AddScoped<GerenciasService>();
builder.Services.Configure<PjesSeap.Api.Modelos.ParametrosPjes>(builder.Configuration.GetSection("Pjes"));

// Constraints com mensagem própria (a validação do serviço vem antes; o banco garante).
builder.Services.AddSingleton(new MensagensConstraint
{
    ["ix_custodia_internado"] = "O detento já está internado em outra custódia.",
    ["ix_detento_prontuario"] = "Já existe detento com este prontuário.",
    ["ix_escala_policial_turno"] = "O policial já está escalado nesta data e turno.",
    ["ix_disponibilidade"] = "Data já lançada para este turno e tipo.",
    ["ix_publicacao"] = "Esta escala já está publicada.",
});

builder.Services.AddControllers(o => o.Filters.Add<TratamentoErrosFilter>())
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// ---- Autenticação: Issuer/Audience próprios, tokens das Diárias e da Carteira não valem aqui ----
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwt.Issuer,
        ValidAudience = jwt.Audience,
        IssuerSigningKey = jwt.Chave(),
        ClockSkew = TimeSpan.FromMinutes(1)
    });
builder.Services.AddAuthorization(PjesSeap.Api.Controllers.PoliticasPjes.Registrar);

// O login fica exposto na internet (pjes.seap.pe.gov.br): limita tentativas por IP.
// - login/senha (usuários da Central e troca de senha): 10 por minuto por IP.
// - Portal do policial: às 16h centenas de policiais entram juntos, muitos atrás do mesmo IP (rede da unidade, VPN,
//   operadora do celular). O limite por IP é largo e serve só contra varredura; a proteção por conta é o bloqueio de
//   15 minutos depois de 5 senhas erradas (AcessoPolicialService). O primeiro acesso, que confere dados pessoais,
//   fica no meio-termo.
//   Os valores podem ser trocados em LimitesPorIp (appsettings ou variável de ambiente), sem nova versão.
var limitesPorIp = new Dictionary<string, int> { ["login"] = 10, ["senha"] = 10, ["login-portal"] = 120, ["primeiro-acesso"] = 30 };
var chavesLimite = new Dictionary<string, string> { ["Login"] = "login", ["Senha"] = "senha", ["LoginPortal"] = "login-portal", ["PrimeiroAcesso"] = "primeiro-acesso" };
foreach (var (chave, politica) in chavesLimite)
    if (builder.Configuration.GetValue<int?>($"LimitesPorIp:{chave}") is int valor && valor > 0) limitesPorIp[politica] = valor;
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    foreach (var (politica, limite) in limitesPorIp)
        o.AddPolicy(politica, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "desconhecido",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = limite, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

// Compressão das respostas (o pacote do portal e o JSON da escala encolhem ~5x no celular). Só em GET: as respostas
// de login e de troca de senha, que refletem dados enviados junto com o token, não são comprimidas (BREACH).
builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);

var app = builder.Build();

// Atrás do gateway: confia em X-Forwarded-* só do loopback e dos IPs de Proxy:IpsConfiaveis.
var forwarded = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto };
foreach (var ip in app.Configuration.GetSection("Proxy:IpsConfiaveis").Get<string[]>() ?? [])
    forwarded.KnownProxies.Add(System.Net.IPAddress.Parse(ip));
app.UseForwardedHeaders(forwarded);

// Monitoramento do pico: requisição acima de Monitoramento:RequisicaoLentaMs (padrão 2 s) vai para o log como aviso.
var lentaMs = app.Configuration.GetValue("Monitoramento:RequisicaoLentaMs", 2000);
var logLentas = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("PjesSeap.Desempenho");
app.Use(async (ctx, next) =>
{
    var t = Stopwatch.GetTimestamp();
    await next();
    var ms = Stopwatch.GetElapsedTime(t).TotalMilliseconds;
    if (ms >= lentaMs)
        logLentas.LogWarning("Requisição lenta: {Ms:F0} ms {Metodo} {Caminho} -> {Status}", ms, ctx.Request.Method, ctx.Request.Path, ctx.Response.StatusCode);
});

app.UseWhen(ctx => HttpMethods.IsGet(ctx.Request.Method), b => b.UseResponseCompression());
app.UseDefaultFiles();
// Arquivos de /assets têm hash no nome (build do Vite): o navegador guarda por um ano. O index.html é sempre conferido.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl =
        c.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache"
});
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/api/saude", () => Results.Ok(new { status = "ok", sistema = "PJES SEAP" })).AllowAnonymous();
app.MapFallbackToFile("index.html");

await app.AplicarSchemasAsync(PjesContext.Modulo, typeof(PjesContext).Assembly);
app.Run();
