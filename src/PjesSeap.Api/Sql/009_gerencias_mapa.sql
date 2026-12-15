-- Fase 3 dos ajustes de 02/12/2026: relatórios por gerência da SEAP e mapa diário de custódias.

-- Gerências da SEAP e as unidades de cada uma. Fica no schema do PJES: o cadastro de unidades (public.unidade) é
-- da Carteira e não muda. Cada unidade pertence a no máximo uma gerência.
CREATE TABLE pjes.gerencia (
    id      SERIAL       NOT NULL,
    nome    VARCHAR(120) NOT NULL,
    sigla   VARCHAR(30)  NULL,
    ativa   BOOLEAN      NOT NULL DEFAULT TRUE,
    CONSTRAINT gerencia_pkey PRIMARY KEY (id)
);
CREATE UNIQUE INDEX ix_gerencia_nome ON pjes.gerencia (lower(nome));

CREATE TABLE pjes.unidade_gerencia (
    unidade_id  INTEGER NOT NULL,
    gerencia_id INTEGER NOT NULL,
    CONSTRAINT unidade_gerencia_pkey PRIMARY KEY (unidade_id),
    CONSTRAINT unidade_gerencia_unidade_fk FOREIGN KEY (unidade_id) REFERENCES public.unidade (id),
    CONSTRAINT unidade_gerencia_gerencia_fk FOREIGN KEY (gerencia_id) REFERENCES pjes.gerencia (id) ON DELETE CASCADE
);
CREATE INDEX ix_unidade_gerencia_gerencia ON pjes.unidade_gerencia (gerencia_id);

-- Custódia acompanhada pela própria unidade prisional (no mapa aparece com 0 cotas): registrada para o mapa ficar
-- completo, sem escala da Central e sem PJES.
ALTER TABLE pjes.custodia ADD COLUMN pela_unidade BOOLEAN NOT NULL DEFAULT FALSE;
