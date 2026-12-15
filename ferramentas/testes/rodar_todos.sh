#!/usr/bin/env bash
# Recria o banco de teste (carteira_e2e no Postgres do docker-compose), sobe as APIs das Diárias (5244) e do PJES
# (5245) e roda as duas baterias de teste. A das Diárias vem primeiro: ela sincroniza os policiais usados pelo PJES.
#   ferramentas/testes/rodar_todos.sh        (compila antes; a saída das APIs fica em $TMPDIR/seap_e2e_*.log)
set -uo pipefail
RAIZ="$(cd "$(dirname "$0")/../.." && pwd)"
CS="Host=localhost;Port=55432;Database=carteira_e2e;Username=carteira_usr;Password=dev_local_123"
LOGS="${TMPDIR:-/tmp}"
cd "$RAIZ"
dotnet build DiariasSeap.sln -v q 2>&1 | grep -E " error |Build succeeded" | sort -u
pkill -f "DiariasSeap.Api.dll|PjesSeap.Api.dll" 2>/dev/null; sleep 1
docker exec diarias-postgres psql -U carteira_usr -d carteira -qc "DROP DATABASE IF EXISTS carteira_e2e WITH (FORCE)" -c "CREATE DATABASE carteira_e2e" || exit 1
for f in 00_carteira_install.sql 01_dados_ficticios.sql; do
  docker exec -i diarias-postgres psql -U carteira_usr -d carteira_e2e -q -v ON_ERROR_STOP=1 < "database/dev/$f" >/dev/null 2>&1 || { echo "FALHA ao carregar $f"; exit 1; }
done

subir() { # projeto porta
  local log="$LOGS/seap_e2e_$1.log"
  (cd "src/$1" && ConnectionStrings__DefaultConnection="$CS" ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://localhost:$2" \
    nohup dotnet "bin/Debug/net10.0/$1.dll" > "$log" 2>&1 &)
  for _ in $(seq 120); do grep -q "Now listening\|Unhandled" "$log" 2>/dev/null && break; sleep 1; done
  grep -q "Now listening" "$log" || { echo "API $1 não subiu (veja $log)"; exit 1; }
}
subir DiariasSeap.Api 5244
subir PjesSeap.Api 5245

falhou=0
for t in e2e_api.py e2e_pjes.py; do
  echo "== $t"
  python3 -u "ferramentas/testes/$t" > "$LOGS/seap_$t.out" 2>&1 || falhou=1
  grep -v "^PASS" "$LOGS/seap_$t.out"; echo "   $(grep -c '^PASS' "$LOGS/seap_$t.out") testes passaram"
done
for p in DiariasSeap.Api PjesSeap.Api; do
  n=$(grep -c "fail:" "$LOGS/seap_e2e_$p.log"); [ "$n" -gt 0 ] && { echo "!! $n erros no log de $p ($LOGS/seap_e2e_$p.log)"; falhou=1; }
done
pkill -f "DiariasSeap.Api.dll|PjesSeap.Api.dll"
exit $falhou
