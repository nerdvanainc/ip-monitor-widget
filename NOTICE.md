# IP Monitor Widget 고지

한국어(이 문서) · English: [NOTICE.en.md](NOTICE.en.md)

제작·유지보수: © 2026 Nerdvana Inc. (㈜너드바나), https://nerdvana.co.kr

라이선스 본문은 [LICENSE](LICENSE)(MIT)입니다.

## 보증 없음

이 소프트웨어는 있는 그대로 제공되며 어떤 보증도 하지 않습니다. 사용으로 생긴 손해에 대해 저작권자는 책임지지 않습니다. 자세한 문구는 [LICENSE](LICENSE)를 따릅니다.

## 네트워크 스캔과 사용자 책임

이 프로그램은 선택한 어댑터의 대역에 있는 모든 주소로 요청을 계속 보냅니다. Windows에서는 ARP 요청을, Linux와 macOS에서는 1바이트 UDP 패킷(포트 9)을 보내 운영체제가 ARP 요청을 하게 합니다. 찾은 장치에는 다음 요청도 보냅니다.

- 이름 확인: 장치에 mDNS(UDP 5353)와 NetBIOS(UDP 137)로, 사설 주소를 쓰는 DNS 서버와 게이트웨이에 DNS(UDP 53)로 묻습니다.
- 서비스 확인: TCP 22, 23, 80과 설정에 더한 포트에 접속해 보고 바로 끊습니다. 자료를 보내거나 로그인을 시도하지 않습니다. 설정에서 끌 수 있습니다. 접속을 하나만 받는 장치에서는 확인하는 순간 다른 접속이 거절될 수 있습니다.

PING은 사용자가 창을 열었을 때만 보냅니다. SSH와 TELNET은 사용자가 눌렀을 때 PC에 있는 프로그램을 띄워 접속합니다.

네트워크에 따라 보안 장비가 이 동작을 스캔으로 감지할 수 있습니다. 직접 관리하거나 허락받은 네트워크에서만 사용하십시오. 판단과 책임은 사용자에게 있습니다.

## 데이터

- 별명, SSH 사용자 이름, 장치 기록(MAC, IP, 호스트 이름, 시각), 설정은 아래 폴더의 `data.json`에, 접속 이력(시각, MAC, IP)은 `history.csv`에만 저장됩니다. 비밀번호는 저장하지 않습니다. 받은 제조사 목록과 오류 기록 `crash.log`도 같은 폴더에 있습니다.
  - Windows: `%APPDATA%\IpMonitorWidget`
  - Linux: `~/.config/IpMonitorWidget`
  - macOS: `~/Library/Application Support/IpMonitorWidget`
- 이 파일에는 내 네트워크의 장치 정보가 들어 있으므로, 이슈에 첨부하거나 다른 사람에게 보낼 때 유의하십시오.
- 자동 실행을 켜면 사용자 단위로 등록합니다. Windows는 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, Linux는 `~/.config/autostart`, macOS는 `~/Library/LaunchAgents`입니다. 프로그램을 지우기 전에 설정에서 자동 실행을 끄십시오.
- 텔레메트리, 자동 업데이트 확인, 오류 보고가 없습니다. 인터넷은 설정에서 제조사 목록 [업데이트]를 누를 때만 쓰고, `standards-oui.ieee.org`에서 파일 세 개를 받습니다. 이때 IEEE 서버에는 일반적인 웹 접속처럼 내 공인 IP와 프로그램 이름, 버전이 전달됩니다.

## 서명되지 않은 실행 파일

Windows 실행 파일에는 코드 서명이 없고 macOS 앱은 공증을 받지 않았습니다. 처음 실행할 때 경고가 뜰 수 있습니다. 받은 파일이 맞는지는 릴리스의 `SHA256SUMS.txt`와 비교해 확인하십시오.

## 제조사 이름과 상표

제조사 이름은 IEEE가 공개한 MAC 주소 등록부에서 가져왔고, 장치를 설명하는 용도로만 표시합니다. 이 소프트웨어는 IEEE나 표시되는 회사들과 제휴, 후원, 보증 관계가 없습니다. 모든 이름과 상표는 각 소유자의 것입니다.

## 서드파티 구성 요소

배포 파일에 들어 있는 구성 요소와 라이선스는 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)에 있습니다.
