-- =====================================================================
-- Unidades do legado sem correspondência conhecida na Carteira (homologação): o legado mistura hospitais, fóruns e
-- unidades numa tabela de locais que não está acessível. Elas viram pjes.local do tipo UNIDADE, com nome provisório,
-- ligadas a public.unidade quando a correspondência é conhecida (unidade_id). Nada é criado em public.unidade.
-- Reforço e cota passam a aceitar a unidade da Carteira OU essa unidade do legado.
-- =====================================================================
ALTER TABLE pjes.local DROP CONSTRAINT local_tipo_ck;
ALTER TABLE pjes.local ADD CONSTRAINT local_tipo_ck CHECK (tipo IN ('HOSPITAL', 'FORUM', 'UNIDADE'));
ALTER TABLE pjes.local ADD COLUMN unidade_id INTEGER NULL;
ALTER TABLE pjes.local ADD CONSTRAINT local_unidade_fk FOREIGN KEY (unidade_id) REFERENCES public.unidade (id);
-- O mesmo local do legado (ex.: fórum 76 na escala) pode já existir com outro legado_id (17 em regiao).
ALTER TABLE pjes.local ADD COLUMN legado_local_id INTEGER NULL;
CREATE UNIQUE INDEX ix_local_legado_local ON pjes.local (legado_local_id) WHERE legado_local_id IS NOT NULL;

ALTER TABLE pjes.escala DROP CONSTRAINT escala_evento_ck;
ALTER TABLE pjes.escala ADD CONSTRAINT escala_evento_ck CHECK (
    (tipo = 'CUSTODIA' AND custodia_id IS NOT NULL AND local_id IS NOT NULL)
    OR (tipo = 'APRESENTACAO' AND local_id IS NOT NULL)
    OR (tipo = 'REFORCO' AND (unidade_id IS NOT NULL OR local_id IS NOT NULL) AND servidor_id IS NOT NULL AND tipo_reforco IS NOT NULL)
    OR (tipo = 'FISCALIZACAO' AND servidor_id IS NOT NULL));
-- Vaga emergencial do legado nunca assumida também é "sem policial".

ALTER TABLE pjes.cota ALTER COLUMN unidade_id DROP NOT NULL;
ALTER TABLE pjes.cota ADD COLUMN local_id INTEGER NULL;
ALTER TABLE pjes.cota ADD CONSTRAINT cota_local_fk FOREIGN KEY (local_id) REFERENCES pjes.local (id);
ALTER TABLE pjes.cota ADD CONSTRAINT cota_alvo_ck CHECK ((unidade_id IS NULL) <> (local_id IS NULL));
DROP INDEX pjes.ix_cota_mes_unidade;
CREATE UNIQUE INDEX ix_cota_mes_unidade ON pjes.cota (mes, unidade_id) WHERE unidade_id IS NOT NULL;
CREATE UNIQUE INDEX ix_cota_mes_local ON pjes.cota (mes, local_id) WHERE local_id IS NOT NULL;
