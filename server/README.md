# WGNest WireGuard 서버 키트

Ubuntu 24.04 VPS에서 순수 WireGuard 서버를 구성하는 운영 키트입니다. 서드파티 VPN 제품의 자산, 서버 주소, API를 사용하지 않습니다.

## 구성 요소

| 파일 | 역할 |
|---|---|
| `setup-server.sh` | WireGuard 설치, 서버 키/설정 생성, IPv4 forwarding, nftables NAT/방화벽, systemd 서비스 구성 |
| `add-client.sh` | 클라이언트 키 생성, `10.8.0.N/32` 할당, peer 추가, 인터페이스 reload, 클라이언트 설정 stdout 출력 |
| `teardown.sh` | peer/인터페이스/방화벽/서비스 제거 |
| `wg0.conf.example` | 서버 설정 템플릿 |
| `client.conf.example` | 클라이언트 설정 템플릿 |

고정 값:

- 터널 서브넷: `10.8.0.0/24`
- 서버 터널 IP: `10.8.0.1`
- UDP 포트: `51820`
- IPv6: 터널에 구성하지 않음

## 1. 사전 준비

1. Ubuntu 24.04 VPS를 준비합니다.
2. SSH로 접속합니다.
3. 클라우드 콘솔의 보안 목록/방화벽에서 **UDP 51820 인바운드**를 허용합니다. Oracle Cloud는 기본 Security List가 막고 있으므로 반드시 별도로 열어야 합니다.
4. VPS의 공인 IPv4 또는 WireGuard endpoint로 사용할 DNS 이름을 준비합니다.

이 키트는 OS의 nftables에 `wgnest` 테이블을 추가합니다. VPS에서 UFW를 직접 운용 중이라면 UDP 51820 허용과 forwarding 정책을 별도로 맞춰야 합니다. 새 Ubuntu VPS의 기본 상태(UFW 비활성)에서는 추가 작업이 필요 없습니다.

## 2. 파일 업로드

로컬 저장소의 `server/` 디렉터리를 VPS로 복사합니다.

```bash
scp -r server ubuntu@VPS_PUBLIC_IP:/home/ubuntu/wgnest-server
ssh ubuntu@VPS_PUBLIC_IP
cd /home/ubuntu/wgnest-server
```

또는 Git 저장소를 VPS에서 clone한 뒤 `server/`로 이동합니다.

## 3. 설치 전 dry run

아무것도 변경하지 않고 실행 명령과 작성될 설정을 확인합니다.

```bash
bash setup-server.sh --dry-run
```

Endpoint를 명시하면 dry run 출력이 더 정확해집니다.

```bash
bash setup-server.sh --dry-run --endpoint vpn.example.com
```

## 4. 서버 설치

Endpoint를 명시하지 않으면 `https://api.ipify.org`로 공인 IPv4를 자동 감지합니다. DNS가 아직 준비되지 않았거나 자동 감지가 실패하면 반드시 `--endpoint`를 지정합니다.

```bash
sudo bash setup-server.sh --endpoint vpn.example.com
```

공인 IP를 직접 지정해도 됩니다.

```bash
sudo bash setup-server.sh --endpoint 203.0.113.10
```

NAT에 사용할 기본 인터페이스를 자동 감지하지 못하는 환경에서는 다음처럼 지정합니다.

```bash
sudo bash setup-server.sh --endpoint vpn.example.com --wan-interface ens3
```

스크립트는 다음을 수행합니다.

- `wireguard`, `wireguard-tools`, `nftables`, `curl` 설치
- `/etc/wireguard/keys/server.key`와 `server.pub` 생성. 이미 있으면 덮어쓰지 않음
- `/etc/wireguard/wg0.conf` 작성. 이미 있으면 기존 키와 peer를 보존
- `/etc/sysctl.d/99-wgnest.conf`에 `net.ipv4.ip_forward = 1` 설정
- `wgnest` nftables 테이블에 UDP 51820 허용, forwarding, NAT masquerade 추가
- `wgnest-firewall.service`와 `wg-quick@wg0.service` enable/start

설치 직후 확인:

```bash
sudo wg show
sudo systemctl status wg-quick@wg0 --no-pager
sudo systemctl status wgnest-firewall --no-pager
sudo nft list table ip wgnest
sysctl net.ipv4.ip_forward
sudo cat /etc/wireguard/keys/server.pub
```

`net.ipv4.ip_forward`가 `1`이고, `wg0` 인터페이스가 `51820`을 listen 중이어야 합니다.

## 5. 클라이언트 추가

클라이언트마다 고유한 이름을 사용합니다.

```bash
umask 077
sudo bash add-client.sh alice > alice.conf
```

`add-client.sh`는 상태 메시지를 stderr로 보내고 클라이언트 설정만 stdout으로 출력합니다. 따라서 리다이렉션 결과는 그대로 WireGuard 설정 파일입니다.

Endpoint나 DNS를 바꾸려면:

```bash
umask 077
sudo bash add-client.sh alice \
  --endpoint vpn.example.com:51820 \
  --dns 1.1.1.1 > alice.conf
```

기본 DNS는 `1.1.1.1`입니다. DNS 서버를 바꾸려면 `--dns`를 사용합니다. 설정 파일에는 `AllowedIPs = 0.0.0.0/0`만 들어가며 `::/0`은 넣지 않습니다.

서버에서 peer 확인:

```bash
sudo wg show
sudo grep -A3 '^# client:' /etc/wireguard/wg0.conf
```

클라이언트 설정 파일은 개인키를 포함합니다. 안전하게 Windows PC로 옮기고, 작업이 끝나면 VPS의 임시 사본을 삭제합니다.

```bash
scp ubuntu@VPS_PUBLIC_IP:/home/ubuntu/wgnest-server/alice.conf .
```

파일 소유자가 root라면 복사 전에 소유권을 조정합니다.

```bash
sudo chown ubuntu:ubuntu alice.conf
```

## 6. Windows 클라이언트 연결 및 검증

1. 공식 WireGuard for Windows를 설치합니다.
2. `alice.conf`를 import합니다.
3. 터널을 활성화합니다.
4. Windows 터미널에서 검증합니다.

```powershell
ping 10.8.0.1
curl.exe https://ifconfig.me
```

`ping 10.8.0.1`이 성공하고 `curl.exe` 결과가 VPS의 공인 IP와 같아야 합니다. 서버에서는 handshake를 확인합니다.

```bash
sudo wg show
```

`latest handshake`가 최근 시간으로 표시되어야 합니다.

## 7. IPv6 누수 방지

이 서버 키트는 터널에 IPv6 주소나 `::/0` 경로를 구성하지 않습니다. 그래도 Windows의 물리 인터페이스에 IPv6가 켜져 있으면 IPv6 트래픽이 터널 밖으로 나갈 수 있습니다.

**IPv6 누수 처리는 이 서버 키트의 범위가 아닙니다.** 아래는 그 전까지 임시로 IPv6 누수를 막는 클라이언트 측 방법입니다.

### 방법 A: WireGuard 어댑터에서만 IPv6 비활성화

터널이 연결된 상태에서 관리자 PowerShell을 열고 WireGuard 어댑터 이름을 확인합니다.

```powershell
Get-NetAdapter | Where-Object InterfaceDescription -like '*WireGuard*' |
  Format-Table Name, InterfaceDescription
```

표시된 이름으로 IPv6 바인딩을 끕니다.

```powershell
Disable-NetAdapterBinding -Name "WGNest" -ComponentID ms_tcpip6
```

`WGNest`는 예시입니다. 실제 어댑터 이름으로 바꾸십시오. 되돌릴 때는 다음 명령을 사용합니다.

```powershell
Enable-NetAdapterBinding -Name "WGNest" -ComponentID ms_tcpip6
```

### 방법 B: 모든 어댑터에서 IPv6 비활성화

IPv6를 완전히 쓰지 않는 PC라면 관리자 PowerShell에서 일괄 비활성화할 수 있습니다. 이 명령은 시스템 전체에 영향을 줍니다.

```powershell
Disable-NetAdapterBinding -Name "*" -ComponentID ms_tcpip6
```

되돌리기:

```powershell
Enable-NetAdapterBinding -Name "*" -ComponentID ms_tcpip6
```

GUI에서는 `네트워크 연결` → WireGuard 어댑터 → 속성 → `인터넷 프로토콜 버전 6(TCP/IPv6)` 체크 해제로 같은 효과를 냅니다.

## 8. 추가 클라이언트와 회수

추가 클라이언트는 이름만 바꿔 반복합니다.

```bash
umask 077
sudo bash add-client.sh bob > bob.conf
```

peer를 회수하려면 live 인터페이스에서 제거하고, 재부팅 후에도 유지되도록 `wg0.conf`의 해당 `[Peer]` 블록을 삭제합니다.

```bash
sudo wg show
sudo wg set wg0 peer CLIENT_PUBLIC_KEY remove
sudo nano /etc/wireguard/wg0.conf
sudo wg syncconf wg0 <(sudo wg-quick strip wg0)
```

`10.8.0.2`부터 `10.8.0.254`까지 순서대로 할당되며, 이미 사용 중인 `/32`는 건너뜁니다. 주소가 모두 차면 스크립트가 실패합니다.

## 9. Teardown

기본 teardown은 인터페이스, peer, NAT/방화벽 규칙, systemd 서비스, `wg0.conf`, 서버 키를 모두 제거합니다.

```bash
sudo bash teardown.sh
```

설정과 키를 보존하고 런타임만 내리려면:

```bash
sudo bash teardown.sh --keep-config
```

`--keep-config`를 쓰면 나중에 `setup-server.sh`를 다시 실행했을 때 기존 키와 peer를 보존합니다.

## 10. 문제 해결

| 증상 | 확인 |
|---|---|
| handshake 없음 | 클라우드 보안 목록/방화벽의 UDP 51820, `sudo wg show`, `sudo ss -lunp | grep 51820` |
| 연결은 되지만 인터넷 불가 | `sysctl net.ipv4.ip_forward`, `sudo nft list table ip wgnest`, NAT 인터페이스 이름 |
| DNS 실패 | 클라이언트 `DNS` 값, 서버의 outbound DNS 가능 여부 |
| 서비스 시작 실패 | `sudo journalctl -u wg-quick@wg0 -u wgnest-firewall --no-pager` |
| endpoint 오류 | `/etc/wireguard/wgnest-endpoint` 내용, 클라우드 공인 IP/DNS |

서버 로그:

```bash
sudo journalctl -u wg-quick@wg0 -u wgnest-firewall --no-pager -n 100
```

## 보안 주의

- 실제 `*.conf`와 키는 절대 Git에 commit하지 않습니다. 저장소 `.gitignore`는 `server/keys/`와 `server/*.conf`를 제외하고 `*.conf.example`만 추적합니다.
- 클라이언트 설정에는 개인키가 들어 있습니다. 전송 후 임시 파일을 삭제하고 안전한 곳에 보관합니다.
- `teardown.sh` 기본 모드는 서버 키를 삭제합니다. 보존이 필요하면 `--keep-config`를 사용합니다.
