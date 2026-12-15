-- Modalidades e valores do PJES (pedido da Central, 02/12/2026): a legislação pode mudar o valor e criar ou
-- extinguir modalidades sem depender de nova versão do sistema.

-- Modalidade: o código é o que fica em pjes.escala.tipo. As 4 existentes têm comportamento próprio (custódia exige
-- custodiado e hospital; apresentação, fórum; reforço, unidade e cota). Modalidade nova é sempre AVULSO: a Central
-- lança data, turno, policial e motivo, como a fiscalização.
CREATE TABLE pjes.modalidade (
    codigo        VARCHAR(12)  NOT NULL,
    nome          VARCHAR(80)  NOT NULL,
    nome_plural   VARCHAR(80)  NOT NULL,
    comportamento VARCHAR(12)  NOT NULL,
    ativa         BOOLEAN      NOT NULL DEFAULT TRUE,
    ordem         INTEGER      NOT NULL DEFAULT 0,
    criado_em     TIMESTAMPTZ  NOT NULL DEFAULT now(),
    alterado_em   TIMESTAMPTZ  NULL,
    alterado_por  VARCHAR(255) NULL,
    CONSTRAINT modalidade_pkey PRIMARY KEY (codigo),
    CONSTRAINT modalidade_comportamento_ck CHECK (comportamento IN ('CUSTODIA', 'APRESENTACAO', 'REFORCO', 'AVULSO')),
    CONSTRAINT modalidade_codigo_ck CHECK (codigo ~ '^[A-Z0-9_]{2,12}$')
);
CREATE UNIQUE INDEX ix_modalidade_nome ON pjes.modalidade (lower(nome));

INSERT INTO pjes.modalidade (codigo, nome, nome_plural, comportamento, ordem) VALUES
    ('CUSTODIA',     'Custódia hospitalar',   'Custódias hospitalares',   'CUSTODIA',     1),
    ('APRESENTACAO', 'Apresentação judicial', 'Apresentações judiciais', 'APRESENTACAO', 2),
    ('REFORCO',      'Reforço/segurança',     'Reforços/segurança',      'REFORCO',      3),
    ('FISCALIZACAO', 'Fiscalização',          'Fiscalizações',           'AVULSO',       4);

-- A escala passa a aceitar qualquer modalidade cadastrada (no lugar da lista fixa).
ALTER TABLE pjes.escala DROP CONSTRAINT escala_tipo_ck;
ALTER TABLE pjes.escala ADD CONSTRAINT escala_modalidade_fk FOREIGN KEY (tipo) REFERENCES pjes.modalidade (codigo);
ALTER TABLE pjes.escala DROP CONSTRAINT escala_evento_ck;
ALTER TABLE pjes.escala ADD CONSTRAINT escala_evento_ck CHECK (
    (tipo = 'CUSTODIA' AND custodia_id IS NOT NULL AND local_id IS NOT NULL)
    OR (tipo = 'APRESENTACAO' AND local_id IS NOT NULL)
    -- Reforço do legado pode vir só com o local (006_locais_legado): manter a regra afrouxada.
    OR (tipo = 'REFORCO' AND (unidade_id IS NOT NULL OR local_id IS NOT NULL) AND servidor_id IS NOT NULL AND tipo_reforco IS NOT NULL)
    OR (tipo NOT IN ('CUSTODIA', 'APRESENTACAO', 'REFORCO') AND servidor_id IS NOT NULL));

-- Valor do PJES por vigência. Modalidade nula = valor geral; um valor da modalidade, quando houver, prevalece sobre
-- o geral. Vale da data de início até a véspera do próximo início. Nunca é alterado: muda-se criando outra vigência,
-- para que os meses já pagos continuem com o valor da época.
CREATE TABLE pjes.valor (
    id            SERIAL         NOT NULL,
    modalidade    VARCHAR(12)    NULL,
    valor         NUMERIC(10, 2) NOT NULL,
    vigente_desde DATE           NOT NULL,
    fundamento    VARCHAR(500)   NULL,
    criado_em     TIMESTAMPTZ    NOT NULL DEFAULT now(),
    criado_por    VARCHAR(255)   NULL,
    CONSTRAINT valor_pkey PRIMARY KEY (id),
    CONSTRAINT valor_modalidade_fk FOREIGN KEY (modalidade) REFERENCES pjes.modalidade (codigo),
    CONSTRAINT valor_positivo_ck CHECK (valor > 0)
);
CREATE UNIQUE INDEX ix_valor_vigencia ON pjes.valor (COALESCE(modalidade, ''), vigente_desde);

INSERT INTO pjes.valor (modalidade, valor, vigente_desde, fundamento, criado_por)
VALUES (NULL, 200.00, DATE '2021-01-01', 'Valor único vigente na implantação do sistema', 'Implantação');
