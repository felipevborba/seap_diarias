-- =====================================================================
-- Entregas 2 e 3: disponibilidade, escala (custódia, apresentação, reforço), publicação, vagas emergenciais,
-- acesso dos policiais ao portal e cotas mensais.
-- =====================================================================

-- Datas e turnos em que o policial se oferece para trabalhar (até N dias à frente). Só é escalado quem lançou data:
-- o registro com data e hora é a prova. Retirar a data não apaga: fica cancelado_em.
CREATE TABLE pjes.disponibilidade (
    id           SERIAL      NOT NULL,
    servidor_id  INTEGER     NOT NULL,
    data         DATE        NOT NULL,
    turno        VARCHAR(5)  NOT NULL,
    tipo         VARCHAR(12) NOT NULL,
    -- Custódia: regiões em que aceita trabalhar. Apresentação: fóruns (pjes.local).
    regiao_ids   INTEGER[]   NOT NULL DEFAULT '{}',
    forum_ids    INTEGER[]   NOT NULL DEFAULT '{}',
    criado_em    TIMESTAMPTZ NOT NULL DEFAULT now(),
    cancelado_em TIMESTAMPTZ NULL,
    legado_id    INTEGER     NULL,
    CONSTRAINT disponibilidade_pkey PRIMARY KEY (id),
    CONSTRAINT disponibilidade_servidor_fk FOREIGN KEY (servidor_id) REFERENCES comum.servidor (id),
    CONSTRAINT disponibilidade_turno_ck CHECK (turno IN ('DIA', 'NOITE')),
    CONSTRAINT disponibilidade_tipo_ck CHECK (tipo IN ('CUSTODIA', 'APRESENTACAO'))
);
CREATE UNIQUE INDEX ix_disponibilidade ON pjes.disponibilidade (servidor_id, data, turno, tipo) WHERE cancelado_em IS NULL;
CREATE INDEX ix_disponibilidade_data ON pjes.disponibilidade (data, turno, tipo) WHERE cancelado_em IS NULL;

-- A escala: cada linha é um policial (ou uma vaga emergencial ainda aberta) num evento, data e turno.
-- Nada é apagado: substituição, falta e cancelamento mudam a situação; só ESCALADO conta para ranking e pagamento.
CREATE TABLE pjes.escala (
    id                SERIAL        NOT NULL,
    data              DATE          NOT NULL,
    turno             VARCHAR(5)    NOT NULL,
    tipo              VARCHAR(12)   NOT NULL,
    custodia_id       INTEGER       NULL,
    -- Hospital (custódia, no dia da escala) ou fórum (apresentação).
    local_id          INTEGER       NULL,
    -- Unidade prisional do reforço.
    unidade_id        INTEGER       NULL,
    servidor_id       INTEGER       NULL,
    emergencial       BOOLEAN       NOT NULL DEFAULT FALSE,
    vaga_ativa        BOOLEAN       NOT NULL DEFAULT FALSE,
    assumida_em       TIMESTAMPTZ   NULL,
    situacao          VARCHAR(12)   NOT NULL DEFAULT 'ESCALADO',
    substituto_de_id  INTEGER       NULL,
    -- 3º policial na custódia (preso perigoso), autorizado com motivo.
    excedente         BOOLEAN       NOT NULL DEFAULT FALSE,
    tipo_reforco      VARCHAR(12)   NULL,
    -- Motivo do reforço, da substituição/falta/cancelamento ou do excedente.
    motivo            VARCHAR(1000) NULL,
    criado_em         TIMESTAMPTZ   NOT NULL DEFAULT now(),
    criado_por        VARCHAR(255)  NULL,
    alterado_em       TIMESTAMPTZ   NULL,
    alterado_por      VARCHAR(255)  NULL,
    legado_id         INTEGER       NULL,
    CONSTRAINT escala_pkey PRIMARY KEY (id),
    CONSTRAINT escala_custodia_fk FOREIGN KEY (custodia_id) REFERENCES pjes.custodia (id),
    CONSTRAINT escala_local_fk FOREIGN KEY (local_id) REFERENCES pjes.local (id),
    CONSTRAINT escala_unidade_fk FOREIGN KEY (unidade_id) REFERENCES public.unidade (id),
    CONSTRAINT escala_servidor_fk FOREIGN KEY (servidor_id) REFERENCES comum.servidor (id),
    CONSTRAINT escala_substituto_fk FOREIGN KEY (substituto_de_id) REFERENCES pjes.escala (id),
    CONSTRAINT escala_turno_ck CHECK (turno IN ('DIA', 'NOITE')),
    CONSTRAINT escala_tipo_ck CHECK (tipo IN ('CUSTODIA', 'APRESENTACAO', 'REFORCO')),
    CONSTRAINT escala_situacao_ck CHECK (situacao IN ('ESCALADO', 'SUBSTITUIDO', 'FALTA', 'CANCELADO')),
    CONSTRAINT escala_tipo_reforco_ck CHECK (tipo_reforco IS NULL OR tipo_reforco IN ('OUTROS', 'APRESENTACAO', 'SAUDE')),
    CONSTRAINT escala_evento_ck CHECK (
        (tipo = 'CUSTODIA' AND custodia_id IS NOT NULL AND local_id IS NOT NULL)
        OR (tipo = 'APRESENTACAO' AND local_id IS NOT NULL)
        OR (tipo = 'REFORCO' AND unidade_id IS NOT NULL AND servidor_id IS NOT NULL AND tipo_reforco IS NOT NULL)),
    -- Sem policial só a vaga emergencial aberta.
    CONSTRAINT escala_vaga_ck CHECK (servidor_id IS NOT NULL OR emergencial)
);
-- Um policial só pode estar em um evento por data e turno.
CREATE UNIQUE INDEX ix_escala_policial_turno ON pjes.escala (servidor_id, data, turno) WHERE servidor_id IS NOT NULL AND situacao = 'ESCALADO';
CREATE INDEX ix_escala_data ON pjes.escala (data, tipo);
CREATE INDEX ix_escala_servidor ON pjes.escala (servidor_id, data);
CREATE INDEX ix_escala_custodia ON pjes.escala (custodia_id, data);

-- Publicação da escala de uma data, por tipo: a partir dela os policiais a enxergam no portal.
CREATE TABLE pjes.publicacao (
    id               SERIAL       NOT NULL,
    data             DATE         NOT NULL,
    tipo             VARCHAR(12)  NOT NULL,
    publicada_em     TIMESTAMPTZ  NOT NULL DEFAULT now(),
    publicada_por    VARCHAR(255) NULL,
    despublicada_em  TIMESTAMPTZ  NULL,
    despublicada_por VARCHAR(255) NULL,
    CONSTRAINT publicacao_pkey PRIMARY KEY (id),
    CONSTRAINT publicacao_tipo_ck CHECK (tipo IN ('CUSTODIA', 'APRESENTACAO'))
);
CREATE UNIQUE INDEX ix_publicacao ON pjes.publicacao (data, tipo) WHERE despublicada_em IS NULL;

-- Acesso do policial ao portal (credencial própria do PJES; não usa public.usuario, que daria acesso à Carteira).
-- senha_hash nulo = primeiro acesso pendente (o próprio policial cria a senha com CPF, matrícula e nascimento).
CREATE TABLE pjes.acesso_policial (
    servidor_id      INTEGER      NOT NULL,
    senha_hash       VARCHAR(200) NULL,
    perfil           VARCHAR(12)  NOT NULL DEFAULT 'POLICIAL',
    -- Supervisor: unidade cujos reforços ele lança (padrão: a lotação dele).
    unidade_id       INTEGER      NULL,
    ativo            BOOLEAN      NOT NULL DEFAULT TRUE,
    falhas           INTEGER      NOT NULL DEFAULT 0,
    bloqueado_ate    TIMESTAMPTZ  NULL,
    senha_definida_em TIMESTAMPTZ NULL,
    ultimo_acesso_em TIMESTAMPTZ  NULL,
    CONSTRAINT acesso_policial_pkey PRIMARY KEY (servidor_id),
    CONSTRAINT acesso_policial_servidor_fk FOREIGN KEY (servidor_id) REFERENCES comum.servidor (id) ON DELETE CASCADE,
    CONSTRAINT acesso_policial_unidade_fk FOREIGN KEY (unidade_id) REFERENCES public.unidade (id),
    CONSTRAINT acesso_policial_perfil_ck CHECK (perfil IN ('POLICIAL', 'SUPERVISOR'))
);

-- Cota mensal de reforços por unidade (mes = primeiro dia do mês).
CREATE TABLE pjes.cota (
    id         SERIAL  NOT NULL,
    mes        DATE    NOT NULL,
    unidade_id INTEGER NOT NULL,
    reforco    INTEGER NOT NULL DEFAULT 0,
    legado_id  INTEGER NULL,
    CONSTRAINT cota_pkey PRIMARY KEY (id),
    CONSTRAINT cota_unidade_fk FOREIGN KEY (unidade_id) REFERENCES public.unidade (id),
    CONSTRAINT cota_reforco_ck CHECK (reforco >= 0),
    CONSTRAINT cota_mes_ck CHECK (extract(day FROM mes) = 1)
);
CREATE UNIQUE INDEX ix_cota_mes_unidade ON pjes.cota (mes, unidade_id);

-- Teto de PJES da SEAP no mês (todos os tipos). Sem linha, vale o padrão da configuração.
CREATE TABLE pjes.teto_mensal (
    mes        DATE    NOT NULL,
    quantidade INTEGER NOT NULL,
    CONSTRAINT teto_mensal_pkey PRIMARY KEY (mes),
    CONSTRAINT teto_mensal_ck CHECK (quantidade >= 0 AND extract(day FROM mes) = 1)
);
