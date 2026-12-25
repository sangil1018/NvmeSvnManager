# NVMe 외장 SVN 서버 매니저 (NvmeSvnManager v1.1) 사양서

## 목표
- Windows용 초경량 포터블 단일 실행 파일(`publish/NvmeSvnManager.exe`) 생성
- 외장 20Gbps USB NVMe SSD를 SVN 서버 저장소로 안정적으로 운영하기 위한 원클릭 매니저
- 초보자도 클릭 1~2회로 운영할 수 있는 **이지 모드(기본값)**와 세부 설정을 제공하는 **고급 모드(5개 탭)** 병행 지원

## 핵심 기능 및 완료 기준 (Acceptance Criteria)
1. **이지 모드 (기본) & 모드 전환**
   - `AppConfig.UiMode` 기본값 `"Easy"`, 상단 헤더의 `[이지 모드] / [고급 모드]` 버튼으로 전환 및 저장
   - **원클릭 `새 연결 / 자동 설정 및 시작`**:
     - USB 드라이브 자동 탐색(1대 자동 선택, 복수 선택 팝업, 0대 로컬 선택 안내)
     - 비-NTFS 경고 팝업, 추천 드라이브 문자(`S:`, 사용 중이면 미사용 문자 제안) 고정 확인
     - USB 선택적 절전 및 디스크 유휴 끄기 자동 해제
     - `svnserve.exe`/`svnadmin.exe` 자동 탐지(외장 `_SvnKit\Subversion\bin` 포함, 미발견 시 파일 선택 팝업)
     - 저장소 루트 자동 생성, 기존 서비스 설정 일치 여부(`sc.exe qc`) 점검 후 등록/갱신 및 시작
     - 저장소가 0개일 때 첫 저장소 생성 팝업 제안
   - **원클릭 `안전 해제 (백업 + 중지 + 분리)`**:
     - 통합 확인 팝업(커밋 확인 안내, 백업 경로 자동 추천 및 동일 드라이브 차단, `verify`·서비스 중지·안전 제거 체크)
     - 백업 실패 시 중단(권장) vs 건너뛰고 진행 선택, 서비스 중지 실패 시 안전 제거 자동 중단
     - `cfgmgr32.dll` 직접 Eject 시도(허브/컨트롤러 오제거 차단) 및 `hotplug.dll` 대화상자 폴백
   - 빠른 저장소 선택, `svn://127.0.0.1:<포트>/<저장소명>` URL 복사, `+ 새 저장소`, `passwd 편집`, `지금만 백업`
2. **고급 모드 — 드라이브 & USB 전원 관리**
   - USB 외장 드라이브(UASP 포함) 목록 조회 (드라이브 문자, 라벨, 파일시스템, 용량, 모델, Volume GUID)
   - `exFAT` 등 비-NTFS 경고 배너, 현재 저장소 드라이브 행 강조, `저장소 루트로 지정`
   - 드라이브 문자 변경/고정 기능 (`C:` 변경 차단, 동일/사용 중 문자 차단, 확인 팝업)
   - `powercfg` USB 선택적 절전 + `DISKIDLE` 해제/복구 및 WMI `MSPower_DeviceEnable` 일괄 제어
3. **고급 모드 — SVN 서비스 & 저장소 관리**
   - `svnserve.exe`를 `--service -r <루트> --listen-port <포트>` + `start= delayed-auto` + `depend= Tcpip`로 Windows 서비스 등록/갱신/제거/시작/중지/재시작 및 장애 자동 재시작 정책 적용
   - `svnserve.exe`/`svnadmin.exe` 자동 탐지 및 방화벽 프로파일 선택(`private,domain`, `private`, `any`)
   - `svnadmin create` 새 저장소 생성(익명 차단 기본값, UTF-8 No-BOM), `svnserve.conf`/`passwd`/폴더 열기, 접속 URL 미리보기 및 복사
4. **고급 모드 — 백업 & 자동 스케줄러**
   - `svnadmin hotcopy`(+선택 `svnadmin verify`) 다중 저장소 자동 순회 백업
   - 실행 전 원본/백업 드라이브 접근성 및 동일 물리 드라이브 차단 검증
   - 실패/부분 실패 시 `_FAILED` 격리 및 기존 정상 백업 보존 정리 차단
   - `--run-backup` CLI 무창 실행 + `schtasks` 작업 스케줄러 등록/조회/삭제 및 한/영 다음 실행 시간 요약 파싱
5. **로그 · 안전 옵션 · 품질 기준**
   - 상단 4-카드 상태 대시보드 + 크기 조절 가능한 컬러 콘솔 로그(`RichTextBox`) + `logs/manager.log` 기록
   - GUI 단일 인스턴스 보장(재실행 시 기존 트레이/창 복원)
   - 시스템 트레이 최소화 + 10초 주기/`WM_DEVICECHANGE` 분리 감지 알림 + 재연결 시 서비스 자동 복구 + 로그인 시 자동 시작
   - `AppConfig` 원자적 저장 및 백그라운드 예약 백업 결과 병합(`MergeExternalBackupStatus`)
   - `ApplicationHighDpiMode=PerMonitorV2` 설정 일원화 (`WFAC010` 경고 제거)
6. **빌드 및 테스트 통과 기준**
   - `dotnet build` 경고 `0개` / 오류 `0개`
   - `dotnet test` 전체 `54/54` 통과
   - `publish\NvmeSvnManager.exe` 최종 생성 확인
