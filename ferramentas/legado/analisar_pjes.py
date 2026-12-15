"""Análise da extração do PJES legado (MySQL diarias_seres) antes da migração. Só lê arquivos; não acessa banco.

Uso: python3 ferramentas/legado/analisar_pjes.py <pasta da extração>/dados [<arquivo de matrículas do cadastro novo>]

O segundo argumento é opcional: um arquivo "matricula|matricula_antiga|t/f (tem Carteira)" por linha, exportado de
comum.servidor, para medir quantos policiais do legado já existem no cadastro novo.
Gera um relatório em texto na saída padrão e TSVs de pendências ao lado da extração (pasta analise_pjes/).
"""
import collections as C
import datetime as D
import json
import os
import re
import sys

dados = sys.argv[1]
saida = os.path.join(os.path.dirname(dados.rstrip('/')), 'analise_pjes')
os.makedirs(saida, exist_ok=True)


def ler(t):
    p = os.path.join(dados, t + '.jsonl')
    return [json.loads(l) for l in open(p, encoding='utf-8')] if os.path.exists(p) else []


def corrigir(s):
    """Texto gravado em UTF-8 e lido como latin1 no legado ("CustÃ³dia" -> "Custódia")."""
    if not isinstance(s, str) or 'Ã' not in s and 'Â' not in s:
        return s
    try:
        return s.encode('latin1').decode('utf8')
    except (UnicodeEncodeError, UnicodeDecodeError):
        return s


def data_br(s):
    for f in ('%d/%m/%Y', '%d-%m-%Y', '%d.%m.%Y', '%Y-%m-%d'):
        try:
            return D.datetime.strptime((s or '').strip()[:10], f).date()
        except ValueError:
            pass
    return None


def tsv(nome, cab, linhas):
    with open(os.path.join(saida, nome), 'w', encoding='utf-8') as f:
        f.write('\t'.join(cab) + '\n')
        for l in linhas:
            f.write('\t'.join(str(x) for x in l) + '\n')


digitos = lambda s: re.sub(r'\D', '', s or '')
print(f'# Análise do PJES legado ({dados})\n')

controle = ler('controle') + ler('controle_copy')
vistos = set()
controle = [r for r in controle if not (r['id'] in vistos or vistos.add(r['id']))]
custodias = ler('custodia') + ler('custodia_old')
login = ler('login')
TIPOS = {'1': 'REFORCO', '2': 'CUSTODIA', '3': 'APRESENTACAO'}

# ---- escala
datas = [data_br(r['data']) for r in controle]
validas = [d for d in datas if d]
print(f'Escala (controle + controle_copy, sem repetir id): {len(controle)} linhas, {len(controle) - len(validas)} sem data válida, '
      f'de {min(validas)} a {max(validas)}')
vig = [r for r in controle if r['ativo'] == '0']
print(f'  ativo=0 (vigente): {len(vig)} · ativo=1 (desativada → CANCELADO): {len(controle) - len(vig)}')
por_mes = C.Counter(data_br(r['data']).strftime('%Y-%m') for r in vig if data_br(r['data']))
print('  vigentes por mês (últimos 12):', ', '.join(f'{m}: {por_mes[m]}' for m in sorted(por_mes)[-12:]))
print('  por tipo:', dict(C.Counter(TIPOS.get(r['tipo_id'], r['tipo_id']) for r in vig)), '· emergenciais:', sum(r['emergencial'] == '1' for r in vig))
dup = C.Counter((r['matricula'], r['data'], r['turno_id']) for r in vig)
repetidas = [(k, n) for k, n in dup.items() if n > 1]
print(f'  mesmo policial, data e turno mais de uma vez (vigentes): {sum(n - 1 for _, n in repetidas)} → migrar uma e relatar o resto')
tsv('escala_repetida.tsv', ['matricula', 'data', 'turno', 'vezes'], [(m, d, t, n) for (m, d, t), n in repetidas])

# ---- locais (a tabela de locais do legado não é acessível: ids sem nome)
uso = C.defaultdict(C.Counter)
for r in controle:
    uso[r['unidade_id']][TIPOS.get(r['tipo_id'], r['tipo_id'])] += 1
for r in custodias:
    uso[r['unidade_id']]['CUSTODIA_CADASTRO'] += 1
print(f'\nLocais referenciados (unidade_id): {len(uso)} ids · com custódia: {sum("CUSTODIA" in c or "CUSTODIA_CADASTRO" in c for c in uso.values())} · '
      f'com apresentação: {sum("APRESENTACAO" in c for c in uso.values())} · só reforço (unidades prisionais): '
      f'{sum(set(c) == {"REFORCO"} for c in uso.values())}')
tsv('locais_sem_nome.tsv', ['unidade_id', 'usos'], sorted(((i, dict(c)) for i, c in uso.items()), key=lambda x: -sum(x[1].values())))

# ---- custódias e detentos
padrao = re.compile(r'^\s*(\d+)\s*-\s*(.+?)\s*\((.+?)\)\s*$')
sem_formato = [r for r in custodias if not padrao.match(corrigir(r['detento']) or '')]
SITUACOES = {'0': 'INTERNADO', '8': 'ALTA', '2': 'OBITO', '4': '? (ALVARA/DOMICILIAR)', '5': '? (ALVARA/DOMICILIAR)'}
print(f'\nCustódias (custodia + custodia_old): {len(custodias)} · detento fora do formato "prontuário-NOME(UNIDADE)": {len(sem_formato)}')
print('  situações:', dict(C.Counter(SITUACOES.get(r['situacao'], r['situacao']) for r in custodias)))
print('  setores com codificação quebrada (corrigível):', sum('Ã' in (r['setor'] or '') for r in custodias))
tsv('detentos_fora_do_formato.tsv', ['id', 'detento'], [(r['id'], corrigir(r['detento'])) for r in sem_formato])

# ---- policiais
cadastro = {}
if len(sys.argv) > 2:
    for l in open(sys.argv[2], encoding='utf-8'):
        p = l.strip().split('|')
        if len(p) >= 3:
            for m in p[:2]:
                if m:
                    cadastro.setdefault(digitos(m), p[2] == 't')
mats = {r['matricula'] for r in controle if r['matricula'] not in ('', '0')}
por_login = {}
for r in login:
    for m in (r['login'], r['login3']):
        if digitos(m):
            por_login.setdefault(digitos(m), r)
sem_login = sorted(m for m in mats if m not in por_login and m[:-2] not in por_login)
nasc = C.Counter('ok' if data_br(r['nascimento']) else 'vazio/inválido' for r in login)
print(f'\nPoliciais: {len(login)} no login do legado · CPF com 11 dígitos: {sum(len(digitos(r["cpf"])) == 11 for r in login)} · nascimento: {dict(nasc)}')
print(f'  matrículas na escala: {len(mats)} · sem login correspondente: {len(sem_login)}')
print('  plantão (login.escala, a confirmar 0=diarista?):', dict(C.Counter(r['escala'] for r in login)), '· perfil (funcao):', dict(C.Counter(r['funcao'] for r in login)))
tsv('matriculas_sem_login.tsv', ['matricula'], [(m,) for m in sem_login])
if cadastro:
    def onde(m):
        for v in (m, m[:-2], m + '01'):
            if v in cadastro:
                return 'Carteira' if cadastro[v] else 'só servidor'
        return 'não encontrado'
    ano = max(validas).year
    recentes = {r['matricula'] for r in vig if (data_br(r['data']) or D.date.min).year == ano}
    c = C.Counter(onde(digitos(m)) for m in recentes)
    print(f'  policiais com PJES em {ano} no cadastro novo: {dict(c)}')

# ---- demais
bloqueios = ler('bloqueios')
absurdos = [r for r in bloqueios if int(r['dias'] or 0) > 3650]
print(f'\nBloqueios: {len(bloqueios)} · com mais de 10 anos (migrar até 31/12/2099 e relatar): {len(absurdos)}')
tsv('bloqueios_longos.tsv', ['id', 'matricula', 'dias', 'motivo'], [(r['id'], r['matricula'], r['dias'], corrigir(r['descricao'])[:120]) for r in absurdos])
cotas = ler('cotas')
print(f'Cotas: {len(cotas)} linhas de {min(cotas, key=lambda r: r["mesano"][-4:] + r["mesano"][:2])["mesano"]} a '
      f'{max(cotas, key=lambda r: r["mesano"][-4:] + r["mesano"][:2])["mesano"]}, {len({r["unidade_id"] for r in cotas})} unidades')
disp = ler('datas_disp') + ler('datas_disp_2025') + ler('datas_disp_antes_2025') + ler('datas_disp_07_01_2025') + ler('datas_disp_11_204')
dd = [data_br(r['data']) for r in disp]
print(f'Disponibilidades (datas_disp + cópias): {len(disp)} linhas' + (f', de {min(d for d in dd if d)} a {max(d for d in dd if d)}' if disp else ''))
avisos = ler('aviso')
print(f'Avisos: {len(avisos)} · sobreaviso: {len(ler("sobreaviso"))} · fiscalização: {len(ler("fiscalizacao"))}')
print(f'\nPendências em {saida}/')
