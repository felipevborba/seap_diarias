-- Policiais que trabalham no PJES mas não estão no cadastro da Carteira (metade dos que tiraram PJES em 2026).
-- Policial no PJES = servidor ligado à Carteira OU com cadastro em pjes.policial (criado pela Central ou pela migração
-- do legado). Para estes, a data de nascimento do primeiro acesso vem daqui (no legado: login.nascimento).
ALTER TABLE pjes.policial ADD COLUMN data_nascimento DATE NULL;
ALTER TABLE pjes.policial ADD COLUMN legado_id INTEGER NULL;
