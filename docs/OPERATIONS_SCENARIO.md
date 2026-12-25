# NVMe 외장 SVN 서버 실전 운영 시나리오 가이드 (v1.1)

외장 20Gbps USB NVMe SSD 1대를 들고 **PC A ↔ PC B ↔ PC C**를 오가며 개발하는 **이동식 개인 SVN 워크플로우**와 **상시 안전 운영·장애 복구 시나리오**입니다. **v1.1 이지 모드(원클릭 자동 연결 / 안전 해제)**를 기준으로 정리했습니다.

> 전체 화면과 고급 탭 세부 옵션은 [USER_MANUAL.md](USER_MANUAL.md)를 참고하세요.

---

## 전체 작업 흐름도 (이지 모드 기준)

```mermaid
flowchart LR
    A1["1. PC A: SSD 연결<br/>[새 연결 / 자동 설정 및 시작]"]
    A2["2. PC A: 작업 & 커밋<br/>(svn://127.0.0.1:3690/ProjectA)"]
    A3["3. PC A: 작업 종료<br/>[안전 해제 (백업+중지+분리)]"]
    B1["4. PC B: SSD 연결<br/>[새 연결 / 자동 설정 및 시작]"]
    B2["5. PC B: Update → 작업 → Commit<br/>(동일 주소 localhost, relocate 불필요)"]
    B3["6. PC B: [안전 해제]<br/>후 PC A/C 복귀"]

    A1 --> A2 --> A3 --> B1 --> B2 --> B3 --> A2
```

### 이동식 운영의 3대 황금 규칙
1. **체크아웃 주소는 모든 PC에서 `svn://127.0.0.1:3690/<저장소명>`으로 통일**합니다(`relocate` 불필요).
2. **SVN 저장소(`S:\Repositories`)는 외장 NVMe SSD에**, **작업 사본(`C:\Work\ProjectA`)은 각 PC의 내장 SSD에** 둡니다.
3. **매니저 실행 파일(`NvmeSvnManager.exe`)은 각 PC의 내장 드라이브(예: `C:\Tools\NvmeSvnManager\`)**에 두고 실행합니다.

---

## 권장 외장 SSD(`S:\`) 폴더 구조 및 PC별 배치

```text
S:\                              (NTFS 포맷 필수)
├── Repositories\                ◀ [필수] SVN 저장소 본체 (프로젝트·이력·계정 passwd 포함)
│   ├── ProjectA\
│   └── SharedAssets\
└── _SvnKit\                     ◀ [권장] 새 PC(B, C) 초기 세팅용 배포 폴더
    ├── NvmeSvnManager.exe       ◀ 독립 실행형 EXE 보관
    ├── Subversion\bin\          ◀ (선택) 포터블 svnserve.exe / svnadmin.exe (자동 탐지 지원)
    └── Docs\                    ◀ (선택) 매뉴얼·운영 시나리오 PDF 2종
```

| 항목 | 권장 위치 | 이유 |
| :--- | :--- | :--- |
| **실제 실행용 `NvmeSvnManager.exe`** | 각 PC 내장 (`C:\Tools\NvmeSvnManager\`) | SSD 분리 시에도 트레이 감시·로그·자동 복구 정상 작동 |
| **작업 사본 (Checkout 폴더)** | 각 PC 내장 (`C:\Work\ProjectA`) | PC A ↔ B ↔ C `svn update` 흐름 유지 및 SSD 분실 대비 |
| **백업 폴더 (`hotcopy`)** | 각 PC 내장 (`D:\SVN_Backups`) | 외장 SSD 고장 대비 (동일 드라이브 백업 자동 차단) |

---

## 시나리오 1: 외장 NVMe SSD 최초 준비 및 PC A 시작 (이지 모드)

1. 외장 NVMe SSD를 PC A에 연결하고 `NvmeSvnManager.exe`를 실행합니다(관리자 권한 자동 요청).
2. 기본 화면인 **이지 모드**에서 **`[새 연결 / 자동 설정 및 시작]`**을 클릭합니다.

![이지 모드 원클릭 연결 화면](screenshots/easy_mode.png)

3. 매니저가 아래 단계를 자동으로 진행합니다.
   - **외장 드라이브 감지**: 1대면 자동 선택(2대 이상이면 선택 팝업 표시)
   - **NTFS 확인**: `exFAT` 등 비-NTFS일 경우에만 경고 팝업 → NTFS 포맷 후 다시 시도
   - **드라이브 문자 고정**: `S:`(사용 중이면 `T:` 등 미사용 문자 추천) 변경 확인 팝업
   - **절전 자동 해제**: USB 선택적 절전 및 디스크 유휴 끄기(`DISKIDLE`) 자동 해제
   - **실행 파일 자동 탐지 & 서비스 등록/시작**: `svnserve.exe`/`svnadmin.exe` 자동 탐색(외장 `\_SvnKit\Subversion\bin` 포함) → 서비스 등록/갱신(`delayed-auto` + 장애 자동 재시작) 및 즉시 시작
   - **첫 저장소 생성 제안**: 저장소가 0개면 바로 `+ 새 저장소` 팝업을 띄워 생성하고 `passwd` 파일에 계정을 등록할 수 있습니다.
4. 상단 4-카드 대시보드가 모두 녹색(**`외장 USB 1대 연결`**, **`절전 해제 완료`**, **`실행 중`**)인지 확인합니다.

### PC A에서 체크아웃 → 작업 → 커밋
```powershell
# PC A에서 최초 체크아웃 (항상 127.0.0.1 사용)
svn checkout svn://127.0.0.1:3690/ProjectA C:\Work\ProjectA --username dev

# 작업 후 커밋
cd C:\Work\ProjectA
svn status
svn commit -m "PC A: 초기 구조 및 기능 구현"
```

---

## 시나리오 2: 작업 종료 후 PC A 로컬 백업 & 안전 분리 (이지 모드)

1. 작업 폴더에서 모든 변경 사항을 `svn commit`으로 커밋합니다.
2. 이지 모드에서 **`[안전 해제 (백업 + 중지 + 분리)]`**를 클릭합니다.

![이지 모드 안전 해제 확인 팝업](screenshots/easy_disconnect_dialog.png)

3. 통합 확인 팝업에서 옵션을 확인하고 **`[안전 해제 진행]`**을 누릅니다.
   - **분리 전 로컬 백업 (`hotcopy`)**: 안전한 내장 데이터 드라이브(예: `D:\SVN_Backups`) 자동 추천
   - **무결성 검증 (`verify`)**: 필요 시 체크해 복제본 손상 여부 확인
   - **SVN 서비스 안전 중지**: 열려 있는 파일 핸들 해제 (중지 실패 시 안전 제거 자동 중단)
   - **외장 SSD 안전 제거(Eject)**: 직접 제거 성공 시 즉시 케이블 분리 가능, 거부 시 열린 Windows **하드웨어 안전하게 제거** 창에서 꺼내기 후 분리

---

## 시나리오 3: PC B(또는 PC C)로 이동해 이어서 작업 & PC A 복귀

1. **PC B 최초 연결 시**: `S:\_SvnKit\NvmeSvnManager.exe`를 `C:\Tools\NvmeSvnManager\`로 복사해 실행하고 **`[새 연결 / 자동 설정 및 시작]`**을 클릭합니다. (2회차부터는 꽂고 버튼 한 번이면 끝납니다.)
2. 계정(`passwd`)과 설정(`svnserve.conf`)은 외장 SSD 안에 들어 있으므로 계정을 다시 만들 필요가 없습니다.
3. PC B에서 작업 후 커밋합니다.
```powershell
# PC B 최초 1회
svn checkout svn://127.0.0.1:3690/ProjectA C:\Work\ProjectA --username dev

# PC B 2회차 이후
cd C:\Work\ProjectA
svn update
svn commit -m "PC B: UI 보완 및 버그 수정"
```
4. 작업 종료 시 PC B에서도 **`[안전 해제 (백업 + 중지 + 분리)]`**를 클릭해 백업·중지·안전 제거 후 분리합니다.
5. PC A로 돌아와 SSD 연결 → **`[새 연결 / 자동 설정 및 시작]`** → 기존 작업 폴더에서 `svn update`만 실행하면 PC B 커밋이 그대로 반영됩니다.

---

## 시나리오 4: 세부 설정 · 정기 예약 백업 · 상시 감시 (고급 모드)

상단 우측 **`[고급 모드]`** 버튼을 누르면 5개 세부 탭을 사용할 수 있습니다.

- **탭 1 (`드라이브 & USB 전원`)**: 비-NTFS 행 강조, 저장소 드라이브 강조, 수동 문자 변경 및 전원 복구
- **탭 2 (`SVN 서비스 & 저장소`)**: 포트 변경, 방화벽 프로파일 선택(`private,domain`/`private`/`any`), `svnserve.conf` 편집, 저장소 폴더 열기
- **탭 3 (`백업 & 자동 스케줄러`)**: `DAILY`/`WEEKLY` + `DateTimePicker`(`HH:mm`) + `SYSTEM` 무인 예약 백업 등록 및 다음 실행 시간 확인

![고급 모드 탭 3: 백업 & 자동 스케줄러](screenshots/tab3_backup_scheduler.png)

- **탭 4 (`로그 & 안전 옵션`)**: 트레이 최소화, 10초 주기 + `WM_DEVICECHANGE` 분리 감지, 재연결 시 자동 재시작, Windows 로그인 시 자동 시작, `config.json`/`manager.log` 바로 열기

![고급 모드 탭 4: 로그 & 안전 옵션](screenshots/tab4_log_options.png)

---

## 빠른 체크리스트 (탭 5에서 직접 체크 가능)

![고급 모드 탭 5: 빠른 체크리스트](screenshots/tab5_quick_checklist.png)

| 시점 | 확인 항목 |
| :--- | :--- |
| **PC 이동 전 (뽑기 전)** | ① `svn status` / `svn commit` 완료 → ② 이지 모드 **`[안전 해제]`** (백업 + 중지 + Eject) |
| **새 PC 연결 후 (꽂은 후)** | ① 이지 모드 **`[새 연결 / 자동 설정 및 시작]`** → ② 상단 대시보드 녹색 확인 → ③ **`svn update`** |
| **장애/돌발 분리 시** | ① 케이블 재연결 → ② 하단 컬러 로그에서 자동 복구 확인 → ③ 필요 시 `verify` 체크 백업으로 무결성 검증 |
