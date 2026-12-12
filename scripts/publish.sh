#!/usr/bin/env bash
set -euo pipefail

# Empacota Slopia.Server e Slopia.Client em binários self-contained para Linux (linux-x64) e Windows (win-x64).
# Uso:
#   ./scripts/publish.sh
#   ./scripts/publish.sh linux-x64

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
PUBLISH_ROOT="${REPO_ROOT}/publish"
CONFIGURATION="${CONFIGURATION:-Release}"
SELF_CONTAINED="${SELF_CONTAINED:-true}"

if [ "$#" -gt 0 ]; then
  RUNTIMES=("$@")
else
  RUNTIMES=("linux-x64" "win-x64")
fi

echo "=== Slopia Cross-Platform Packager (${CONFIGURATION} | self-contained=${SELF_CONTAINED}) ==="

for rid in "${RUNTIMES[@]}"; do
  SERVER_OUT="${PUBLISH_ROOT}/${rid}/slopia-server"
  CLIENT_OUT="${PUBLISH_ROOT}/${rid}/slopia-client"

  echo ""
  echo "[1/2] Publicando Slopia.Server (${rid}) -> ${SERVER_OUT}"
  dotnet publish "${REPO_ROOT}/src/Slopia.Server/Slopia.Server.csproj" \
    -c "${CONFIGURATION}" -r "${rid}" --self-contained "${SELF_CONTAINED}" \
    -p:PublishSingleFile=false -o "${SERVER_OUT}"

  echo "[2/2] Publicando Slopia.Client (${rid}) -> ${CLIENT_OUT}"
  dotnet publish "${REPO_ROOT}/src/Slopia.Client/Slopia.Client.csproj" \
    -c "${CONFIGURATION}" -r "${rid}" --self-contained "${SELF_CONTAINED}" \
    -p:PublishSingleFile=false -o "${CLIENT_OUT}"
done

echo ""
echo "Empacotamento concluído com sucesso em: ${PUBLISH_ROOT}"
