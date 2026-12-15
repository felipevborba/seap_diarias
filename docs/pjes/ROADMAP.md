# PJES SEAP: escopo, situação e roadmap

Módulo 2 da especificação (`especificação_simplificada_seres_pjes_e_diarias_completo.docx`): 140 horas, líquidas do que
o módulo de Diárias já construiu. Este documento é vivo: atualize a coluna **Situação** a cada entrega.

Fontes usadas na análise (10/11/2026):

- Especificação do Word (16 itens do módulo PJES).
- Gravação da demonstração do sistema atual com a Central de Custódia (25/05/2026, 107 min), transcrita em
  `legado/pjes/demonstracao/` (fora do git).
- Estrutura e dados do legado (MySQL `diarias_seres`), extraídos em `legado/pjes_20261110_2026/` (fora do git), sem
  as colunas de senha e sessão.

## 1. O que o legado faz hoje (achados)

O PJES antigo é o portal "Central de Custódia" (`seres.pe.gov.br/portal_central`), feito por empresa terceirizada
(JDE Tecnologia), sem suporte desde 2021. A própria Central listou mais de 20 melhorias nunca entregues.

| Tabela viva | Registros | Para que serve |
|---|---|---|
| `controle` | 166 mil (≈ 6 mil/mês) | A escala: cada linha é um policial num evento, numa data e num turno |
| `datas_disp` | 76 mil (+ 760 mil em cópias anuais) | Disponibilidade lançada pelo policial |
| `custodia` | 1.088 (+ 1.949 em `custodia_old`) | Presos internados em hospitais |
| `cotas` | 4.322 | Cotas mensais de reforço por unidade |
| `bloqueios` | 960 | Bloqueios de policiais (faltas, processos) |
| `aviso` | 2.080 | Mural de avisos da Central |
| `login` | 2.857 | Cadastro dos policiais (login, plantão, perfil) |

As demais tabelas (`cadpjes`, `cadpjesvaga`, `capsdatas`, `datas_recebidas`, `user`...) são do sistema anterior e
estão paradas desde 2021. Ficam só para a migração do histórico, se a SEAP quiser.

Códigos decifrados (dados e telas):

| Campo | Valores |
|---|---|
| `controle.tipo_id` | 1 = reforço · 2 = custódia · 3 = apresentação |
| `controle.turno_id` | 1 = dia · 2 = noite |
| `controle.tipo_reforco` | 0 = outros · 1 = reforço de apresentação · 2 = reforço de saúde |
| `controle.emergencial` | 1 = vaga emergencial (assumida pelo próprio policial) |
| `custodia.situacao` | 0 = internado · 8 = alta médica · 2 = óbito · 4 e 5 = alvará e domiciliar (a confirmar) |
| `login.escala` | 0 a 4: diarista e plantões A, B, C e D (a confirmar a ordem) |
| `login.funcao` | 1 = policial · 2 = supervisor RMR · 3 = supervisor interior · 4 = administrador |
| `regiao.tipo` | 1 = região de custódia · 2 = fórum |
| `ativo` | Em várias tabelas 0 = vigente e 1 = excluído (invertido) |
| Matrícula | Formato novo da SAD sem barra (`352780801` = 3527808/01) |

Datas gravadas como texto (`dd/mm/aaaa`), nomes com codificação quebrada e detento gravado como
`prontuário-NOME(UNIDADE)` num campo só. Tudo isso é tratado na migração.

## 2. Regras de negócio levantadas

1. **Disponibilidade:** o policial lança datas e turnos até 30 dias à frente, escolhendo regiões (custódia) ou
   fórum (apresentação). Só pode ser escalado quem lançou data, e o registro com data e hora prova isso.
2. **Ranking:** é a quantidade de PJES do policial no mês. Quem tem menos tem prioridade, com teto de 10 PJES por
   policial por mês. A Central escolhe na lista ordenada, filtrando por plantão (A, B, C, D, diarista) e região.
   Hoje falta o filtro de diarista nas apresentações.
3. **Custódia:** são 2 policiais de dia e 2 de noite por custodiado. A Central quer poder autorizar um terceiro
   para preso perigoso.
4. **Vaga emergencial:** quando faltam voluntários, a Central abre vagas, ativa depois de publicar a escala e o
   policial assume pelo portal. Ele entra direto na escala. Bloqueado pode assumir vaga emergencial.
5. **Publicação:** a escala do dia seguinte é montada durante o dia e publicada às 16h (custódia, apresentação ou
   ambas). Pode ser despublicada. **Hoje a escala publicada some quando o preso tem alta**, e a Central guarda PDFs
   numa pasta: a nova precisa congelar o que foi publicado.
6. **Substituição e falta:** hoje a Central apaga o policial da escala para ele não ir ao pagamento e perde o
   histórico. A nova deve marcar substituído ou faltou, manter o histórico e tirar do pagamento.
7. **Bloqueio:** falta sem justificativa gera 15 dias de bloqueio, que deveria ser automático. Bloqueado não entra
   na escala.
8. **Custodiado:** a Central cadastra pelo prontuário (busca no CIAB; cadastro manual se não achar), com data de
   entrada, hospital, setor e se é capital ou interior. Ciclo de vida: alta médica, óbito, alvará, domiciliar e
   transferência de hospital, com data. O policial escalado pode atualizar o setor. O histórico de todos os
   policiais escalados para o custodiado é crítico.
9. **Reforço:** o supervisor da unidade lança reforço (data, turno, tipo, motivo livre, policial pela matrícula),
   que baixa da cota mensal da unidade. Falta mostrar o saldo da cota.
10. **Cotas e teto:** a Central distribui cotas de reforço por unidade e mês (ex.: COTEL 120). Custódia e
    apresentação são controladas pela própria Central. O teto da SEAP é de **5.280 PJES por mês**, acompanhado à
    mão.
11. **Pagamento:** no início do mês a Central gera o relatório "completo" do mês anterior e manda à GGP. Antes,
    tira à mão os policiais de férias e licença (cruzando com planilha da GGP) e os 13 policiais lotados na Central
    que fazem serviço ordinário nos hospitais (hoje com matrículas fictícias para não gerar pagamento).
12. **Perfis:** administrador (Central, menu completo), supervisor (cotas e reforços da unidade) e policial (início,
    custódia, lançar datas, avisos e escalas). O uso pelo celular é intenso.
13. **Avisos:** mural oficial (alta, óbito, transferência, dispensa), replicado no WhatsApp.

## 3. O que já está pronto

| Item | Situação |
|---|---|
| Publicação em `pjes.seap.pe.gov.br` → servidor:4445 (serviço de teste) | Pacote pronto; envio pendente por queda da rede |
| Base compartilhada com as Diárias: login com os usuários da Carteira e perfil próprio do PJES, usuários e perfis, troca de senha, auditoria, tratamento de erros, versionamento de schema | **Pronto** (`Seap.Compartilhado/Acesso` e `Web`) |
| Telas comuns: layout, login, usuários, auditoria, componentes, municípios e servidores | **Pronto** (`src/Seap.Web`, usadas pelos dois sistemas) |
| Schema `pjes` com regiões de atuação e locais (hospitais e fóruns) | **Pronto** |
| Telas de hospitais e fóruns e de regiões de atuação | **Pronto** |
| **Entrega 1**: policiais no PJES (plantão, serviço ordinário), bloqueios com liberação registrada, detentos, custódias com setor, transferência, saída, reabertura, correção e linha do tempo, painel inicial | **Pronto** (11/11/2026) |
| **Entrega 2**: disponibilidade, montagem da escala com ranking do mês e filtros de plantão e região, limite de 2 por turno com excedente autorizado, vagas emergenciais (abrir, ativar, assumir), substituição, falta com bloqueio automático de 15 dias, falta justificada, retirada, publicação por tipo, histórico de escalados por custódia, controle de datas | **Pronto** (11/11/2026) |
| **Entrega 3**: portal do policial (primeiro acesso, login, início, lançar datas, vagas, minhas escalas, escala publicada, setor da custódia em andamento), supervisor com reforços e saldo da cota, cotas por unidade e teto mensal, gestão do acesso pela Central | **Pronto** (11/11/2026) |
| **Entrega 4**: painel da Central (escala de amanhã, PJES do mês x teto, por dia, por lotação e por local), relatórios mensais em Excel (completo/pagamento com aba de serviço ordinário, financeiro com dados bancários, total de cotas), escala diária para imprimir/PDF (Central e portal), consulta por prontuário ou policial, avisos, sobreaviso com relatório, fiscalização como PJES | **Pronto** (11/11/2026) |
| Preparação da **Entrega 5**: extração completa com histórico, análise reutilizável (`ferramentas/legado/analisar_pjes.py`) e plano de migração ([MIGRACAO.md](MIGRACAO.md)) | **Pronto**; migração depende das decisões A e B |
| Testes: 112 das Diárias e 171 do PJES (API) em `ferramentas/testes/rodar_todos.sh`, além das telas no navegador (computador e celular) | Passando |

## 4. Backlog e roadmap

Estimativas da especificação. "Delta" são ajustes que a demonstração revelou além do texto do Word.

### Entrega 1: Custódias (Central) · pronta em 11/11/2026

| Item da especificação | Horas | Inclui |
|---|---|---|
| Cadastros de apoio | 12 | Regiões, hospitais e fóruns, policial no PJES (plantão, serviço ordinário da Central, telefone). O setor ficou como texto livre na custódia, como no legado (419 grafias diferentes) |
| Cadastro de detentos | 4 | Prontuário, nome, unidade; cadastro manual ao registrar a custódia. Falta a busca no CIAB (decisão 2) |
| Gestão de custódias | 15 | Internação, setor, alta, óbito, alvará, domiciliar, transferência, reabertura e correção com motivo, linha do tempo. Setor pelo policial escalado entra com o portal; policiais escalados por custodiado, com a escala |
| Bloqueio de policiais | 4 | Motivo, início e dias, fim automático, liberação antecipada com motivo, histórico com nome e filtro por período. O bloqueio automático por falta entra com a escala |

### Entrega 2: Escala (núcleo) · pronta em 11/11/2026

| Item | Horas | Inclui |
|---|---|---|
| Disponibilidade de datas | 4 | Até 30 dias, turnos, regiões ou fórum, registro com data e hora |
| Motor de escala | 8 | Ranking do mês, teto de 10, filtros de plantão (com diarista) e região, bloqueio, 2 + 2 por custodiado com terceiro autorizado |
| Ativação e publicação | 4 | Por tipo e data, **escala publicada congelada**, despublicar, vagas emergenciais |
| Substituição e falta (delta) | (no motor) | Substituído e faltou sem apagar, fora do pagamento, bloqueio automático de 15 dias |

### Entrega 3: Portal do policial e unidades · pronta em 11/11/2026

| Item | Horas | Inclui |
|---|---|---|
| Portal do policial | 8 | Minhas escalas, lançar datas, assumir vaga emergencial, informar setor, extrato do mês; pensado para celular |
| Reforços | 4 | Lançamento pelo supervisor, tipo, motivo, baixa na cota |
| Cotas mensais | 8 | Por unidade e mês, saldo, realizadas, teto mensal da SEAP |
| Perfis e menus por papel | 6 | Administrador, operador, supervisor (escopo da unidade), policial |

### Entrega 4: Relatórios e comunicação · pronta em 11/11/2026

| Item | Horas | Inclui |
|---|---|---|
| Consultas e relatórios | 20 | Escala diária em PDF, relatórios mensais em Excel (completo/pagamento, financeiro, cotas), consulta por prontuário e período, painéis |
| Avisos e mensagens | 4 | Mural com filtro por período |
| Sobreaviso | 4 | Plantão da Central e ocorrências, com relatório |
| Fiscalização | 4 | Fiscais por data e resultado |

### Entrega 5: Migração e corte

| Item | Horas | Inclui |
|---|---|---|
| Engenharia reversa | 8 | Concluída: estrutura, dados, códigos e de-para em [MIGRACAO.md](MIGRACAO.md) |
| Migração de dados | 15 | Policiais (ver abaixo), custodiados e histórico, escalas, cotas, bloqueios e avisos, com conferência de totais por mês |

**Policiais fora da Carteira (levantado em 11/11/2026, leitura em produção):** dos 1.686 policiais com PJES em 2026, só
883 estão no cadastro de policiais da Carteira. Outros 514 existem em `comum.servidor` (vindos das Diárias) e 289 não
existem. Por isso, policial no PJES é quem está na Carteira **ou** tem cadastro em `pjes.policial`. A migração cria esse
cadastro a partir do `login` do legado (CPF, matrícula, nascimento, plantão), ligando ao servidor existente pela matrícula
ou criando o servidor. A Central também pode incluir um servidor manualmente (tela de policiais). Na Carteira de
produção, os 1.458 policiais ligados têm CPF, matrícula e data de nascimento: o primeiro acesso funciona para todos eles.

Corte recomendado: **na virada de um mês**, depois da homologação com dados migrados, para que o relatório de
pagamento de um mês saia inteiro de um só sistema. Até lá o legado segue em uso e cada entrega é homologada num
ambiente com cópia dos dados.

### Fora do escopo do Word (pedidos da demonstração, a orçar se a SEAP quiser)

- Integração com a GGP (férias, licenças, afastamentos) para alertar ao escalar e tirar do pagamento.
- Integração com o CIAB, se exigir mais do que uma consulta simples por prontuário.
- Envio de avisos e escalas para o WhatsApp.
- Plantão da Central no início do portal, com telefone.

## 5. Decisões pendentes

| # | Decisão | Quem | Recomendação |
|---|---|---|---|
| 1 | ~~Como os policiais entram no portal~~ | Equipe e SEAP | **Adotado**: credencial própria do PJES (`pjes.acesso_policial`, PBKDF2), primeiro acesso por CPF, matrícula e data de nascimento do cadastro da Carteira. Falta conferir quantos policiais têm data de nascimento na Carteira de produção |
| 2 | Acesso ao CIAB para buscar o preso pelo prontuário | SEAP/GTI | Saber se há API ou leitura do banco; até lá, cadastro manual |
| 3 | Regra exata do ranking: contar todos os tipos de PJES ou só custódia e apresentação? Teto de 10 por mês vale para todos? | Central de Custódia | Configurável em `Pjes:RankingContaReforco` e `Pjes:TetoPolicialMes` (hoje: conta tudo, teto 10 só avisa). Confirmar com o Antônio Sales |
| 4 | Códigos de situação 4 e 5 da custódia e ordem dos plantões em `login.escala` | Central | Confirmar com 2 ou 3 casos reais |
| 5 | Tabela de locais do legado (hospitais, fóruns e unidades, 205 ids): não está em nenhum banco que o usuário de leitura acessa | Diogo/GTI | Pedir exportação ou grant (decisão A de [MIGRACAO.md](MIGRACAO.md)) |
| 6 | Policiais da Central em serviço ordinário: marcar no cadastro do policial para não entrar no pagamento | Central | Sim, no lugar das matrículas fictícias |
| 7 | Data de corte | SEAP | Virada de mês, após homologação |

## 6. Regras ajustáveis (appsettings, seção `Pjes`)

| Chave | Padrão | O que controla |
|---|---|---|
| `DiasDisponibilidade` | 30 | Até quantos dias à frente o policial lança datas |
| `PoliciaisPorTurnoCustodia` | 2 | Policiais por turno numa custódia; acima disso a Central autoriza com motivo |
| `TetoPolicialMes` | 10 | PJES por policial no mês; acima disso a lista de candidatos avisa ("no teto") |
| `RankingContaReforco` | true | Se o ranking do mês conta também os reforços |
| `DiasBloqueioFalta` | 15 | Bloqueio automático por falta sem justificativa (começa no dia seguinte à falta) |
| `TetoSeapPadrao` | 5280 | Teto de PJES da SEAP quando o mês não tem teto próprio definido em Cotas e teto |
