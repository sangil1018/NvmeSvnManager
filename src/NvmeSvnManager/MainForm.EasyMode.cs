using NvmeSvnManager.Services;
using NvmeSvnManager.UI;

namespace NvmeSvnManager;

public partial class MainForm
{
    // 이지 모드 전용 컨트롤
    private readonly Panel _easyHeroAccent = new();
    private readonly Label _lblEasyHeroBadge = new();
    private readonly Label _lblEasyHeroTitle = new();
    private readonly Label _lblEasyHeroSubtitle = new();
    private readonly Label _lblEasySteps = new();

    private readonly Button _btnEasyConnect = new();
    private readonly Button _btnEasyDisconnect = new();
    private readonly ComboBox _cmbEasyRepos = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 195 };
    private readonly TextBox _txtEasyUrl = new() { ReadOnly = true, BackColor = UiTheme.PageBg };
    private readonly Button _btnEasyCopyUrl = new() { Text = "URL 복사", Width = 84, Height = 28 };
    private readonly Button _btnEasyNewRepo = new() { Text = "+ 새 저장소", Width = 104, Height = 30 };
    private readonly Button _btnEasyPasswd = new() { Text = "passwd 편집", Width = 104, Height = 30 };
    private readonly Button _btnEasyBackupNow = new() { Text = "지금만 백업", Width = 100, Height = 30 };
    private bool _syncingEasyRepos = false;
    private int _lastUsbCount = 0;

    private void ApplyUiMode(bool easyMode, bool saveConfig)
    {
        _config.UiMode = easyMode ? "Easy" : "Advanced";
        if (saveConfig) _config.Save();

        _pnlEasyView.Visible = easyMode;
        _tabs.Visible = !easyMode;

        if (easyMode)
        {
            UiTheme.StylePrimaryButton(_btnModeEasy);
            _btnModeEasy.Font = new Font("Malgun Gothic", 8.2f, FontStyle.Bold);
            UiTheme.StyleSecondaryButton(_btnModeAdvanced);
            _btnModeAdvanced.Font = new Font("Malgun Gothic", 8.2f, FontStyle.Regular);
            RefreshEasyModeSummary();
        }
        else
        {
            UiTheme.StyleSecondaryButton(_btnModeEasy);
            _btnModeEasy.Font = new Font("Malgun Gothic", 8.2f, FontStyle.Regular);
            UiTheme.StylePrimaryButton(_btnModeAdvanced);
            _btnModeAdvanced.Font = new Font("Malgun Gothic", 8.2f, FontStyle.Bold);
        }
    }

    private void SetEasyModeButtonsEnabled(bool enabled)
    {
        _btnEasyConnect.Enabled = enabled;
        _btnEasyDisconnect.Enabled = enabled;
        _btnEasyNewRepo.Enabled = enabled;
        _btnEasyPasswd.Enabled = enabled;
        _btnEasyBackupNow.Enabled = enabled;
    }

    private void BuildEasyModeView()
    {
        _pnlEasyView.Padding = new Padding(4, 4, 4, 2);
        _pnlEasyView.AutoScroll = true;

        var root = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            BackColor = UiTheme.PageBg
        };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 146));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        root.Controls.Add(BuildEasyHeroCard(), 0, 0);
        root.Controls.Add(BuildEasyActionCards(), 0, 1);
        root.Controls.Add(BuildEasyQuickToolsCard(), 0, 2);

        _pnlEasyView.Controls.Add(root);
    }

    private Panel BuildEasyHeroCard()
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.CardBg,
            Margin = new Padding(0, 0, 0, 8)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.CardBorder);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        _easyHeroAccent.Dock = DockStyle.Left;
        _easyHeroAccent.Width = 6;
        _easyHeroAccent.BackColor = UiTheme.Primary;

        var content = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(16, 6, 16, 6)
        };
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        content.RowStyles.Add(new RowStyle(SizeType.Absolute, 18));

        _lblEasyHeroBadge.Dock = DockStyle.Fill;
        _lblEasyHeroBadge.AutoSize = false;
        _lblEasyHeroBadge.TextAlign = ContentAlignment.MiddleLeft;
        _lblEasyHeroBadge.Font = new Font("Malgun Gothic", 8.5f, FontStyle.Bold);
        _lblEasyHeroBadge.ForeColor = UiTheme.TextMuted;
        _lblEasyHeroBadge.Text = "● 상태 확인 중";

        _lblEasyHeroTitle.Dock = DockStyle.Fill;
        _lblEasyHeroTitle.AutoSize = false;
        _lblEasyHeroTitle.AutoEllipsis = true;
        _lblEasyHeroTitle.TextAlign = ContentAlignment.MiddleLeft;
        _lblEasyHeroTitle.Font = new Font("Malgun Gothic", 14.0f, FontStyle.Bold);
        _lblEasyHeroTitle.ForeColor = UiTheme.TextPrimary;
        _lblEasyHeroTitle.Text = "외장 NVMe SVN 서버 준비";

        _lblEasyHeroSubtitle.Dock = DockStyle.Fill;
        _lblEasyHeroSubtitle.AutoSize = false;
        _lblEasyHeroSubtitle.AutoEllipsis = true;
        _lblEasyHeroSubtitle.TextAlign = ContentAlignment.MiddleLeft;
        _lblEasyHeroSubtitle.ForeColor = UiTheme.TextMuted;
        _lblEasyHeroSubtitle.Text = "아래 버튼 한 번으로 연결·설정·시작 또는 백업·중지·안전 제거를 자동 수행합니다.";

        _lblEasySteps.Dock = DockStyle.Fill;
        _lblEasySteps.AutoSize = false;
        _lblEasySteps.AutoEllipsis = true;
        _lblEasySteps.TextAlign = ContentAlignment.MiddleLeft;
        _lblEasySteps.Font = new Font("Malgun Gothic", 8.3f, FontStyle.Bold);
        _lblEasySteps.ForeColor = UiTheme.TextMuted;
        _lblEasySteps.Text = "자동 연결 순서:  1. 드라이브 감지  →  2. 문자/전원 최적화  →  3. SVN 서비스 등록·시작  →  4. 준비 완료";

        content.Controls.Add(_lblEasyHeroBadge, 0, 0);
        content.Controls.Add(_lblEasyHeroTitle, 0, 1);
        content.Controls.Add(_lblEasyHeroSubtitle, 0, 2);
        content.Controls.Add(_lblEasySteps, 0, 3);

        card.Controls.Add(content);
        card.Controls.Add(_easyHeroAccent);
        return card;
    }

    private TableLayoutPanel BuildEasyActionCards()
    {
        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Margin = new Padding(0, 0, 0, 8)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));

        // 왼쪽: 새 연결 / 자동 설정 및 시작
        var connectCard = CreateEasyBigCard(
            "외장 SSD 연결 및 시작",
            "• 외장 USB 드라이브 자동 탐색 (복수 감지 시 선택 팝업)\n" +
            "• NTFS 확인 · S: 문자 고정 확인 · USB/디스크 절전 자동 해제\n" +
            "• SVN 실행 파일 탐지 · 서비스 자동 등록/갱신 및 즉시 시작",
            _btnEasyConnect,
            "새 연결 / 자동 설정 및 시작",
            isPrimary: true,
            new Padding(0, 0, 5, 0));
        _btnEasyConnect.Click += async (_, _) => await RunEasyConnectWorkflowAsync();

        // 오른쪽: 안전 해제
        var disconnectCard = CreateEasyBigCard(
            "작업 종료 및 안전 분리",
            "• 분리 전 로컬 백업(hotcopy + 선택 verify) 자동 실행\n" +
            "• SVN 서비스 안전 중지 (열린 DB/파일 핸들 해제)\n" +
            "• 완료 후 외장 SSD 안전 제거(Eject) 실행",
            _btnEasyDisconnect,
            "안전 해제 (백업 + 중지 + 분리)",
            isPrimary: false,
            new Padding(5, 0, 0, 0));
        _btnEasyDisconnect.Click += async (_, _) => await RunEasyDisconnectWorkflowAsync();

        grid.Controls.Add(connectCard, 0, 0);
        grid.Controls.Add(disconnectCard, 1, 0);
        return grid;
    }

    private Panel CreateEasyBigCard(
        string heading,
        string bullets,
        Button actionButton,
        string buttonText,
        bool isPrimary,
        Padding margin)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.CardBg,
            Margin = margin,
            Padding = new Padding(14, 10, 14, 10)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.CardBorder);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        var lblHead = new Label
        {
            Dock = DockStyle.Top,
            Height = 24,
            Font = new Font("Malgun Gothic", 10.5f, FontStyle.Bold),
            ForeColor = isPrimary ? UiTheme.Primary : UiTheme.Success,
            Text = heading
        };

        var lblBullets = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 2, 0, 2),
            Font = new Font("Malgun Gothic", 8.5f),
            ForeColor = UiTheme.TextMuted,
            Text = bullets
        };

        actionButton.Text = buttonText;
        actionButton.Dock = DockStyle.Bottom;
        actionButton.Height = 40;
        if (isPrimary) UiTheme.StylePrimaryButton(actionButton);
        else UiTheme.StyleSuccessButton(actionButton);
        // Style*Button 내부에서 Font가 9f로 초기화되므로 반드시 스타일 적용 후 확대 폰트 지정
        actionButton.Font = new Font("Malgun Gothic", 10.0f, FontStyle.Bold);

        card.Controls.Add(lblBullets);
        card.Controls.Add(lblHead);
        card.Controls.Add(actionButton);
        return card;
    }

    private Panel BuildEasyQuickToolsCard()
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.CardBg,
            Margin = new Padding(0),
            Padding = new Padding(14, 8, 14, 6)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.CardBorder);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        var lblTitle = new Label
        {
            Dock = DockStyle.Top,
            Height = 20,
            Font = new Font("Malgun Gothic", 9.6f, FontStyle.Bold),
            ForeColor = UiTheme.TextPrimary,
            Text = "빠른 저장소 · 접속 주소"
        };

        var rowUrl = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 30,
            ColumnCount = 3,
            Padding = new Padding(0, 2, 0, 2)
        };
        rowUrl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 205));
        rowUrl.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        rowUrl.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));

        _cmbEasyRepos.Dock = DockStyle.Fill;
        _cmbEasyRepos.SelectedIndexChanged += (_, _) =>
        {
            if (_syncingEasyRepos) return;
            if (_cmbEasyRepos.SelectedIndex >= 0 && _cmbEasyRepos.SelectedIndex < _cmbExistingRepos.Items.Count)
            {
                _cmbExistingRepos.SelectedIndex = _cmbEasyRepos.SelectedIndex;
                UpdateSvnUrlPreview();
                _txtEasyUrl.Text = _txtSvnUrlPreview.Text;
            }
        };

        _txtEasyUrl.Dock = DockStyle.Fill;
        _txtEasyUrl.Margin = new Padding(8, 2, 6, 0);

        UiTheme.StyleSecondaryButton(_btnEasyCopyUrl);
        _btnEasyCopyUrl.Dock = DockStyle.Fill;
        _btnEasyCopyUrl.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_txtEasyUrl.Text))
            {
                Clipboard.SetText(_txtEasyUrl.Text);
                _logger.Info($"접속 URL 클립보드 복사됨: {_txtEasyUrl.Text}");
            }
        };

        rowUrl.Controls.Add(_cmbEasyRepos, 0, 0);
        rowUrl.Controls.Add(_txtEasyUrl, 1, 0);
        rowUrl.Controls.Add(_btnEasyCopyUrl, 2, 0);

        var rowButtons = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            Padding = new Padding(0, 3, 0, 0),
            WrapContents = false
        };

        UiTheme.StyleSecondaryButton(_btnEasyNewRepo);
        _btnEasyNewRepo.Click += async (_, _) => await RunEasyCreateRepoDialogAsync();

        UiTheme.StyleSecondaryButton(_btnEasyPasswd);
        _btnEasyPasswd.Click += (_, _) => OpenSelectedRepoFile("passwd");

        UiTheme.StyleSecondaryButton(_btnEasyBackupNow);
        _btnEasyBackupNow.Click += async (_, _) => await RunManualBackupAsync(_btnEasyBackupNow);

        rowButtons.Controls.AddRange(new Control[] { _btnEasyNewRepo, _btnEasyPasswd, _btnEasyBackupNow });

        var bottomHint = new Panel { Dock = DockStyle.Bottom, Height = 24 };
        var lblHint = new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.TextMuted,
            Font = new Font("Malgun Gothic", 8.2f),
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "포트·방화벽·자동 백업 스케줄러·체크리스트 등 세부 설정은 고급 모드에서 변경할 수 있습니다."
        };
        var btnOpenAdv = new Button
        {
            Text = "고급 모드 열기 →",
            Dock = DockStyle.Right,
            Width = 128,
            Height = 24
        };
        UiTheme.StyleSecondaryButton(btnOpenAdv);
        btnOpenAdv.Font = new Font("Malgun Gothic", 8.2f);
        btnOpenAdv.Click += (_, _) => ApplyUiMode(easyMode: false, saveConfig: true);

        bottomHint.Controls.Add(lblHint);
        bottomHint.Controls.Add(btnOpenAdv);

        card.Controls.Add(bottomHint);
        card.Controls.Add(rowButtons);
        card.Controls.Add(rowUrl);
        card.Controls.Add(lblTitle);
        return card;
    }

    private void SyncEasyReposDropdown()
    {
        _syncingEasyRepos = true;
        try
        {
            _cmbEasyRepos.Items.Clear();
            foreach (var item in _cmbExistingRepos.Items)
                _cmbEasyRepos.Items.Add(item);

            if (_cmbExistingRepos.SelectedIndex >= 0 && _cmbExistingRepos.SelectedIndex < _cmbEasyRepos.Items.Count)
                _cmbEasyRepos.SelectedIndex = _cmbExistingRepos.SelectedIndex;
            else if (_cmbEasyRepos.Items.Count > 0)
                _cmbEasyRepos.SelectedIndex = 0;

            _txtEasyUrl.Text = _txtSvnUrlPreview.Text;
        }
        finally
        {
            _syncingEasyRepos = false;
        }
    }

    private void RefreshEasyModeSummary()
    {
        var svcStatus = _svnService.GetStatus(_txtServiceName.Text.Trim());
        var repoCount = _cmbExistingRepos.Items.Count;
        var root = _txtRepoRoot.Text.Trim();
        var rootReady = DrivePowerService.IsPathOnAvailableDrive(root);

        if (svcStatus == "실행 중" && rootReady)
        {
            _easyHeroAccent.BackColor = UiTheme.Success;
            _lblEasyHeroBadge.Text = "● 정상 실행 중";
            _lblEasyHeroBadge.ForeColor = UiTheme.Success;
            _lblEasyHeroTitle.Text = "SVN 서버가 정상적으로 실행 중입니다";
            _lblEasyHeroSubtitle.Text = $"저장소 경로: {root}  |  저장소 {repoCount}개  |  포트 {_numPort.Value}  |  자동 복구 감시: {(_chkMonitorDisconnect.Checked && _chkAutoRecoverService.Checked ? "켜짐" : "꺼짐")}";
        }
        else if (rootReady || _lastUsbCount > 0)
        {
            _easyHeroAccent.BackColor = UiTheme.Primary;
            _lblEasyHeroBadge.Text = $"● 연결 대기 (SVN: {svcStatus})";
            _lblEasyHeroBadge.ForeColor = UiTheme.Primary;
            _lblEasyHeroTitle.Text = "외장 드라이브가 감지되었습니다 — 시작할 준비가 되었습니다";
            _lblEasyHeroSubtitle.Text = $"[새 연결 / 자동 설정 및 시작]을 누르면 절전 해제·서비스 등록·시작을 한 번에 처리합니다. (현재 저장소 {repoCount}개)";
        }
        else
        {
            _easyHeroAccent.BackColor = UiTheme.Warning;
            _lblEasyHeroBadge.Text = "● 외장 SSD 미감지";
            _lblEasyHeroBadge.ForeColor = UiTheme.Warning;
            _lblEasyHeroTitle.Text = "외장 NVMe SSD를 PC에 연결해 주세요";
            _lblEasyHeroSubtitle.Text = $"연결 후 [새 연결 / 자동 설정 및 시작] 버튼을 누르면 나머지 설정을 자동으로 진행합니다. (SVN: {svcStatus})";
        }

        _txtEasyUrl.Text = _txtSvnUrlPreview.Text;
    }

    private void SetEasyProgressStep(string text, Color color)
    {
        if (IsDisposed) return;
        _lblEasySteps.Text = text;
        _lblEasySteps.ForeColor = color;
    }

    private async Task RunEasyConnectWorkflowAsync()
    {
        await RunBusyAsync("자동 연결 및 설정 진행 중...", async () =>
        {
            bool madeConfigOrServiceChange = false;
            SetEasyProgressStep("진행 중:  [1/4] 외장 드라이브 탐색  →  2. 문자/전원  →  3. SVN 서비스  →  4. 완료", UiTheme.Primary);

            // 1. 외장 USB 드라이브 자동 탐색
            var usbDrives = await Task.Run(() => _driveService.GetDrives(includeAllLocal: false));
            DriveItem? selectedDrive = null;

            if (usbDrives.Count == 1)
            {
                selectedDrive = usbDrives[0];
                _logger.Info($"[이지 연결] 외장 USB 드라이브 자동 선택: {selectedDrive.Letter} ({selectedDrive.Model})");
            }
            else if (usbDrives.Count >= 2)
            {
                using var picker = new EasyDrivePickerDialog(
                    usbDrives,
                    _config.RepositoryRoot,
                    "외장 드라이브 선택",
                    "연결된 외장 USB 드라이브가 여러 대입니다. SVN 저장소로 사용할 드라이브를 선택하세요.");
                if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedDrive == null)
                {
                    _logger.Info("[이지 연결] 사용자가 드라이브 선택을 취소했습니다.");
                    ResetEasyStepText();
                    return;
                }
                selectedDrive = picker.SelectedDrive;
            }
            else
            {
                var choice = MessageBox.Show(
                    this,
                    "외장 USB 드라이브가 감지되지 않았습니다.\n\n• [예]: 모든 로컬 드라이브 목록에서 직접 선택\n• [아니오]: 취소",
                    "외장 SSD 미감지",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (choice != DialogResult.Yes)
                {
                    ResetEasyStepText();
                    return;
                }

                var allDrives = await Task.Run(() => _driveService.GetDrives(includeAllLocal: true));
                using var picker = new EasyDrivePickerDialog(
                    allDrives,
                    _config.RepositoryRoot,
                    "드라이브 직접 선택",
                    "SVN 저장소로 사용할 드라이브를 목록에서 선택하세요.");
                if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedDrive == null)
                {
                    ResetEasyStepText();
                    return;
                }
                selectedDrive = picker.SelectedDrive;
            }

            // 2. 파일시스템(NTFS) 점검
            if (!selectedDrive.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
            {
                var fsRes = MessageBox.Show(
                    this,
                    $"선택한 {selectedDrive.Letter} 드라이브가 '{selectedDrive.FileSystem}' 형식입니다.\n" +
                    "SVN 저장소는 손상 방지를 위해 NTFS 포맷을 강력히 권장합니다.\n\n" +
                    "• [예]: 탐색기를 열고 중단 (NTFS 포맷 후 다시 시도)\n" +
                    "• [아니오]: 경고 무시하고 계속 진행\n" +
                    "• [취소]: 작업 취소",
                    "NTFS 파일시스템 경고",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Warning);

                if (fsRes == DialogResult.Yes)
                {
                    OpenPathInExplorer(selectedDrive.Letter + "\\");
                    ResetEasyStepText();
                    return;
                }
                if (fsRes == DialogResult.Cancel)
                {
                    ResetEasyStepText();
                    return;
                }
            }

            // 3. 드라이브 문자 고정 확인 (S: 우선 추천)
            SetEasyProgressStep("진행 중:  1. 드라이브 ✓  →  [2/4] 문자 고정 및 전원 최적화  →  3. SVN 서비스  →  4. 완료", UiTheme.Primary);
            var existingRoots = DriveInfo.GetDrives().Select(d => d.Name).ToList();
            var configuredLetter = DrivePowerService.NormalizeDriveLetter(Path.GetPathRoot(_config.RepositoryRoot));
            var preferredLetter = configuredLetter != null && configuredLetter != "C:" ? configuredLetter : "S:";
            var suggestedLetter = DrivePowerService.SuggestTargetDriveLetter(existingRoots, preferredLetter);

            string activeLetter = selectedDrive.Letter;
            if (!activeLetter.Equals("C:", StringComparison.OrdinalIgnoreCase) &&
                !activeLetter.Equals(suggestedLetter, StringComparison.OrdinalIgnoreCase))
            {
                var letterRes = MessageBox.Show(
                    this,
                    $"PC를 옮겨 다녀도 동일한 경로를 쓰도록 드라이브 문자를 '{activeLetter}' → '{suggestedLetter}'(으)로 고정할까요?\n\n" +
                    "• [예]: 문자를 변경하고 고정 (권장)\n" +
                    "• [아니오]: 현재 문자 그대로 사용\n" +
                    "• [취소]: 작업 취소",
                    "드라이브 문자 고정 확인",
                    MessageBoxButtons.YesNoCancel,
                    MessageBoxIcon.Question);

                if (letterRes == DialogResult.Cancel)
                {
                    ResetEasyStepText();
                    return;
                }

                if (letterRes == DialogResult.Yes)
                {
                    var (ok, log) = await _driveService.ChangeDriveLetterAsync(activeLetter, suggestedLetter);
                    if (!ok)
                    {
                        _logger.Error(log);
                        MessageBox.Show(this, log, "드라이브 문자 변경 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        ResetEasyStepText();
                        return;
                    }
                    _logger.Info(log);
                    activeLetter = suggestedLetter;
                    madeConfigOrServiceChange = true;
                }
            }

            // 저장소 루트 경로 자동 동기화
            string targetRepoRoot;
            var curRoot = _config.RepositoryRoot.Trim();
            if (!string.IsNullOrEmpty(curRoot) && curRoot.Length > 2 && curRoot[1] == ':' &&
                SvnServiceManager.ValidateRepoRoot(activeLetter + curRoot[2..]).Valid)
            {
                targetRepoRoot = activeLetter + curRoot[2..];
            }
            else
            {
                targetRepoRoot = Path.Combine(activeLetter + "\\", "Repositories");
            }

            if (!string.Equals(_txtRepoRoot.Text.Trim(), targetRepoRoot, StringComparison.OrdinalIgnoreCase))
            {
                _txtRepoRoot.Text = targetRepoRoot;
                madeConfigOrServiceChange = true;
            }

            // 4. USB/디스크 절전 자동 해제 (미최적화 시 팝업 없이 자동 적용)
            var powerStatus = await _driveService.GetPowerPolicyStatusAsync();
            if (!powerStatus.IsFullyOptimized)
            {
                var powerLog = await _driveService.ApplyUsbPowerPolicyAsync(disablePowerSaving: true);
                _logger.Info($"[이지 연결] 전원 최적화 자동 적용: {powerLog}");
                madeConfigOrServiceChange = true;
            }

            // 5. SVN 바이너리 자동 탐지 (미발견 시에만 파일 선택 팝업)
            SetEasyProgressStep("진행 중:  1. 드라이브 ✓  →  2. 문자/전원 ✓  →  [3/4] SVN 서비스 등록·시작  →  4. 완료", UiTheme.Primary);
            string servePath = _config.SvnServePath.Trim();
            string adminPath = _config.SvnAdminPath.Trim();
            if (!File.Exists(servePath))
            {
                var (detServe, detAdmin) = SvnServiceManager.DetectSvnBinaries(activeLetter);
                if (detServe != null)
                {
                    servePath = detServe;
                    adminPath = detAdmin ?? adminPath;
                    _logger.Info($"[이지 연결] svnserve.exe 자동 탐지: {servePath}");
                    madeConfigOrServiceChange = true;
                }
                else
                {
                    MessageBox.Show(
                        this,
                        "svnserve.exe를 자동으로 찾지 못했습니다.\n다음 창에서 Subversion의 svnserve.exe 파일을 선택해 주세요.",
                        "Subversion 실행 파일 선택",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);

                    using var dlg = new OpenFileDialog { Filter = "svnserve.exe|svnserve.exe|실행 파일|*.exe" };
                    if (dlg.ShowDialog(this) != DialogResult.OK)
                    {
                        ResetEasyStepText();
                        return;
                    }
                    servePath = dlg.FileName;
                    var sibling = Path.Combine(Path.GetDirectoryName(servePath) ?? "", "svnadmin.exe");
                    if (File.Exists(sibling)) adminPath = sibling;
                    madeConfigOrServiceChange = true;
                }
            }
            if (!File.Exists(adminPath))
            {
                var sibling = Path.Combine(Path.GetDirectoryName(servePath) ?? "", "svnadmin.exe");
                if (File.Exists(sibling)) adminPath = sibling;
            }
            _txtSvnServePath.Text = servePath;
            _txtSvnAdminPath.Text = adminPath;

            // 6. 저장소 루트 폴더 자동 생성
            if (!Directory.Exists(targetRepoRoot))
            {
                try
                {
                    Directory.CreateDirectory(targetRepoRoot);
                    _logger.Info($"[이지 연결] 저장소 루트 폴더 자동 생성: {targetRepoRoot}");
                    madeConfigOrServiceChange = true;
                }
                catch (Exception ex)
                {
                    var msg = $"저장소 루트 폴더 생성 실패 ({targetRepoRoot}): {ex.Message}";
                    _logger.Error(msg);
                    MessageBox.Show(this, msg, "폴더 생성 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    ResetEasyStepText();
                    return;
                }
            }

            // 보호 옵션 기본 활성화 및 설정 저장
            _chkMonitorDisconnect.Checked = true;
            _chkAutoRecoverService.Checked = true;
            _chkAutoRecoverService.Enabled = true;
            SaveUiToConfig();

            // 7. SVN 서비스 등록/갱신 및 시작
            bool upToDate = await _svnService.IsServiceConfigUpToDateAsync(
                _config.ServiceName, _config.SvnServePath, _config.RepositoryRoot, _config.Port);
            if (!upToDate)
            {
                var regRes = await _svnService.RegisterAsync(
                    _config.ServiceName,
                    _config.SvnServePath,
                    _config.RepositoryRoot,
                    _config.Port,
                    _config.AutoFirewall,
                    _config.FirewallProfile);
                if (!regRes.Ok)
                {
                    _logger.Error(regRes.Log);
                    MessageBox.Show(this, regRes.Log, "SVN 서비스 등록 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    ResetEasyStepText();
                    return;
                }
                _logger.Info(regRes.Log);
                madeConfigOrServiceChange = true;
            }

            var startRes = await _svnService.StartAsync(_config.ServiceName);
            if (!startRes.Ok)
            {
                _logger.Error(startRes.Log);
                MessageBox.Show(this, startRes.Log, "SVN 서비스 시작 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
                ResetEasyStepText();
                return;
            }
            _logger.Info(startRes.Log);

            await RefreshAllAsync();
            SetEasyProgressStep("완료:  1. 드라이브 ✓  →  2. 문자/전원 ✓  →  3. SVN 서비스 실행 중 ✓  →  4. 작업 준비 완료!", UiTheme.Success);

            // 8. 저장소가 0개면 첫 저장소 생성 제안
            if (_cmbExistingRepos.Items.Count == 0)
            {
                var makeRepo = MessageBox.Show(
                    this,
                    $"연결 및 SVN 서비스 시작이 완료되었습니다!\n({targetRepoRoot})\n\n아직 저장소가 없습니다. 지금 첫 SVN 저장소를 만들까요?",
                    "첫 저장소 생성",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question);
                if (makeRepo == DialogResult.Yes)
                {
                    await CreateRepositoryViaDialogInternalAsync();
                }
            }
            else if (madeConfigOrServiceChange)
            {
                MessageBox.Show(
                    this,
                    $"자동 설정 및 SVN 서비스 시작이 완료되었습니다!\n\n저장소 경로: {_config.RepositoryRoot}\n접속 주소: {_txtSvnUrlPreview.Text}",
                    "연결 및 시작 완료",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
            }
        }, _btnEasyConnect);
    }

    private async Task RunEasyDisconnectWorkflowAsync()
    {
        var svcStatus = _svnService.GetStatus(_txtServiceName.Text.Trim());
        bool svcRunning = svcStatus == "실행 중";

        var readyRoots = DriveInfo.GetDrives().Where(d => d.IsReady).Select(d => d.Name).ToList();
        string defaultBackup = _config.BackupDestination;
        if (string.IsNullOrWhiteSpace(defaultBackup) ||
            BackupSchedulerService.AreOnSameDrive(_config.RepositoryRoot, defaultBackup) ||
            !BackupSchedulerService.IsBackupDestinationAccessible(defaultBackup))
        {
            defaultBackup = BackupSchedulerService.SuggestSafeBackupDestination(_config.RepositoryRoot, readyRoots) ?? "";
        }

        using var dlg = new EasyDisconnectDialog(
            _config.RepositoryRoot,
            defaultBackup,
            _config.VerifyBackupAfterHotcopy,
            svcRunning);

        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        await RunBusyAsync("안전 해제 진행 중...", async () =>
        {
            bool backupOk = true;
            string backupSummary = "건너뜀";
            string stopSummary = "건너뜀";
            string ejectSummary = "건너뜀";

            // 1. 로컬 백업
            if (dlg.RunBackup)
            {
                SetEasyProgressStep("진행 중:  [1/3] 로컬 백업(hotcopy)  →  2. 서비스 중지  →  3. 안전 제거", UiTheme.Primary);
                _txtBackupDest.Text = dlg.BackupDestination;
                _chkVerifyBackup.Checked = dlg.VerifyBackup;
                SaveUiToConfig();

                var (ok, summary) = await _backupService.RunBackupAsync(_config);
                _config.LastBackupTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
                _config.LastBackupStatus = ok ? "성공" : "실패";
                _config.Save();
                RefreshBackupHeader();

                backupOk = ok;
                backupSummary = summary;

                if (!ok)
                {
                    var cont = MessageBox.Show(
                        this,
                        $"백업에 실패했습니다:\n{summary}\n\n그래도 백업을 건너뛰고 서비스 중지 및 안전 제거를 계속할까요?\n(권장: [아니오]를 눌러 원인 확인)",
                        "백업 실패 확인",
                        MessageBoxButtons.YesNo,
                        MessageBoxIcon.Warning);
                    if (cont != DialogResult.Yes)
                    {
                        ResetEasyStepText();
                        return;
                    }
                }
            }

            // 2. SVN 서비스 안전 중지
            if (dlg.StopService)
            {
                SetEasyProgressStep("진행 중:  1. 백업 ✓  →  [2/3] SVN 서비스 안전 중지  →  3. 안전 제거", UiTheme.Primary);
                var stopRes = await _svnService.StopAsync(_config.ServiceName);
                if (!stopRes.Ok)
                {
                    _logger.Error(stopRes.Log);
                    MessageBox.Show(
                        this,
                        $"SVN 서비스 중지에 실패하여 데이터 보호를 위해 안전 제거를 중단합니다.\n\n{stopRes.Log}",
                        "서비스 중지 실패",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Error);
                    ResetEasyStepText();
                    return;
                }
                _logger.Info(stopRes.Log);
                stopSummary = stopRes.Log;
            }

            // 3. 외장 드라이브 안전 제거(Eject)
            bool ejectDirectly = false;
            if (dlg.EjectDrive)
            {
                SetEasyProgressStep("진행 중:  1. 백업 ✓  →  2. 서비스 중지 ✓  →  [3/3] 외장 드라이브 안전 제거", UiTheme.Primary);
                var repoLetter = DrivePowerService.NormalizeDriveLetter(Path.GetPathRoot(_config.RepositoryRoot));
                if (repoLetter == null)
                {
                    ejectSummary = "저장소 드라이브 문자를 확인할 수 없어 안전 제거를 건너뛰었습니다.";
                }
                else
                {
                    var ejectRes = await _driveService.TrySafeEjectDriveAsync(repoLetter);
                    ejectDirectly = ejectRes.EjectedDirectly;
                    ejectSummary = ejectRes.Message;
                    if (ejectRes.Ok) _logger.Info($"[안전 해제] {ejectRes.Message}");
                    else _logger.Warn($"[안전 해제] {ejectRes.Message}");
                }
            }

            await RefreshAllAsync();
            SetEasyProgressStep(
                ejectDirectly
                    ? "완료:  백업 ✓  →  서비스 중지 ✓  →  안전 제거 완료! 이제 USB 케이블을 분리하세요."
                    : "완료:  안전 해제 절차 종료 (아래 안내에 따라 케이블을 분리하세요)",
                backupOk ? UiTheme.Success : UiTheme.Warning);

            MessageBox.Show(
                this,
                $"안전 해제 절차가 완료되었습니다.\n\n" +
                $"• 백업: {backupSummary}\n" +
                $"• 서비스 중지: {stopSummary}\n" +
                $"• 안전 제거: {ejectSummary}",
                "안전 해제 결과",
                MessageBoxButtons.OK,
                backupOk ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }, _btnEasyDisconnect);
    }

    private async Task RunEasyCreateRepoDialogAsync()
    {
        await RunBusyAsync("새 저장소 생성 중...", CreateRepositoryViaDialogInternalAsync, _btnEasyNewRepo);
    }

    private async Task CreateRepositoryViaDialogInternalAsync()
    {
        SaveUiToConfig();
        using var dlg = new EasyCreateRepoDialog(_config.RepositoryRoot);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        var (ok, log) = await _svnService.CreateRepositoryAsync(
            _config.ResolveSvnAdminPath(),
            _config.RepositoryRoot,
            dlg.RepoName,
            dlg.SecureDefaults);

        if (!ok)
        {
            _logger.Error(log);
            MessageBox.Show(this, log, "저장소 생성 실패", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        _logger.Info(log);
        RefreshRepositoryDropdown();
        UpdateSvnUrlPreview();
        SyncEasyReposDropdown();

        var createdPath = Path.Combine(_config.RepositoryRoot.Trim().TrimEnd('\\'), dlg.RepoName);
        if (dlg.OpenPasswdAfterCreate)
        {
            var (confOk, confLog) = SvnServiceManager.OpenConfFile(createdPath, "passwd");
            if (confOk) _logger.Info(confLog);
            else _logger.Warn(confLog);
        }
    }

    private void ResetEasyStepText()
    {
        SetEasyProgressStep(
            "자동 연결 순서:  1. 드라이브 감지  →  2. 문자/전원 최적화  →  3. SVN 서비스 등록·시작  →  4. 준비 완료",
            UiTheme.TextMuted);
    }
}
