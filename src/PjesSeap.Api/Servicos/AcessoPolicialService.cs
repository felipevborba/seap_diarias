using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PjesSeap.Api.Dados;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Acesso;
using Seap.Compartilhado.Respostas;
using Seap.Compartilhado.Seguranca;

namespace PjesSeap.Api.Servicos;

public record LoginPolicialRequest(string Cpf, string Senha);
public record PrimeiroAcessoRequest(string Cpf, string Matricula, DateOnly DataNascimento, string NovaSenha);
public record SenhaPolicialRequest(string SenhaAtual, string NovaSenha);
public record AcessoPolicialDto(string Situacao, string Perfil, int? UnidadeId, string? Unidade, DateTime? SenhaDefinidaEm, DateTime? UltimoAcessoEm);
public record AcessoPolicialRequest(string Perfil, int? UnidadeId, bool Ativo);

public static class ClaimsPjes
{
    public const string ServidorId = "ServidorId";
    public static int? ServidorLogado(this ClaimsPrincipal u) => int.TryParse(u.FindFirstValue(ServidorId), out var id) ? id : null;
}

/// <summary>
/// Acesso dos policiais ao portal: credencial própria do PJES (hash PBKDF2 do ASP.NET Identity), separada de
/// public.usuario, porque um usuário lá ganharia acesso à Carteira. O primeiro acesso é feito pelo próprio policial,
/// conferindo CPF, matrícula e data de nascimento do cadastro da Carteira; a Central pode redefinir o acesso.
/// </summary>
public class AcessoPolicialService
{
    private const int FalhasAteBloquear = 5;
    private static readonly TimeSpan TempoBloqueio = TimeSpan.FromMinutes(15);
    private readonly PjesContext _db;
    private readonly TokenService _tokens;
    private readonly PasswordHasher<AcessoPolicial> _hasher = new();

    public AcessoPolicialService(PjesContext db, TokenService tokens)
    {
        _db = db;
        _tokens = tokens;
    }

    private static void ValidarSenha(string? senha)
    {
        if (string.IsNullOrWhiteSpace(senha) || senha.Length < 8 || !senha.Any(char.IsLetter) || !senha.Any(char.IsDigit))
            throw new RegraNegocioException("A senha deve ter ao menos 8 caracteres, com letras e números.");
    }

    private async Task<SessaoDto> SessaoAsync(Seap.Compartilhado.Modelos.Servidor s, AcessoPolicial a)
    {
        a.Falhas = 0;
        a.BloqueadoAte = null;
        a.UltimoAcessoEm = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        var (token, expira) = _tokens.Gerar($"pol:{s.Id}", s.Nome, s.Matricula, s.Cpf, PjesContext.Modulo, a.Perfil,
            new[] { new Claim(ClaimsPjes.ServidorId, s.Id.ToString()) });
        return new SessaoDto(token, expira, 0, s.Nome, s.Matricula, a.Perfil);
    }

    private Task<Seap.Compartilhado.Modelos.Servidor?> PolicialPorCpfAsync(string cpf) =>
        _db.PoliciaisAtivos().Include(s => s.PoliciaPenal).FirstOrDefaultAsync(s => s.Cpf == cpf);

    public async Task<SessaoDto> EntrarAsync(LoginPolicialRequest req)
    {
        var cpf = CifraDelphi.SomenteDigitos(req.Cpf);
        if (cpf.Length != 11 || string.IsNullOrEmpty(req.Senha)) throw new RegraNegocioException("Informe CPF e senha.");
        var s = await PolicialPorCpfAsync(cpf);
        var a = s == null ? null : await _db.AcessosPoliciais.FindAsync(s.Id);
        if (s == null || a?.SenhaHash == null) throw new AcessoNegadoException("CPF ou senha inválidos. Se é o seu primeiro acesso, use \"Primeiro acesso do policial\".");
        if (!a.Ativo) throw new AcessoNegadoException("Seu acesso ao PJES está suspenso. Procure a Central de Custódia.");
        if (a.BloqueadoAte > DateTime.UtcNow) throw new AcessoNegadoException("Muitas tentativas com senha errada. Tente de novo em 15 minutos.");

        if (_hasher.VerifyHashedPassword(a, a.SenhaHash, req.Senha) == PasswordVerificationResult.Failed)
        {
            a.Falhas++;
            if (a.Falhas >= FalhasAteBloquear) { a.BloqueadoAte = DateTime.UtcNow.Add(TempoBloqueio); a.Falhas = 0; }
            await _db.SaveChangesAsync();
            throw new AcessoNegadoException("CPF ou senha inválidos.");
        }
        return await SessaoAsync(s, a);
    }

    /// <summary>Cria a senha conferindo os dados do cadastro (só quando ainda não há senha).</summary>
    public async Task<SessaoDto> PrimeiroAcessoAsync(PrimeiroAcessoRequest req)
    {
        var cpf = CifraDelphi.SomenteDigitos(req.Cpf);
        var falha = new RegraNegocioException("Os dados não conferem com o cadastro de policiais. Confira CPF, matrícula e data de nascimento ou procure a Central.");
        var s = cpf.Length == 11 ? await PolicialPorCpfAsync(cpf) : null;
        if (s == null) throw falha;
        var mat = CifraDelphi.SomenteDigitos(req.Matricula);
        var nova = CifraDelphi.SomenteDigitos(s.Matricula);
        var antiga = CifraDelphi.SomenteDigitos(s.MatriculaAntiga);
        // Aceita a matrícula com ou sem o dígito do vínculo (1234567 ou 1234567/01) e a antiga.
        var matriculaOk = mat.Length >= 5 && (mat == nova || mat == antiga || (nova.Length > mat.Length && nova.StartsWith(mat)));
        var nascimento = s.PoliciaPenal?.DataNascimento
                         ?? await _db.Policiais.Where(p => p.ServidorId == s.Id).Select(p => p.DataNascimento).FirstOrDefaultAsync();
        if (!matriculaOk || nascimento == null || nascimento != req.DataNascimento) throw falha;

        var a = await _db.AcessosPoliciais.FindAsync(s.Id);
        if (a?.SenhaHash != null) throw new RegraNegocioException("Você já tem senha. Se esqueceu, peça à Central de Custódia para redefinir o acesso.");
        if (a is { Ativo: false }) throw new RegraNegocioException("Seu acesso ao PJES está suspenso. Procure a Central de Custódia.");
        ValidarSenha(req.NovaSenha);
        a ??= _db.AcessosPoliciais.Add(new AcessoPolicial { ServidorId = s.Id, UnidadeId = s.UnidadeId }).Entity;
        a.SenhaHash = _hasher.HashPassword(a, req.NovaSenha);
        a.SenhaDefinidaEm = DateTime.UtcNow;
        return await SessaoAsync(s, a);
    }

    public async Task AlterarSenhaAsync(int servidorId, SenhaPolicialRequest req)
    {
        var a = await _db.AcessosPoliciais.FindAsync(servidorId) ?? throw new NaoEncontradoException("Acesso não encontrado.");
        if (a.SenhaHash == null || _hasher.VerifyHashedPassword(a, a.SenhaHash, req.SenhaAtual ?? "") == PasswordVerificationResult.Failed)
            throw new RegraNegocioException("A senha atual não confere.");
        ValidarSenha(req.NovaSenha);
        if (_hasher.VerifyHashedPassword(a, a.SenhaHash, req.NovaSenha) != PasswordVerificationResult.Failed)
            throw new RegraNegocioException("A nova senha deve ser diferente da atual.");
        a.SenhaHash = _hasher.HashPassword(a, req.NovaSenha);
        a.SenhaDefinidaEm = DateTime.UtcNow;
        await _db.SaveChangesAsync();
    }

    // ------------------------------------------------------------------ gestão pela Central

    public async Task<AcessoPolicialDto> ObterAsync(int servidorId)
    {
        var a = await _db.AcessosPoliciais.AsNoTracking().Include(x => x.Unidade).FirstOrDefaultAsync(x => x.ServidorId == servidorId);
        if (a == null) return new AcessoPolicialDto("PENDENTE", PerfisPortal.Policial, null, null, null, null);
        return new AcessoPolicialDto(!a.Ativo ? "SUSPENSO" : a.SenhaHash == null ? "PENDENTE" : "ATIVO", a.Perfil, a.UnidadeId,
            a.Unidade != null ? a.Unidade.Sigla ?? a.Unidade.Nome : null, a.SenhaDefinidaEm, a.UltimoAcessoEm);
    }

    public async Task SalvarAsync(int servidorId, AcessoPolicialRequest req)
    {
        var s = await _db.PoliciaisAtivos().FirstOrDefaultAsync(x => x.Id == servidorId)
                ?? throw new NaoEncontradoException("Policial não encontrado.");
        if (!PerfisPortal.Todos.Contains(req.Perfil)) throw new RegraNegocioException("Perfil inválido.");
        var unidade = req.Perfil == PerfisPortal.Supervisor ? req.UnidadeId ?? s.UnidadeId : null;
        if (req.Perfil == PerfisPortal.Supervisor && unidade == null) throw new RegraNegocioException("Informe a unidade do supervisor.");
        var a = await _db.AcessosPoliciais.FindAsync(servidorId) ?? _db.AcessosPoliciais.Add(new AcessoPolicial { ServidorId = servidorId }).Entity;
        a.Perfil = req.Perfil;
        a.UnidadeId = unidade;
        a.Ativo = req.Ativo;
        await _db.SaveChangesAsync();
    }

    /// <summary>Apaga a senha: o policial refaz o primeiro acesso (esqueceu a senha).</summary>
    public async Task RedefinirAsync(int servidorId)
    {
        var a = await _db.AcessosPoliciais.FindAsync(servidorId) ?? throw new RegraNegocioException("Este policial ainda não criou o acesso.");
        a.SenhaHash = null;
        a.SenhaDefinidaEm = null;
        a.Falhas = 0;
        a.BloqueadoAte = null;
        await _db.SaveChangesAsync();
    }

    /// <summary>Unidade cujos reforços o supervisor lança (nulo para quem não é supervisor ativo).</summary>
    public Task<int?> UnidadeSupervisorAsync(int servidorId) => _db.AcessosPoliciais
        .Where(a => a.ServidorId == servidorId && a.Ativo && a.Perfil == PerfisPortal.Supervisor).Select(a => a.UnidadeId).FirstOrDefaultAsync();
}
