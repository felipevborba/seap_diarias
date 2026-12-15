using Microsoft.EntityFrameworkCore;
using PjesSeap.Api.Modelos;
using Seap.Compartilhado.Acesso;
using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Dados;
using Seap.Compartilhado.Modelos;

namespace PjesSeap.Api.Dados;

public static class ConsultasPjes
{
    /// <summary>
    /// Policial no PJES: servidor ativo ligado ao cadastro da Carteira OU com cadastro próprio do PJES (pjes.policial,
    /// criado pela Central ou pela migração do legado para quem não está na Carteira).
    /// </summary>
    public static IQueryable<Servidor> PoliciaisAtivos(this PjesContext db) =>
        db.Servidores.Where(s => s.Ativo && (s.PoliciaPenalId != null || db.Policiais.Any(p => p.ServidorId == s.Id)));
}

public class PjesContext : DbContext, IContextoSeap
{
    public const string Schema = "pjes";
    public const string Modulo = "PJES";

    public PjesContext(DbContextOptions<PjesContext> options) : base(options) { }

    // Compartilhadas
    public DbSet<Usuario> Usuarios => Set<Usuario>();
    public DbSet<Unidade> Unidades => Set<Unidade>();
    public DbSet<Tabuf> Ufs => Set<Tabuf>();
    public DbSet<Tabnaturalidade> Municipios => Set<Tabnaturalidade>();
    public DbSet<Servidor> Servidores => Set<Servidor>();
    public DbSet<UsuarioPerfil> UsuariosPerfis => Set<UsuarioPerfil>();
    public DbSet<RegistroAuditoria> Auditoria => Set<RegistroAuditoria>();

    // Módulo
    public DbSet<RegiaoAtuacao> Regioes => Set<RegiaoAtuacao>();
    public DbSet<Local> Locais => Set<Local>();
    public DbSet<PolicialPjes> Policiais => Set<PolicialPjes>();
    public DbSet<Bloqueio> Bloqueios => Set<Bloqueio>();
    public DbSet<Detento> Detentos => Set<Detento>();
    public DbSet<Custodia> Custodias => Set<Custodia>();
    public DbSet<CustodiaEvento> CustodiasEventos => Set<CustodiaEvento>();
    public DbSet<Disponibilidade> Disponibilidades => Set<Disponibilidade>();
    public DbSet<Escala> Escalas => Set<Escala>();
    public DbSet<Publicacao> Publicacoes => Set<Publicacao>();
    public DbSet<AcessoPolicial> AcessosPoliciais => Set<AcessoPolicial>();
    public DbSet<Cota> Cotas => Set<Cota>();
    public DbSet<TetoMensal> TetosMensais => Set<TetoMensal>();
    public DbSet<Aviso> Avisos => Set<Aviso>();
    public DbSet<Modalidade> Modalidades => Set<Modalidade>();
    public DbSet<ValorPjes> Valores => Set<ValorPjes>();
    public DbSet<Gerencia> Gerencias => Set<Gerencia>();
    public DbSet<UnidadeGerencia> UnidadesGerencias => Set<UnidadeGerencia>();
    public DbSet<Sobreaviso> Sobreavisos => Set<Sobreaviso>();
    public DbSet<PoliciaPenal> PoliciaisPenais => Set<PoliciaPenal>();

    protected override void OnModelCreating(ModelBuilder mb)
    {
        mb.MapearTabelasCompartilhadas();

        mb.Entity<RegiaoAtuacao>().ToTable("regiao", Schema);
        mb.Entity<Local>(e =>
        {
            e.ToTable("local", Schema);
            e.HasOne(x => x.Regiao).WithMany().HasForeignKey(x => x.RegiaoId);
            e.HasOne(x => x.Municipio).WithMany().HasForeignKey(x => x.MunicipioId);
            e.HasOne(x => x.Unidade).WithMany().HasForeignKey(x => x.UnidadeId);
        });

        mb.Entity<PolicialPjes>(e =>
        {
            e.ToTable("policial", Schema);
            e.HasKey(x => x.ServidorId);
            e.Property(x => x.ServidorId).ValueGeneratedNever();
            e.HasOne(x => x.Servidor).WithMany().HasForeignKey(x => x.ServidorId);
        });
        mb.Entity<Bloqueio>(e =>
        {
            e.ToTable("bloqueio", Schema);
            e.HasOne(x => x.Servidor).WithMany().HasForeignKey(x => x.ServidorId);
        });
        mb.Entity<Detento>(e =>
        {
            e.ToTable("detento", Schema);
            e.HasOne(x => x.Unidade).WithMany().HasForeignKey(x => x.UnidadeId);
        });
        mb.Entity<Custodia>(e =>
        {
            e.ToTable("custodia", Schema);
            e.HasOne(x => x.Detento).WithMany().HasForeignKey(x => x.DetentoId);
            e.HasOne(x => x.Local).WithMany().HasForeignKey(x => x.LocalId);
            e.HasMany(x => x.Eventos).WithOne().HasForeignKey(x => x.CustodiaId);
        });
        mb.Entity<CustodiaEvento>().ToTable("custodia_evento", Schema);

        mb.Entity<Disponibilidade>(e =>
        {
            e.ToTable("disponibilidade", Schema);
            e.HasOne(x => x.Servidor).WithMany().HasForeignKey(x => x.ServidorId);
        });
        mb.Entity<Escala>(e =>
        {
            e.ToTable("escala", Schema);
            e.HasOne(x => x.Custodia).WithMany().HasForeignKey(x => x.CustodiaId);
            e.HasOne(x => x.Local).WithMany().HasForeignKey(x => x.LocalId);
            e.HasOne(x => x.Unidade).WithMany().HasForeignKey(x => x.UnidadeId);
            e.HasOne(x => x.Servidor).WithMany().HasForeignKey(x => x.ServidorId);
        });
        mb.Entity<Publicacao>().ToTable("publicacao", Schema);
        mb.Entity<AcessoPolicial>(e =>
        {
            e.ToTable("acesso_policial", Schema);
            e.HasKey(x => x.ServidorId);
            e.Property(x => x.ServidorId).ValueGeneratedNever();
            e.HasOne(x => x.Servidor).WithMany().HasForeignKey(x => x.ServidorId);
            e.HasOne(x => x.Unidade).WithMany().HasForeignKey(x => x.UnidadeId);
        });
        mb.Entity<Cota>(e =>
        {
            e.ToTable("cota", Schema);
            e.HasOne(x => x.Unidade).WithMany().HasForeignKey(x => x.UnidadeId);
            e.HasOne(x => x.Local).WithMany().HasForeignKey(x => x.LocalId);
        });
        mb.Entity<TetoMensal>(e =>
        {
            e.ToTable("teto_mensal", Schema);
            e.HasKey(x => x.Mes);
        });

        mb.Entity<Modalidade>(e =>
        {
            e.ToTable("modalidade", Schema);
            e.HasKey(x => x.Codigo);
        });
        mb.Entity<ValorPjes>(e =>
        {
            e.ToTable("valor", Schema);
            e.Property(x => x.Valor).HasPrecision(10, 2);
        });

        mb.Entity<Gerencia>().ToTable("gerencia", Schema);
        mb.Entity<UnidadeGerencia>(e =>
        {
            e.ToTable("unidade_gerencia", Schema);
            e.HasKey(x => x.UnidadeId);
            e.Property(x => x.UnidadeId).ValueGeneratedNever();
        });

        mb.Entity<Aviso>().ToTable("aviso", Schema);
        mb.Entity<Sobreaviso>().ToTable("sobreaviso", Schema);

        mb.AplicarSnakeCase();
    }
}
