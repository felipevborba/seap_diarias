using Seap.Compartilhado.Auditoria;

namespace PjesSeap.Api.Modelos;

/// <summary>Como a modalidade é lançada. As 3 primeiras são as regras próprias do PJES; AVULSO é o lançamento direto pela Central.</summary>
public static class Comportamentos
{
    public const string Custodia = "CUSTODIA";
    public const string Apresentacao = "APRESENTACAO";
    public const string Reforco = "REFORCO";
    public const string Avulso = "AVULSO";
}

/// <summary>Modalidade do PJES. O código fica em <see cref="Escala.Tipo"/>.</summary>
public class Modalidade : IAuditavel
{
    public string Codigo { get; set; } = null!;
    public string Nome { get; set; } = null!;
    public string NomePlural { get; set; } = null!;
    public string Comportamento { get; set; } = Comportamentos.Avulso;
    public bool Ativa { get; set; } = true;
    public int Ordem { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    public DateTime? AlteradoEm { get; set; }
    public string? AlteradoPor { get; set; }
}

/// <summary>Valor do PJES a partir de uma data (geral, ou só de uma modalidade). Nunca é alterado: cria-se outra vigência.</summary>
public class ValorPjes : IAuditavel
{
    public int Id { get; set; }
    public string? Modalidade { get; set; }
    public decimal Valor { get; set; }
    public DateOnly VigenteDesde { get; set; }
    public string? Fundamento { get; set; }
    public DateTime CriadoEm { get; set; } = DateTime.UtcNow;
    public string? CriadoPor { get; set; }
}
