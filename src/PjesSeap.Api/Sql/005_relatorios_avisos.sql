-- =====================================================================
-- Entrega 4: avisos (mural oficial), sobreaviso (plantão da Central) e fiscalização como evento da escala.
-- =====================================================================

-- Mural oficial da Central: altas, óbitos, transferências, dispensas, autorizações. Excluir não apaga.
CREATE TABLE pjes.aviso (
    id           SERIAL        NOT NULL,
    texto        VARCHAR(4000) NOT NULL,
    publicado_em TIMESTAMPTZ   NOT NULL DEFAULT now(),
    publicado_por VARCHAR(255) NULL,
    excluido_em  TIMESTAMPTZ   NULL,
    excluido_por VARCHAR(255)  NULL,
    legado_id    INTEGER       NULL,
    CONSTRAINT aviso_pkey PRIMARY KEY (id)
);
CREATE INDEX ix_aviso_publicado ON pjes.aviso (publicado_em DESC) WHERE excluido_em IS NULL;

-- Sobreaviso: quem responde pela Central fora do expediente (noite, fim de semana, feriado) e o que aconteceu.
CREATE TABLE pjes.sobreaviso (
    id            SERIAL        NOT NULL,
    data          DATE          NOT NULL,
    responsavel   VARCHAR(255)  NOT NULL,
    telefone      VARCHAR(30)   NULL,
    ocorrencias   VARCHAR(8000) NULL,
    registrado_por VARCHAR(255) NULL,
    atualizado_em TIMESTAMPTZ   NOT NULL DEFAULT now(),
    legado_id     INTEGER       NULL,
    CONSTRAINT sobreaviso_pkey PRIMARY KEY (id)
);
CREATE UNIQUE INDEX ix_sobreaviso_data ON pjes.sobreaviso (data);

-- Fiscalização das custódias: o fiscal também recebe PJES, por isso é um evento da escala.
ALTER TABLE pjes.escala DROP CONSTRAINT escala_tipo_ck;
ALTER TABLE pjes.escala ADD CONSTRAINT escala_tipo_ck CHECK (tipo IN ('CUSTODIA', 'APRESENTACAO', 'REFORCO', 'FISCALIZACAO'));
ALTER TABLE pjes.escala DROP CONSTRAINT escala_evento_ck;
ALTER TABLE pjes.escala ADD CONSTRAINT escala_evento_ck CHECK (
    (tipo = 'CUSTODIA' AND custodia_id IS NOT NULL AND local_id IS NOT NULL)
    OR (tipo = 'APRESENTACAO' AND local_id IS NOT NULL)
    OR (tipo = 'REFORCO' AND unidade_id IS NOT NULL AND servidor_id IS NOT NULL AND tipo_reforco IS NOT NULL)
    OR (tipo = 'FISCALIZACAO' AND servidor_id IS NOT NULL));
