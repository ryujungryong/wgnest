# Native dependencies

`Wgnest.Tunnel` does not commit `wintun.dll` or `wireguard.dll`.
Download the official release archives, then place the DLL for the target
architecture under `Native/<architecture>/`:

```text
src/Wgnest.Tunnel/Native/
  x64/
    wintun.dll
    wireguard.dll
  arm64/
    wintun.dll
    wireguard.dll
```

## Wintun

- Official download: <https://www.wintun.net/builds/wintun-0.14.1.zip>
- Project page: <https://www.wintun.net/>
- Architecture: use `bin/amd64/wintun.dll` for x64 Windows or
  `bin/arm64/wintun.dll` for ARM64 Windows.
- License: see `LICENSE.txt` in the archive. Wintun is GPL-2.0 with a
  separate permitted-use statement for signed binaries; review the archive
  before redistribution.

## WireGuardNT

- Official download: <https://download.wireguard.com/wireguard-nt/wireguard-nt-1.1.zip>
- SDK page: <https://download.wireguard.com/wireguard-nt/>
- Project page: <https://git.zx2c4.com/wireguard-nt/>
- Architecture: use `bin/amd64/wireguard.dll` for x64 Windows or
  `bin/arm64/wireguard.dll` for ARM64 Windows.
- License: see `LICENSE.txt` in the archive (GPL-2.0 OR MIT).

The build copies any DLLs found below `src/Wgnest.Tunnel/Native/` into the
output directory while preserving their architecture folder. At connect time,
DLL resolution first checks `AppContext.BaseDirectory`, then
`AppContext.BaseDirectory/<architecture>/`. If either DLL is absent, connect
throws `NativeBinariesMissingException` with the missing file names and all
expected paths.

WireGuardNT's `WireGuardCreateAdapter` owns the tunnel adapter and performs the
WireGuard handshake and packet processing internally. The Wintun API is included
for the packet/session surface required by this layer and for later packet-level
work; the engine does not create a second, unused Wintun adapter.

Creating or opening the WireGuard/Wintun adapter requires an elevated process
(local Administrator). Unit tests use a mocked native API and do not require
elevation.
