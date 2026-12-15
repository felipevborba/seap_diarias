# PJES: plano da migração do legado (Entrega 5)

Preparado em 11/11/2026 com a extração completa do MySQL `diarias_seres` (leitura apenas, sem senhas) e com o cadastro
de produção (`comum.servidor`, leitura apenas). Para refazer os números sobre uma extração nova:

```
python3 ferramentas/legado/analisar_pjes.py <extração>/dados [matriculas_do_cadastro_novo.txt]
```

As pendências saem em `<extração>/analise_pjes/*.tsv`.

## 1. O que existe no legado

| Dado | Origem no legado | Volume | Período |
|---|---|---|---|
| Escala | `controle` + `controle_copy` (sem repetir id) | 334.190 linhas (297.789 vigentes) | 22/05/2021 a 30/11/2026 |
| Disponibilidade | `datas_disp` + 4 cópias anuais | 832.151 linhas, 577.044 ids distintos, **201.564 lançamentos distintos** (as cópias se sobrepõem) | 21/05/2021 a 10/12/2026 |
| Custódias | `custodia` + `custodia_old` | 3.037 internações | 2021 a hoje |
| Policiais | `login` | 2.857 (2.747 com CPF válido) | — |
| Bloqueios | `bloqueios` | 960 | — |
| Cotas de reforço | `cotas` | 4.322 (87 unidades) | 04/2021 a 11/2026 |
| Avisos | `aviso` | 2.080 | 05/2021 a hoje |
| Sobreaviso / fiscalização | `sobreaviso` / `fiscalizacao` | 233 / 3 | uso esporádico |

Volume da escala vigente: de 4.800 a 5.700 PJES por mês, compatível com o teto de 5.280.

## 2. De-para

| Legado | Novo | Regras |
|---|---|---|
| `login` | `comum.servidor` + `pjes.policial` | Ligar ao servidor existente pela matrícula (com e sem o dígito do vínculo) e pelo CPF. Se não existir, criar o servidor (origem LEGADO). Plantão: `escala` 1–4 = A–D e 0 = diarista (a confirmar). Nome com "SERVICO ORDINARIO" ou matrícula fictícia da Central marca serviço ordinário. Senhas **não** migram: cada policial faz o primeiro acesso. |
| `login.funcao` 2/3 | `pjes.acesso_policial` perfil SUPERVISOR | Unidade do supervisor = lotação; a Central confirma depois. |
| `funcao` 4 (administrador) | `comum.usuario_perfil` (PJES, ADMIN) | Só para quem já é usuário da Carteira; os demais a Central cadastra. |
| `regiao` tipo 1 | `pjes.regiao` | Já carregadas com `legado_id` (Recife 15, Paulista/Olinda 3, Jaboatão/Prazeres 2, Moreno 22, Cabo 23, Interior 4). |
| `regiao` tipo 2 | `pjes.local` (FORUM) | Joana Bezerra 17 e Thomaz de Aquino 20 já carregados. Na escala, os fóruns aparecem como `unidade_id` 76 e 77. |
| `unidade_id` (205 ids) | `pjes.local` (HOSPITAL) ou `public.unidade` | **A tabela de locais do legado não é acessível ao usuário de leitura** (ver decisões). 138 ids têm custódia (hospitais), 65 só reforço (unidades prisionais). |
| `custodia.detento` "prontuário-NOME(UNIDADE)" | `pjes.detento` | 97% no formato; os 78 fora dele vão para relatório. Unidade pela sigla em `public.unidade`, ou texto. Nome completado por `siap_seres.detentos` (177 mil presos, parado desde 2020) quando faltar. |
| `custodia` | `pjes.custodia` + `custodia_evento` | Situação 0 internado, 8 alta, 2 óbito, 4 e 5 alvará/domiciliar (a confirmar), 1 (8 casos) a confirmar. `infosetor` e `infostatus` ("data : matrícula-nome") viram eventos da linha do tempo. Corrigir a codificação (781 setores). |
| `controle` | `pjes.escala` | tipo 1 reforço, 2 custódia, 3 apresentação; turno 1 dia, 2 noite; `emergencial`; `ativo` 0 = ESCALADO, 1 = CANCELADO (desativada). `id_custodia` liga à custódia. `tipo_reforco` 0/1/2 = OUTROS/APRESENTACAO/SAUDE. As 293 repetições (mesmo policial, data e turno) migram uma vez e vão para relatório. |
| `datas_disp` + cópias | `pjes.disponibilidade` | Unificar as cópias por policial, data, turno e tipo, ficando com o lançamento mais antigo (é a prova). Turno DIA/NOITE, tipo CUSTODIA/APRESENTACAO, região por nome, `datahoracadastro` vira `criado_em` (prova). `ativo` = 1 vira retirada. |
| `bloqueios` | `pjes.bloqueio` (origem LEGADO) | Fim = data + dias. Os 5 com mais de 10 anos (até 1 bilhão de dias) migram até 31/12/2099 e vão para relatório. |
| `cotas` | `pjes.cota` | `mesano` MM/AAAA, só reforço (custódia e apresentação são controladas pela Central). |
| `aviso` | `pjes.aviso` | `ativo` 1 = excluído. Corrigir a codificação. |
| `sobreaviso`, `fiscalizacao` | `pjes.sobreaviso`, escala FISCALIZACAO | Poucos registros; datas em formatos variados. |
| `cadpjes`, `cadpjesvaga`, `capsdatas`, `datas_recebidas`, `user`... | não migram | Sistema anterior, parado desde 2021. Ficam no backup do legado. |

## 3. Como a migração vai rodar

Mesmo modelo das Diárias, que já funcionou no corte de 03/11:

1. Extração do dia do corte (`ferramentas/legado/Extrator.java`, resistente a quedas da VPN).
2. Migrador em **ensaio** (executa tudo numa transação e desfaz), com conferência:
   - PJES vigentes por mês, por tipo e por policial, iguais ao legado;
   - custódias internadas no dia do corte iguais às do legado.
3. Ensaio no servidor da SEAP (`deploy/migracao`), como nas Diárias: a VPN não aguenta a gravação daqui.
4. Gravação com `--confirmar` **na virada do mês**, para que o relatório de pagamento do mês saia inteiro do sistema novo.
5. O legado fica só para consulta.

## 4. Decisões que bloqueiam a migração

| # | Decisão | Por quê | Recomendação |
|---|---|---|---|
| A | Acesso à tabela de locais (hospitais, fóruns e unidades) do legado | 205 ids da escala e das custódias sem nome. O usuário de leitura só enxerga `diarias_seres`, `diarias?seres`, `siap_seres` e outros, e a tabela não está em nenhum. | Pedir ao Diogo/GTI uma exportação (id, nome, sigla, tipo) ou o grant de leitura no banco do portal. Sem isso, os nomes teriam de ser reconstruídos à mão a partir das telas. |
| B | Primeiro acesso de quem não está na Carteira | Cerca de 790 dos policiais ativos não estão na Carteira, e o legado só tem data de nascimento válida para 321 dos 2.857. | (1) A Central gera, pela tela de policiais, um código de primeiro acesso com validade (CPF + matrícula + código). Ou (2) cadastrar esses policiais na Carteira, que é o cadastro oficial. |
| C | Ordem dos plantões em `login.escala` (0 a 4) | Define o filtro de folga | Conferir com 3 ou 4 policiais conhecidos |
| D | Situações 1, 4 e 5 da custódia | Alvará, domiciliar ou outra | Conferir com a Central com casos reais |
| E | Desde quando migrar a escala | O ranking e os relatórios só precisam do mês corrente; o histórico serve para consulta | Migrar tudo (2021 em diante): 334 mil linhas, sem impacto de desempenho |
| F | Data do corte | Pagamento mensal | Virada de mês, depois da homologação com os dados migrados |

## 5. Carga para homologação (recarga até o corte)

O legado segue em uso durante a homologação; a mesma migração é repetida sempre que for preciso, e a última, na virada
do mês, é o corte.

- **Movimento substituído** a cada carga (TRUNCATE): escala, publicações, disponibilidades, custódias e eventos,
  detentos, bloqueios, cotas, avisos e sobreaviso. O que for lançado no sistema novo nessas tabelas é descartado.
- **Cadastros preservados** (só entram os novos): locais, `pjes.policial`, `pjes.acesso_policial`, servidores.
  Renomear um hospital ou mudar o plantão sobrevive à recarga.
- Ids de custódia e escala = ids do legado, estáveis entre cargas.
- Locais sem nome (decisão A pendente) entram como "Hospital legado nº X (nome a confirmar)" / "Unidade legado nº X".
- O migrador aborta sem gravar se faltar qualquer tabela na pasta `--dados`.

Ensaio no espelho com a extração de 11/11/2026 13:16: legado 297.814 PJES vigentes = 297.495 gravados + 319
repetidos/não migrados (0,11%); 3.037 custódias (21 internadas); 200.580 disponibilidades; 942 bloqueios; 3.951 cotas;
2.081 avisos.

Pacote: `deploy/migracao/empacotar.sh pjes <extração>/dados` → `SISTEMA=pjes deploy/migracao/enviar.sh` (ensaio) →
`SISTEMA=pjes deploy/migracao/enviar.sh confirmar`.
