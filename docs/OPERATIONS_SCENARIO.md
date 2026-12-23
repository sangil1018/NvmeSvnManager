# NVMe 외장 SVN 서버 실전 운영 시나리오 가이드

외장 20Gbps USB NVMe SSD 1대를 들고 **PC A ↔ PC B ↔ PC C**를 오가며 개발하는 **이동식 개인 SVN 워크플로우**와 **상시 안전 운영·장애 복구 시나리오**를 스크린샷과 함께 단계별로 정리한 가이드입니다.

> 기본 기능 상세 설명은 [USER_MANUAL.md](USER_MANUAL.md)를 참고하세요.

---

## 전체 작업 흐름도 (PC A ↔ PC B ↔ PC C)

```mermaid
flowchart LR
    A1["1. PC A 초기 세팅<br/>(NTFS · S: 고정 · 절전 해제 · 서비스 시작)"]
    A2["2. PC A 작업 & 커밋<br/>(svn://127.0.0.1:3690/ProjectA)"]
    A3["3. PC A 백업 & 안전 분리<br/>(hotcopy · 서비스 중지 · 안전 제거)"]
    B1["4. PC B 연결 & 서비스 시작<br/>(S: 확인 · 시작 클릭)"]
    B2["5. PC B Update → 작업 → Commit<br/>(동일 주소 localhost, relocate 불필요)"]
    B3["6. PC B 안전 분리 후 PC A/C 복귀<br/>(Update로 즉시 이어서 작업)"]

    A1 --> A2 --> A3 --> B1 --> B2 --> B3 --> A2
```

### 이동식 운영의 3대 황금 규칙
1. **체크아웃 주소는 모든 PC에서 `svn://127.0.0.1:3690/<저장소명>`으로 통일**합니다(`relocate` 불필요).
2. **SVN 저장소(`S:\Repositories`)는 외장 NVMe SSD에**, **작업 사본(`C:\Work\ProjectA`)은 각 PC의 내장 SSD에** 둡니다.
3. **매니저 실행 파일(`NvmeSvnManager.exe`)은 각 PC의 내장 드라이브(예: `C:\Tools\NvmeSvnManager\`)**에 두고 실행합니다(`.NET` 미설치 PC는 `publish-standalone\NvmeSvnManager.exe` 사용).

---

## 권장 외장 SSD(`S:\`) 폴더 구조 및 각 PC 내장 파일 위치

### 1. 외장 NVMe SSD(`S:\`)에 넣어 다닐 파일
```text
S:\                              (NTFS 포맷 필수)
├── Repositories\                ◀ [필수] SVN 저장소 본체 (프로젝트·이력·계정 passwd 포함)
│   ├── ProjectA\
│   └── SharedAssets\
└── _SvnKit\                     ◀ [권장] 새 PC(B, C) 초기 세팅용 배포 폴더
    ├── NvmeSvnManager.exe       ◀ 독립 실행형(publish-standalone\NvmeSvnManager.exe, 68.45 MB)
    ├── Subversion\              ◀ (선택) 포터블 svnserve.exe / svnadmin.exe 폴더
    └── Docs\                    ◀ (선택) 매뉴얼·운영 시나리오 PDF 2종
        ├── NvmeSvnManager_UserManual.pdf
        └── NvmeSvnManager_OperationsScenario.pdf
```

### 2. 외장 SSD가 아닌 각 PC 내장 드라이브에 두어야 할 파일

| 항목 | 권장 위치 | 이유 |
| :--- | :--- | :--- |
| **실제 실행용 `NvmeSvnManager.exe`** | 각 PC 내장 (`C:\Tools\NvmeSvnManager\`) | 외장 SSD(`S:\_SvnKit\`)에서 복사해 내장에서 실행해야 SSD 분리 시 트레이 감시·로그·자동 복구가 정상 작동 |
| **작업 사본 (Checkout 폴더)** | 각 PC 내장 (`C:\Work\ProjectA`) | PC A ↔ B ↔ C 간 `svn update` 흐름 유지 및 외장 SSD 분실 시 이중 안전망 |
| **백업 폴더 (`hotcopy`)** | 각 PC 내장 (`D:\SVN_Backups`) | 외장 SSD 고장 대비 (동일 드라이브 백업은 매니저에서 자동 차단됨) |

> **요약**: 외장 SSD에는 **`Repositories\`**와 새 PC 복사용 **`_SvnKit\NvmeSvnManager.exe`(독립 실행형)**만 넣어 다니고, 새 PC에 처음 연결할 때 `NvmeSvnManager.exe`를 그 PC의 `C:\Tools\NvmeSvnManager\`로 한 번 복사해 실행하면 됩니다.

---

## 시나리오 1: 외장 NVMe SSD 최초 준비 (PC A)

### Step 1-1. 외장 SSD 연결 및 파일시스템 점검 (`exFAT` 경고 확인)
새로 구매한 외장 NVMe SSD는 출고 시 `exFAT`로 포맷되어 있는 경우가 많습니다. 매니저를 실행해 **탭 1(`1. 드라이브 & USB 전원`)**에서 파일시스템을 먼저 확인합니다.

![시나리오 1-1: exFAT 파일시스템 경고](screenshots/scenarios/step0_exfat_warning.png)

- **`exFAT` 경고(붉은 문구)가 표시되면**: Windows 탐색기(드라이브 우클릭 → 포맷) 또는 디스크 관리에서 **NTFS**로 포맷한 뒤 **`드라이브 새로고침`**을 누르세요.

### Step 1-2. 드라이브 문자 `S:` 고정 및 USB/디스크 절전 일괄 해제
NTFS 확인 후, 어느 PC에서든 동일한 경로(`S:\Repositories`)를 쓰도록 문자를 `S:`로 고정하고 절전을 해제합니다.

![시나리오 1-2: NTFS 확인, S: 고정 및 절전 해제 완료](screenshots/scenarios/step1_drive_ready.png)

1. 목록에서 외장 USB NVMe 드라이브 클릭 → 하단에 녹색 **`NTFS 확인됨`** 메시지 확인.
2. 대상 문자를 **`S:`**로 선택 → **`선택 드라이브 문자 변경/고정`** 클릭 (탭 2 저장소 루트도 `S:\Repositories`로 자동 반영).
3. **`USB/디스크 절전 일괄 해제 (권장)`** 클릭 → 상단 상태바가 **`USB/디스크 절전: 해제됨`**(녹색)으로 바뀌는지 확인.

---

## 시나리오 2: PC A에서 저장소 생성 → 체크아웃 → 작업 → 커밋

### Step 2-1. SVN 서비스 등록·시작 및 새 저장소 생성
**탭 2(`2. SVN 서비스 & 저장소`)**로 이동해 서비스를 등록·시작하고 프로젝트 저장소를 생성합니다.

![시나리오 2-1: PC A SVN 서비스 실행 및 ProjectA 생성](screenshots/scenarios/step2_pc_a_svn_running.png)

1. `svnserve.exe`, `svnadmin.exe`, `저장소 루트 경로(S:\Repositories)`, `포트(3690)`를 확인합니다.
2. **`서비스 등록/갱신`** 클릭 → `지연된 자동 시작(delayed-auto)` + `자동 복구 정책` + `개인/도메인 방화벽 허용`이 한 번에 적용됩니다.
3. **`시작`** 클릭 → 상단 상태바가 **`SVN: 실행 중`**(녹색)으로 변경됩니다.
4. 하단 간편 저장소 도구에서 `익명 차단 + 인증 강제` 체크 유지 → `ProjectA` 입력 → **`새 저장소 생성`** 클릭.
5. 드롭다운에서 `S:\Repositories\ProjectA` 선택 → **`passwd 열기`** 클릭 후 `[users]` 섹션에 계정 등록 후 저장:
   ```ini
   [users]
   dev = strong_password_123
   ```

### Step 2-2. PC A에서 Checkout → 작업 → Commit
PC A의 내장 드라이브(`C:\Work\ProjectA`)에 체크아웃하여 개발 후 커밋합니다.

```powershell
# PC A에서 최초 체크아웃 (항상 127.0.0.1 사용)
svn checkout svn://127.0.0.1:3690/ProjectA C:\Work\ProjectA --username dev

# 작업 후 커밋
cd C:\Work\ProjectA
svn status
svn commit -m "PC A: 초기 구조 및 기능 구현"
```
> TortoiseSVN 사용 시에도 동일하게 URL에 `svn://127.0.0.1:3690/ProjectA`를 입력해 체크아웃/커밋합니다.

---

## 시나리오 3: 작업 종료 후 PC A 로컬 백업 & 안전 분리

외장 SSD를 뽑아 다른 PC로 이동하기 전에는 **① 로컬 백업(권장) → ② 서비스 중지 → ③ 안전 제거** 순서를 지킵니다.

### Step 3-1. 이동 전 즉시 백업(`hotcopy`) 및 정기 백업 등록
**탭 3(`3. 백업 & 자동 스케줄러`)**에서 PC A의 내장 드라이브(예: `D:\SVN_Backups`)에 무중단 복제를 수행합니다.

![시나리오 3-1: 이동 전 hotcopy + verify 백업 완료](screenshots/scenarios/step3_backup_before_move.png)

1. 백업 저장 경로가 **원본(`S:`)과 다른 내장 드라이브(`D:\SVN_Backups`)**인지 확인합니다.
2. 필요 시 **`백업 후 무결성 검증(verify)`**을 체크한 뒤 **`지금 즉시 백업 실행 (hotcopy)`** 클릭.
3. 상단 상태바 **`백업: 성공 (...)`** 및 하단 로그 `무결성 검증 통과`를 확인합니다.
4. 상시 자동 백업이 필요하면 **`작업 스케줄러 등록`**을 눌러 매일 지정 시각(예: `03:00`, SYSTEM 무인 실행)에 자동 백업되게 해둡니다.

### Step 3-2. SVN 서비스 중지 후 하드웨어 안전 제거
외장 SSD를 뽑기 직전에 **탭 2**에서 반드시 **`중지`**를 눌러 열려 있는 파일 핸들을 해제합니다.

![시나리오 3-2: 안전 분리 전 SVN 서비스 중지](screenshots/scenarios/step4_safe_stop_before_eject.png)

1. 탭 2에서 **`중지`** 클릭 → 상단 상태바 **`SVN: 중지됨`** 확인.
2. Windows 작업 표시줄 트레이의 **하드웨어 안전하게 제거 및 미디어 꺼내기**에서 외장 NVMe SSD를 안전 제거한 뒤 케이블을 분리합니다.

---

## 시나리오 4: PC B(또는 PC C)로 이동해 이어서 작업 & PC A 복귀

### Step 4-1. PC B에 외장 SSD 연결 및 서비스 시작
PC B에 처음 연결하는 경우에만 **탭 1(`S:` 고정 + 절전 해제) → 탭 2(`서비스 등록/갱신`)**을 1회 진행합니다. 2회차부터는 외장 SSD를 꽂고 **탭 2에서 `시작`**만 누르면 바로 준비됩니다.

![시나리오 4-1: PC B에서 연결 및 서비스 시작](screenshots/scenarios/step5_pc_b_resume.png)

- 상단 상태바 **`외장 USB: 1대`**, **`SVN: 실행 중`**과 드롭다운의 `S:\Repositories\ProjectA` 자동 인식을 확인합니다.
- 계정 정보(`passwd`)와 설정(`svnserve.conf`)이 외장 SSD 안에 들어 있으므로 **계정을 다시 만들 필요가 없습니다.**

### Step 4-2. PC B에서 작업 후 커밋 (최초는 Checkout, 2회차부터는 Update)
```powershell
# PC B 최초 1회
svn checkout svn://127.0.0.1:3690/ProjectA C:\Work\ProjectA --username dev

# PC B 2회차 이후 (PC A에서 커밋한 내용 바로 반영)
cd C:\Work\ProjectA
svn update

# PC B에서 이어서 작업 후 커밋
svn commit -m "PC B: UI 보완 및 버그 수정"
```

### Step 4-3. PC B 안전 분리 후 PC A로 복귀
1. PC B에서도 동일하게 **(권장) 탭 3 `지금 즉시 백업 실행` → 탭 2 `중지` → Windows 안전 제거**로 분리합니다.
2. 다시 PC A에 외장 SSD를 연결하고 탭 2에서 **`시작`**을 누릅니다.
3. PC A의 기존 작업 폴더에서 **`svn update`**만 실행하면 PC B에서 커밋한 내용이 그대로 반영됩니다:
   ```powershell
   cd C:\Work\ProjectA
   svn update
   ```

---

## 시나리오 5: 상시 안전 감시 & 돌발 분리 자동 복구

작업 중 실수로 USB 케이블이 건드려져 일시 분리되거나, PC 재부팅 후 백그라운드 감시를 유지하려면 **탭 4(`4. 로그 & 안전 옵션`)**의 안전 옵션을 활성화합니다.

![시나리오 5: 상시 안전 옵션 및 돌발 분리 자동 복구](screenshots/scenarios/step6_disconnect_recovery.png)

### 권장 체크 구성
- **`창 닫기 시 시스템 트레이로 최소화`**: 창을 닫아도 트레이에서 10초 주기로 드라이브 상태 감시 유지
- **`외장 저장소 드라이브 분리 실시간 감시 및 알림`**: 케이블이 빠지면 즉시 트레이 경고 알림 + 오류 로그 기록
- **`외장 드라이브 재연결 시 SVN 서비스 자동 재시작`**: 케이블을 다시 꽂으면 `NvmeSvnServer`를 자동으로 중지 후 재시작해 끊김 복구
- **`Windows 로그인 시 시스템 트레이로 자동 시작`**: PC를 켤 때 UAC 방해 없이 트레이로 자동 실행

---

## 빠른 체크리스트 (이동 전후 10초 점검)

| 시점 | 확인 항목 |
| :--- | :--- |
| **PC 이동 전 (뽑기 전)** | ① 현재 PC 작업 폴더 `svn status`로 미커밋 파일 없음 확인 → ② `svn commit` 완료 → ③ (권장) 탭 3 즉시 백업 → ④ 탭 2 **`중지`** → ⑤ Windows 안전 제거 |
| **새 PC 연결 후 (꽂은 후)** | ① 탭 1 드라이브 문자 `S:` & NTFS 확인 → ② 탭 2 **`시작`** (`SVN: 실행 중`) → ③ 작업 폴더에서 **`svn update`** 실행 후 작업 시작 |
| **장애/분리 발생 시** | ① 케이블 재연결 → ② 탭 4 자동 복구 로그(`서비스 'NvmeSvnServer' 시작 완료`) 확인 → ③ 필요 시 탭 3 `verify` 백업으로 저장소 무결성 점검 |
