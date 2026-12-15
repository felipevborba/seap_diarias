using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Modelos;
using Seap.Compartilhado.Respostas;
using Seap.Compartilhado.Seguranca;

namespace Seap.Compartilhado.Acesso;

/// <summary>O que login, usuários, localidades e auditoria precisam do contexto de qualquer módulo.</summary>
public interface IContextoSeap
{
    DbSet<Usuario> Usuarios { get; }
    DbSet<UsuarioPerfil> UsuariosPerfis { get; }
    DbSet<RegistroAuditoria> Auditoria { get; }
    DbSet<Servidor> Servidores { get; }
    DbSet<Unidade> Unidades { get; }
    DbSet<Tabuf> Ufs { get; }
    DbSet<Tabnaturalidade> Municipios { get; }
    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}

/// <summary>Identificação do módulo (comum.usuario_perfil.modulo) e os perfis que ele aceita.</summary>
/// <param name="Codigo">Ex.: DIARIAS, PJES.</param>
/// <param name="Nome">Nome curto usado nas mensagens (ex.: Diárias, PJES).</param>
public sealed record ModuloSeap(string Codigo, string Nome, IReadOnlyList<string> Perfis);

public record LoginRequest(string Cpf, string Senha);
public record SessaoDto(string Token, DateTime Expira, int UsuarioId, string Nome, string? Matricula, string Perfil);

/// <summary>
/// Login com os mesmos usuários (public.usuario) e a mesma cifra de senha do CarteiraPenal.
/// O acesso ao módulo exige perfil em comum.usuario_perfil; o administrador geral (principal = 'S')
/// entra como ADMIN mesmo sem perfil, para que o primeiro acesso seja possível.
/// </summary>
public class AuthService
{
    private readonly IContextoSeap _db;
    private readonly ModuloSeap _modulo;
    private readonly TokenService _tokens;

    public AuthService(IContextoSeap db, TokenService tokens, ModuloSeap modulo)
    {
        _db = db;
        _modulo = modulo;
        _tokens = tokens;
    }

    public async Task<SessaoDto> EntrarAsync(LoginRequest req)
    {
        var cpf = CifraDelphi.SomenteDigitos(req.Cpf);
        if (cpf.Length != 11 || string.IsNullOrWhiteSpace(req.Senha))
            throw new RegraNegocioException("Informe CPF e senha.");

        var senha = CifraDelphi.Criptografar(req.Senha);
        var usuario = await _db.Usuarios.AsNoTracking()
            .FirstOrDefaultAsync(u => u.Documento == cpf && u.Senha == senha)
            ?? throw new AcessoNegadoException("CPF ou senha inválidos.");

        var perfil = await PerfilAsync(usuario)
            ?? throw new AcessoNegadoException($"Seu usuário não tem acesso ao sistema {_modulo.Nome}. Procure o administrador.");

        var (token, expira) = _tokens.Gerar(usuario, _modulo.Codigo, perfil);
        return new SessaoDto(token, expira, usuario.Id, usuario.Nome, usuario.Matricula, perfil);
    }

    public async Task<string?> PerfilAsync(Usuario usuario)
    {
        var perfil = await _db.UsuariosPerfis.AsNoTracking()
            .Where(p => p.UsuarioId == usuario.Id && p.Modulo == _modulo.Codigo)
            .Select(p => p.Perfil).FirstOrDefaultAsync();
        if (perfil == Perfis.SemAcesso) return null;
        return perfil ?? (usuario.EhAdministradorGeral ? Perfis.Administrador : null);
    }
}

public class AcessoNegadoException : Exception
{
    public AcessoNegadoException(string mensagem) : base(mensagem) { }
}

public record UsuarioDto(int Id, string Nome, string? Matricula, string? Cpf, bool AdministradorGeral, string? Perfil, bool CriadoPeloModulo);
public record DefinirPerfilRequest(string? Perfil);
public record CriarUsuarioRequest(string Nome, string Cpf, string? Matricula, string Senha, string Perfil);
public record EditarUsuarioRequest(string Nome, string Cpf, string? Matricula, string? NovaSenha, string? Perfil);
public record AlterarSenhaRequest(string SenhaAtual, string NovaSenha);
public record ExclusaoUsuarioDto(bool RemovidoDoBanco, string Mensagem);

/// <summary>
/// Gestão de usuários do módulo. Os usuários são os mesmos do CarteiraPenal (public.usuario): editar nome, CPF,
/// matrícula ou senha vale para os dois sistemas. Atenção: enquanto o CarteiraPenal não verificar perfil por módulo,
/// um usuário criado aqui também consegue entrar na Carteira (Usuarios:PermitirCriacao controla a criação).
/// Exclusão: usuário criado pelo módulo é removido do banco; usuário da Carteira só perde o acesso ao módulo.
/// </summary>
public class UsuariosService
{
    private readonly IContextoSeap _db;
    private readonly ModuloSeap _modulo;
    private readonly IConfiguration _config;
    private readonly IUsuarioAtual _usuarioAtual;

    public UsuariosService(IContextoSeap db, IConfiguration config, IUsuarioAtual usuarioAtual, ModuloSeap modulo)
    {
        _db = db;
        _modulo = modulo;
        _config = config;
        _usuarioAtual = usuarioAtual;
    }

    public bool CriacaoPermitida => _config.GetValue<bool>("Usuarios:PermitirCriacao");

    public async Task<PagedResult<UsuarioDto>> ListarAsync(string? busca, bool somenteComAcesso, int page, int pageSize)
    {
        (page, pageSize) = PagedResult<UsuarioDto>.Normalizar(page, pageSize);
        var q = from u in _db.Usuarios.AsNoTracking()
                join p in _db.UsuariosPerfis.Where(p => p.Modulo == _modulo.Codigo) on u.Id equals p.UsuarioId into pj
                from p in pj.DefaultIfEmpty()
                select new { u, Perfil = p != null ? p.Perfil : null };

        if (!string.IsNullOrWhiteSpace(busca))
        {
            var termo = $"%{busca.Trim()}%";
            var digitos = CifraDelphi.SomenteDigitos(busca);
            q = q.Where(x => EF.Functions.ILike(x.u.Nome, termo) || EF.Functions.ILike(x.u.Matricula ?? "", termo)
                             || (digitos.Length > 0 && (x.u.Documento ?? "").Contains(digitos)));
        }
        if (somenteComAcesso)
            q = q.Where(x => x.Perfil != Perfis.SemAcesso && (x.Perfil != null || x.u.Principal == 'S'));

        var total = await q.CountAsync();
        var itens = await q.OrderBy(x => x.u.Nome).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new UsuarioDto(x.u.Id, x.u.Nome, x.u.Matricula, x.u.Documento, x.u.Principal == 'S',
                x.Perfil == Perfis.SemAcesso ? null : x.Perfil ?? (x.u.Principal == 'S' ? Perfis.Administrador : null),
                _db.Auditoria.Any(a => a.Modulo == _modulo.Codigo && a.Entidade == "usuario" && a.Acao == "INCLUSAO"
                                       && a.EntidadeId == x.u.Id.ToString())))
            .ToListAsync();
        return new PagedResult<UsuarioDto>(itens, page, pageSize, total);
    }

    public async Task DefinirPerfilAsync(int usuarioId, string? perfil, int? usuarioLogadoId)
    {
        if (usuarioId == usuarioLogadoId)
            throw new RegraNegocioException("Você não pode alterar o seu próprio perfil.");
        if (perfil != null && !_modulo.Perfis.Contains(perfil))
            throw new RegraNegocioException("Perfil inválido.");
        if (!await _db.Usuarios.AnyAsync(u => u.Id == usuarioId))
            throw new NaoEncontradoException("Usuário não encontrado.");

        var atual = await _db.UsuariosPerfis
            .FirstOrDefaultAsync(p => p.UsuarioId == usuarioId && p.Modulo == _modulo.Codigo);
        var adminGeral = await _db.Usuarios.Where(u => u.Id == usuarioId).Select(u => u.Principal == 'S').FirstAsync();
        if (perfil != Perfis.Administrador) await GarantirOutroAdministradorAsync(usuarioId);
        // Administrador geral da Carteira sem perfil entraria como ADMIN: "sem acesso" fica registrado explicitamente.
        if (perfil == null && adminGeral) perfil = Perfis.SemAcesso;
        if (perfil == null)
        {
            if (atual != null) _db.UsuariosPerfis.Remove(atual);
        }
        else if (atual == null)
            _db.UsuariosPerfis.Add(new UsuarioPerfil { UsuarioId = usuarioId, Modulo = _modulo.Codigo, Perfil = perfil });
        else
            atual.Perfil = perfil;

        await _db.SaveChangesAsync();
    }

    /// <summary>Impede que a retirada de acesso deixe o módulo sem nenhum administrador.</summary>
    private async Task GarantirOutroAdministradorAsync(int usuarioId)
    {
        var admins = await (from u in _db.Usuarios
                            join p in _db.UsuariosPerfis.Where(p => p.Modulo == _modulo.Codigo) on u.Id equals p.UsuarioId into pj
                            from p in pj.DefaultIfEmpty()
                            where p != null ? p.Perfil == Perfis.Administrador : u.Principal == 'S'
                            select u.Id).ToListAsync();
        if (admins.Count == 1 && admins[0] == usuarioId)
            throw new RegraNegocioException($"Este é o único administrador do módulo {_modulo.Nome}: conceda o perfil de administrador a outro usuário antes.");
    }

    public async Task<int> CriarAsync(CriarUsuarioRequest req)
    {
        if (!CriacaoPermitida)
            throw new RegraNegocioException("A criação de usuários está desabilitada neste módulo. Cadastre o usuário no sistema da Carteira e conceda o acesso aqui.");
        var cpf = CifraDelphi.SomenteDigitos(req.Cpf);
        if (!Cpf.Valido(cpf)) throw new RegraNegocioException("CPF inválido.");
        if (string.IsNullOrWhiteSpace(req.Nome)) throw new RegraNegocioException("Informe o nome.");
        if (string.IsNullOrWhiteSpace(req.Senha) || req.Senha.Length < 6)
            throw new RegraNegocioException("A senha deve ter ao menos 6 caracteres.");
        if (!_modulo.Perfis.Contains(req.Perfil)) throw new RegraNegocioException("Perfil inválido.");
        if (await _db.Usuarios.AnyAsync(u => u.Documento == cpf))
            throw new RegraNegocioException("Já existe usuário com este CPF. Use a opção de conceder acesso.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var usuario = new Usuario
        {
            Nome = req.Nome.Trim(), Documento = cpf, Matricula = req.Matricula?.Trim(),
            Senha = CifraDelphi.Criptografar(req.Senha), Principal = 'N'
        };
        _db.Usuarios.Add(usuario);
        await _db.SaveChangesAsync();
        _db.UsuariosPerfis.Add(new UsuarioPerfil { UsuarioId = usuario.Id, Modulo = _modulo.Codigo, Perfil = req.Perfil });
        // Marca a origem: usuários criados pelo módulo podem ser excluídos daqui (os da Carteira, não).
        _db.Auditoria.Add(new RegistroAuditoria
        {
            Modulo = _modulo.Codigo, Entidade = "usuario", EntidadeId = usuario.Id.ToString(), RaizEntidade = "usuario",
            RaizId = usuario.Id.ToString(), Acao = "INCLUSAO", UsuarioId = _usuarioAtual.Id, UsuarioNome = _usuarioAtual.Nome,
            DataHora = DateTime.UtcNow,
            Alteracoes = System.Text.Json.JsonSerializer.Serialize(new { Nome = new { de = (string?)null, para = usuario.Nome }, Perfil = new { de = (string?)null, para = req.Perfil } })
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return usuario.Id;
    }

    public async Task EditarAsync(int id, EditarUsuarioRequest req, int? usuarioLogadoId)
    {
        var usuario = await _db.Usuarios.FindAsync(id) ?? throw new NaoEncontradoException("Usuário não encontrado.");
        var cpf = CifraDelphi.SomenteDigitos(req.Cpf);
        if (!Cpf.Valido(cpf)) throw new RegraNegocioException("CPF inválido.");
        if (string.IsNullOrWhiteSpace(req.Nome)) throw new RegraNegocioException("Informe o nome.");
        if (await _db.Usuarios.AnyAsync(u => u.Documento == cpf && u.Id != id))
            throw new RegraNegocioException("Já existe outro usuário com este CPF.");
        if (!string.IsNullOrEmpty(req.NovaSenha) && req.NovaSenha.Length < 6)
            throw new RegraNegocioException("A senha deve ter ao menos 6 caracteres.");

        await using var tx = await _db.Database.BeginTransactionAsync();
        var alteracoes = new Dictionary<string, object?>();
        void Mudou(string campo, object? de, object? para) { if (!Equals(de, para)) alteracoes[campo] = new { de, para }; }
        Mudou("Nome", usuario.Nome, req.Nome.Trim());
        Mudou("Cpf", usuario.Documento, cpf);
        Mudou("Matricula", usuario.Matricula, string.IsNullOrWhiteSpace(req.Matricula) ? null : req.Matricula.Trim());
        usuario.Nome = req.Nome.Trim();
        usuario.Documento = cpf;
        usuario.Matricula = string.IsNullOrWhiteSpace(req.Matricula) ? null : req.Matricula.Trim();
        if (!string.IsNullOrEmpty(req.NovaSenha))
        {
            usuario.Senha = CifraDelphi.Criptografar(req.NovaSenha);
            alteracoes["Senha"] = new { de = "***", para = "*** (redefinida)" };
        }
        await _db.SaveChangesAsync();
        // public.usuario não é auditado automaticamente (tabela da Carteira): registra a alteração aqui.
        if (alteracoes.Count > 0)
            _db.Auditoria.Add(new RegistroAuditoria
            {
                Modulo = _modulo.Codigo, Entidade = "usuario", EntidadeId = id.ToString(), RaizEntidade = "usuario", RaizId = id.ToString(),
                Acao = "ALTERACAO", UsuarioId = _usuarioAtual.Id, UsuarioNome = _usuarioAtual.Nome, DataHora = DateTime.UtcNow,
                Alteracoes = System.Text.Json.JsonSerializer.Serialize(alteracoes)
            });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        if (req.Perfil != null || id != usuarioLogadoId)
            await DefinirPerfilAsync(id, string.IsNullOrEmpty(req.Perfil) ? null : req.Perfil, usuarioLogadoId);
    }

    /// <summary>O próprio usuário troca a senha, confirmando a atual. A senha é a mesma da Carteira.</summary>
    public async Task AlterarPropriaSenhaAsync(int usuarioId, AlterarSenhaRequest req)
    {
        var usuario = await _db.Usuarios.FindAsync(usuarioId) ?? throw new NaoEncontradoException("Usuário não encontrado.");
        // Erro de regra, não 401: o front trata 401 como sessão expirada e derrubaria o login.
        if (string.IsNullOrWhiteSpace(req.SenhaAtual) || CifraDelphi.Criptografar(req.SenhaAtual) != usuario.Senha)
            throw new RegraNegocioException("A senha atual não confere.");
        // A cifra ignora espaços nas pontas: é o tamanho sem eles que conta.
        if (string.IsNullOrWhiteSpace(req.NovaSenha) || req.NovaSenha.Trim().Length < 6)
            throw new RegraNegocioException("A senha deve ter ao menos 6 caracteres.");
        var nova = CifraDelphi.Criptografar(req.NovaSenha);
        if (nova == usuario.Senha) throw new RegraNegocioException("A nova senha deve ser diferente da atual.");

        usuario.Senha = nova;
        _db.Auditoria.Add(new RegistroAuditoria
        {
            Modulo = _modulo.Codigo, Entidade = "usuario", EntidadeId = usuarioId.ToString(), RaizEntidade = "usuario", RaizId = usuarioId.ToString(),
            Acao = "ALTERACAO", UsuarioId = _usuarioAtual.Id, UsuarioNome = _usuarioAtual.Nome, DataHora = DateTime.UtcNow,
            Alteracoes = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?> { ["Senha"] = new { de = "***", para = "*** (alterada pelo próprio usuário)" } })
        });
        await _db.SaveChangesAsync();
    }

    public async Task<ExclusaoUsuarioDto> ExcluirAsync(int id, int? usuarioLogadoId)
    {
        if (id == usuarioLogadoId) throw new RegraNegocioException("Você não pode excluir o seu próprio usuário.");
        var usuario = await _db.Usuarios.FindAsync(id) ?? throw new NaoEncontradoException("Usuário não encontrado.");
        await GarantirOutroAdministradorAsync(id);

        var idTexto = id.ToString();
        var criadoPeloModulo = await _db.Auditoria.AnyAsync(a => a.Modulo == _modulo.Codigo && a.Entidade == "usuario"
                                                                   && a.EntidadeId == idTexto && a.Acao == "INCLUSAO");
        await using var tx = await _db.Database.BeginTransactionAsync();
        var perfil = await _db.UsuariosPerfis.FirstOrDefaultAsync(p => p.UsuarioId == id && p.Modulo == _modulo.Codigo);
        if (criadoPeloModulo)
        {
            if (perfil != null) _db.UsuariosPerfis.Remove(perfil);
            _db.Usuarios.Remove(usuario);
        }
        else if (usuario.EhAdministradorGeral)
        {
            // Administrador geral da Carteira: continua lá; aqui o acesso é bloqueado explicitamente.
            if (perfil == null) _db.UsuariosPerfis.Add(new UsuarioPerfil { UsuarioId = id, Modulo = _modulo.Codigo, Perfil = Perfis.SemAcesso });
            else perfil.Perfil = Perfis.SemAcesso;
        }
        else if (perfil != null) _db.UsuariosPerfis.Remove(perfil);
        await _db.SaveChangesAsync();
        _db.Auditoria.Add(new RegistroAuditoria
        {
            Modulo = _modulo.Codigo, Entidade = "usuario", EntidadeId = idTexto, RaizEntidade = "usuario", RaizId = idTexto,
            Acao = "EXCLUSAO", UsuarioId = _usuarioAtual.Id, UsuarioNome = _usuarioAtual.Nome, DataHora = DateTime.UtcNow,
            Alteracoes = System.Text.Json.JsonSerializer.Serialize(new { Nome = new { de = usuario.Nome, para = (string?)null },
                Escopo = new { de = (string?)null, para = criadoPeloModulo ? "removido do banco" : $"acesso ao módulo {_modulo.Nome} revogado (mantido na Carteira)" } })
        });
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        return criadoPeloModulo
            ? new ExclusaoUsuarioDto(true, "Usuário excluído.")
            : new ExclusaoUsuarioDto(false, $"Acesso ao módulo {_modulo.Nome} removido. O usuário continua existindo no sistema da Carteira.");
    }
}

public record OpcaoDto(int Id, string Nome);
public record MunicipioDto(int Id, string Nome, string Uf);

public class LocalidadesService
{
    private readonly IContextoSeap _db;

    public LocalidadesService(IContextoSeap db) => _db = db;

    public Task<List<OpcaoDto>> UfsAsync() => _db.Ufs.AsNoTracking().OrderBy(u => u.Sigla)
        .Select(u => new OpcaoDto(u.Id, u.Sigla)).ToListAsync();

    public Task<List<OpcaoDto>> UnidadesAsync() => _db.Unidades.AsNoTracking().OrderBy(u => u.Nome)
        .Select(u => new OpcaoDto(u.Id, u.Sigla != null && u.Sigla != "" ? u.Nome + " (" + u.Sigla + ")" : u.Nome)).ToListAsync();

    public async Task<List<MunicipioDto>> MunicipiosAsync(string? busca, int? ufId, int limite = 30)
    {
        var q = _db.Municipios.AsNoTracking().AsQueryable();
        if (ufId.HasValue) q = q.Where(m => m.UfId == ufId);
        if (!string.IsNullOrWhiteSpace(busca))
            q = q.Where(m => EF.Functions.ILike(EF.Functions.Unaccent(m.Nome), EF.Functions.Unaccent($"%{busca.Trim()}%")));
        return await q.OrderBy(m => m.Uf.Sigla != "PE").ThenBy(m => m.Nome).Take(Math.Clamp(limite, 1, 100))
            .Select(m => new MunicipioDto(m.Id, m.Nome, m.Uf.Sigla)).ToListAsync();
    }
}

public record AuditoriaFiltro(string? Entidade, string? Usuario, DateOnly? DataInicio, DateOnly? DataFim, int Page = 1, int PageSize = 50);
public record AuditoriaDto(long Id, string Entidade, string EntidadeId, string RaizEntidade, string RaizId, string Acao,
    string? UsuarioNome, DateTime DataHora, System.Text.Json.JsonElement Alteracoes, string? ServidorMatricula, string? ServidorCpf);

/// <summary>Auditoria geral do módulo: quem alterou o quê e quando.</summary>
public class AuditoriaService
{
    private readonly IContextoSeap _db;
    private readonly ModuloSeap _modulo;

    public AuditoriaService(IContextoSeap db, ModuloSeap modulo)
    {
        _db = db;
        _modulo = modulo;
    }

    public async Task<PagedResult<AuditoriaDto>> ConsultarAsync(AuditoriaFiltro f)
    {
        var (page, pageSize) = PagedResult<AuditoriaDto>.Normalizar(f.Page, f.PageSize);
        var q = _db.Auditoria.AsNoTracking().Where(a => a.Modulo == _modulo.Codigo);
        if (!string.IsNullOrWhiteSpace(f.Entidade)) q = q.Where(a => a.Entidade == f.Entidade || a.RaizEntidade == f.Entidade);
        if (!string.IsNullOrWhiteSpace(f.Usuario)) q = q.Where(a => EF.Functions.ILike(a.UsuarioNome ?? "", $"%{f.Usuario.Trim()}%"));
        if (f.DataInicio.HasValue)
        {
            var ini = f.DataInicio.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
            q = q.Where(a => a.DataHora >= ini);
        }
        if (f.DataFim.HasValue)
        {
            var fim = f.DataFim.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Local).ToUniversalTime();
            q = q.Where(a => a.DataHora < fim);
        }

        var total = await q.CountAsync();
        var itens = await q.OrderByDescending(a => a.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync();
        // Registros de servidor mostram matrícula ou CPF (o número interno não diz quem é).
        var idsServidor = itens.Where(a => a.Entidade == "servidor").Select(a => int.TryParse(a.EntidadeId, out var n) ? n : 0).Distinct().ToList();
        var servidores = await _db.Servidores.AsNoTracking().Where(s => idsServidor.Contains(s.Id))
            .Select(s => new { s.Id, s.Matricula, s.Cpf }).ToDictionaryAsync(s => s.Id.ToString());
        return new PagedResult<AuditoriaDto>(itens.Select(a =>
        {
            var servidor = a.Entidade == "servidor" ? servidores.GetValueOrDefault(a.EntidadeId) : null;
            return new AuditoriaDto(a.Id, a.Entidade, a.EntidadeId, a.RaizEntidade, a.RaizId, a.Acao, a.UsuarioNome, a.DataHora,
                System.Text.Json.JsonDocument.Parse(a.Alteracoes).RootElement.Clone(), servidor?.Matricula, servidor?.Cpf);
        }).ToList(), page, pageSize, total);
    }
}
