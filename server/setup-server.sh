#!/usr/bin/env bash
set -euo pipefail

IFS=$'\n\t'

readonly WG_IFACE="wg0"
readonly WG_SUBNET="10.8.0.0/24"
readonly WG_SERVER_ADDRESS="10.8.0.1/24"
readonly WG_LISTEN_PORT="51820"
readonly WG_DIR="/etc/wireguard"
readonly WG_CONFIG="${WG_DIR}/${WG_IFACE}.conf"
readonly KEY_DIR="${WG_DIR}/keys"
readonly SERVER_PRIVATE_KEY="${KEY_DIR}/server.key"
readonly SERVER_PUBLIC_KEY="${KEY_DIR}/server.pub"
readonly ENDPOINT_FILE="${WG_DIR}/wgnest-endpoint"
readonly FIREWALL_DIR="/etc/wgnest"
readonly FIREWALL_RULES="${FIREWALL_DIR}/firewall.nft"
readonly FIREWALL_SCRIPT="/usr/local/sbin/wgnest-firewall"
readonly FIREWALL_UNIT="/etc/systemd/system/wgnest-firewall.service"
readonly SYSCTL_FILE="/etc/sysctl.d/99-wgnest.conf"

DRY_RUN=0
WG_ENDPOINT="${WG_ENDPOINT:-}"
WG_WAN_IFACE="${WG_WAN_IFACE:-}"

usage() {
  cat <<'EOF'
Usage: sudo bash setup-server.sh [options]

Options:
  --dry-run                 Print commands and file contents without changing anything.
  --endpoint HOST[:PORT]    Public endpoint clients should connect to.
  --wan-interface IFACE     Outbound interface for NAT (default: default-route interface).
  -h, --help                Show this help.

Environment:
  WG_ENDPOINT               Same as --endpoint.
  WG_WAN_IFACE              Same as --wan-interface.

If --endpoint is omitted, the script tries https://api.ipify.org to discover the
public IPv4 address. Set the endpoint explicitly when DNS is not ready or the VPS
uses a NAT address that cannot be discovered automatically.
EOF
}

die() {
  printf 'error: %s\n' "$*" >&2
  exit 1
}

log() {
  printf '==> %s\n' "$*"
}

require_root() {
  if (( EUID != 0 )); then
    die "run this script as root (sudo bash setup-server.sh)"
  fi
}

parse_args() {
  while (( $# > 0 )); do
    case "$1" in
      --dry-run)
        DRY_RUN=1
        ;;
      --endpoint)
        (( $# >= 2 )) || die "--endpoint requires a value"
        WG_ENDPOINT="$2"
        shift
        ;;
      --endpoint=*)
        WG_ENDPOINT="${1#*=}"
        ;;
      --wan-interface)
        (( $# >= 2 )) || die "--wan-interface requires a value"
        WG_WAN_IFACE="$2"
        shift
        ;;
      --wan-interface=*)
        WG_WAN_IFACE="${1#*=}"
        ;;
      -h|--help)
        usage
        exit 0
        ;;
      *)
        die "unknown option: $1"
        ;;
    esac
    shift
  done
}

print_cmd() {
  printf '+ '
  printf '%q ' "$@"
  printf '\n'
}

run() {
  if (( DRY_RUN )); then
    print_cmd "$@"
  else
    "$@"
  fi
}

write_file() {
  local path="$1"
  local mode="$2"

  if (( DRY_RUN )); then
    printf '\n# write %s (mode %s)\n' "$path" "$mode"
    printf "tmp=\"\$(mktemp %q)\"\n" "${path}.tmp.XXXXXX"
    printf "cat > \"\$tmp\" <<'WGNEST_EOF'\n"
    cat
    printf 'WGNEST_EOF\n'
    printf "chmod %s \"\$tmp\"\n" "$mode"
    printf "mv -f \"\$tmp\" %q\n" "$path"
    return 0
  fi

  local tmp
  tmp="$(mktemp "${path}.tmp.XXXXXX")"
  if ! cat >"$tmp"; then
    rm -f "$tmp"
    return 1
  fi
  if ! chmod "$mode" "$tmp"; then
    rm -f "$tmp"
    return 1
  fi
  mv -f "$tmp" "$path"
}

detect_wan_interface() {
  if command -v ip >/dev/null 2>&1; then
    ip -4 route show default 2>/dev/null |
      awk '$1 == "default" { for (i = 1; i <= NF; i++) if ($i == "dev") { print $(i + 1); exit } }' ||
      true
  fi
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

render_sysctl() {
  cat <<'EOF'
# Managed by WGNest setup-server.sh.
net.ipv4.ip_forward = 1
EOF
}

render_wg_config() {
  cat <<EOF
# Managed by WGNest setup-server.sh.
# Re-running setup preserves this file; add clients with add-client.sh.
[Interface]
Address = ${WG_SERVER_ADDRESS}
ListenPort = ${WG_LISTEN_PORT}
PrivateKey = ${server_private_key}
SaveConfig = false
EOF
}

render_firewall_rules() {
  cat <<EOF
#!/usr/sbin/nft -f
# Managed by WGNest setup-server.sh.
table ip wgnest {
    chain input {
        type filter hook input priority 0; policy accept;
        udp dport ${WG_LISTEN_PORT} accept
    }

    chain forward {
        type filter hook forward priority 0; policy accept;
        iifname "${WG_IFACE}" accept
        oifname "${WG_IFACE}" ct state established,related accept
    }

    chain postrouting {
        type nat hook postrouting priority 100; policy accept;
        ip saddr ${WG_SUBNET} oifname "${WG_WAN_IFACE}" masquerade
    }
}
EOF
}

render_firewall_script() {
  cat <<'EOF'
#!/usr/bin/env bash
set -euo pipefail

readonly RULES="/etc/wgnest/firewall.nft"

if (( EUID != 0 )); then
  printf 'error: wgnest-firewall must run as root\n' >&2
  exit 1
fi

case "${1:-}" in
  up)
    command -v nft >/dev/null 2>&1 || {
      printf 'error: nft is not installed\n' >&2
      exit 1
    }
    if nft list table ip wgnest >/dev/null 2>&1; then
      nft delete table ip wgnest
    fi
    nft -f "$RULES"
    ;;
  down)
    if command -v nft >/dev/null 2>&1 && nft list table ip wgnest >/dev/null 2>&1; then
      nft delete table ip wgnest
    fi
    ;;
  *)
    printf 'usage: %s {up|down}\n' "$0" >&2
    exit 2
    ;;
esac
EOF
}

render_firewall_unit() {
  cat <<EOF
[Unit]
Description=WGNest WireGuard firewall and NAT
Wants=network-online.target
After=network-online.target
Before=wg-quick@${WG_IFACE}.service

[Service]
Type=oneshot
RemainAfterExit=yes
ExecStart=${FIREWALL_SCRIPT} up
ExecStop=${FIREWALL_SCRIPT} down

[Install]
WantedBy=multi-user.target
EOF
}

parse_args "$@"

if (( DRY_RUN == 0 )); then
  require_root
  [[ -r /etc/os-release ]] || die "/etc/os-release is missing; Ubuntu 24.04 is required"
  grep -q '^ID=ubuntu' /etc/os-release || die "this kit targets Ubuntu 24.04"
  command -v apt-get >/dev/null 2>&1 || die "apt-get is required"
fi

if [[ -z "$WG_WAN_IFACE" ]]; then
  WG_WAN_IFACE="$(detect_wan_interface)"
fi
if [[ -z "$WG_WAN_IFACE" ]]; then
  if (( DRY_RUN )); then
    WG_WAN_IFACE="<default-route-interface>"
  else
    die "could not detect the default-route interface; set WG_WAN_IFACE"
  fi
fi

if [[ -z "$WG_ENDPOINT" ]]; then
  if (( DRY_RUN )); then
    WG_ENDPOINT="<auto-detected-public-ip>"
  else
    command -v curl >/dev/null 2>&1 || die "curl is required to auto-detect the public IP"
    WG_ENDPOINT="$(curl -4fsS --max-time 10 https://api.ipify.org || true)"
    if [[ -z "$WG_ENDPOINT" ]]; then
      die "could not auto-detect the public IPv4 address; set WG_ENDPOINT or use --endpoint"
    fi
  fi
fi

if [[ "$WG_ENDPOINT" == *[[:space:]]* ]]; then
  die "endpoint must not contain whitespace"
fi
WG_ENDPOINT="$(normalize_endpoint "$WG_ENDPOINT")"

if (( DRY_RUN )); then
  log "WGNest setup plan (dry run; no changes will be made)"
else
  log "installing WireGuard and firewall dependencies"
fi

run apt-get update
run env DEBIAN_FRONTEND=noninteractive apt-get install -y wireguard wireguard-tools nftables curl ca-certificates

run install -d -m 0700 "$WG_DIR" "$KEY_DIR" "$FIREWALL_DIR"
run install -d -m 0755 /usr/local/sbin

if (( DRY_RUN )); then
  printf '\n# generate server keys only if missing; existing keys are never overwritten\n'
  printf 'if [[ ! -s %q ]]; then\n' "$SERVER_PRIVATE_KEY"
  printf '  (umask 077; wg genkey > %q)\n' "$SERVER_PRIVATE_KEY"
  printf 'fi\n'
  printf 'wg pubkey < %q > %q\n' "$SERVER_PRIVATE_KEY" "$SERVER_PUBLIC_KEY"
  printf 'chmod 0600 %q %q\n' "$SERVER_PRIVATE_KEY" "$SERVER_PUBLIC_KEY"
  server_private_key="<server-private-key-from-${SERVER_PRIVATE_KEY}>"
else
  if [[ ! -s "$SERVER_PRIVATE_KEY" && -s "$WG_CONFIG" ]]; then
    existing_key="$(extract_private_key "$WG_CONFIG")"
    if [[ -z "$existing_key" ]]; then
      die "existing $WG_CONFIG has no PrivateKey; refusing to overwrite it"
    fi
    printf '%s\n' "$existing_key" | write_file "$SERVER_PRIVATE_KEY" 0600
  fi

  if [[ ! -s "$SERVER_PRIVATE_KEY" ]]; then
    (umask 077; wg genkey >"$SERVER_PRIVATE_KEY")
  fi
  chmod 0600 "$SERVER_PRIVATE_KEY"
  (umask 077; wg pubkey <"$SERVER_PRIVATE_KEY" >"$SERVER_PUBLIC_KEY")
  chmod 0600 "$SERVER_PUBLIC_KEY"
  server_private_key="$(<"$SERVER_PRIVATE_KEY")"
fi

if [[ -s "$WG_CONFIG" ]]; then
  log "preserving existing $WG_CONFIG"
else
  log "writing $WG_CONFIG"
  render_wg_config | write_file "$WG_CONFIG" 0600
fi

render_sysctl | write_file "$SYSCTL_FILE" 0644
printf '%s\n' "$WG_ENDPOINT" | write_file "$ENDPOINT_FILE" 0600
render_firewall_rules | write_file "$FIREWALL_RULES" 0600
render_firewall_script | write_file "$FIREWALL_SCRIPT" 0700
render_firewall_unit | write_file "$FIREWALL_UNIT" 0644

run sysctl --system
run systemctl daemon-reload
run systemctl enable wgnest-firewall.service
run systemctl restart wgnest-firewall.service
run systemctl enable --now "wg-quick@${WG_IFACE}.service"

if (( DRY_RUN )); then
  log "dry run complete; inspect the commands and file contents above"
else
  log "server configured; verify with: wg show && nft list table ip wgnest"
  log "server public key: $(<"$SERVER_PUBLIC_KEY")"
fi
