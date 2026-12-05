#!/usr/bin/env bash
set -euo pipefail

ROOT_DIR="$(cd "$(dirname "$0")/.." && pwd)"
OUT_DIR="${TLS_CERTS_PATH:-$ROOT_DIR/.docker/certs}"
HOST_NAME=""
SERVER_IP=""

while [[ $# -gt 0 ]]; do
  case "$1" in
    --host) HOST_NAME="$2"; shift 2 ;;
    --ip) SERVER_IP="$2"; shift 2 ;;
    --out) OUT_DIR="$2"; shift 2 ;;
    --force) FORCE=1; shift ;;
    *) echo "Uso: $0 [--host <dominio>] [--ip <ip>] [--out <dir>] [--force]" >&2; exit 2 ;;
  esac
done

mkdir -p "$OUT_DIR"
if [ -f "$OUT_DIR/server.crt" ] && [ -f "$OUT_DIR/server.key" ] && [ "${FORCE:-0}" != "1" ]; then
  printf 'Certificados existentes conservados en %s (FORCE=1 o --force para regenerar).\n' "$OUT_DIR"
  exit 0
fi

SANS="DNS:localhost,IP:127.0.0.1"
CN="localhost"
if [ -n "$HOST_NAME" ] && [ "$HOST_NAME" != "localhost" ]; then
  SANS="${SANS},DNS:${HOST_NAME}"
  CN="$HOST_NAME"
fi
if [ -n "$SERVER_IP" ] && [ "$SERVER_IP" != "127.0.0.1" ]; then
  SANS="${SANS},IP:${SERVER_IP}"
  [ "$CN" = "localhost" ] && CN="$SERVER_IP"
fi

openssl req -x509 -nodes -days 365 -newkey rsa:2048 \
  -keyout "$OUT_DIR/server.key" -out "$OUT_DIR/server.crt" \
  -subj "/CN=$CN" \
  -addext "subjectAltName=$SANS"

printf 'Certificados TLS generados en %s (CN=%s, SAN=%s).\n' "$OUT_DIR" "$CN" "$SANS"
