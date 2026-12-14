# WGNest 운영 런북

이 문서는 VPS 준비부터 Windows 서비스 설치, 앱 실행, 연결 검증, 해제 후 잔여물 확인까지의 실제 순서를 설명합니다. 서비스 통합(C2)이 병합되어 `VpnSession`/`VpnController`/`ServiceController`가 실제 구현입니다. 다만 실제 `ConnectAsync` 성공은 아직 검증되지 않았습니다(아래 9절).

## 이 머신에서 실행된 것과 실행되지 않은 것

기준 시각: 2026-11-12 (Asia/Seoul).

| 단계 | 실행 여부 | 비고 |
|---|---|---|
| Release 빌드 | 실행함 | `dotnet build Wgnest.sln -c Release`: 0 warnings, 0 errors |
| 전체 테스트 | 실행함 | 모든 테스트 프로젝트 통과 (skip 2개는 관리자 권한이 필요한 host interop 테스트) |
| PipeHarness 왕복 | 실행함 | `ExitCode=0`, `ServiceRunning=True`, `VpnState=Disconnected` |
| 서비스/앱 publish | 실행함 | `src\Wgnest.Service\bin\publish\win-x64`, `src\Wgnest.App\bin\publish\win-x64` |
| VPS 프로비저닝 | 실행 안 함 | 이 머신에 VPS 자격 증명/서버 없음 |
| 클라이언트 프로필 발급 | 실행 안 함 | VPS가 없어 `add-client.sh` 실행 불가 |
| 네이티브 DLL 배치 | 실행함 | `src/Wgnest.Tunnel/Native/x64/`에 `wintun.dll` 0.14.1, `wireguard.dll` 1.1. Authenticode `Valid`, `CN=WireGuard LLC`. Git에는 커밋하지 않음 |
| 서비스 설치 | 실행 안 함 | 관리자 권한 없음 |
| 앱 실행 | 실행함 | 게시된 `Wgnest.App.exe` 기동, 창 제목 `Wgnest` 확인. 단 서비스 미설치 상태 |
| 실제 VPN 연결 | 실행 안 함 | VPS/프로필/관리자 권한 없음. `WireGuardCreateAdapter`가 Win32 error 5(액세스 거부)로 실패 |
| 실제 라우트/NRPT/어댑터 변경 | 실행 안 함 | 아래 관리자 권한 오류 참조 |

현재 셸은 관리자 권한이 아닙니다. 확인 결과는 다음과 같습니다.

```text
> net session
System error 5 has occurred.
Access is denied.

> [Security.Principal.WindowsPrincipal]::new(
    [Security.Principal.WindowsIdentity]::GetCurrent()
  ).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
False
```

따라서 실제 어댑터 생성, 라우트 추가, NRPT 적용은 수행하지 않았습니다. 이 문서의 5~8단계는 관리자 PowerShell에서 실행해야 합니다.

## 0. 전제

- Windows 10 1809 이상 x64
- .NET SDK 10.0.404
- Ubuntu 24.04 VPS와 공인 IPv4(또는 endpoint DNS)
- 관리자 권한 PowerShell (서비스 설치 및 네트워크 변경)
- 서비스 통합(C2) 병합 완료. 실제 연결에는 여전히 관리자 권한과 실 소유 프로필이 필요합니다.

## 1. VPS에 서버 키트 설치

저장소의 `server/` 디렉터리를 VPS로 복사한 뒤 `server/README.md`를 따릅니다. 요약하면 다음과 같습니다.

```bash
scp -r server ubuntu@VPS_PUBLIC_IP:/home/ubuntu/wgnest-server
ssh ubuntu@VPS_PUBLIC_IP
cd /home/ubuntu/wgnest-server
sudo bash setup-server.sh --endpoint vpn.example.com
```

클라우드 보안 목록과 OS 방화벽 양쪽에서 UDP 51820 인바운드를 허용해야 합니다. 설치 후 VPS에서 `sudo wg show`와 `sudo systemctl status wg-quick@wg0 --no-pager`로 확인합니다.

## 2. 클라이언트 프로필 발급

VPS에서 클라이언트 이름을 정해 프로필을 발급합니다.

```bash
umask 077
sudo bash add-client.sh alice > alice.conf
```

프로필에는 개인키가 들어 있습니다. Windows로 안전하게 옮기고, VPS의 임시 사본은 삭제합니다. 실제 `*.conf`와 키는 절대 Git에 커밋하지 않습니다.

## 3. 네이티브 DLL 배치

`src/Wgnest.Tunnel/Native/README.md`에 적힌 공식 배포본에서 다음 두 DLL을 받습니다.

```text
src/Wgnest.Tunnel/Native/x64/wintun.dll
src/Wgnest.Tunnel/Native/x64/wireguard.dll
```

빌드하면 이 DLL들이 서비스 출력 디렉터리의 `x64\` 아래로 복사됩니다. 런타임은 exe 옆과 exe 옆 `x64\`를 모두 확인하며, 없으면 `NativeBinariesMissingException`으로 필요한 파일과 예상 경로를 알려 줍니다. DLL은 저장소에 커밋하지 않습니다.

## 4. 서비스와 앱 게시

관리자 셸이 아니어도 됩니다.

```powershell
dotnet build Wgnest.sln -c Release

dotnet publish src\Wgnest.Service\Wgnest.Service.csproj -c Release -r win-x64 `
  --self-contained true -o src\Wgnest.Service\bin\publish\win-x64

dotnet publish src\Wgnest.App\Wgnest.App.csproj -c Release -r win-x64 `
  --self-contained true -o src\Wgnest.App\bin\publish\win-x64
```

서비스와 앱을 다른 설치 디렉터리로 복사하려면 그 경로를 5단계의 `-AllowedClientPath`에 넘깁니다.

## 5. 서비스 설치 (관리자)

관리자 PowerShell에서 실행합니다.

```powershell
.\scripts\install-service.ps1 `
  -BinaryPath .\src\Wgnest.Service\bin\publish\win-x64\Wgnest.Service.exe `
  -AllowedClientPath .\src\Wgnest.App\bin\publish\win-x64

sc.exe start Wgnest
Get-Service Wgnest
```

클라이언트 허용 경로는 설치 시점에 `-AllowedClientPath`로 설정됩니다. 이 스위치를 생략한 기본 설치는 서비스 자기 이미지만 허용하므로 앱이 `Unauthenticated`로 거부됩니다. 서비스가 실제 앱 경로를 허용하는지 확인하려면 서비스 출력 디렉터리의 `appsettings.Production.json`과 앱 exe 위치를 비교합니다.

## 6. 앱 실행

```powershell
.\src\Wgnest.App\bin\publish\win-x64\Wgnest.App.exe
```

앱은 exe 옆의 선택적 `wgnest-profiles.json`을 읽습니다. 현재 계약에는 프로필 목록 RPC가 없으므로 이 파일이 유일한 앱 프로필 공급원입니다.

```json
[
  {
    "Name": "alice",
    "ServerEndpoint": "vpn.example.com:51820",
    "ServerPublicKey": "<SERVER_PUBLIC_KEY>",
    "AssignedAddress": "10.8.0.2/32",
    "DnsServer": "1.1.1.1"
  }
]
```

이 파일에는 개인키를 넣지 않습니다. 앱 프로필은 서비스에 보내는 요청일 뿐이고, 실제 키는 서비스가 소유합니다.

### 서비스 프로필 (필수, 관리자)

서비스는 `%ProgramData%\Wgnest\profiles\active.conf` 하나만 읽습니다. 표준 WireGuard 클라이언트 설정 형식이며 개인키가 여기에 있습니다.

```ini
[Interface]
PrivateKey = <CLIENT_PRIVATE_KEY>
Address = 10.8.0.2/32
DNS = 10.8.0.1

[Peer]
PublicKey = <SERVER_PUBLIC_KEY>
PresharedKey = <PRESHARED_KEY>
AllowedIPs = 0.0.0.0/0
Endpoint = <SERVER_IP>:51820
```

`server/add-client.sh`가 만드는 `client.conf`를 그대로 복사하면 됩니다.

```powershell
$dir = Join-Path $env:ProgramData 'Wgnest\profiles'
New-Item -ItemType Directory -Force -Path $dir | Out-Null
Copy-Item .\client.conf (Join-Path $dir 'active.conf')

# LocalSystem만 읽을 수 있게 한다. 개인키가 들어 있다.
icacls (Join-Path $dir 'active.conf') /inheritance:r /grant:r 'SYSTEM:(R)' 'Administrators:(F)'
```

앱의 `wgnest-profiles.json`과 `active.conf`가 일치하지 않으면 서비스가 연결을 거부합니다. `ServerEndpoint`, `ServerPublicKey`, `AssignedAddress`, `DnsServer` 중 앱이 보낸 값이 프로필과 다르면 어느 필드가 다른지 메시지에 나옵니다.

## 7. 연결 검증 (관리자)

앱에서 프로필을 선택하고 연결한 뒤 다음을 확인합니다.

```powershell
ping 10.8.0.1
Get-NetRoute -AddressFamily IPv4 |
  Where-Object { $_.InterfaceAlias -eq 'WGNest' } |
  Format-Table DestinationPrefix, NextHop, InterfaceAlias, RouteMetric
Get-DnsClientNrptRule |
  Format-Table Name, Namespace, NameServers
curl.exe https://ifconfig.me
```

VPS에서는 handshake를 확인합니다.

```bash
sudo wg show
```

기대 결과는 `ping 10.8.0.1` 성공, `WGNest` 인터페이스에 `0.0.0.0/1`과 `128.0.0.0/1` 경로 존재, endpoint `/32` 예외 경로 존재, NRPT 규칙 존재, `curl.exe` 결과가 VPS 공인 IP와 일치하는 것입니다.

## 8. 연결 해제와 잔여물 확인 (관리자)

앱에서 연결을 끊은 뒤 다음 명령의 출력이 비어 있어야 합니다.

```powershell
Get-NetRoute -AddressFamily IPv4 |
  Where-Object { $_.InterfaceAlias -eq 'WGNest' }

Get-DnsClientNrptRule |
  Where-Object { $_.DisplayName -like '*Wgnest*' -or $_.Comment -like '*Wgnest*' }

Get-NetAdapter -Name 'WGNest' -ErrorAction SilentlyContinue

Get-ItemProperty 'HKLM:\SOFTWARE\Wgnest\RoutingTable' -ErrorAction SilentlyContinue
Get-ItemProperty 'HKLM:\SOFTWARE\Wgnest\NrptRules' -ErrorAction SilentlyContinue
```

라우트나 NRPT가 남아 있으면 서비스 로그의 reclaim 경고를 확인합니다. 회수 실패는 조용히 넘어가지 않도록 구현되어 있습니다.

## 9. 현재 검증 상태

이 문서의 절차 중 **이 저장소에서 실제로 실행한 것은 1~3단계의 스크립트 문법 검사와 `--dry-run`까지입니다.**

| 단계 | 실행 여부 |
|---|---|
| 1~3. VPS 준비, 스크립트 문법, `setup-server.sh --dry-run` | 실행함 |
| 4. 솔루션 빌드, 서비스/앱 publish | 실행함 |
| 5. 서비스 설치, `sc.exe create` | 실행 안 함 |
| 6. 앱 실행 (창 표시까지) | 실행함 |
| 6. `%ProgramData%\Wgnest\profiles\active.conf` 배치 | 실행 안 함 |
| 7. 실제 연결 (Wintun 어댑터 생성, 라우트/NRPT 변경) | **실행 안 함** |

7단계를 실행하지 못한 이유는 관리자 권한입니다. `wintun.dll`과 `wireguard.dll`은 `src/Wgnest.Tunnel/Native/x64`에 배치되어 있고 게시 출력으로 복사되지만, 비승격 상태에서는 `WireGuardCreateAdapter`가 Win32 error 5(액세스 거부)로 실패합니다. 따라서 실제 WireGuard handshake는 아직 한 번도 성립한 적이 없습니다. 이 실패는 호출이 DLL까지 도달했다는 것만 증명하며, 어댑터·라우트·NRPT·handshake의 동작을 증명하지 않습니다.

## 10. 서비스 제거

관리자 PowerShell에서 실행합니다.

```powershell
.\scripts\uninstall-service.ps1
```

서비스 삭제 후 필요하면 4단계의 publish 디렉터리를 정리합니다. VPS 자원은 `server/teardown.sh`로 제거할 수 있습니다.

## 11. 문제 해결

| 증상 | 확인 |
|---|---|
| 앱이 `Unauthenticated`로 거부됨 | 서비스 설치 시 `-AllowedClientPath`를 앱 디렉터리로 지정했는지 확인. 기본 설치는 서비스 이미지만 허용 |
| `NativeBinariesMissingException` | `wintun.dll`, `wireguard.dll`이 서비스 출력의 루트 또는 `x64\`에 있는지 확인 |
| 서비스 시작 실패 | `Get-Service Wgnest`, `sc.exe start Wgnest`, Windows 이벤트 로그 확인 |
| 관리자 작업 거부 | 관리자 PowerShell인지 확인. 서비스는 LocalSystem으로 실행되어야 함 |
| 라우트/NRPT가 남음 | `Get-NetRoute`, `Get-DnsClientNrptRule`, 서비스 reclaim 로그 확인 |
| 킬스위치가 동작하지 않음 | WFP 킬스위치는 아직 미구현. 현재 `SetKillSwitchAsync` 성공 응답을 신뢰하지 말 것 |
