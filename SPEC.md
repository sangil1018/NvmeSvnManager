# NVMe 외장 SVN 서버 매니저 (NvmeSvnManager) 사양서

## 목표
- Windows용 초경량 포터블 단일 실행 파일(`publish/NvmeSvnManager.exe`) 생성
- 외장 20Gbps USB NVMe SSD를 SVN 서버 저장소로 안정적으로 운영하기 위한 원클릭 매니저

## 핵심 기능 및 완료 기준 (Acceptance Criteria)
1. **드라이브 & USB 전원 관리**
   - USB 외장 드라이브 목록 조회 (드라이브 문자, 라벨, 파일시스템, 용량, 모델, Volume GUID)
   - `exFAT` 등 비-NTFS 파일시스템 경고 표시
   - 드라이브 문자 변경/고정 기능 (`C:` 변경 차단, 사용 중 문자 차단)
   - `powercfg` USB 선택적 절전 해제(AC/DC) + WMI `MSPower_DeviceEnable` USB 장치 전원 관리 일괄 해제 및 기본값 복구
2. **SVN 서비스 & 저장소 관리**
   - `svnserve.exe`를 `--service -r <루트> --listen-port <포트>` + `depend= Tcpip`로 Windows 서비스 등록/제거/시작/중지/재시작
   - Windows Defender 방화벽 TCP 인바운드 규칙 자동 추가/정리
   - `svnadmin create` 새 저장소 생성 및 `svnserve.conf`, `passwd` 바로 열기
3. **백업 & 자동 스케줄러**
   - `svnadmin hotcopy` 다중 저장소 자동 순회 백업
   - 실행 전 외장 드라이브 연결 여부 선검증(분리 시 백업 중단)
   - 보존 개수(`RetentionCount`) 초과 타임스탬프 폴더만 안전 정리 (사용자 수동 폴더 보호)
   - `--run-backup` CLI 무창 실행 + `schtasks` 작업 스케줄러 등록/조회/삭제
4. **로그 & 안전 옵션**
   - `logs/manager.log` 기록 + UI 실시간 로그
   - 시스템 트레이 최소화 + 10초 주기 외장 저장소 분리 감지 알림
5. **빌드 및 테스트 통과 기준**
   - `powershell -ExecutionPolicy Bypass -File scripts\build_and_verify.ps1` 종료 코드 `0`
   - `dotnet test` 전체 통과
   - `publish\NvmeSvnManager.exe` 생성 확인
