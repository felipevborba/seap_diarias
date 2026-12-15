-- Índices das chaves estrangeiras mais consultadas (substituições e históricos) e para apagar em massa sem varrer a
-- tabela a cada linha (FK de pjes.escala.substituto_de_id para ela mesma).
CREATE INDEX IF NOT EXISTS ix_escala_substituto ON pjes.escala (substituto_de_id) WHERE substituto_de_id IS NOT NULL;
CREATE INDEX IF NOT EXISTS ix_escala_local ON pjes.escala (local_id, data);
CREATE INDEX IF NOT EXISTS ix_custodia_detento ON pjes.custodia (detento_id);
CREATE INDEX IF NOT EXISTS ix_disponibilidade_servidor ON pjes.disponibilidade (servidor_id, data);
CREATE INDEX IF NOT EXISTS ix_bloqueio_vigente ON pjes.bloqueio (inicio, fim) WHERE liberado_em IS NULL;
