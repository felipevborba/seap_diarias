using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Modelos;

namespace PjesSeap.Api.Modelos;

public static class Turnos
{
    public const string Dia = "DIA";
    public const string Noite = "NOITE";
    public static readonly string[] Todos = { Dia, Noite };
}

public static class TiposEvento
{
    public const string Custodia = "CUSTODIA";
    public const string Apresentacao = "APRESENTACAO";
    public const string Reforco = "REFORCO";
    public const string Fiscalizacao = "FISCALIZACAO";
    /// <summary>Tipos que o policial oferece na disponibilidade e que a Central publica.</summary>
    public static readonly string[] Publicaveis = { Custodia, Apresentacao };
}

public static class SituacoesEscala
{
    public const string Escalado = "ESCALADO";
    public const string Substituido = "SUBSTITUIDO";
    public const string Falta = "FALTA";
    public const string Cancelado = "CANCELADO";
}

public static class TiposReforco
{
    public static readonly string[] Todos = { "OUTROS", "APRESENTACAO", "SAUDE" };
}

/// <summary>Data e turno em que o policial se oferece para trabalhar.</summary>
public class Disponibilidade : IAuditavel
{
    public int Id { get; set; }
    public int ServidorId { get; set; }
    public Servidor Servidor { get; set; } = null!;
    public DateOnly Data { get; set; }
    public string Turno { get; set; } = null!;
    public string Tipo { get; set; } = null!;
    public List<int> RegiaoIds { get; set; } = new();
    public List<int> ForumIds { get; set; } = new();
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    public DateTime? CanceladoEm { get; set; }
    public int? LegadoId { get; set; }
}

/// <summary>Um policial (ou vaga emergencial aberta) num evento, data e turno.</summary>
public class Escala : IAuditavel
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }
    public string Turno { get; set; } = null!;
    public string Tipo { get; set; } = null!;
    public int? CustodiaId { get; set; }
    public Custodia? Custodia { get; set; }
    public int? LocalId { get; set; }
    public Local? Local { get; set; }
    public int? UnidadeId { get; set; }
    public Unidade? Unidade { get; set; }
    public int? ServidorId { get; set; }
    public Servidor? Servidor { get; set; }
    public bool Emergencial { get; set; }
    public bool VagaAtiva { get; set; }
    public DateTime? AssumidaEm { get; set; }
    public string Situacao { get; set; } = SituacoesEscala.Escalado;
    public int? SubstitutoDeId { get; set; }
    public bool Excedente { get; set; }
    public string? TipoReforco { get; set; }
    public string? Motivo { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    public string? CriadoPor { get; set; }
    public DateTime? AlteradoEm { get; set; }
    public string? AlteradoPor { get; set; }
    public int? LegadoId { get; set; }
}

public class Publicacao : IAuditavel
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }
    public string Tipo { get; set; } = null!;
    public DateTime PublicadaEm { get; set; } = DateTime.UtcNow;
    public string? PublicadaPor { get; set; }
    public DateTime? DespublicadaEm { get; set; }
    public string? DespublicadaPor { get; set; }
}

public static class PerfisPortal
{
    public const string Policial = "POLICIAL";
    public const string Supervisor = "SUPERVISOR";
    public static readonly string[] Todos = { Policial, Supervisor };
}

/// <summary>Credencial do policial no portal do PJES (independente de public.usuario).</summary>
public class AcessoPolicial
{
    public int ServidorId { get; set; }
    public Servidor Servidor { get; set; } = null!;
    public string? SenhaHash { get; set; }
    public string Perfil { get; set; } = PerfisPortal.Policial;
    public int? UnidadeId { get; set; }
    public Unidade? Unidade { get; set; }
    public bool Ativo { get; set; } = true;
    public int Falhas { get; set; }
    public DateTime? BloqueadoAte { get; set; }
    public DateTime? SenhaDefinidaEm { get; set; }
    public DateTime? UltimoAcessoEm { get; set; }
}

public class Cota : IAuditavel
{
    public int Id { get; set; }
    public DateOnly Mes { get; set; }
    public int? UnidadeId { get; set; }
    public Unidade? Unidade { get; set; }
    /// <summary>Unidade do legado ainda sem correspondência na Carteira.</summary>
    public int? LocalId { get; set; }
    public Local? Local { get; set; }
    public int Reforco { get; set; }
    public int? LegadoId { get; set; }
}

public class TetoMensal : IAuditavel
{
    public DateOnly Mes { get; set; }
    public int Quantidade { get; set; }
}

/// <summary>Regras ajustáveis do PJES (seção "Pjes" do appsettings).</summary>
public class ParametrosPjes
{
    /// <summary>Até quantos dias à frente o policial lança disponibilidade.</summary>
    public int DiasDisponibilidade { get; set; } = 30;
    /// <summary>Policiais por turno numa custódia (o excedente exige motivo).</summary>
    public int PoliciaisPorTurnoCustodia { get; set; } = 2;
    /// <summary>PJES por policial no mês: acima disso a Central é avisada.</summary>
    public int TetoPolicialMes { get; set; } = 10;
    /// <summary>Se o ranking conta também os reforços (a confirmar com a Central).</summary>
    public bool RankingContaReforco { get; set; } = true;
    /// <summary>Bloqueio automático por falta sem justificativa.</summary>
    public int DiasBloqueioFalta { get; set; } = 15;
    /// <summary>Teto de PJES da SEAP no mês, quando não há valor definido para o mês.</summary>
    public int TetoSeapPadrao { get; set; } = 5280;
    /// <summary>Rubrica do PJES no arquivo de frequências enviado à SAD (modelo de 10/11/2026).</summary>
    public int RubricaSad { get; set; } = 146;
    /// <summary>Data conhecida do rodízio das equipes do plantão da Central (informativo de março/2025: 01/03 = B).</summary>
    public DateOnly PlantaoReferenciaData { get; set; } = new(2025, 3, 1);
    /// <summary>Equipe de serviço na data de referência; o rodízio segue A→B→C→D um dia por equipe.</summary>
    public string PlantaoReferenciaEquipe { get; set; } = "B";
    /// <summary>Equipes do rodízio, na ordem.</summary>
    public string PlantaoEquipes { get; set; } = "ABCD";
}

/// <summary>Aviso do mural oficial da Central. Excluir só marca a exclusão.</summary>
public class Aviso : IAuditavel
{
    public int Id { get; set; }
    public string Texto { get; set; } = null!;
    public DateTime PublicadoEm { get; set; } = DateTime.UtcNow;
    public string? PublicadoPor { get; set; }
    public DateTime? ExcluidoEm { get; set; }
    public string? ExcluidoPor { get; set; }
    public int? LegadoId { get; set; }
}

/// <summary>Sobreaviso da Central num dia: responsável fora do expediente e ocorrências do plantão.</summary>
public class Sobreaviso : IAuditavel
{
    public int Id { get; set; }
    public DateOnly Data { get; set; }
    public string Responsavel { get; set; } = null!;
    public string? Telefone { get; set; }
    public string? Ocorrencias { get; set; }
    public string? RegistradoPor { get; set; }
    public DateTime AtualizadoEm { get; set; } = DateTime.UtcNow;
    public int? LegadoId { get; set; }
}
