using Seap.Compartilhado.Auditoria;
using Seap.Compartilhado.Modelos;

namespace PjesSeap.Api.Modelos;

/// <summary>Região de atuação das custódias (Recife, Paulista / Olinda...).</summary>
public class RegiaoAtuacao : IAuditavel
{
    public int Id { get; set; }
    public string Nome { get; set; } = null!;
    public bool Ativo { get; set; } = true;
    public int? LegadoId { get; set; }
}

public static class TiposLocal
{
    public const string Hospital = "HOSPITAL";
    public const string Forum = "FORUM";
    /// <summary>Unidade do legado sem correspondência conhecida na Carteira (reforços e cotas migrados).</summary>
    public const string Unidade = "UNIDADE";
    public static readonly string[] Todos = { Hospital, Forum, Unidade };
}

/// <summary>Local de evento: hospital (custódia) ou fórum (apresentação).</summary>
public class Local : IAuditavel
{
    public int Id { get; set; }
    public string Tipo { get; set; } = null!;
    public string? Sigla { get; set; }
    public string Nome { get; set; } = null!;
    public int? RegiaoId { get; set; }
    public RegiaoAtuacao? Regiao { get; set; }
    public int? MunicipioId { get; set; }
    public Tabnaturalidade? Municipio { get; set; }
    public bool Interior { get; set; }
    public bool Ativo { get; set; } = true;
    public int? LegadoId { get; set; }
    /// <summary>Unidade: correspondente na Carteira, quando conhecida.</summary>
    public int? UnidadeId { get; set; }
    public Unidade? Unidade { get; set; }
    /// <summary>Id na tabela de locais do legado (unidade_id da escala e das custódias).</summary>
    public int? LegadoLocalId { get; set; }
}

/// <summary>Gerência da SEAP, para agrupar unidades nos relatórios do PJES.</summary>
public class Gerencia : IAuditavel
{
    public int Id { get; set; }
    public string Nome { get; set; } = null!;
    public string? Sigla { get; set; }
    public bool Ativa { get; set; } = true;
}

/// <summary>Unidade prisional (public.unidade) ligada a uma gerência.</summary>
public class UnidadeGerencia : IAuditavel
{
    public int UnidadeId { get; set; }
    public int GerenciaId { get; set; }
}
