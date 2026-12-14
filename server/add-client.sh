#!/usr/bin/env bash
set -euo pipefail

IFS=$'\n\t'

readonly WG_IFACE="wg0"
readonly WG_CONFIG="/etc/wireguard/wg0.conf"
readonly ENDPOINT_FILE="/etc/wireguard/wgnest-endpoint"
readonly WG_LISTEN_PORT="51820"
readonly WG_SUBNET_PREFIX="10.8.0."
readonly WG_DNS_DEFAULT="1.1.1.1"

ENDPOINT="${WG_ENDPOINT:-}"
DNS="${WG_DNS:-$WG_DNS_DEFAULT}"
CLIENT_NAME=""

usage() {
  cat <<'EOF'
Usage: sudo bash add-client.sh CLIENT_NAME [options]

Options:
  --endpoint HOST[:PORT]  Public server endpoint (default: /etc/wireguard/wgnest-endpoint)
  --dns ADDRESS           DNS server written to the client config (default: 1.1.1.1)
  -h, --help              Show this help.

Environment:
  WG_ENDPOINT             Same as --endpoint.
  WG_DNS                  Same as --dns.

The generated client configuration is written to stdout. All status messages go
to stderr, so `sudo bash add-client.sh alice > alice.conf` produces a clean file.
EOF
}

die() {
  printf 'error: %s\n' "$*" >&2
  exit 1
}

log() {
  printf '==> %s\n' "$*" >&2
}

require_root() {
  if (( EUID != 0 )); then
    die "run this script as root (sudo bash add-client.sh alice)"
  fi
}

parse_args() {
  while (( $# > 0 )); do
    case "$1" in
      --endpoint)
        (( $# >= 2 )) || die "--endpoint requires a value"
        ENDPOINT="$2"
        shift
        ;;
      --endpoint=*)
        ENDPOINT="${1#*=}"
        ;;
      --dns)
        (( $# >= 2 )) || die "--dns requires a value"
        DNS="$2"
        shift
        ;;
      --dns=*)
        DNS="${1#*=}"
        ;;
      -h|--help)
        usage
        exit 0
        ;;
      -*)
        die "unknown option: $1"
        ;;
      *)
        if [[ -n "$CLIENT_NAME" ]]; then
          die "only one client name is allowed"
        fi
        CLIENT_NAME="$1"
        ;;
    esac
    shift
  done

  [[ -n "$CLIENT_NAME" ]] || die "client name is required"
  [[ "$CLIENT_NAME" =~ ^[A-Za-z0-9_.-]+$ ]] || die "client name may contain only letters, digits, dot, underscore, and dash"
  [[ -n "$DNS" ]] || die "DNS must not be empty"
  [[ "$DNS" != *[[:space:]]* ]] || die "DNS must not contain whitespace"
}

normalize_endpoint() {
  local value="$1"
  if [[ "$value" != *:* ]]; then
    value="${value}:${WG_LISTEN_PORT}"
  fi
  printf '%s\n' "$value"
}

extract_private_key() {
  awk '
    /^[[:space:]]*PrivateKey[[:space:]]*=/ {
      key = $0
      sub(/^[^=]*=[[:space:]]*/, "", key)
      sub(/[[:space:]]+$/, "", key)
      print key
      exit
    }
  ' "$1"
}

find_next_address() {
  local used_hosts
  local octet
  local candidate

  used_hosts="$(grep -oE '10\.8\.0\.[0-9]{1,3}/32' "$WG_CONFIG" || true)"
  for octet in $(seq 2 254); do
    candidate="${WG_SUBNET_PREFIX}${octet}/32"
    if ! grep -Fxq "$candidate" <<<"$used_hosts"; then
      printf '%s\n' "$candidate"
      return 0
    fi
  done
  return 1
}

reload_interface() {
  local stripped
  stripped="$(mktemp)"

  if ! wg-quick strip "$WG_IFACE" >"$stripped"; then
    rm -f "$stripped"
    return 1
  fi

  if wg show "$WG_IFACE" >/dev/null 2>&1; then
    if ! wg syncconf "$WG_IFACE" "$stripped"; then
      rm -f "$stripped"
      return 1
    fi
  else
    if ! systemctl start "wg-quick@${WG_IFACE}.service"; then
      rm -f "$stripped"
      return 1
    fi
  fi

  rm -f "$stripped"
}

parse_args "$@"
require_root

[[ -s "$WG_CONFIG" ]] || die "$WG_CONFIG is missing; run setup-server.sh first"
command -v wg >/dev/null 2>&1 || die "wg is not installed"
command -v wg-quick >/dev/null 2>&1 || die "wg-quick is not installed"

if grep -Fxq "# client: ${CLIENT_NAME}" "$WG_CONFIG"; then
  die "client '${CLIENT_NAME}' already exists in $WG_CONFIG"
fi

if [[ -z "$ENDPOINT" && -r "$ENDPOINT_FILE" ]]; then
  ENDPOINT="$(<"$ENDPOINT_FILE")"
fi
if [[ -z "$ENDPOINT" ]]; then
  command -v curl >/dev/null 2>&1 || die "endpoint is unknown; pass --endpoint HOST[:PORT]"
  ENDPOINT="$(curl -4fsS --max-time 10 https://api.ipify.org || true)"
fi
[[ -n "$ENDPOINT" ]] || die "could not determine the endpoint; pass --endpoint HOST[:PORT]"
[[ "$ENDPOINT" != *[[:space:]]* ]] || die "endpoint must not contain whitespace"
ENDPOINT="$(normalize_endpoint "$ENDPOINT")"

next_address="$(find_next_address)" || die "no free address remains in 10.8.0.0/24"

server_private_key="$(extract_private_key "$WG_CONFIG")"
[[ -n "$server_private_key" ]] || die "could not read PrivateKey from $WG_CONFIG"
server_public_key="$(printf '%s\n' "$server_private_key" | wg pubkey)"

client_private_key="$(wg genkey)"
[[ -n "$client_private_key" ]] || die "failed to generate the client private key"
client_public_key="$(printf '%s\n' "$client_private_key" | wg pubkey)"

tmp="$(mktemp "${WG_CONFIG}.tmp.XXXXXX")"
backup="$(mktemp "${WG_CONFIG}.bak.XXXXXX")"
cleanup() {
  rm -f "$tmp" "$backup"
}
trap cleanup EXIT

cp -p "$WG_CONFIG" "$tmp"
cp -p "$WG_CONFIG" "$backup"

{
  printf '\n[Peer]\n'
  printf '# client: %s\n' "$CLIENT_NAME"
  printf 'PublicKey = %s\n' "$client_public_key"
  printf 'AllowedIPs = %s\n' "$next_address"
} >>"$tmp"

chmod 0600 "$tmp"
mv -f "$tmp" "$WG_CONFIG"

log "reloading ${WG_IFACE} with the new peer"
if ! reload_interface; then
  cp -p "$backup" "$WG_CONFIG"
  chmod 0600 "$WG_CONFIG"
  reload_interface || true
  die "failed to reload $WG_IFACE; $WG_CONFIG was restored"
fi

trap - EXIT
rm -f "$backup"

log "added client '${CLIENT_NAME}' at ${next_address}"

cat <<EOF
[Interface]
PrivateKey = ${client_private_key}
Address = ${next_address}
DNS = ${DNS}

[Peer]
PublicKey = ${server_public_key}
AllowedIPs = 0.0.0.0/0
Endpoint = ${ENDPOINT}
PersistentKeepalive = 25
EOF
