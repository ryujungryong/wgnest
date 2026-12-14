# WGNest

## English overview

WGNest is a Windows WireGuard VPN client and an Ubuntu 24.04 WireGuard server kit. It uses WireGuardNT/Wintun on Windows and does not bundle or depend on a third-party VPN service.

### Components

| Component | Role |
|---|---|
| `src/Wgnest.App` | WinUI 3 desktop client |
| `src/Wgnest.Service` | LocalSystem Windows service, named-pipe gRPC, client authorization, and VPN session ownership |
| `src/Wgnest.Tunnel` | WireGuardNT/Wintun tunnel engine and native interop |
| `src/Wgnest.Network` | Full-tunnel routes, endpoint exception, and NRPT DNS configuration |
| `src/Wgnest.Contracts` | Shared service/client contracts |
| `server/` | Ubuntu 24.04 WireGuard server setup, client provisioning, and teardown scripts |
| `tools/Wgnest.PipeHarness` | In-process service/gRPC round-trip harness |

### Build and test

```powershell
dotnet build Wgnest.sln -c Release
dotnet test Wgnest.sln -c Release
```

**Actual VPN tunnel connections are not verified.** Adapter creation, route/NRPT changes, and the WireGuard handshake require elevation and a real server/profile. The WFP kill switch, split tunneling, and IPv6 leak prevention are not implemented.

### License

This project is licensed under the [MIT License](LICENSE). Third-party native DLLs are not committed; see the [native dependency instructions](src/Wgnest.Tunnel/Native/README.md) for official downloads and license terms.

---

## 한국어 상세 문서

자체 Windows WireGuard VPN 클라이언트와 Ubuntu 24.04 VPS용 WireGuard 서버 키트입니다. 서드파티 VPN 제품의 바이너리, 키, 서버, 프로토콜을 사용하지 않으며 WireGuard와 Wintun/WireGuardNT만 사용합니다. 운영 절차는 `docs/RUNBOOK.md`를 따릅니다.

## 5계층

| 계층 | 프로젝트 | 역할 | 현재 상태 |
|---|---|---|---|
| L1 UI | `src/Wgnest.App` | WinUI 3 + CommunityToolkit.Mvvm 클라이언트 | 빌드/게시 및 ViewModel 테스트 통과. 실제 실행/연결은 미검증 |
| L2 서비스 | `src/Wgnest.Service` | LocalSystem Windows 서비스, named-pipe gRPC, 클라이언트 경로 인가, VPN 세션 소유 | 실제 `VpnSession`/`VpnController`/`ServiceController`로 통합됨. 실제 연결은 미검증 |
| L3 터널 | `src/Wgnest.Tunnel` | WireGuardNT/Wintun 기반 터널 엔진 | 구현 및 fake native 단위 테스트 통과. 실제 어댑터 생성은 미검증 |
| L4 네트워크 | `src/Wgnest.Network` | 전체 터널 라우트, endpoint 예외, NRPT DNS 누수 방지 | 구현 및 단위 테스트 통과. 실제 변경은 관리자 권한 필요 |
| L5 OS | Windows | WFP, Wintun 드라이버, TCP/IP | WFP 킬스위치는 미구현 |

## 지금 동작하는 것

- .NET SDK 10.0.404에서 전체 솔루션 Release 빌드
- 계약, 터널, 네트워크, 서비스 인가, 앱 ViewModel 단위 테스트
- `tools/Wgnest.PipeHarness`를 통한 서비스 호스트와 in-process gRPC 클라이언트 왕복
- 서비스/앱 `dotnet publish` (win-x64, self-contained)
- WireGuard 설정 파서, native 구조체 번역기, 라우트/NRPT 계획 및 회수 로직
- 서비스가 터널 → 물리 경로 해석 → 라우트 → NRPT 순서로 연결하고, 실패하면 역순으로 롤백
- 구독자별 상태 스트림과 `GetStatusAsync`가 같은 `VpnSession` 상태를 읽음
- 시작 시 이전 프로세스가 남긴 라우트/NRPT를 회수하고, 회수 실패 시 서비스 기동을 중단

## 지금 동작하지 않는 것과 제한

- **실제 VPN 연결 미검증**: 어댑터 생성, 라우트/NRPT 변경, WireGuard handshake는 관리자 권한이 필요해 아직 한 번도 실행되지 않았습니다. 비승격 상태에서 `WireGuardCreateAdapter`가 Win32 error 5(액세스 거부)로 실패하며, 이는 호출이 DLL까지 도달했다는 것만 증명합니다.
- **WFP 킬스위치 미구현**: `SetKillSwitchAsync`는 `StatusCode.Unimplemented`를 던집니다. 성공을 가장하지 않습니다.
- **스플릿 터널 미구현**: 앱별 경로 분기가 없습니다.
- **IPv6 처리 미구현**: 서버/터널은 IPv4 전용이며 IPv6 누수 방지가 없습니다.
- **프로필 목록 RPC 없음**: 앱은 exe 옆의 선택적 `wgnest-profiles.json`만 읽습니다. 실제 개인키는 서비스가 `%ProgramData%\Wgnest\profiles\active.conf`에서 소유하며, 앱 요청과 값이 다르면 서비스가 연결을 거부합니다.
- **기본 서비스 인가**: `AllowedClientPaths`가 비어 있으면 서비스는 자기 이미지만 허용합니다. 앱을 쓰려면 설치 시 `scripts/install-service.ps1 -AllowedClientPath <앱 디렉터리>`로 경로를 설정해야 합니다. 기본 설치만으로 앱이 허용된다고 가정하지 마십시오.

## 빌드와 테스트

```powershell
dotnet build Wgnest.sln -c Release
dotnet test Wgnest.sln -c Release
dotnet run --project tools/Wgnest.PipeHarness
```

## 게시

```powershell
dotnet publish src\Wgnest.Service\Wgnest.Service.csproj -c Release -r win-x64 `
  --self-contained true -o src\Wgnest.Service\bin\publish\win-x64

dotnet publish src\Wgnest.App\Wgnest.App.csproj -c Release -r win-x64 `
  --self-contained true -o src\Wgnest.App\bin\publish\win-x64
```

네이티브 DLL은 저장소에 커밋하지 않습니다. `src/Wgnest.Tunnel/Native/README.md`에 적힌 공식 배포본에서 `wintun.dll`과 `wireguard.dll`을 받아 `src/Wgnest.Tunnel/Native/x64/`에 둡니다. 이 경로는 `.gitignore`로 제외되어 있습니다.
