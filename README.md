# IP Monitor Widget: 방금 켠 장비의 IP를 바로 찾는 위젯

한국어(이 페이지) · English: [README.en.md](README.en.md)

제작·유지보수: [Nerdvana Inc.](https://nerdvana.co.kr) (㈜너드바나) · 라이선스 MIT · [고지](NOTICE.md)

DHCP로 접속하는 보드를 개발하면, 보드가 받은 IP를 알아내려고 공유기 관리 페이지를 자꾸 열게 됩니다. IP Monitor Widget은 로컬 네트워크를 계속 스캔해서 새로 접속한 장치의 IP와 MAC 주소를 작은 창 맨 위에 보여 줍니다. IP를 클릭하면 복사됩니다.

![IP Monitor Widget 시연 화면: 가짜 장치 목록](docs/images/widget-demo.ko.png)

*`--demo` 모드 화면입니다. 장치와 별명은 모두 시연용 가짜 데이터입니다.*

## 무엇을 하는 도구인가

- **새 장치를 맨 위에** 최근 접속한 순서로 보여 줍니다. 5분 안에 접속한 장치에는 NEW가 붙습니다(1~120분으로 조절).
- **별명**을 붙일 수 있습니다. 별명은 MAC 주소에 저장되므로 DHCP로 IP가 바뀌어도 따라갑니다.
- **PING 시험**을 장치마다 창으로 띄웁니다. 1초 간격으로 응답 시간, 손실률, 최소/평균/최대를 보여 주고, 여러 장치를 동시에 시험할 수 있습니다.
- **호스트 이름**을 알려 주는 장치는 이름도 표시합니다.
- **SSH, TELNET, HTTP** 포트가 열려 있으면 카드에 표시합니다. HTTP를 누르면 브라우저로 엽니다.
- **제조사**를 MAC 주소로 찾아 표시합니다. 목록은 프로그램에 들어 있고, 설정에서 IEEE 최신 목록으로 업데이트할 수 있습니다.
- 응답이 끊긴 장치는 접힌 "연결 안 됨" 그룹으로 내려갑니다.
- 관리자 권한이 필요 없습니다. 한국어와 영어를 지원합니다.

## 지원 환경

| OS | 버전 | 검증 상태 |
|---|---|---|
| Windows (x64) | 10, 11 | Windows 11에서 실제 네트워크로 확인 |
| Linux (x64, arm64) | glibc 2.27 이상, X11 또는 XWayland | WSL2(Ubuntu 22.04)에서 실행과 ARP 조회 확인. 일반 데스크톱은 미확인 |
| macOS (Apple 칩, Intel) | 15 이상 | 실제 기기 미확인. 써 보신 결과를 이슈로 알려 주시면 도움이 됩니다 |

.NET은 따로 설치하지 않아도 됩니다. 전역 단축키는 Windows에서만 됩니다. Linux의 트레이 아이콘은 데스크톱 환경에 따라 보이지 않을 수 있는데, 그때는 프로그램을 한 번 더 실행하면 기존 창이 앞으로 나옵니다. Linux에서 한글이 네모로 나오면 한글 글꼴(예: `fonts-noto-cjk`)을 설치하십시오.

## 다운로드와 실행

[Releases 페이지](https://github.com/nerdvanainc/ip-monitor-widget/releases)에서 OS에 맞는 파일을 받아 압축을 풀고 실행합니다. `SHA256SUMS.txt`로 받은 파일을 확인할 수 있습니다.

- **Windows**: `IpMonitorWidget.exe`. 코드 서명이 없어 SmartScreen 경고가 뜰 수 있습니다.
- **Linux**: `./IpMonitorWidget`
- **macOS**: `IP Monitor Widget.app`. 공증을 받지 않아 첫 실행이 막힙니다. "시스템 설정 > 개인정보 보호 및 보안"에서 허용하십시오. 로컬 네트워크 접근을 물으면 허용해야 장치를 찾을 수 있습니다.

## 사용법

| 하려는 일 | 방법 |
|---|---|
| IP 복사 | 카드의 IP 클릭 |
| 별명 붙이기 | "별명 추가" 클릭 후 입력, Enter로 저장, Esc로 취소 |
| PING | 카드의 PING 버튼 |
| MAC·호스트 이름 복사, 브라우저로 열기, 이름과 서비스 다시 확인, 기록 삭제 | 카드 우클릭 |
| 창 숨기기, 다시 열기 | ✕로 숨기고 트레이 아이콘으로 다시 열기. Windows는 `Ctrl+Alt+Shift+I`도 가능 |
| 스캔할 어댑터, 스레드 수, 포트 확인 끄기, 제조사 목록 | 설정(⚙) |

`--demo`로 실행하면 네트워크를 쓰지 않고 가짜 장치로 화면을 볼 수 있습니다.

## 새 장치를 찾는 데 걸리는 시간

여러 스레드가 대역의 모든 주소에 ARP로 묻는 일을 반복합니다. Windows에서 254개 주소(/24)를 한 바퀴 도는 시간을 재 보니 64스레드는 약 12.7초, 기본값인 128스레드는 약 6.4초였습니다. 새 장치는 보통 한두 바퀴 안에 나타납니다. 더 빨라야 하면 설정에서 스레드를 256까지 올릴 수 있습니다.

연속 세 바퀴 응답하지 않으면 "연결 안 됨"으로 내립니다. 절전 중인 장치는 응답을 몇 번씩 거르기도 하므로, 2분 안에 같은 IP로 돌아오면 NEW를 붙이지 않고 원래 자리에 둡니다. IP가 바뀌었으면 바로 NEW가 됩니다.

## 알아 둘 한계

- **같은 네트워크만 보입니다.** 라우터 너머의 장치, AP 격리가 켜진 Wi-Fi의 다른 장치는 찾을 수 없습니다.
- **랜덤 MAC**을 쓰는 스마트폰이나 PC는 MAC이 바뀌면 새 장치로 나오고, 제조사 대신 "랜덤 MAC"으로 표시됩니다.
- **제조사**는 네트워크 칩이나 모듈의 제조사일 수 있어 제품 제조사와 다를 수 있습니다.
- **호스트 이름**은 장치가 mDNS나 NetBIOS로 답하거나, 공유기의 DNS가 알고 있을 때만 나옵니다. ESP-IDF의 mDNS는 주소로 이름을 묻는 요청에 기본으로 답하지 않으므로 펌웨어에서 `CONFIG_MDNS_RESPOND_REVERSE_QUERIES`를 켜야 합니다.
- **SSH, TELNET, HTTP 표시**는 기본 포트(22, 23, 80)가 접속을 받는다는 뜻입니다. 로그인이 되는지는 확인하지 않고, 다른 포트를 쓰는 서비스는 찾지 못합니다. 접속 직후 약 3분 동안 네 번, 그 뒤로 30분마다 확인하므로 방금 바뀐 상태는 늦게 보일 수 있습니다.
- **PING을 막은 장치**는 목록에 있어도 PING은 100% 손실로 나올 수 있습니다.
- **/22보다 큰 대역**은 내 IP가 속한 /24만 스캔합니다.
- **macOS와 Linux**는 OS의 ARP 표를 읽기 때문에 끊김을 늦게 알아챌 수 있습니다. macOS가 더 늦을 수 있습니다.
- ARP 요청을 계속 보내므로, 회사나 기관의 네트워크에서는 보안 장비가 스캔으로 감지할 수 있습니다. 관리 권한이 있거나 허락받은 네트워크에서 쓰십시오.

## 개인정보와 네트워크

장치 목록, 별명, 설정은 내 PC에만 저장합니다. 텔레메트리와 자동 업데이트 확인은 없습니다. 인터넷은 설정에서 제조사 목록 [업데이트]를 누를 때만 쓰며, IEEE에서 목록 전체를 내려받을 뿐 장치의 MAC이나 IP는 보내지 않습니다. 저장 위치는 [NOTICE.md](NOTICE.md)에 있습니다.

## 소스에서 빌드

.NET 10 SDK가 필요합니다.

```bash
dotnet build IpMonitor.slnx -c Release
dotnet test IpMonitor.slnx -c Release
dotnet run --project src/IpMonitor.App -- --demo
bash packaging/make_release.sh 0.1.0 win-x64   # dist/에 배포 파일 생성. Windows에서는 Git Bash 사용
```

macOS용 배포 파일은 macOS에서만 만들 수 있습니다. 내장 제조사 목록은 `tools/BuildVendors`로 다시 만듭니다.

## 라이선스

소스 코드는 MIT입니다([LICENSE](LICENSE)). 배포 파일에 들어 있는 서드파티 구성 요소는 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)에, 변경 내역은 [CHANGELOG.md](CHANGELOG.md)에 있습니다.

## 관련 도구

[COM Port Widget](https://github.com/nerdvanainc/com-port-widget): 방금 꽂은 장비의 COM 포트를 찾는 Windows 위젯입니다.
