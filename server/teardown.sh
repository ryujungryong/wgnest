#!/usr/bin/env bash
set -euo pipefail

IFS=$'\n\t'

readonly WG_IFACE="wg0"
readonly WG_DIR="/etc/wireguard"
readonly WG_CONFIG="${WG_DIR}/${WG_IFACE}.conf"
readonly KEY_DIR="${WG_DIR}/keys"
readonly ENDPOINT_FILE="${WG_DIR}/wgnest-endpoint"
readonly FIREWALL_DIR="/etc/wgnest"
readonly FIREWALL_SCRIPT="/usr/local/sbin/wgnest-firewall"
readonly FIREWALL_UNIT="/etc/systemd/system/wgnest-firewall.service"
readonly SYSCTL_FILE="/etc/sysctl.d/99-wgnest.conf"

KEEP_CONFIG=0

usage() {
  cat <<'EOF'
Usage: sudo bash teardown.sh [options]

Options:
  --keep-config   Keep /etc/wireguard/wg0.conf and /etc/wireguard/keys.
  -h, --help      Show this help.

By default, teardown removes the live interface, all peers, firewall/NAT rules,
the systemd units, wg0.conf, and the server keys. Use --keep-config to preserve
the configuration and keys for a later reinstall.
EOF
}

die() {
  printf 'error: %s\n' "$*" >&2
  exit 1
}

log() {
  printf '==> %s\n' "$*"
}

parse_args() {
  while (( $# > 0 )); do
    case "$1" in
      --keep-config)
        KEEP_CONFIG=1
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

parse_args "$@"

if (( EUID != 0 )); then
  die "run this script as root (sudo bash teardown.sh)"
fi

if command -v wg >/dev/null 2>&1 && wg show "$WG_IFACE" >/dev/null 2>&1; then
  while IFS= read -r peer; do
    [[ -n "$peer" ]] || continue
    wg set "$WG_IFACE" peer "$peer" remove
  done < <(wg show "$WG_IFACE" peers)
fi

if systemctl is-active --quiet "wg-quick@${WG_IFACE}.service"; then
  systemctl disable --now "wg-quick@${WG_IFACE}.service"
elif systemctl is-enabled --quiet "wg-quick@${WG_IFACE}.service" 2>/dev/null; then
  systemctl disable "wg-quick@${WG_IFACE}.service"
fi

if command -v ip >/dev/null 2>&1 && ip link show "$WG_IFACE" >/dev/null 2>&1; then
  wg-quick down "$WG_IFACE" || true
fi

if systemctl is-active --quiet wgnest-firewall.service; then
  systemctl disable --now wgnest-firewall.service
else
  systemctl disable wgnest-firewall.service 2>/dev/null || true
fi

if [[ -x "$FIREWALL_SCRIPT" ]]; then
  "$FIREWALL_SCRIPT" down || true
fi
if command -v nft >/dev/null 2>&1 && nft list table ip wgnest >/dev/null 2>&1; then
  nft delete table ip wgnest
fi

rm -f "$FIREWALL_UNIT"
rm -f "$FIREWALL_SCRIPT"
rm -rf "$FIREWALL_DIR"

rm -f "$SYSCTL_FILE"
sysctl --system >/dev/null 2>&1 || true
systemctl daemon-reload

if (( KEEP_CONFIG == 0 )); then
  log "removing wg0.conf and server keys"
  rm -f "$WG_CONFIG"
  rm -f "$ENDPOINT_FILE"
  rm -rf "$KEY_DIR"
  rmdir "$WG_DIR" 2>/dev/null || true
else
  log "keeping $WG_CONFIG and $KEY_DIR"
fi

log "teardown complete"
