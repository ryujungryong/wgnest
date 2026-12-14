# Wgnest.Network

Layer 4 owns the full-tunnel route set, the server endpoint exception, and
NRPT-based DNS leak prevention. All mutation is intended to run in the
administrator service, never in the UI process.

## Route plan

`RoutePlanner` installs exactly three IPv4 entries:

| Destination | Next hop | Interface |
|---|---|---|
| `<server endpoint>/32` | physical next hop | physical LUID |
| `0.0.0.0/1` | `0.0.0.0` (on-link) | tunnel LUID supplied by the tunnel engine |
| `128.0.0.0/1` | `0.0.0.0` (on-link) | tunnel LUID supplied by the tunnel engine |

There is deliberately no `0.0.0.0/0` replacement. The `/1` pair covers the
whole IPv4 space while the `/32` endpoint exception keeps the encrypted outer
packet on the physical interface. The endpoint exception is installed first so
the outer transport never gets steered into the tunnel during the install
window; teardown runs in reverse and removes it last.

## Persistent records

Routes are recorded before each `CreateIpForwardEntry2` call:

- Key: `HKLM\SOFTWARE\Wgnest\RoutingTable`
- Value name: `Entries`
- Type: `REG_MULTI_SZ`
- Line format: `v2|state|destination|mask|prefixLength|nextHop|interfaceLuid|interfaceIndex|metric`
- `state` is `pending` before `CreateIpForwardEntry2` returns success and
  `created` only after it does. Only a `created` record can authorize deletion;
  a pending record is inspected on startup and never deleted. Legacy `v1`
  lines carry no confirmation and are therefore read as `pending`.

NRPT rules use the same crash-recovery pattern:

- Key: `HKLM\SOFTWARE\Wgnest\NrptRules`
- Value name: `Rules`
- Type: `REG_MULTI_SZ`
- One JSON record per line; a pending record has no rule name and is matched by
  namespace, display name, and comment marker after a crash.

`RouteManager.ApplyAsync` and `DnsManager.ApplyAsync` call their stale-record
reclaim paths before installing anything. A recorded route that no longer
exists is simply dropped; a recorded route whose live tuple differs is left in
place and surfaced as a survivor instead of deleting a route Wgnest did not
create. Reclaim retries a failed delete/remove once, then throws a typed
`RouteReclaimException` or `NrptReclaimException` listing the survivors.

## NRPT implementation choice

`WmiNrptRuleApi` uses the inbox DnsClient WMI provider
(`root\Microsoft\Windows\DNS:PS_DnsClientNrptRule`), equivalent to
`Add/Get/Remove-DnsClientNrptRule`. The `dnsapi.dll` NRPT exports exist, but
their rule structures are undocumented in the public Windows SDK. The WMI
contract is documented and avoids guessing an ABI.

The catch-all namespace is `.` and is verified after installation. If the
provider cannot list or add the rule, connect fails; it never reports success
with missing NRPT.

## Native interop and ABI assertions

All P/Invokes are in `iphlpapi.dll`:

- `InitializeIpForwardEntry`
- `GetIpForwardEntry2`
- `CreateIpForwardEntry2`
- `DeleteIpForwardEntry2`

The static constructor asserts the x64/arm64 layouts:

- `SOCKADDR_INET`: 28 bytes
- `IP_ADDRESS_PREFIX`: 32 bytes
- `MIB_IPFORWARD_ROW2`: 104 bytes, with `Metric` at offset 84 and `Origin` at
  offset 100. The unit tests assert every field offset used by the interop
  layer, not just the total size.

## Privilege requirement

Real route and NRPT mutation needs administrator rights. Unit tests use fake
route/NRPT stores and never require elevation. The two host-level interop tests
are explicitly skipped with the missing privilege named in the skip reason.
