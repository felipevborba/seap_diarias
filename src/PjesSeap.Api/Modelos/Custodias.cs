using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Modelos;

namespace PjesSeap.Api.Modelos;

public static class Plantoes
{
    public static readonly string[] Todos = { "A", "B", "C", "D", "DIARISTA" };
}

/// <summary>Dados do policial que só o PJES usa (plantão, serviço ordinário da Central).</summary>
public class PolicialPjes : IAuditavel
{
    public int ServidorId { get; set; }
    public Servidor Servidor { get; set; } = null!;
    public string? Plantao { get; set; }
    public bool ServicoOrdinario { get; set; }
    public string? Telefone { get; set; }
    public string? Observacao { get; set; }
    /// <summary>Para quem não está na Carteira (lá a data de nascimento vem de policia_penal).</summary>
    public DateOnly? DataNascimento { get; set; }
    public DateTime AtualizadoEm { get; set; } = DateTime.UtcNow;
    public int? LegadoId { get; set; }
}

public static class OrigensBloqueio
{
    public const string Manual = "MANUAL";
    public const string Falta = "FALTA";
    public const string Legado = "LEGADO";
}

/// <summary>Período em que o policial não entra na escala. Nunca é apagado; a liberação antecipada fica registrada.</summary>
public class Bloqueio : IAuditavel
{
    public int Id { get; set; }
    public int ServidorId { get; set; }
    public Servidor Servidor { get; set; } = null!;
    public string Motivo { get; set; } = null!;
    public DateOnly Inicio { get; set; }
    public DateOnly Fim { get; set; }
    public string Origem { get; set; } = OrigensBloqueio.Manual;
    public DateTime? LiberadoEm { get; set; }
    public string? LiberadoPor { get; set; }
    public string? MotivoLiberacao { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    public string? CriadoPor { get; set; }
    public int? LegadoId { get; set; }

    /// <summary>Bloqueia a data informada (vigente e não liberado).</summary>
    public bool BloqueiaEm(DateOnly data) => LiberadoEm == null && Inicio <= data && data <= Fim;
}

public static class OrigensDetento
{
    public const string Manual = "MANUAL";
    public const string Ciab = "CIAB";
    public const string Legado = "LEGADO";
}

public class Detento : IAuditavel
{
    public int Id { get; set; }
    public string Prontuario { get; set; } = null!;
    public string Nome { get; set; } = null!;
    public int? UnidadeId { get; set; }
    public Unidade? Unidade { get; set; }
    public string? UnidadeTexto { get; set; }
    public string Origem { get; set; } = OrigensDetento.Manual;
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
}

public static class SituacoesCustodia
{
    public const string Internado = "INTERNADO";
    public const string Alta = "ALTA";
    public const string Obito = "OBITO";
    public const string Alvara = "ALVARA";
    public const string Domiciliar = "DOMICILIAR";
    public static readonly string[] Saidas = { Alta, Obito, Alvara, Domiciliar };

    public static string Rotulo(string s) => s switch
    {
        Internado => "Internado",
        Alta => "Alta médica",
        Obito => "Óbito",
        Alvara => "Alvará de soltura",
        Domiciliar => "Prisão domiciliar",
        _ => s
    };
}

/// <summary>Uma internação hospitalar do detento, do registro até a saída.</summary>
public class Custodia : IAuditavel
{
    public int Id { get; set; }
    public int DetentoId { get; set; }
    public Detento Detento { get; set; } = null!;
    public int LocalId { get; set; }
    public Local Local { get; set; } = null!;
    public string? Setor { get; set; }
    public DateOnly DataEntrada { get; set; }
    public bool Interior { get; set; }
    /// <summary>Acompanhada pela própria unidade prisional: entra no mapa (0 cotas), sem escala da Central nem PJES.</summary>
    public bool PelaUnidade { get; set; }
    public string Situacao { get; set; } = SituacoesCustodia.Internado;
    public DateOnly? DataSaida { get; set; }
    public string? Observacao { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    public DateTime AtualizadoEm { get; set; } = DateTime.UtcNow;
    public int? LegadoId { get; set; }
    public List<CustodiaEvento> Eventos { get; set; } = new();
}

public static class TiposEventoCustodia
{
    public const string Internacao = "INTERNACAO";
    public const string Setor = "SETOR";
    public const string Transferencia = "TRANSFERENCIA";
    public const string Saida = "SAIDA";
    public const string Reabertura = "REABERTURA";
    public const string Correcao = "CORRECAO";
}

/// <summary>Linha do tempo da custódia (não é auditada: ela própria é o histórico).</summary>
public class CustodiaEvento
{
    public int Id { get; set; }
    public int CustodiaId { get; set; }
    public string Tipo { get; set; } = null!;
    public DateOnly Data { get; set; }
    public string Descricao { get; set; } = null!;
    public int? UsuarioId { get; set; }
    public string? UsuarioNome { get; set; }
    public DateTime RegistradoEm { get; set; } = DateTime.UtcNow;
}
