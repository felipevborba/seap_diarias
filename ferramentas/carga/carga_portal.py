"""Teste de carga do portal do PJES: reproduz o pico das 16h, quando a escala do dia seguinte é publicada e os
policiais entram juntos para conferir (pedido #4 do Antonio, ~1.700 policiais).

Cada policial virtual faz o que o portal faz ao abrir: login, início, informativo do mês, vagas e escala publicada
de amanhã. Depois repete início e escala algumas vezes (quem volta para conferir). Usa só a biblioteca padrão.

Uso:
  python3 ferramentas/carga/carga_portal.py --url https://homologacao:4445 --contas contas.csv [--usuarios 1700]
         [--rampa 120] [--repeticoes 2] [--paralelo 300]

  contas.csv: uma conta do portal por linha, "cpf;senha". Com menos contas que usuários, as contas são reusadas
  (cada usuário virtual faz o próprio login e recebe o próprio token).

Atenção:
- Rode contra a HOMOLOGAÇÃO, nunca contra a produção.
- O limite de logins do portal por IP (LimitesPorIp:LoginPortal, padrão 120/min) vale também para este script, que
  sai de um IP só. Para medir o servidor, suba a homologação com LimitesPorIp__LoginPortal=100000; para conferir o
  limite, rode com o padrão e veja a contagem de 429.
"""
import argparse, json, random, statistics, sys, threading, time, urllib.error, urllib.request
from collections import defaultdict
from concurrent.futures import ThreadPoolExecutor
from datetime import date, timedelta

ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
ap.add_argument("--url", required=True)
ap.add_argument("--contas", required=True, help="arquivo cpf;senha")
ap.add_argument("--usuarios", type=int, default=1700)
ap.add_argument("--rampa", type=float, default=120, help="segundos para todos os usuários começarem")
ap.add_argument("--repeticoes", type=int, default=2, help="vezes que cada um volta a conferir (5 a 30 s depois)")
ap.add_argument("--paralelo", type=int, default=600, help="usuários ativos ao mesmo tempo no máximo")
a = ap.parse_args()

contas = [l.strip().split(";", 1) for l in open(a.contas, encoding="utf-8") if ";" in l]
if not contas: sys.exit("Nenhuma conta em " + a.contas)
amanha = (date.today() + timedelta(days=1)).isoformat()
mes = date.today().replace(day=1).isoformat()
tempos, erros, trava = defaultdict(list), defaultdict(lambda: defaultdict(int)), threading.Lock()

def chamar(nome, metodo, caminho, corpo=None, tok=None):
    req = urllib.request.Request(a.url.rstrip("/") + caminho, method=metodo, data=json.dumps(corpo).encode() if corpo else None,
                                 headers={"Content-Type": "application/json", "Accept-Encoding": "gzip, br",
                                          **({"Authorization": "Bearer " + tok} if tok else {})})
    t0 = time.perf_counter(); status, dados = 0, None
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            status, corpo_r = r.status, r.read()
            # Só o login (POST, nunca comprimido) precisa do corpo: o token.
            if r.headers.get("Content-Encoding") is None and corpo_r: dados = json.loads(corpo_r)
    except urllib.error.HTTPError as e: status = e.code
    except Exception as e: status = type(e).__name__
    ms = (time.perf_counter() - t0) * 1000
    with trava:
        tempos[nome].append(ms)
        if status != 200: erros[nome][status] += 1
    return status, dados

def usuario(i):
    # Hora marcada de início (não um atraso relativo): a rampa vale mesmo quando todas as conexões estão ocupadas.
    time.sleep(max(0, INICIO + a.rampa * i / max(a.usuarios, 1) - time.time()))
    cpf, senha = contas[i % len(contas)]
    s, r = chamar("login", "POST", "/api/portal/login", {"cpf": cpf, "senha": senha})
    if s != 200 or not r: return
    tok = r["data"]["token"]
    chamar("inicio", "GET", "/api/portal/inicio", tok=tok)
    chamar("informativo", "GET", f"/api/portal/informativo?mes={mes}", tok=tok)
    chamar("vagas", "GET", "/api/portal/vagas", tok=tok)
    chamar("escala", "GET", f"/api/portal/escala-publicada?data={amanha}", tok=tok)
    for _ in range(a.repeticoes):
        time.sleep(random.uniform(5, 30))
        chamar("inicio", "GET", "/api/portal/inicio", tok=tok)
        chamar("escala", "GET", f"/api/portal/escala-publicada?data={amanha}", tok=tok)

print(f"{a.usuarios} usuários em {a.rampa:.0f}s, {len(contas)} conta(s), até {a.paralelo} simultâneos -> {a.url}")
t0 = INICIO = time.time()
with ThreadPoolExecutor(max_workers=a.paralelo) as ex: list(ex.map(usuario, range(a.usuarios)))
dur = time.time() - t0
total = sum(len(v) for v in tempos.values())
print(f"\n{total} requisições em {dur:.0f}s ({total / dur:.1f}/s)\n")
print(f"{'operação':<12}{'n':>7}{'média':>9}{'p50':>8}{'p95':>8}{'p99':>8}{'máx':>8}  erros")
for nome, v in tempos.items():
    v.sort(); q = lambda p: v[min(len(v) - 1, int(len(v) * p))]
    print(f"{nome:<12}{len(v):>7}{statistics.mean(v):>9.0f}{q(.5):>8.0f}{q(.95):>8.0f}{q(.99):>8.0f}{v[-1]:>8.0f}  {dict(erros[nome]) or '-'}")
print("\nTempos em ms. Meta para o pico: p95 da escala e do início abaixo de 2.000 ms, sem erros 5xx.")
sys.exit(1 if any(str(k).startswith("5") or not str(k).isdigit() for e in erros.values() for k in e) else 0)
