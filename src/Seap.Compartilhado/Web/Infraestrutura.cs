using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;
using Seap.Compartilhado.Acesso;
using Seap.Compartilhado.Dados;
using Seap.Compartilhado.Modelos;
using Seap.Compartilhado.Respostas;

namespace Seap.Compartilhado.Web;

/// <summary>Políticas de autorização por perfil do módulo (claim Role do JWT), iguais em todos os módulos.</summary>
public static class Politicas
{
    /// <summary>Somente ADMIN do módulo: usuários, cadastros de apoio, auditoria geral.</summary>
    public const string Gestao = "Gestao";
    /// <summary>ADMIN ou OPERADOR: lançamentos e manutenção do dia a dia.</summary>
    public const string Lancamento = "Lancamento";

    public static void Registrar(AuthorizationOptions o)
    {
        o.AddPolicy(Gestao, p => p.RequireAuthenticatedUser().RequireRole(Perfis.Administrador));
        o.AddPolicy(Lancamento, p => p.RequireAuthenticatedUser().RequireRole(Perfis.Administrador, Perfis.Operador));
    }
}

/// <summary>
/// Mensagens para violações de constraint do banco, registradas por cada módulo
/// (ex.: sobreposição de períodos de diária). As demais caem nas mensagens genéricas.
/// </summary>
public class MensagensConstraint : Dictionary<string, string> { }

/// <summary>
/// Converte exceções em respostas ApiResponse padronizadas, para que os serviços possam simplesmente
/// lançar RegraNegocioException/NaoEncontradoException em vez de montar respostas de erro.
/// </summary>
public class TratamentoErrosFilter : IExceptionFilter
{
    private readonly ILogger<TratamentoErrosFilter> _logger;
    private readonly MensagensConstraint _constraints;

    public TratamentoErrosFilter(ILogger<TratamentoErrosFilter> logger, MensagensConstraint? constraints = null)
    {
        _logger = logger;
        _constraints = constraints ?? new MensagensConstraint();
    }

    public void OnException(ExceptionContext context)
    {
        var (status, mensagem) = context.Exception switch
        {
            RegraNegocioException e => (400, e.Message),
            NaoEncontradoException e => (404, e.Message),
            AcessoNegadoException e => (401, e.Message),
            Microsoft.EntityFrameworkCore.DbUpdateException { InnerException: PostgresException pg } => Traduzir(pg),
            PostgresException pg => Traduzir(pg),
            _ => (500, "Erro inesperado ao processar a solicitação.")
        };

        if (status == 500)
            _logger.LogError(context.Exception, "Erro não tratado em {Path}", context.HttpContext.Request.Path);

        context.Result = new ObjectResult(ApiResponse<object>.ErrorResponse(mensagem)) { StatusCode = status };
        context.ExceptionHandled = true;
    }

    private (int, string) Traduzir(PostgresException pg)
    {
        // Rede de segurança: o serviço valida antes, mas a constraint do banco é quem garante.
        if (pg.ConstraintName != null && _constraints.TryGetValue(pg.ConstraintName, out var mensagem)) return (409, mensagem);
        return pg.SqlState switch
        {
            PostgresErrorCodes.UniqueViolation => (409, "Já existe um registro com esses dados."),
            PostgresErrorCodes.ForeignKeyViolation => (409, "O registro está em uso por outros cadastros e não pode ser removido."),
            _ => (500, "Erro inesperado ao gravar no banco de dados.")
        };
    }
}

public static class ControllerExtensions
{
    public static OkObjectResult Sucesso<T>(this ControllerBase c, T data, string mensagem = "Operação realizada com sucesso.")
        => c.Ok(ApiResponse<T>.SuccessResponse(data, mensagem));

    /// <summary>Id do usuário logado (claim NameIdentifier), ou nulo sem sessão.</summary>
    public static int? UsuarioLogadoId(this ControllerBase c)
        => int.TryParse(c.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : null;
}

public static class InicializacaoBanco
{
    /// <summary>Aplica os scripts do schema comum e os do módulo no start (idempotente, com lock entre aplicações).</summary>
    public static async Task AplicarSchemasAsync(this WebApplication app, string modulo, Assembly scriptsDoModulo)
    {
        var cs = app.Configuration.GetConnectionString("DefaultConnection")!;
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Schema");
        var versionador = new VersionadorSchema(cs, logger);
        await versionador.AplicarAsync("COMUM", typeof(VersionadorSchema).Assembly);
        await versionador.AplicarAsync(modulo, scriptsDoModulo);
    }
}

public static class RegistroAcesso
{
    /// <summary>
    /// Login, usuários e perfis, localidades e auditoria do módulo, com os mesmos usuários da Carteira (public.usuario).
    /// O contexto do módulo precisa implementar <see cref="IContextoSeap"/>.
    /// </summary>
    public static IServiceCollection AddAcessoSeap<TContexto>(this IServiceCollection services, ModuloSeap modulo)
        where TContexto : class, IContextoSeap
    {
        services.AddSingleton(modulo);
        services.AddScoped<IContextoSeap>(sp => sp.GetRequiredService<TContexto>());
        services.AddScoped<AuthService>();
        services.AddScoped<UsuariosService>();
        services.AddScoped<LocalidadesService>();
        services.AddScoped<AuditoriaService>();
        return services;
    }
}
