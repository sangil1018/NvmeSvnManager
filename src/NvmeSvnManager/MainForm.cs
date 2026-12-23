using System.Diagnostics;
using NvmeSvnManager.Models;
using NvmeSvnManager.Services;

namespace NvmeSvnManager;

public class MainForm : Form
{
    private readonly AppLogger _logger = new();
    private readonly DrivePowerService _driveService = new();
    private readonly SvnServiceManager _svnService = new();
    private readonly BackupSchedulerService _backupService;
    private readonly StartupTaskService _startupService = new();
    private readonly bool _startMinimized;
    private AppConfig _config;

    // 상단 상태바
    private readonly Label _lblDriveStatus = new() { AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
    private readonly Label _lblPowerStatus = new() { AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
    private readonly Label _lblSvnStatus = new() { AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
    private readonly Label _lblBackupStatus = new() { AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };

    // 탭 1: 드라이브 & USB 전원
    private readonly ListView _lvDrives = new();
    private readonly CheckBox _chkShowAllDrives = new() { Text = "모든 로컬 드라이브 표시", AutoSize = true };
    private readonly ComboBox _cmbTargetLetter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 68 };
    private readonly Label _lblFsWarning = new() { AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };

    // 탭 2: SVN 서비스 & 저장소
    private readonly TextBox _txtServiceName = new();
    private readonly TextBox _txtSvnServePath = new();
    private readonly TextBox _txtSvnAdminPath = new();
    private readonly TextBox _txtRepoRoot = new();
    private readonly NumericUpDown _numPort = new() { Minimum = 1, Maximum = 65535, Value = 3690 };
    private readonly CheckBox _chkAutoFirewall = new() { Text = "등록 시 방화벽 TCP 인바운드 허용 (개인/도메인 네트워크만)", AutoSize = true };
    private readonly TextBox _txtNewRepoName = new() { PlaceholderText = "새 저장소 이름 (예: ProjectA)", Width = 210 };
    private readonly CheckBox _chkSecureNewRepo = new() { Text = "익명 차단 + 인증 강제", AutoSize = true, Checked = true, Padding = new Padding(6, 4, 0, 0) };
    private readonly ComboBox _cmbExistingRepos = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };

    // 탭 3: 백업 & 스케줄러
    private readonly TextBox _txtBackupDest = new();
    private readonly NumericUpDown _numRetention = new() { Minimum = 1, Maximum = 365, Value = 7, Width = 80 };
    private readonly ComboBox _cmbFreq = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 100 };
    private readonly ComboBox _cmbDayOfWeek = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 85 };
    private readonly TextBox _txtScheduleTime = new() { Width = 80 };
    private readonly CheckBox _chkRunAsSystem = new() { Text = "로그오프 시에도 실행 (SYSTEM)", AutoSize = true, Padding = new Padding(0, 4, 8, 0) };
    private readonly CheckBox _chkVerifyBackup = new() { Text = "백업 후 무결성 검증(verify)", AutoSize = true, Padding = new Padding(0, 4, 8, 0) };
    private readonly NumericUpDown _numBackupTimeout = new() { Minimum = 5, Maximum = 1440, Value = 60, Width = 65 };
    private readonly Label _lblScheduleState = new() { AutoSize = true, ForeColor = Color.DimGray };

    // 탭 4: 로그 & 안전 옵션
    private readonly CheckBox _chkMinimizeToTray = new() { Text = "창 닫기 시 시스템 트레이로 최소화", AutoSize = true };
    private readonly CheckBox _chkMonitorDisconnect = new() { Text = "외장 저장소 드라이브 분리 실시간 감시 및 알림", AutoSize = true };
    private readonly CheckBox _chkAutoRecoverService = new() { Text = "외장 드라이브 재연결 시 SVN 서비스 자동 재시작", AutoSize = true };
    private readonly CheckBox _chkStartWithWindows = new() { Text = "Windows 로그인 시 시스템 트레이로 자동 시작 (작업 스케줄러)", AutoSize = true };
    private readonly TextBox _txtLog = new();

    // 트레이 & 드라이브 감시 타이머
    private readonly NotifyIcon _trayIcon = new();
    private readonly System.Windows.Forms.Timer _monitorTimer = new() { Interval = 10_000 };
    private bool _lastRepoDriveAvailable = true;
    private bool _isCheckingDriveHealth = false;
    private bool _forceExit = false;
    private bool _isLoadingUi = false;

    public MainForm(bool startMinimized = false)
    {
        _startMinimized = startMinimized;
        _config = AppConfig.Load();
        _backupService = new BackupSchedulerService(_logger);

        Text = "NVMe 외장 SVN 서버 매니저 v1.0";
        Size = new Size(840, 670);
        MinimumSize = new Size(800, 630);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Malgun Gothic", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;

        if (_startMinimized)
        {
            // 자동 시작(--minimized) 시 창 깜빡임 없이 트레이로 즉시 진입
            ShowInTaskbar = false;
            Opacity = 0;
            WindowState = FormWindowState.Minimized;
        }

        _logger.OnLogWritten += AppendLogThreadSafe;

        BuildLayout();
        InitTrayIcon();
        LoadConfigToUi();

        _monitorTimer.Tick += async (_, _) => await CheckDriveHealthTickAsync();
        _monitorTimer.Start();

        Shown += async (_, _) =>
        {
            _lastRepoDriveAvailable = DrivePowerService.IsPathOnAvailableDrive(_config.RepositoryRoot);
            await RefreshAllAsync();

            if (_startMinimized)
            {
                Hide();
                _logger.Info("시스템 트레이 모드로 백그라운드 시작되었습니다.");
            }
        };

        FormClosing += MainForm_FormClosing;
    }

    private void BuildLayout()
    {
        // 상단 상태 바
        var headerPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = Color.FromArgb(242, 245, 249),
            Padding = new Padding(12, 12, 12, 8)
        };
        headerPanel.Controls.AddRange(new Control[]
        {
            _lblDriveStatus,
            new Label { Text = "  |  ", AutoSize = true, ForeColor = Color.Gray },
            _lblPowerStatus,
            new Label { Text = "  |  ", AutoSize = true, ForeColor = Color.Gray },
            _lblSvnStatus,
            new Label { Text = "  |  ", AutoSize = true, ForeColor = Color.Gray },
            _lblBackupStatus
        });

        // 5개 탭 구성
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(BuildDriveTab());
        tabs.TabPages.Add(BuildSvnTab());
        tabs.TabPages.Add(BuildBackupTab());
        tabs.TabPages.Add(BuildLogOptionsTab());
        tabs.TabPages.Add(BuildQuickChecklistTab());

        // 하단 실시간 로그
        var logPanel = new Panel { Dock = DockStyle.Bottom, Height = 155, Padding = new Padding(8) };
        _txtLog.Dock = DockStyle.Fill;
        _txtLog.Multiline = true;
        _txtLog.ReadOnly = true;
        _txtLog.ScrollBars = ScrollBars.Vertical;
        _txtLog.BackColor = Color.FromArgb(24, 26, 30);
        _txtLog.ForeColor = Color.FromArgb(220, 226, 232);
        _txtLog.Font = new Font("Consolas", 9f);
        logPanel.Controls.Add(_txtLog);

        Controls.Add(tabs);
        Controls.Add(headerPanel);
        Controls.Add(logPanel);
    }

    private TabPage BuildDriveTab()
    {
        var page = new TabPage("1. 드라이브 & USB 전원") { Padding = new Padding(10) };

        _lvDrives.Dock = DockStyle.Top;
        _lvDrives.Height = 200;
        _lvDrives.View = View.Details;
        _lvDrives.FullRowSelect = true;
        _lvDrives.GridLines = true;
        _lvDrives.Columns.Add("드라이브", 70);
        _lvDrives.Columns.Add("볼륨 라벨", 125);
        _lvDrives.Columns.Add("파일시스템", 80);
        _lvDrives.Columns.Add("여유 / 전체(GB)", 125);
        _lvDrives.Columns.Add("장치 모델", 210);
        _lvDrives.Columns.Add("구분", 55);
        _lvDrives.Columns.Add("Volume GUID", 120);
        _lvDrives.SelectedIndexChanged += (_, _) => UpdateSelectedDriveWarning();

        var topBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(0, 6, 0, 0) };
        var btnRefresh = new Button { Text = "드라이브 새로고침", Width = 135, Height = 28 };
        btnRefresh.Click += async (_, _) => await RefreshAllAsync();
        _chkShowAllDrives.CheckedChanged += async (_, _) => await RefreshAllAsync();

        for (char c = 'D'; c <= 'Z'; c++) _cmbTargetLetter.Items.Add($"{c}:");
        _cmbTargetLetter.SelectedItem = "S:";

        var btnAssignLetter = new Button { Text = "선택 드라이브 문자 변경/고정", Width = 185, Height = 28 };
        btnAssignLetter.Click += async (_, _) =>
        {
            if (_lvDrives.SelectedItems.Count == 0 || _lvDrives.SelectedItems[0].Tag is not DriveItem d)
            {
                _logger.Warn("문자를 변경할 드라이브를 목록에서 먼저 선택하세요.");
                return;
            }
            var target = _cmbTargetLetter.SelectedItem?.ToString() ?? "";
            var (ok, log) = await _driveService.ChangeDriveLetterAsync(d.Letter, target);
            if (ok)
            {
                _logger.Info(log);
                // 기존 저장소 루트 경로가 변경 전 드라이브 문자로 시작하면 새 문자로 자동 동기화
                var oldRoot = _txtRepoRoot.Text.Trim();
                if (!string.IsNullOrEmpty(oldRoot) &&
                    oldRoot.StartsWith(d.Letter, StringComparison.OrdinalIgnoreCase))
                {
                    _txtRepoRoot.Text = target + oldRoot[d.Letter.Length..];
                    SaveUiToConfig();
                    _logger.Info($"저장소 루트 경로를 '{_txtRepoRoot.Text}'로 자동 업데이트했습니다. 등록된 SVN 서비스가 있다면 '서비스 등록/갱신'을 실행하세요.");
                }
            }
            else _logger.Error(log);
            await RefreshAllAsync();
        };

        topBar.Controls.AddRange(new Control[]
        {
            btnRefresh, _chkShowAllDrives,
            new Label { Text = "  대상 문자:", AutoSize = true, Padding = new Padding(8, 6, 0, 0) },
            _cmbTargetLetter, btnAssignLetter
        });

        var warnPanel = new Panel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(2, 6, 0, 0) };
        warnPanel.Controls.Add(_lblFsWarning);

        var actionPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(0, 8, 0, 0) };
        var btnDisableSleep = new Button
        {
            Text = "USB/디스크 절전 일괄 해제 (권장)",
            Width = 245,
            Height = 36,
            BackColor = Color.FromArgb(30, 115, 210),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        btnDisableSleep.Click += async (_, _) =>
        {
            var result = await _driveService.ApplyUsbPowerPolicyAsync(disablePowerSaving: true);
            _logger.Info(result);
            await RefreshPowerStatusAsync();
        };

        var btnRestoreSleep = new Button { Text = "전원 설정 기본값 복구", Width = 170, Height = 36 };
        btnRestoreSleep.Click += async (_, _) =>
        {
            var result = await _driveService.ApplyUsbPowerPolicyAsync(disablePowerSaving: false);
            _logger.Info(result);
            await RefreshPowerStatusAsync();
        };

        actionPanel.Controls.AddRange(new Control[] { btnDisableSleep, btnRestoreSleep });

        page.Controls.Add(actionPanel);
        page.Controls.Add(warnPanel);
        page.Controls.Add(topBar);
        page.Controls.Add(_lvDrives);
        return page;
    }

    private TabPage BuildSvnTab()
    {
        var page = new TabPage("2. SVN 서비스 & 저장소") { Padding = new Padding(12) };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 3,
            RowCount = 6,
            Height = 205
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));

        _txtServiceName.Dock = DockStyle.Fill;
        _txtSvnServePath.Dock = DockStyle.Fill;
        _txtSvnAdminPath.Dock = DockStyle.Fill;
        _txtRepoRoot.Dock = DockStyle.Fill;
        _numPort.Width = 100;

        var btnBrowseServe = new Button { Text = "찾기...", Dock = DockStyle.Fill };
        btnBrowseServe.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "svnserve.exe|svnserve.exe|실행 파일|*.exe" };
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                _txtSvnServePath.Text = dlg.FileName;
                var siblingAdmin = Path.Combine(Path.GetDirectoryName(dlg.FileName) ?? "", "svnadmin.exe");
                if (File.Exists(siblingAdmin)) _txtSvnAdminPath.Text = siblingAdmin;
            }
        };

        var btnBrowseAdmin = new Button { Text = "찾기...", Dock = DockStyle.Fill };
        btnBrowseAdmin.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "svnadmin.exe|svnadmin.exe|실행 파일|*.exe" };
            if (dlg.ShowDialog() == DialogResult.OK) _txtSvnAdminPath.Text = dlg.FileName;
        };

        var btnBrowseRepo = new Button { Text = "폴더...", Dock = DockStyle.Fill };
        btnBrowseRepo.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog();
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                _txtRepoRoot.Text = dlg.SelectedPath;
                RefreshRepositoryDropdown();
            }
        };

        grid.Controls.Add(new Label { Text = "서비스 이름", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        grid.Controls.Add(_txtServiceName, 1, 0);

        grid.Controls.Add(new Label { Text = "svnserve.exe", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
        grid.Controls.Add(_txtSvnServePath, 1, 1);
        grid.Controls.Add(btnBrowseServe, 2, 1);

        grid.Controls.Add(new Label { Text = "svnadmin.exe", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
        grid.Controls.Add(_txtSvnAdminPath, 1, 2);
        grid.Controls.Add(btnBrowseAdmin, 2, 2);

        grid.Controls.Add(new Label { Text = "저장소 루트 경로", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 3);
        grid.Controls.Add(_txtRepoRoot, 1, 3);
        grid.Controls.Add(btnBrowseRepo, 2, 3);

        grid.Controls.Add(new Label { Text = "서비스 포트", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 4);
        grid.Controls.Add(_numPort, 1, 4);

        grid.Controls.Add(_chkAutoFirewall, 1, 5);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 46, Padding = new Padding(0, 8, 0, 0) };

        var btnSave = new Button { Text = "설정 저장", Width = 90, Height = 32 };
        btnSave.Click += (_, _) => { SaveUiToConfig(); _logger.Info("config.json 저장 완료"); RefreshRepositoryDropdown(); };

        var btnRegister = new Button { Text = "서비스 등록/갱신", Width = 118, Height = 32, BackColor = Color.FromArgb(30, 115, 210), ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
        btnRegister.Click += async (_, _) =>
        {
            SaveUiToConfig();
            var (ok, log) = await _svnService.RegisterAsync(
                _config.ServiceName,
                _config.SvnServePath,
                _config.RepositoryRoot,
                _config.Port,
                _config.AutoFirewall,
                _config.FirewallProfile);
            if (ok) _logger.Info(log); else _logger.Error(log);
            RefreshSvnStatus();
        };

        var btnDelete = new Button { Text = "서비스 제거", Width = 100, Height = 32 };
        btnDelete.Click += async (_, _) =>
        {
            SaveUiToConfig();
            var (ok, log) = await _svnService.DeleteAsync(_config.ServiceName, _config.Port);
            if (ok) _logger.Info(log); else _logger.Error(log);
            RefreshSvnStatus();
        };

        var btnStart = new Button { Text = "시작", Width = 72, Height = 32 };
        btnStart.Click += async (_, _) =>
        {
            var (ok, log) = await _svnService.StartAsync(_txtServiceName.Text.Trim());
            if (ok) _logger.Info(log); else _logger.Error(log);
            RefreshSvnStatus();
        };

        var btnStop = new Button { Text = "중지", Width = 72, Height = 32 };
        btnStop.Click += async (_, _) =>
        {
            var (ok, log) = await _svnService.StopAsync(_txtServiceName.Text.Trim());
            if (ok) _logger.Info(log); else _logger.Error(log);
            RefreshSvnStatus();
        };

        var btnRestart = new Button { Text = "재시작", Width = 78, Height = 32 };
        btnRestart.Click += async (_, _) =>
        {
            var name = _txtServiceName.Text.Trim();
            _logger.Info((await _svnService.StopAsync(name)).Log);
            var (ok, log) = await _svnService.StartAsync(name);
            if (ok) _logger.Info(log); else _logger.Error(log);
            RefreshSvnStatus();
        };

        btnBar.Controls.AddRange(new Control[] { btnSave, btnRegister, btnDelete, btnStart, btnStop, btnRestart });

        // 간편 저장소 도구 영역
        var repoGroup = new GroupBox { Text = "간편 저장소 도구 (생성 및 설정 파일 열기)", Dock = DockStyle.Top, Height = 110, Padding = new Padding(10) };

        var rowCreate = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
        var btnCreateRepo = new Button { Text = "새 저장소 생성 (svnadmin create)", Width = 215, Height = 28 };
        btnCreateRepo.Click += async (_, _) =>
        {
            SaveUiToConfig();
            var (ok, log) = await _svnService.CreateRepositoryAsync(
                _config.ResolveSvnAdminPath(),
                _config.RepositoryRoot,
                _txtNewRepoName.Text,
                _config.SecureNewRepoDefaults);
            if (ok) { _logger.Info(log); _txtNewRepoName.Clear(); RefreshRepositoryDropdown(); }
            else _logger.Error(log);
        };
        rowCreate.Controls.AddRange(new Control[] { _txtNewRepoName, btnCreateRepo, _chkSecureNewRepo });

        var rowConf = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36 };
        var btnOpenConf = new Button { Text = "svnserve.conf 열기", Width = 140, Height = 28 };
        btnOpenConf.Click += (_, _) => OpenSelectedRepoFile("svnserve.conf");

        var btnOpenPasswd = new Button { Text = "passwd 열기", Width = 115, Height = 28 };
        btnOpenPasswd.Click += (_, _) => OpenSelectedRepoFile("passwd");

        var btnRefreshRepos = new Button { Text = "목록 갱신", Width = 80, Height = 28 };
        btnRefreshRepos.Click += (_, _) => RefreshRepositoryDropdown();

        rowConf.Controls.AddRange(new Control[] { _cmbExistingRepos, btnOpenConf, btnOpenPasswd, btnRefreshRepos });

        repoGroup.Controls.Add(rowConf);
        repoGroup.Controls.Add(rowCreate);

        page.Controls.Add(repoGroup);
        page.Controls.Add(btnBar);
        page.Controls.Add(grid);
        return page;
    }

    private TabPage BuildBackupTab()
    {
        var page = new TabPage("3. 백업 & 자동 스케줄러") { Padding = new Padding(12) };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 3,
            RowCount = 5,
            Height = 166
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 140));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 85));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));

        _txtBackupDest.Dock = DockStyle.Fill;
        var btnBrowseBackup = new Button { Text = "폴더...", Dock = DockStyle.Fill };
        btnBrowseBackup.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog();
            if (dlg.ShowDialog() == DialogResult.OK) _txtBackupDest.Text = dlg.SelectedPath;
        };

        _cmbFreq.Items.AddRange(new object[] { "DAILY", "WEEKLY" });
        _cmbDayOfWeek.Items.AddRange(new object[] { "MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN" });
        _cmbFreq.SelectedIndexChanged += (_, _) =>
            _cmbDayOfWeek.Enabled = string.Equals(_cmbFreq.SelectedItem?.ToString(), "WEEKLY", StringComparison.OrdinalIgnoreCase);

        var schedPanel = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0, 2, 0, 0), WrapContents = false };
        schedPanel.Controls.AddRange(new Control[]
        {
            _cmbFreq,
            new Label { Text = "요일:", AutoSize = true, Padding = new Padding(6, 5, 0, 0) },
            _cmbDayOfWeek,
            new Label { Text = "시간(HH:mm):", AutoSize = true, Padding = new Padding(6, 5, 0, 0) },
            _txtScheduleTime
        });

        var optRow = new FlowLayoutPanel { Dock = DockStyle.Fill, Margin = new Padding(0), Padding = new Padding(0, 2, 0, 0), WrapContents = false };
        optRow.Controls.AddRange(new Control[]
        {
            _chkRunAsSystem,
            _chkVerifyBackup,
            new Label { Text = "타임아웃(분):", AutoSize = true, Padding = new Padding(4, 5, 0, 0) },
            _numBackupTimeout
        });

        grid.Controls.Add(new Label { Text = "백업 저장 경로", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        grid.Controls.Add(_txtBackupDest, 1, 0);
        grid.Controls.Add(btnBrowseBackup, 2, 0);

        grid.Controls.Add(new Label { Text = "최대 보존 개수 (회)", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
        grid.Controls.Add(_numRetention, 1, 1);

        grid.Controls.Add(new Label { Text = "자동 실행 주기", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
        grid.Controls.Add(schedPanel, 1, 2);

        grid.Controls.Add(new Label { Text = "백업 안전 옵션", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 3);
        grid.Controls.Add(optRow, 1, 3);
        grid.SetColumnSpan(optRow, 2);

        grid.Controls.Add(new Label { Text = "등록 상태", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 4);
        grid.Controls.Add(_lblScheduleState, 1, 4);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(0, 10, 0, 0) };

        var btnRunNow = new Button
        {
            Text = "지금 즉시 백업 실행 (hotcopy)",
            Width = 215,
            Height = 36,
            BackColor = Color.FromArgb(26, 135, 84),
            ForeColor = Color.White,
            FlatStyle = FlatStyle.Flat
        };
        btnRunNow.Click += async (_, _) => await RunManualBackupAsync(btnRunNow);

        var btnRegSched = new Button { Text = "작업 스케줄러 등록", Width = 155, Height = 36 };
        btnRegSched.Click += async (_, _) =>
        {
            SaveUiToConfig();
            var (ok, log) = await _backupService.RegisterScheduleAsync(_config);
            if (ok) _logger.Info(log); else _logger.Error(log);
            await RefreshScheduleStatusAsync();
        };

        var btnDelSched = new Button { Text = "스케줄 삭제", Width = 110, Height = 36 };
        btnDelSched.Click += async (_, _) =>
        {
            var (ok, log) = await _backupService.DeleteScheduleAsync(_config.TaskName);
            if (ok) _logger.Info(log); else _logger.Error(log);
            await RefreshScheduleStatusAsync();
        };

        btnBar.Controls.AddRange(new Control[] { btnRunNow, btnRegSched, btnDelSched });

        var note = new Label
        {
            Dock = DockStyle.Top,
            Height = 68,
            Padding = new Padding(4, 8, 4, 0),
            ForeColor = Color.DimGray,
            Text = "• 무중단 안전 복제(svnadmin hotcopy)로 원본 외장 SSD와 다른 물리 드라이브에 타임스탬프 백업을 생성합니다.\n" +
                   "• 드라이브 분리 시 백업을 중단하며, 실패·부분 실패 백업은 _FAILED로 격리해 기존 정상 백업을 보호합니다.\n" +
                   "• SYSTEM 무인 실행 옵션은 로그오프 상태에서도 동작합니다(네트워크 매핑 드라이브 대신 로컬 드라이브 권장)."
        };

        page.Controls.Add(note);
        page.Controls.Add(btnBar);
        page.Controls.Add(grid);
        return page;
    }

    private TabPage BuildLogOptionsTab()
    {
        var page = new TabPage("4. 로그 & 안전 옵션") { Padding = new Padding(14) };

        var optPanel = new FlowLayoutPanel { Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, Height = 135 };
        _chkMinimizeToTray.CheckedChanged += (_, _) => SaveUiToConfig();
        _chkMonitorDisconnect.CheckedChanged += (_, _) => SaveUiToConfig();
        _chkAutoRecoverService.CheckedChanged += (_, _) => SaveUiToConfig();
        _chkStartWithWindows.CheckedChanged += async (_, _) => await ToggleStartWithWindowsAsync();
        optPanel.Controls.AddRange(new Control[]
        {
            _chkMinimizeToTray,
            _chkMonitorDisconnect,
            _chkAutoRecoverService,
            _chkStartWithWindows
        });

        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(0, 8, 0, 0) };
        var btnOpenLogs = new Button { Text = "로그 폴더 열기", Width = 135, Height = 32 };
        btnOpenLogs.Click += (_, _) =>
        {
            Directory.CreateDirectory(_logger.LogDirectory);
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{_logger.LogDirectory}\"") { UseShellExecute = true });
        };

        var btnClearUiLog = new Button { Text = "화면 로그 비우기", Width = 135, Height = 32 };
        btnClearUiLog.Click += (_, _) => _txtLog.Clear();

        btnPanel.Controls.AddRange(new Control[] { btnOpenLogs, btnClearUiLog });

        page.Controls.Add(btnPanel);
        page.Controls.Add(optPanel);
        return page;
    }

    private TabPage BuildQuickChecklistTab()
    {
        // 기능 실행 없이 이동식/상시 SVN 운영 수칙을 빠르게 확인하는 읽기 전용 안내 탭
        var page = new TabPage("5. 빠른 체크리스트")
        {
            Padding = new Padding(10),
            AutoScroll = true
        };

        var container = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(0, 0, 8, 6)
        };
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        static GroupBox CreateChecklistCard(string title, Color titleColor, string body)
        {
            var group = new GroupBox
            {
                Text = title,
                ForeColor = titleColor,
                Font = new Font("Malgun Gothic", 9f, FontStyle.Bold),
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(10, 6, 10, 8),
                Margin = new Padding(0, 0, 0, 8)
            };

            var lbl = new Label
            {
                Text = body,
                ForeColor = Color.FromArgb(35, 38, 44),
                Font = new Font("Malgun Gothic", 8.8f, FontStyle.Regular),
                Dock = DockStyle.Top,
                AutoSize = true,
                UseMnemonic = false,
                MaximumSize = new Size(740, 0)
            };

            group.Controls.Add(lbl);
            return group;
        }

        container.Controls.Add(CreateChecklistCard(
            "핵심 운영 규칙 (PC A ↔ B ↔ C 이동 작업 공통)",
            Color.FromArgb(24, 92, 175),
            "• 모든 PC에서 접속 주소 통일: svn://127.0.0.1:3690/<저장소명> (PC 이동 시 relocate 불필요)\n" +
            "• 저장소(S:\\Repositories)는 외장 NVMe SSD에, 작업 사본(C:\\Work\\...)은 각 PC 내장 SSD에 보관\n" +
            "• 매니저 EXE는 각 PC 내장 드라이브에서 실행 권장 / 외장 SSD 파일시스템은 반드시 NTFS 유지"));

        container.Controls.Add(CreateChecklistCard(
            "1. PC 이동 전 (외장 SSD 분리 전 체크)",
            Color.FromArgb(180, 60, 40),
            "☐ 작업 폴더에서 svn status 확인 후 수정·추가 파일 모두 커밋(svn commit) 완료\n" +
            "☐ (권장) [3. 백업 & 자동 스케줄러] 탭에서 '지금 즉시 백업 실행 (hotcopy)' 완료\n" +
            "☐ [2. SVN 서비스 & 저장소] 탭에서 '중지' 클릭 → 상단 상태바 'SVN: 중지됨' 확인\n" +
            "☐ Windows 트레이의 '하드웨어 안전하게 제거' 실행 후 USB 케이블 분리"));

        container.Controls.Add(CreateChecklistCard(
            "2. 새 PC 연결 후 (외장 SSD 연결 후 체크)",
            Color.FromArgb(26, 125, 76),
            "☐ [1. 드라이브 & USB 전원] 탭에서 드라이브 문자 S: 및 NTFS 확인 (최초 1회: 문자 고정 + 절전 해제)\n" +
            "☐ [2. SVN 서비스 & 저장소] 탭에서 '시작' 클릭 → 'SVN: 실행 중' 확인 (최초 1회: 서비스 등록/갱신)\n" +
            "☐ 해당 PC 작업 폴더에서 'svn update' 실행 후 이어서 작업 시작 (신규 PC 최초 1회는 svn checkout)\n" +
            "☐ 새 저장소를 생성한 경우 'passwd 열기'에서 [users] 계정 등록 확인 (익명 접근 기본 차단)"));

        container.Controls.Add(CreateChecklistCard(
            "3. 돌발 분리 · 장애 발생 시 체크",
            Color.FromArgb(100, 90, 40),
            "☐ USB 케이블 재연결 후 [4. 로그 & 안전 옵션] 자동 복구 로그('서비스 시작 완료') 확인\n" +
            "☐ 필요 시 [3. 백업 & 자동 스케줄러]에서 '백업 후 무결성 검증(verify)' 체크 후 백업으로 무결성 확인\n" +
            "☐ 백업 저장 경로는 원본 외장 SSD(S:)와 다른 물리 드라이브(예: D:\\SVN_Backups) 유지"));

        page.Controls.Add(container);
        return page;
    }

    private void InitTrayIcon()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("매니저 열기", null, (_, _) => RestoreFromTray());
        menu.Items.Add("지금 즉시 백업", null, async (_, _) => await RunManualBackupAsync(null));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("프로그램 종료", null, (_, _) => { _forceExit = true; Close(); });

        _trayIcon.Icon = SystemIcons.Application;
        _trayIcon.Text = "NVMe 외장 SVN 서버 매니저";
        _trayIcon.ContextMenuStrip = menu;
        _trayIcon.Visible = true;
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
    }

    private void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Opacity = 1;
        Show();
        WindowState = FormWindowState.Normal;
        Activate();
    }

    private void MainForm_FormClosing(object? sender, FormClosingEventArgs e)
    {
        if (!_forceExit && _chkMinimizeToTray.Checked && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            Hide();
            _trayIcon.ShowBalloonTip(2500, "NVMe SVN 매니저", "트레이에서 외장 드라이브 상태를 계속 감시합니다.", ToolTipIcon.Info);
            return;
        }

        _monitorTimer.Stop();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
    }

    private async Task CheckDriveHealthTickAsync()
    {
        if (!_chkMonitorDisconnect.Checked || _isCheckingDriveHealth) return;

        _isCheckingDriveHealth = true;
        try
        {
            bool nowAvailable = DrivePowerService.IsPathOnAvailableDrive(_config.RepositoryRoot);
            if (_lastRepoDriveAvailable && !nowAvailable)
            {
                var msg = $"경고: SVN 저장소 드라이브({_config.RepositoryRoot}) 연결이 끊겼습니다!";
                _logger.Error(msg);
                _trayIcon.ShowBalloonTip(5000, "외장 SVN 드라이브 분리 감지", msg, ToolTipIcon.Warning);
            }
            else if (!_lastRepoDriveAvailable && nowAvailable)
            {
                var msg = $"SVN 저장소 드라이브({_config.RepositoryRoot})가 다시 연결되었습니다.";
                _logger.Info(msg);
                _trayIcon.ShowBalloonTip(3000, "외장 SVN 드라이브 복구", msg, ToolTipIcon.Info);

                // 재연결 시 깨진 핸들/중지 상태를 방지하기 위해 등록된 SVN 서비스를 자동 재시작
                if (_chkAutoRecoverService.Checked && _svnService.ServiceExists(_config.ServiceName))
                {
                    _logger.Info($"외장 드라이브 재연결 감지 → SVN 서비스 '{_config.ServiceName}' 자동 재시작 시도...");
                    await _svnService.StopAsync(_config.ServiceName);
                    var (ok, svcLog) = await _svnService.StartAsync(_config.ServiceName);
                    if (ok)
                    {
                        _logger.Info($"자동 복구 완료: {svcLog}");
                        _trayIcon.ShowBalloonTip(3000, "SVN 서비스 자동 복구 완료", svcLog, ToolTipIcon.Info);
                    }
                    else
                    {
                        _logger.Error($"자동 복구 실패: {svcLog}");
                        _trayIcon.ShowBalloonTip(5000, "SVN 서비스 자동 복구 실패", svcLog, ToolTipIcon.Warning);
                    }
                    RefreshSvnStatus();
                }
            }
            _lastRepoDriveAvailable = nowAvailable;
        }
        finally
        {
            _isCheckingDriveHealth = false;
        }
    }

    private async Task ToggleStartWithWindowsAsync()
    {
        if (_isLoadingUi) return;

        bool wantEnable = _chkStartWithWindows.Checked;
        var (ok, log) = wantEnable
            ? await _startupService.EnableAutoStartAsync(_config.AutoStartTaskName)
            : await _startupService.DisableAutoStartAsync(_config.AutoStartTaskName);

        if (ok)
        {
            _logger.Info(log);
            SaveUiToConfig();
        }
        else
        {
            _logger.Error(log);
            _isLoadingUi = true;
            try { _chkStartWithWindows.Checked = !wantEnable; }
            finally { _isLoadingUi = false; }
        }
    }

    private async Task RunManualBackupAsync(Button? triggerButton)
    {
        SaveUiToConfig();
        if (triggerButton != null) triggerButton.Enabled = false;
        try
        {
            var (ok, _) = await _backupService.RunBackupAsync(_config);
            _config.LastBackupTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _config.LastBackupStatus = ok ? "성공" : "실패";
            _config.Save();
            RefreshBackupHeader();
        }
        finally
        {
            if (triggerButton != null) triggerButton.Enabled = true;
        }
    }

    private void OpenSelectedRepoFile(string fileName)
    {
        var selected = _cmbExistingRepos.SelectedItem?.ToString();
        if (string.IsNullOrEmpty(selected))
        {
            _logger.Warn("저장소를 먼저 선택하세요.");
            return;
        }

        var (ok, log) = SvnServiceManager.OpenConfFile(selected, fileName);
        if (ok) _logger.Info(log); else _logger.Warn(log);
    }

    private void LoadConfigToUi()
    {
        _isLoadingUi = true;
        try
        {
        _txtServiceName.Text = _config.ServiceName;
        _txtSvnServePath.Text = _config.SvnServePath;
        _txtSvnAdminPath.Text = _config.SvnAdminPath;
        _txtRepoRoot.Text = _config.RepositoryRoot;
        _numPort.Value = Math.Clamp(_config.Port, 1, 65535);
        _chkAutoFirewall.Checked = _config.AutoFirewall;
        _chkSecureNewRepo.Checked = _config.SecureNewRepoDefaults;

        _txtBackupDest.Text = _config.BackupDestination;
        _numRetention.Value = Math.Clamp(_config.RetentionCount, 1, 365);
        _cmbFreq.SelectedItem = _config.ScheduleFrequency.Equals("WEEKLY", StringComparison.OrdinalIgnoreCase) ? "WEEKLY" : "DAILY";
        _cmbDayOfWeek.SelectedItem = _cmbDayOfWeek.Items.Contains(_config.ScheduleDayOfWeek) ? _config.ScheduleDayOfWeek : "MON";
        _cmbDayOfWeek.Enabled = _cmbFreq.SelectedItem?.ToString() == "WEEKLY";
        _txtScheduleTime.Text = _config.ScheduleTime;
        _chkRunAsSystem.Checked = _config.RunScheduleAsSystem;
        _chkVerifyBackup.Checked = _config.VerifyBackupAfterHotcopy;
        _numBackupTimeout.Value = Math.Clamp(_config.BackupTimeoutMinutes, 5, 1440);

        _chkMinimizeToTray.Checked = _config.MinimizeToTray;
        _chkMonitorDisconnect.Checked = _config.MonitorDriveDisconnect;
        _chkAutoRecoverService.Checked = _config.AutoRecoverServiceOnReconnect;
        _chkStartWithWindows.Checked = _config.StartWithWindows;
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void SaveUiToConfig()
    {
        if (_isLoadingUi) return;
        _config.ServiceName = _txtServiceName.Text.Trim();
        _config.SvnServePath = _txtSvnServePath.Text.Trim();
        _config.SvnAdminPath = _txtSvnAdminPath.Text.Trim();
        _config.RepositoryRoot = _txtRepoRoot.Text.Trim();
        _config.Port = (int)_numPort.Value;
        _config.AutoFirewall = _chkAutoFirewall.Checked;
        _config.SecureNewRepoDefaults = _chkSecureNewRepo.Checked;

        _config.BackupDestination = _txtBackupDest.Text.Trim();
        _config.RetentionCount = (int)_numRetention.Value;
        _config.ScheduleFrequency = _cmbFreq.SelectedItem?.ToString() ?? "DAILY";
        _config.ScheduleDayOfWeek = _cmbDayOfWeek.SelectedItem?.ToString() ?? "MON";
        _config.ScheduleTime = _txtScheduleTime.Text.Trim();
        _config.RunScheduleAsSystem = _chkRunAsSystem.Checked;
        _config.VerifyBackupAfterHotcopy = _chkVerifyBackup.Checked;
        _config.BackupTimeoutMinutes = (int)_numBackupTimeout.Value;

        _config.MinimizeToTray = _chkMinimizeToTray.Checked;
        _config.MonitorDriveDisconnect = _chkMonitorDisconnect.Checked;
        _config.AutoRecoverServiceOnReconnect = _chkAutoRecoverService.Checked;
        _config.StartWithWindows = _chkStartWithWindows.Checked;
        _config.Save();
    }

    private async Task RefreshAllAsync()
    {
        RefreshDrives();
        await RefreshPowerStatusAsync();
        RefreshSvnStatus();
        RefreshRepositoryDropdown();
        RefreshBackupHeader();
        await RefreshScheduleStatusAsync();
        await RefreshAutoStartStatusAsync();
    }

    private async Task RefreshAutoStartStatusAsync()
    {
        bool enabled = await _startupService.IsAutoStartEnabledAsync(_config.AutoStartTaskName);
        _isLoadingUi = true;
        try
        {
            _chkStartWithWindows.Checked = enabled;
            _config.StartWithWindows = enabled;
        }
        finally
        {
            _isLoadingUi = false;
        }
    }

    private void RefreshDrives()
    {
        _lvDrives.Items.Clear();
        var drives = _driveService.GetDrives(_chkShowAllDrives.Checked);

        foreach (var d in drives)
        {
            var item = new ListViewItem(d.Letter) { Tag = d };
            item.SubItems.Add(d.Label);
            item.SubItems.Add(d.FileSystem);
            item.SubItems.Add($"{d.FreeGb:F1} / {d.TotalGb:F1}");
            item.SubItems.Add(d.Model);
            item.SubItems.Add(d.IsUsb ? "USB" : "로컬");
            item.SubItems.Add(d.VolumeGuid);

            if (!d.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
                item.BackColor = Color.MistyRose;

            _lvDrives.Items.Add(item);
        }

        int usbCount = drives.Count(d => d.IsUsb);
        _lblDriveStatus.Text = usbCount > 0 ? $"외장 USB: {usbCount}대" : "외장 USB: 미감지";
        _lblDriveStatus.ForeColor = usbCount > 0 ? Color.ForestGreen : Color.DarkOrange;
        UpdateSelectedDriveWarning();
    }

    private void UpdateSelectedDriveWarning()
    {
        if (_lvDrives.SelectedItems.Count == 0 || _lvDrives.SelectedItems[0].Tag is not DriveItem d)
        {
            _lblFsWarning.Text = "";
            return;
        }

        if (!d.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
        {
            _lblFsWarning.Text = $"경고: {d.Letter} 드라이브가 {d.FileSystem}입니다. SVN 저장소 손상 방지를 위해 NTFS 포맷을 권장합니다.";
            _lblFsWarning.ForeColor = Color.Firebrick;
        }
        else
        {
            _lblFsWarning.Text = $"{d.Letter} ({d.Model}) - NTFS 확인됨. SVN 저장소 사용에 적합합니다.";
            _lblFsWarning.ForeColor = Color.ForestGreen;
        }
    }

    private async Task RefreshPowerStatusAsync()
    {
        bool disabled = await _driveService.IsUsbSelectiveSuspendDisabledAsync();
        _lblPowerStatus.Text = disabled ? "USB/디스크 절전: 해제됨" : "USB/디스크 절전: 설정 필요";
        _lblPowerStatus.ForeColor = disabled ? Color.ForestGreen : Color.Firebrick;
    }

    private void RefreshSvnStatus()
    {
        var status = _svnService.GetStatus(_txtServiceName.Text.Trim());
        _lblSvnStatus.Text = $"SVN: {status}";
        _lblSvnStatus.ForeColor = status == "실행 중" ? Color.ForestGreen : Color.DimGray;
    }

    private void RefreshBackupHeader()
    {
        var text = string.IsNullOrEmpty(_config.LastBackupTime)
            ? "백업: 기록 없음"
            : $"백업: {_config.LastBackupStatus} ({_config.LastBackupTime})";
        _lblBackupStatus.Text = text;
        _lblBackupStatus.ForeColor = _config.LastBackupStatus == "성공" ? Color.ForestGreen : Color.DimGray;
    }

    private void RefreshRepositoryDropdown()
    {
        _cmbExistingRepos.Items.Clear();
        foreach (var repo in BackupSchedulerService.DiscoverRepositories(_txtRepoRoot.Text.Trim()))
            _cmbExistingRepos.Items.Add(repo);
        if (_cmbExistingRepos.Items.Count > 0)
            _cmbExistingRepos.SelectedIndex = 0;
    }

    private async Task RefreshScheduleStatusAsync()
    {
        var res = await _backupService.QueryScheduleStatusAsync(_config.TaskName);
        _lblScheduleState.Text = res == "미등록"
            ? "미등록"
            : $"등록됨 ({_config.TaskName})";
        _lblScheduleState.ForeColor = res == "미등록" ? Color.DimGray : Color.ForestGreen;
    }

    private void AppendLogThreadSafe(string line)
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(() => AppendLogThreadSafe(line));
            return;
        }
        _txtLog.AppendText(line + Environment.NewLine);
    }
}
