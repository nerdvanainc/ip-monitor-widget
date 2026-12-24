# 진행 상황

## 결정

- 멀티 플랫폼(Avalonia 12, .NET 10), GitHub 공개(MIT), 공개 문서는 한/영 병행.
- 빌드, 시험, 실행은 자율. 푸시와 GitHub 저장소 생성은 사용자 확인 후.
- 커밋 작성자는 nerdvana-sj, 회사 메일(이 저장소의 로컬 git 설정이므로 다른 PC에서는 다시 설정).
- 저장소는 nerdvanainc/ip-monitor-widget(공개, 2026-12-25). 소개 페이지 원본은 회사 사이트 저장소의 src/content/pages/ip-monitor-widget.*.yml이다.

## 상태 (2026-12-25)

- 완료: Core, Platform, App, 제조사 목록 업데이트, 호스트 이름, SSH/TELNET/HTTP 확인, 스캔 범위 지정, 장치별 접속/끊김 알림, 공개 문서, 자동 시험과 릴리스 워크플로, 패키징 스크립트.
- 확인: Windows 11에서 배포 exe로 실제 스캔(arp -a의 같은 대역 장치가 모두 목록에 있음), PING, 제조사 업데이트, 종료.
  WSL2에서 Linux 배포 파일의 실행, 화면, 두 번째 실행, 종료.
  GitHub Actions 시험이 Windows, Linux, macOS에서 통과.
- 미확인: macOS 실기, 일반 Linux 데스크톱,  실제 보드 전원 시험(docs/2026-12-25/[01]).
- 공개(2026-12-25): v0.1.0 릴리스(5개 배포 파일, 해시 대조와 Windows/Linux 실행 확인), 소개 페이지 https://nerdvana.co.kr/ip-monitor-widget/ (한/영).

## 남은 일

1. 실기 확인 절차 수행.
2. 검색 등록(구글, 네이버 등)에 소개 페이지 추가.
