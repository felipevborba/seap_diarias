#!/usr/bin/env bash
# Monta o pacote da migração para rodar no servidor (deploy/migracao/enviar.sh):
#   deploy/migracao/empacotar.sh diarias <pasta da extração>/dados
#   deploy/migracao/empacotar.sh pjes    <pasta da extração>/dados
# Leva o migrador (Linux, arquivo único) e só as tabelas do legado que ele lê.
set -euo pipefail
RAIZ="$(cd "$(dirname "$0")/../.." && pwd)"
SISTEMA="${1:?Informe diarias ou pjes}"
DADOS="$(cd "${2:?Informe a pasta dados da extração}" && pwd)"
case "$SISTEMA" in
  diarias) PROJETO=DiariasSeap.Migracao; TABELAS="diaria servidor servidor_1 servidor_antigo consultamatricula usuarios" ;;
  pjes)    PROJETO=PjesSeap.Migracao; TABELAS="controle controle_copy custodia custodia_old login datas_disp datas_disp_2025 datas_disp_antes_2025 datas_disp_07_01_2025 datas_disp_11_204 bloqueios cotas aviso sobreaviso fiscalizacao" ;;
  *) echo "Sistema inválido: $SISTEMA"; exit 2 ;;
esac
SAIDA="$RAIZ/../publish/migracao-$SISTEMA"
TMP="$(mktemp -d -t migracao-$SISTEMA)"
trap 'rm -rf "$TMP"' EXIT
mkdir -p "$TMP/app/dados" "$SAIDA"
dotnet publish "$RAIZ/src/$PROJETO/$PROJETO.csproj" -c Release -r linux-x64 --self-contained true -p:PublishSingleFile=true -p:BuildSpa=false \
  -o "$TMP/app" -v q | grep -E " error " || true
rm -f "$TMP/app"/*.pdb "$TMP/app/appsettings.Development.json"
[ -x "$TMP/app/$PROJETO" ] || { echo "Falha ao publicar $PROJETO"; exit 1; }
for t in $TABELAS; do
  [ -f "$DADOS/$t.jsonl" ] || { echo "Falta $t.jsonl em $DADOS"; exit 1; }
  cp "$DADOS/$t.jsonl" "$TMP/app/dados/"
done
echo "$PROJETO" > "$TMP/app/MIGRADOR"
cp "$RAIZ/deploy/migracao/rodar.sh" "$TMP/"
COPYFILE_DISABLE=1 tar --no-xattrs -czf "$SAIDA/pacote.tgz" -C "$TMP/app" . -C "$TMP" rodar.sh
echo "Pacote: $SAIDA/pacote.tgz ($(du -h "$SAIDA/pacote.tgz" | cut -f1)) · extração: $DADOS"
