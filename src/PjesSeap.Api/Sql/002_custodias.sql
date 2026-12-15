-- =====================================================================
-- Entrega 1: policiais no PJES, bloqueios, detentos e custódias hospitalares.
-- Policial = comum.servidor ligado ao cadastro da Carteira (policia_penal_id), sincronizado pelas Diárias.
-- =====================================================================

-- Dados do policial que só o PJES usa. Sem linha aqui, valem os padrões (sem plantão, gera pagamento).
CREATE TABLE pjes.policial (
    servidor_id       INTEGER      NOT NULL,
    -- Plantão em que trabalha na unidade: define em que dias está de folga para o PJES.
    plantao           VARCHAR(10)  NULL,
    -- Lotado na Central fazendo serviço ordinário nos hospitais: entra na escala, mas não no pagamento de PJES.
    servico_ordinario BOOLEAN      NOT NULL DEFAULT FALSE,
    telefone          VARCHAR(20)  NULL,
    observacao        VARCHAR(500) NULL,
    atualizado_em     TIMESTAMPTZ  NOT NULL DEFAULT now(),
    CONSTRAINT policial_pkey PRIMARY KEY (servidor_id),
    CONSTRAINT policial_servidor_fk FOREIGN KEY (servidor_id) REFERENCES comum.servidor (id) ON DELETE CASCADE,
    CONSTRAINT policial_plantao_ck CHECK (plantao IN ('A', 'B', 'C', 'D', 'DIARISTA'))
);

-- Bloqueio: o policial não entra na escala de inicio até fim (inclusive). Pode assumir vaga emergencial.
-- Nunca é apagado: a liberação antecipada fica registrada em liberado_em/motivo_liberacao.
CREATE TABLE pjes.bloqueio (
    id                SERIAL       NOT NULL,
    servidor_id       INTEGER      NOT NULL,
    motivo            VARCHAR(1000) NOT NULL,
    inicio            DATE         NOT NULL,
    fim               DATE         NOT NULL,
    origem            VARCHAR(10)  NOT NULL DEFAULT 'MANUAL',
    liberado_em       TIMESTAMPTZ  NULL,
    liberado_por      VARCHAR(255) NULL,
    motivo_liberacao  VARCHAR(500) NULL,
    criado_em         TIMESTAMPTZ  NOT NULL DEFAULT now(),
    criado_por        VARCHAR(255) NULL,
    legado_id         INTEGER      NULL,
    CONSTRAINT bloqueio_pkey PRIMARY KEY (id),
    CONSTRAINT bloqueio_servidor_fk FOREIGN KEY (servidor_id) REFERENCES comum.servidor (id),
    CONSTRAINT bloqueio_periodo_ck CHECK (fim >= inicio),
    CONSTRAINT bloqueio_origem_ck CHECK (origem IN ('MANUAL', 'FALTA', 'LEGADO'))
);
CREATE INDEX ix_bloqueio_servidor ON pjes.bloqueio (servidor_id, inicio, fim);

-- Pessoa privada de liberdade. Prontuário é a chave do sistema prisional (CIAB).
CREATE TABLE pjes.detento (
    id            SERIAL       NOT NULL,
    prontuario    VARCHAR(20)  NOT NULL,
    nome          VARCHAR(255) NOT NULL,
    unidade_id    INTEGER      NULL,
    -- Sigla da unidade como veio do legado/CIAB quando não há unidade correspondente.
    unidade_texto VARCHAR(50)  NULL,
    origem        VARCHAR(10)  NOT NULL DEFAULT 'MANUAL',
    criado_em     TIMESTAMPTZ  NOT NULL DEFAULT now(),
    CONSTRAINT detento_pkey PRIMARY KEY (id),
    CONSTRAINT detento_unidade_fk FOREIGN KEY (unidade_id) REFERENCES public.unidade (id),
    CONSTRAINT detento_origem_ck CHECK (origem IN ('MANUAL', 'CIAB', 'LEGADO'))
);
CREATE UNIQUE INDEX ix_detento_prontuario ON pjes.detento (prontuario);

-- Custódia hospitalar: uma internação do detento, do registro até a saída.
CREATE TABLE pjes.custodia (
    id            SERIAL        NOT NULL,
    detento_id    INTEGER       NOT NULL,
    local_id      INTEGER       NOT NULL,
    setor         VARCHAR(255)  NULL,
    data_entrada  DATE          NOT NULL,
    -- Custodiante local: interior (unidade da região) ou capital (Central), copiado do hospital e ajustável.
    interior      BOOLEAN       NOT NULL DEFAULT FALSE,
    situacao      VARCHAR(12)   NOT NULL DEFAULT 'INTERNADO',
    data_saida    DATE          NULL,
    observacao    VARCHAR(1000) NULL,
    criado_em     TIMESTAMPTZ   NOT NULL DEFAULT now(),
    atualizado_em TIMESTAMPTZ   NOT NULL DEFAULT now(),
    legado_id     INTEGER       NULL,
    CONSTRAINT custodia_pkey PRIMARY KEY (id),
    CONSTRAINT custodia_detento_fk FOREIGN KEY (detento_id) REFERENCES pjes.detento (id),
    CONSTRAINT custodia_local_fk FOREIGN KEY (local_id) REFERENCES pjes.local (id),
    CONSTRAINT custodia_situacao_ck CHECK (situacao IN ('INTERNADO', 'ALTA', 'OBITO', 'ALVARA', 'DOMICILIAR')),
    -- Internado não tem saída; quem saiu tem data de saída (não anterior à entrada).
    CONSTRAINT custodia_saida_ck CHECK ((situacao = 'INTERNADO') = (data_saida IS NULL) AND (data_saida IS NULL OR data_saida >= data_entrada))
);
-- Um detento só pode estar internado uma vez ao mesmo tempo.
CREATE UNIQUE INDEX ix_custodia_internado ON pjes.custodia (detento_id) WHERE situacao = 'INTERNADO';
CREATE INDEX ix_custodia_situacao ON pjes.custodia (situacao, data_saida);

-- Linha do tempo da custódia (internação, setor, transferência, saída, reabertura): o histórico que a Central
-- consulta. A auditoria geral continua registrando quem alterou cada campo.
CREATE TABLE pjes.custodia_evento (
    id            SERIAL        NOT NULL,
    custodia_id   INTEGER       NOT NULL,
    tipo          VARCHAR(15)   NOT NULL,
    data          DATE          NOT NULL,
    descricao     VARCHAR(1000) NOT NULL,
    usuario_id    INTEGER       NULL,
    usuario_nome  VARCHAR(255)  NULL,
    registrado_em TIMESTAMPTZ   NOT NULL DEFAULT now(),
    CONSTRAINT custodia_evento_pkey PRIMARY KEY (id),
    CONSTRAINT custodia_evento_custodia_fk FOREIGN KEY (custodia_id) REFERENCES pjes.custodia (id) ON DELETE CASCADE,
    CONSTRAINT custodia_evento_tipo_ck CHECK (tipo IN ('INTERNACAO', 'SETOR', 'TRANSFERENCIA', 'SAIDA', 'REABERTURA', 'CORRECAO'))
);
CREATE INDEX ix_custodia_evento ON pjes.custodia_evento (custodia_id, registrado_em);
