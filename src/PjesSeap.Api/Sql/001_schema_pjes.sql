-- =====================================================================
-- Schema "pjes": tabelas exclusivas do PJES (Central de Custódia).
-- Depende de comum.* (Seap.Compartilhado/Sql) e de public.* (CarteiraPenal).
-- legado_id guarda o id do sistema antigo (MySQL diarias_seres) para a migração.
-- =====================================================================

CREATE SCHEMA IF NOT EXISTS pjes;

-- Regiões de atuação das custódias: o policial escolhe em quais aceita trabalhar ao lançar datas.
CREATE TABLE pjes.regiao (
    id        SERIAL       NOT NULL,
    nome      VARCHAR(100) NOT NULL,
    ativo     BOOLEAN      NOT NULL DEFAULT TRUE,
    legado_id INTEGER      NULL,
    CONSTRAINT regiao_pkey PRIMARY KEY (id)
);
CREATE UNIQUE INDEX ix_regiao_nome ON pjes.regiao (lower(nome));

INSERT INTO pjes.regiao (nome, ativo, legado_id) VALUES
    ('Recife', TRUE, 15),
    ('Paulista / Olinda', TRUE, 3),
    ('Jaboatão / Prazeres', TRUE, 2),
    ('Moreno', TRUE, 22),
    ('Cabo', TRUE, 23),
    ('Interior', FALSE, 4);

-- Locais dos eventos: hospitais (custódias) e fóruns (apresentações).
CREATE TABLE pjes.local (
    id           SERIAL       NOT NULL,
    tipo         VARCHAR(10)  NOT NULL,
    sigla        VARCHAR(30)  NULL,
    nome         VARCHAR(200) NOT NULL,
    regiao_id    INTEGER      NULL,
    municipio_id INTEGER      NULL,
    -- Custodiante local: hospitais do interior são atendidos pela unidade da região, não pela Central.
    interior     BOOLEAN      NOT NULL DEFAULT FALSE,
    ativo        BOOLEAN      NOT NULL DEFAULT TRUE,
    legado_id    INTEGER      NULL,
    CONSTRAINT local_pkey PRIMARY KEY (id),
    CONSTRAINT local_tipo_ck CHECK (tipo IN ('HOSPITAL', 'FORUM')),
    CONSTRAINT local_regiao_fk FOREIGN KEY (regiao_id) REFERENCES pjes.regiao (id),
    CONSTRAINT local_municipio_fk FOREIGN KEY (municipio_id) REFERENCES public.tabnaturalidade (id)
);
CREATE UNIQUE INDEX ix_local_nome ON pjes.local (tipo, lower(nome));

INSERT INTO pjes.local (tipo, nome, regiao_id, legado_id)
SELECT 'FORUM', f.nome, (SELECT id FROM pjes.regiao WHERE nome = 'Recife'), f.legado_id
FROM (VALUES ('Fórum Joana Bezerra', 17), ('Fórum Thomaz de Aquino', 20)) AS f (nome, legado_id);
