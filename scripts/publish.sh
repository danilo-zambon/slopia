#!/usr/bin/env bash
set -euo pipefail

# Empacota Slopia.Server e Slopia.Client em binários self-contained organizados:
# apenas o executável fica na raiz; todos os demais arquivos ficam em 'arquivos/'.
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

organize_folder() {
  local folder="$1"
  local exe_name="$2"
  mkdir -p "${folder}/arquivos"
  shopt -s dotglob nullglob
  for item in "${folder}"/*; do
    local base
    base="$(basename "${item}")"
    if [[ "${base}" == "${exe_name}" || "${base}" == "arquivos" ]]; then
      continue
    fi
    rm -rf "${folder}/arquivos/${base}"
    mv "${item}" "${folder}/arquivos/${base}"
  done
  shopt -u dotglob nullglob
}

echo "=== Slopia Cross-Platform Packager (${CONFIGURATION} | self-contained=${SELF_CONTAINED} | single-file=true) ==="

for rid in "${RUNTIMES[@]}"; do
  SERVER_OUT="${PUBLISH_ROOT}/${rid}/slopia-server"
  CLIENT_OUT="${PUBLISH_ROOT}/${rid}/slopia-client"
  EXT=""
  if [[ "${rid}" == win* ]]; then
    EXT=".exe"
  fi

  rm -rf "${SERVER_OUT}" "${CLIENT_OUT}"

  echo ""
  echo "[1/2] Publicando Slopia.Server (${rid}) -> ${SERVER_OUT}"
  dotnet publish "${REPO_ROOT}/src/Slopia.Server/Slopia.Server.csproj" \
    -c "${CONFIGURATION}" -r "${rid}" --self-contained "${SELF_CONTAINED}" \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
    -p:DebugType=None -p:DebugSymbols=false -o "${SERVER_OUT}"
  organize_folder "${SERVER_OUT}" "Slopia.Server${EXT}"

  echo "[2/2] Publicando Slopia.Client (${rid}) -> ${CLIENT_OUT}"
  dotnet publish "${REPO_ROOT}/src/Slopia.Client/Slopia.Client.csproj" \
    -c "${CONFIGURATION}" -r "${rid}" --self-contained "${SELF_CONTAINED}" \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true \
    -p:DebugType=None -p:DebugSymbols=false -o "${CLIENT_OUT}"
  organize_folder "${CLIENT_OUT}" "Slopia.Client${EXT}"
done

echo ""
echo "Empacotamento concluído com sucesso (executável na raiz + pasta 'arquivos/') em: ${PUBLISH_ROOT}"
