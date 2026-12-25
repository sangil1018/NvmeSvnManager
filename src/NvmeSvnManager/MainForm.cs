using System.Diagnostics;
using NvmeSvnManager.Models;
using NvmeSvnManager.Services;
using NvmeSvnManager.UI;

namespace NvmeSvnManager;

public partial class MainForm : Form
{
    private const int WmDeviceChange = 0x0219;
    private const int DbtDevNodesChanged = 0x0007;
    private const int DbtDeviceArrival = 0x8000;
    private const int DbtDeviceRemoveComplete = 0x8004;
    private const int MaxLogLines = 1000;
    private const int PruneLogLines = 200;

    private readonly AppLogger _logger = new();
    private readonly DrivePowerService _driveService = new();
    private readonly SvnServiceManager _svnService = new();
    private readonly BackupSchedulerService _backupService;
    private readonly StartupTaskService _startupService = new();
    private readonly bool _startMinimized;
    private AppConfig _config;

    // 아이콘 / 트레이 / 타이머
    private readonly Icon _appIcon;
    private readonly ContextMenuStrip _trayMenu = new();
    private readonly NotifyIcon _trayIcon = new();
    private readonly System.Windows.Forms.Timer _monitorTimer = new() { Interval = 10_000 };
    private readonly System.Windows.Forms.Timer _deviceDebounceTimer = new() { Interval = 1_000 };

    // 모드 전환 버튼 및 이지 모드 뷰
    private readonly Button _btnModeEasy = new() { Text = "이지 모드", Width = 80, Height = 26 };
    private readonly Button _btnModeAdvanced = new() { Text = "고급 모드", Width = 80, Height = 26 };
    private readonly Panel _pnlEasyView = new() { Dock = DockStyle.Fill, BackColor = UiTheme.PageBg };

    // 레이아웃 컨테이너
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Padding = new Point(10, 5) };
    private readonly SplitContainer _mainSplit = new()
    {
        Dock = DockStyle.Fill,
        Orientation = Orientation.Horizontal,
        SplitterWidth = 6,
        BackColor = UiTheme.PageBg
    };

    // 상단 4-카드 대시보드
    private readonly Panel _cardDriveAccent = new();
    private readonly Label _lblDriveStatus = new();
    private readonly Panel _cardPowerAccent = new();
    private readonly Label _lblPowerStatus = new();
    private readonly Panel _cardSvnAccent = new();
    private readonly Label _lblSvnStatus = new();
    private readonly Panel _cardBackupAccent = new();
    private readonly Label _lblBackupStatus = new();
    private readonly Button _btnHeaderRefresh = new() { Text = "새로고침", Width = 86, Height = 38 };

    // 하단 컬러 로그 콘솔
    private readonly Label _lblBusyState = new()
    {
        AutoSize = true,
        ForeColor = Color.FromArgb(148, 194, 255),
        Font = new Font("Malgun Gothic", 8.5f, FontStyle.Bold),
        Padding = new Padding(10, 5, 0, 0)
    };
    private readonly RichTextBox _rtbLog = new();

    // 탭 1: 드라이브 & USB 전원
    private readonly ListView _lvDrives = new();
    private readonly CheckBox _chkShowAllDrives = new() { Text = "모든 로컬 드라이브 표시", AutoSize = true, Padding = new Padding(4, 4, 0, 0) };
    private readonly ComboBox _cmbTargetLetter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 66 };
    private readonly Button _btnAssignLetter = new() { Text = "문자 변경/고정", Width = 112, Height = 28 };
    private readonly Button _btnUseAsRepoRoot = new() { Text = "저장소 루트로 지정", Width = 132, Height = 28 };
    private readonly Panel _pnlFsBanner = new();
    private readonly Label _lblFsWarning = new() { Dock = DockStyle.Fill, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold) };
    private readonly Label _lblUsbSuspendDetail = new() { AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
    private readonly Label _lblDiskIdleDetail = new() { AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };

    // 탭 2: SVN 서비스 & 저장소
    private readonly TextBox _txtServiceName = new();
    private readonly TextBox _txtSvnServePath = new();
    private readonly TextBox _txtSvnAdminPath = new();
    private readonly TextBox _txtRepoRoot = new();
    private readonly NumericUpDown _numPort = new() { Minimum = 1, Maximum = 65535, Value = 3690, Width = 95 };
    private readonly CheckBox _chkAutoFirewall = new() { Text = "방화벽 TCP 인바운드 자동 허용", AutoSize = true, Padding = new Padding(0, 3, 6, 0) };
    private readonly ComboBox _cmbFirewallProfile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 175 };
    private readonly Button _btnSvcStart = new() { Text = "시작", Width = 72, Height = 32 };
    private readonly Button _btnSvcStop = new() { Text = "중지", Width = 72, Height = 32 };
    private readonly Button _btnSvcRestart = new() { Text = "재시작", Width = 76, Height = 32 };
    private readonly Button _btnSvcDelete = new() { Text = "서비스 제거", Width = 100, Height = 32 };
    private readonly TextBox _txtNewRepoName = new() { PlaceholderText = "새 저장소 이름 (예: ProjectA)", Width = 210 };
    private readonly CheckBox _chkSecureNewRepo = new() { Text = "익명 차단 + 인증 강제", AutoSize = true, Checked = true, Padding = new Padding(6, 4, 0, 0) };
    private readonly ComboBox _cmbExistingRepos = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
    private readonly TextBox _txtSvnUrlPreview = new() { ReadOnly = true, BackColor = UiTheme.PageBg };
    private readonly Button _btnCopyUrl = new() { Text = "URL 복사", Width = 86, Height = 26 };

    // 탭 3: 백업 & 자동 스케줄러
    private readonly TextBox _txtBackupDest = new();
    private readonly NumericUpDown _numRetention = new() { Minimum = 1, Maximum = 365, Value = 7, Width = 78 };
    private readonly NumericUpDown _numBackupTimeout = new() { Minimum = 5, Maximum = 1440, Value = 60, Width = 78 };
    private readonly CheckBox _chkVerifyBackup = new() { Text = "백업 후 무결성 검증 수행 (svnadmin verify)", AutoSize = true };
    private readonly ComboBox _cmbFreq = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 98 };
    private readonly ComboBox _cmbDayOfWeek = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 82 };
    private readonly DateTimePicker _dtpScheduleTime = new()
    {
        Format = DateTimePickerFormat.Custom,
        CustomFormat = "HH:mm",
        ShowUpDown = true,
        Width = 78
    };
    private readonly CheckBox _chkRunAsSystem = new() { Text = "로그오프 시에도 무인 실행 (SYSTEM 계정 권장)", AutoSize = true };
    private readonly Label _lblScheduleState = new() { Dock = DockStyle.Fill, AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = UiTheme.TextMuted, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };

    // 탭 4: 로그 & 안전 옵션
    private readonly CheckBox _chkMinimizeToTray = new() { Text = "창 닫기(X) 시 시스템 트레이로 최소화", AutoSize = true };
    private readonly CheckBox _chkMonitorDisconnect = new() { Text = "외장 저장소 드라이브 분리 실시간 감시 및 알림 (10초 주기 + 장치 변경 이벤트)", AutoSize = true };
    private readonly CheckBox _chkAutoRecoverService = new() { Text = "외장 드라이브 재연결 시 등록된 SVN 서비스 자동 재시작", AutoSize = true };
    private readonly CheckBox _chkStartWithWindows = new() { Text = "Windows 로그인 시 시스템 트레이로 자동 시작 (작업 스케줄러)", AutoSize = true };

    // 탭 5: 빠른 체크리스트
    private readonly List<CheckBox> _checklistBoxes = new();
    private readonly List<Control> _checklistWrapControls = new();

    private bool _lastRepoDriveAvailable = true;
    private bool _isCheckingDriveHealth = false;
    private bool _isBusy = false;
    private bool _forceExit = false;
    private bool _isLoadingUi = false;
    private bool _disposedResources = false;
    private int _logLineCount = 0;

    private record FirewallProfileOption(string Label, string Value)
    {
        public override string ToString() => Label;
    }

    private record RepoComboItem(string DisplayName, string FullPath)
    {
        public override string ToString() => DisplayName;
    }

    public MainForm(bool startMinimized = false)
    {
        _startMinimized = startMinimized;
        _config = AppConfig.Load();
        _backupService = new BackupSchedulerService(_logger);
        _appIcon = UiTheme.CreateAppIcon();

        Text = "NVMe 외장 SVN 서버 매니저 v1.1";
        Icon = _appIcon;
        Size = new Size(960, 760);
        MinimumSize = new Size(880, 680);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Malgun Gothic", 9f);
        BackColor = UiTheme.PageBg;
        AutoScaleMode = AutoScaleMode.Dpi;
        DoubleBuffered = true;

        if (_startMinimized)
        {
            ShowInTaskbar = false;
            Opacity = 0;
            WindowState = FormWindowState.Minimized;
        }

        _logger.OnLogWritten += AppendLogThreadSafe;

        BuildLayout();
        InitTrayIcon();
        LoadConfigToUi();
        UpdateSvnUrlPreview();
        ApplyUiMode(_config.IsEasyMode, saveConfig: false);

        _monitorTimer.Tick += async (_, _) => await CheckDriveHealthTickAsync();
        _monitorTimer.Start();

        _deviceDebounceTimer.Tick += async (_, _) =>
        {
            _deviceDebounceTimer.Stop();
            await CheckDriveHealthTickAsync();
            if (!_isBusy)
                await RefreshDrivesAsync();
        };

        Shown += async (_, _) =>
        {
            AdjustInitialSplitter();
            _lastRepoDriveAvailable = await Task.Run(() => DrivePowerService.IsPathOnAvailableDrive(_config.RepositoryRoot));
            await RefreshAllAsync();

            if (_startMinimized)
            {
                Hide();
                _logger.Info("시스템 트레이 모드로 백그라운드 시작되었습니다.");
            }
        };

        FormClosing += MainForm_FormClosing;
    }

    protected override void WndProc(ref Message m)
    {
        if (Program.RestoreWindowMessage != 0 && m.Msg == (int)Program.RestoreWindowMessage)
        {
            RestoreFromTray();
            return;
        }

        if (m.Msg == WmDeviceChange)
        {
            int wParam = m.WParam.ToInt32();
            if (wParam == DbtDeviceArrival || wParam == DbtDeviceRemoveComplete || wParam == DbtDevNodesChanged)
            {
                if (IsHandleCreated && !IsDisposed)
                {
                    _deviceDebounceTimer.Stop();
                    _deviceDebounceTimer.Start();
                }
            }
        }

        base.WndProc(ref m);
    }

    private void AdjustInitialSplitter()
    {
        try
        {
            if (_mainSplit.Height >= 360)
            {
                _mainSplit.Panel1MinSize = 260;
                _mainSplit.Panel2MinSize = 110;
                // 창이 작을 때도 상단 이지/고급 뷰가 잘리지 않도록 로그 높이를 유동적으로 조절
                int targetLogHeight = Math.Clamp(_mainSplit.Height - 442, 120, 168);
                int desired = Math.Max(_mainSplit.Panel1MinSize, _mainSplit.Height - targetLogHeight);
                desired = Math.Min(desired, _mainSplit.Height - _mainSplit.Panel2MinSize - _mainSplit.SplitterWidth);
                _mainSplit.SplitterDistance = desired;
            }
        }
        catch
        {
            // 초기 창 크기 축소 등 극단 상황 무시
        }
    }

    private void BuildLayout()
    {
        var headerPanel = BuildDashboardHeader();

        _tabs.TabPages.Add(BuildDriveTab());
        _tabs.TabPages.Add(BuildSvnTab());
        _tabs.TabPages.Add(BuildBackupTab());
        _tabs.TabPages.Add(BuildLogOptionsTab());
        _tabs.TabPages.Add(BuildQuickChecklistTab());

        var tabHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 6, 10, 4), BackColor = UiTheme.PageBg };
        BuildEasyModeView();
        tabHost.Controls.Add(_tabs);
        tabHost.Controls.Add(_pnlEasyView);

        var logHost = BuildLogConsolePanel();

        // 초기 레이아웃 계산 시 MinSize 충돌 방지를 위해 크기 선지정
        _mainSplit.Size = new Size(920, 610);
        _mainSplit.Panel1.Controls.Add(tabHost);
        _mainSplit.Panel2.Controls.Add(logHost);

        // WinForms 도킹 순서: Fill을 먼저 추가하고 Top을 나중에 추가해야 상단 바가 맨 위에 위치
        Controls.Add(_mainSplit);
        Controls.Add(headerPanel);
    }

    private Panel BuildDashboardHeader()
    {
        var outer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 84,
            BackColor = UiTheme.HeaderBg,
            Padding = new Padding(10, 10, 10, 8)
        };
        outer.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.CardBorder);
            e.Graphics.DrawLine(pen, 0, outer.Height - 1, outer.Width, outer.Height - 1);
        };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Size = new Size(924, 66),
            ColumnCount = 5,
            RowCount = 1,
            Margin = new Padding(0)
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 180));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        grid.Controls.Add(CreateStatusCard("외장 USB 드라이브", _cardDriveAccent, _lblDriveStatus, 0), 0, 0);
        grid.Controls.Add(CreateStatusCard("USB / 디스크 전원", _cardPowerAccent, _lblPowerStatus, 0), 1, 0);
        grid.Controls.Add(CreateStatusCard("SVN 서비스 상태", _cardSvnAccent, _lblSvnStatus, 1), 2, 0);
        grid.Controls.Add(CreateStatusCard("최근 백업 상태", _cardBackupAccent, _lblBackupStatus, 2), 3, 0);

        var rightControls = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Size = new Size(176, 66),
            ColumnCount = 2,
            RowCount = 2,
            Margin = new Padding(4, 0, 0, 0)
        };
        rightControls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        rightControls.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        rightControls.RowStyles.Add(new RowStyle(SizeType.Absolute, 29));
        rightControls.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        _btnModeEasy.Dock = DockStyle.Fill;
        _btnModeEasy.Margin = new Padding(0, 0, 2, 2);
        _btnModeEasy.Click += (_, _) => ApplyUiMode(easyMode: true, saveConfig: true);

        _btnModeAdvanced.Dock = DockStyle.Fill;
        _btnModeAdvanced.Margin = new Padding(2, 0, 0, 2);
        _btnModeAdvanced.Click += (_, _) => ApplyUiMode(easyMode: false, saveConfig: true);

        UiTheme.StyleSecondaryButton(_btnHeaderRefresh);
        _btnHeaderRefresh.Dock = DockStyle.Fill;
        _btnHeaderRefresh.Margin = new Padding(0, 2, 0, 0);
        _btnHeaderRefresh.Font = new Font("Malgun Gothic", 8.6f, FontStyle.Bold);
        _btnHeaderRefresh.Click += async (_, _) => await RunBusyAsync("상태 새로고침 중...", RefreshAllAsync, _btnHeaderRefresh);

        rightControls.Controls.Add(_btnModeEasy, 0, 0);
        rightControls.Controls.Add(_btnModeAdvanced, 1, 0);
        rightControls.Controls.Add(_btnHeaderRefresh, 0, 1);
        rightControls.SetColumnSpan(_btnHeaderRefresh, 2);

        grid.Controls.Add(rightControls, 4, 0);

        outer.Controls.Add(grid);
        return outer;
    }

    private Panel CreateStatusCard(string title, Panel accentBar, Label valueLabel, int targetTabIndex)
    {
        var card = new Panel
        {
            Dock = DockStyle.Fill,
            Size = new Size(176, 66),
            BackColor = UiTheme.CardBg,
            Margin = new Padding(0, 0, 8, 0),
            Cursor = Cursors.Hand
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.CardBorder);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        accentBar.Dock = DockStyle.Left;
        accentBar.Width = 4;
        accentBar.BackColor = Color.FromArgb(180, 188, 200);

        var cardLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            Size = new Size(172, 66),
            ColumnCount = 1,
            RowCount = 2,
            Padding = new Padding(10, 6, 8, 6),
            Cursor = Cursors.Hand
        };
        cardLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        cardLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        var titleLbl = new Label
        {
            Text = title,
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoEllipsis = true,
            TextAlign = ContentAlignment.BottomLeft,
            ForeColor = UiTheme.TextMuted,
            Font = new Font("Malgun Gothic", 8.0f),
            Cursor = Cursors.Hand
        };

        valueLabel.Text = "확인 중...";
        valueLabel.Dock = DockStyle.Fill;
        valueLabel.AutoSize = false;
        valueLabel.AutoEllipsis = true;
        valueLabel.TextAlign = ContentAlignment.MiddleLeft;
        valueLabel.Font = new Font("Malgun Gothic", 9.2f, FontStyle.Bold);
        valueLabel.ForeColor = UiTheme.TextPrimary;
        valueLabel.Cursor = Cursors.Hand;

        void GoTab(object? s, EventArgs e)
        {
            if (!_config.IsEasyMode)
                _tabs.SelectedIndex = targetTabIndex;
            else
                _logger.Info("세부 설정을 보려면 상단 우측 [고급 모드] 버튼을 누르세요.");
        }
        card.Click += GoTab;
        cardLayout.Click += GoTab;
        titleLbl.Click += GoTab;
        valueLabel.Click += GoTab;

        cardLayout.Controls.Add(titleLbl, 0, 0);
        cardLayout.Controls.Add(valueLabel, 0, 1);
        card.Controls.Add(cardLayout);
        card.Controls.Add(accentBar);
        return card;
    }

    private Panel BuildLogConsolePanel()
    {
        var outer = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(10, 2, 10, 10),
            BackColor = UiTheme.PageBg
        };

        var header = new Panel
        {
            Dock = DockStyle.Top,
            Height = 30,
            BackColor = UiTheme.ConsoleHeaderBg,
            Padding = new Padding(10, 0, 6, 0)
        };

        var leftFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 2, 0, 0)
        };
        leftFlow.Controls.Add(new Label
        {
            Text = "실시간 작업 로그",
            AutoSize = true,
            ForeColor = Color.FromArgb(228, 234, 242),
            Font = new Font("Malgun Gothic", 8.8f, FontStyle.Bold),
            Padding = new Padding(0, 4, 0, 0)
        });
        leftFlow.Controls.Add(_lblBusyState);

        var rightFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            Padding = new Padding(0, 3, 0, 0)
        };

        var btnCopyLog = new Button { Text = "복사", Width = 54, Height = 23 };
        UiTheme.StyleConsoleButton(btnCopyLog);
        btnCopyLog.Click += (_, _) =>
        {
            if (_rtbLog.TextLength > 0)
                Clipboard.SetText(_rtbLog.Text);
        };

        var btnClearLog = new Button { Text = "지우기", Width = 58, Height = 23 };
        UiTheme.StyleConsoleButton(btnClearLog);
        btnClearLog.Click += (_, _) =>
        {
            _rtbLog.Clear();
            _logLineCount = 0;
        };

        var btnOpenLogDir = new Button { Text = "로그 폴더", Width = 72, Height = 23 };
        UiTheme.StyleConsoleButton(btnOpenLogDir);
        btnOpenLogDir.Click += (_, _) => OpenLogDirectory();

        rightFlow.Controls.AddRange(new Control[] { btnCopyLog, btnClearLog, btnOpenLogDir });

        header.Controls.Add(rightFlow);
        header.Controls.Add(leftFlow);

        _rtbLog.Dock = DockStyle.Fill;
        _rtbLog.ReadOnly = true;
        _rtbLog.BorderStyle = BorderStyle.None;
        _rtbLog.DetectUrls = false;
        _rtbLog.ScrollBars = RichTextBoxScrollBars.Vertical;
        _rtbLog.BackColor = UiTheme.ConsoleBg;
        _rtbLog.ForeColor = UiTheme.ConsoleInfo;
        _rtbLog.Font = new Font("Consolas", 9f);
        _rtbLog.WordWrap = false;

        outer.Controls.Add(_rtbLog);
        outer.Controls.Add(header);
        return outer;
    }

    private TabPage BuildDriveTab()
    {
        var page = new TabPage("1. 드라이브 & USB 전원") { Padding = new Padding(10), BackColor = UiTheme.PageBg };

        var driveCard = UiTheme.CreateSectionCard("연결된 드라이브 목록 및 문자 고정");
        driveCard.Dock = DockStyle.Fill;

        var driveInner = new Panel { Dock = DockStyle.Fill, Font = new Font("Malgun Gothic", 9f, FontStyle.Regular) };

        _lvDrives.Dock = DockStyle.Fill;
        _lvDrives.View = View.Details;
        _lvDrives.FullRowSelect = true;
        _lvDrives.GridLines = true;
        _lvDrives.HideSelection = false;
        _lvDrives.BorderStyle = BorderStyle.FixedSingle;
        _lvDrives.Columns.Add("드라이브", 70);
        _lvDrives.Columns.Add("볼륨 라벨", 125);
        _lvDrives.Columns.Add("파일시스템", 80);
        _lvDrives.Columns.Add("여유 / 전체 (GB)", 125);
        _lvDrives.Columns.Add("장치 모델", 220);
        _lvDrives.Columns.Add("구분", 60);
        _lvDrives.Columns.Add("Volume GUID", 160);
        _lvDrives.SelectedIndexChanged += (_, _) => UpdateSelectedDriveWarning();

        var topBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 38, Padding = new Padding(0, 6, 0, 2), WrapContents = false };
        var btnRefresh = new Button { Text = "새로고침", Width = 86, Height = 28 };
        UiTheme.StyleSecondaryButton(btnRefresh);
        btnRefresh.Click += async (_, _) => await RunBusyAsync("드라이브 목록 조회 중...", RefreshAllAsync, btnRefresh);

        _chkShowAllDrives.CheckedChanged += async (_, _) =>
        {
            if (!_isLoadingUi)
                await RefreshDrivesAsync();
        };

        for (char c = 'D'; c <= 'Z'; c++) _cmbTargetLetter.Items.Add($"{c}:");
        _cmbTargetLetter.SelectedItem = "S:";

        UiTheme.StyleSecondaryButton(_btnAssignLetter);
        _btnAssignLetter.Enabled = false;
        _btnAssignLetter.Click += async (_, _) => await ChangeSelectedDriveLetterAsync();

        UiTheme.StyleSecondaryButton(_btnUseAsRepoRoot);
        _btnUseAsRepoRoot.Enabled = false;
        _btnUseAsRepoRoot.Click += (_, _) => UseSelectedDriveAsRepoRoot();

        topBar.Controls.AddRange(new Control[]
        {
            btnRefresh,
            _chkShowAllDrives,
            new Label { Text = "  대상 문자:", AutoSize = true, Padding = new Padding(8, 6, 0, 0) },
            _cmbTargetLetter,
            _btnAssignLetter,
            _btnUseAsRepoRoot
        });

        _pnlFsBanner.Dock = DockStyle.Bottom;
        _pnlFsBanner.Height = 32;
        _pnlFsBanner.Padding = new Padding(10, 7, 10, 5);
        _pnlFsBanner.BackColor = UiTheme.PageBg;
        _pnlFsBanner.Controls.Add(_lblFsWarning);

        driveInner.Controls.Add(_lvDrives);
        driveInner.Controls.Add(topBar);
        driveInner.Controls.Add(_pnlFsBanner);
        driveCard.Controls.Add(driveInner);

        var powerCard = UiTheme.CreateSectionCard("USB && 디스크 절전 최적화");
        powerCard.Dock = DockStyle.Bottom;
        powerCard.Height = 98;

        var powerInner = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Font = new Font("Malgun Gothic", 9f, FontStyle.Regular)
        };
        powerInner.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        powerInner.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 420));

        var powerStatusFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            Padding = new Padding(2, 6, 0, 0),
            WrapContents = false
        };
        powerStatusFlow.Controls.Add(_lblUsbSuspendDetail);
        powerStatusFlow.Controls.Add(_lblDiskIdleDetail);

        var powerBtnFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 10, 0, 0),
            WrapContents = false
        };

        var btnRestoreSleep = new Button { Text = "기본값 복구", Width = 120, Height = 36 };
        UiTheme.StyleSecondaryButton(btnRestoreSleep);
        btnRestoreSleep.Click += async (_, _) => await RunBusyAsync("전원 기본값 복구 중...", async () =>
        {
            var result = await _driveService.ApplyUsbPowerPolicyAsync(disablePowerSaving: false);
            _logger.Info(result);
            await RefreshPowerStatusAsync();
        }, btnRestoreSleep);

        var btnDisableSleep = new Button { Text = "USB/디스크 절전 일괄 해제 (권장)", Width = 245, Height = 36 };
        UiTheme.StylePrimaryButton(btnDisableSleep);
        btnDisableSleep.Click += async (_, _) => await RunBusyAsync("USB/디스크 절전 해제 적용 중...", async () =>
        {
            var result = await _driveService.ApplyUsbPowerPolicyAsync(disablePowerSaving: true);
            _logger.Info(result);
            await RefreshPowerStatusAsync();
        }, btnDisableSleep);

        powerBtnFlow.Controls.Add(btnRestoreSleep);
        powerBtnFlow.Controls.Add(btnDisableSleep);

        powerInner.Controls.Add(powerStatusFlow, 0, 0);
        powerInner.Controls.Add(powerBtnFlow, 1, 0);
        powerCard.Controls.Add(powerInner);

        var spacer = new Panel { Dock = DockStyle.Bottom, Height = 8, BackColor = UiTheme.PageBg };

        page.Controls.Add(driveCard);
        page.Controls.Add(spacer);
        page.Controls.Add(powerCard);
        return page;
    }

    private TabPage BuildSvnTab()
    {
        var page = new TabPage("2. SVN 서비스 & 저장소") { Padding = new Padding(10), AutoScroll = true, BackColor = UiTheme.PageBg };

        var svcCard = UiTheme.CreateSectionCard("Windows SVN 서비스 설정 및 제어");
        svcCard.Dock = DockStyle.Top;
        svcCard.Height = 238;

        var svcInner = new Panel { Dock = DockStyle.Fill, Font = new Font("Malgun Gothic", 9f, FontStyle.Regular) };

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            ColumnCount = 4,
            RowCount = 5,
            Height = 155
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 122));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 88));
        for (int r = 0; r < 5; r++)
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));

        _txtServiceName.Dock = DockStyle.Fill;
        _txtSvnServePath.Dock = DockStyle.Fill;
        _txtSvnAdminPath.Dock = DockStyle.Fill;
        _txtRepoRoot.Dock = DockStyle.Fill;
        _txtRepoRoot.Leave += (_, _) => { RefreshRepositoryDropdown(); UpdateSvnUrlPreview(); };
        _numPort.ValueChanged += (_, _) => UpdateSvnUrlPreview();

        var btnBrowseServe = new Button { Text = "찾기...", Dock = DockStyle.Fill, Margin = new Padding(4, 2, 2, 2) };
        UiTheme.StyleSecondaryButton(btnBrowseServe);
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

        var btnAutoDetect = new Button { Text = "자동 탐지", Dock = DockStyle.Fill, Margin = new Padding(2, 2, 0, 2) };
        UiTheme.StyleSecondaryButton(btnAutoDetect);
        btnAutoDetect.Click += (_, _) =>
        {
            var (serve, admin) = SvnServiceManager.DetectSvnBinaries();
            if (serve == null && admin == null)
            {
                _logger.Warn("svnserve.exe / svnadmin.exe를 기본 설치 경로 및 PATH에서 찾지 못했습니다. 직접 선택하세요.");
                return;
            }
            if (serve != null) _txtSvnServePath.Text = serve;
            if (admin != null) _txtSvnAdminPath.Text = admin;
            _logger.Info($"SVN 실행 파일 자동 탐지 완료: svnserve={serve ?? "미발견"}, svnadmin={admin ?? "미발견"}");
        };

        var btnBrowseAdmin = new Button { Text = "찾기...", Dock = DockStyle.Fill, Margin = new Padding(4, 2, 2, 2) };
        UiTheme.StyleSecondaryButton(btnBrowseAdmin);
        btnBrowseAdmin.Click += (_, _) =>
        {
            using var dlg = new OpenFileDialog { Filter = "svnadmin.exe|svnadmin.exe|실행 파일|*.exe" };
            if (dlg.ShowDialog() == DialogResult.OK) _txtSvnAdminPath.Text = dlg.FileName;
        };

        var btnBrowseRepo = new Button { Text = "폴더...", Dock = DockStyle.Fill, Margin = new Padding(4, 2, 2, 2) };
        UiTheme.StyleSecondaryButton(btnBrowseRepo);
        btnBrowseRepo.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog();
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                _txtRepoRoot.Text = dlg.SelectedPath;
                RefreshRepositoryDropdown();
                UpdateSvnUrlPreview();
            }
        };

        _cmbFirewallProfile.Items.AddRange(new object[]
        {
            new FirewallProfileOption("개인/도메인 (권장)", "private,domain"),
            new FirewallProfileOption("개인 네트워크만", "private"),
            new FirewallProfileOption("모든 프로파일 (주의)", "any")
        });

        var portFwFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0, 2, 0, 0) };
        portFwFlow.Controls.AddRange(new Control[]
        {
            _numPort,
            new Label { Text = "   ", AutoSize = true },
            _chkAutoFirewall,
            _cmbFirewallProfile
        });

        grid.Controls.Add(new Label { Text = "서비스 이름", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        grid.Controls.Add(_txtServiceName, 1, 0);

        grid.Controls.Add(new Label { Text = "svnserve.exe", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
        grid.Controls.Add(_txtSvnServePath, 1, 1);
        grid.Controls.Add(btnBrowseServe, 2, 1);
        grid.Controls.Add(btnAutoDetect, 3, 1);

        grid.Controls.Add(new Label { Text = "svnadmin.exe", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
        grid.Controls.Add(_txtSvnAdminPath, 1, 2);
        grid.Controls.Add(btnBrowseAdmin, 2, 2);

        grid.Controls.Add(new Label { Text = "저장소 루트 경로", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 3);
        grid.Controls.Add(_txtRepoRoot, 1, 3);
        grid.Controls.Add(btnBrowseRepo, 2, 3);

        grid.Controls.Add(new Label { Text = "포트 / 방화벽", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 4);
        grid.Controls.Add(portFwFlow, 1, 4);
        grid.SetColumnSpan(portFwFlow, 3);

        var btnBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 5, 0, 0), WrapContents = false };

        var btnSave = new Button { Text = "설정 저장", Width = 88, Height = 32 };
        UiTheme.StyleSecondaryButton(btnSave);
        btnSave.Click += (_, _) =>
        {
            SaveUiToConfig();
            _logger.Info("config.json 저장 완료");
            RefreshRepositoryDropdown();
            UpdateSvnUrlPreview();
        };

        var btnRegister = new Button { Text = "서비스 등록/갱신", Width = 126, Height = 32 };
        UiTheme.StylePrimaryButton(btnRegister);
        btnRegister.Click += async (_, _) => await RunBusyAsync("SVN 서비스 등록/갱신 중...", async () =>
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
        }, btnRegister);

        UiTheme.StyleDangerOutlineButton(_btnSvcDelete);
        _btnSvcDelete.Click += async (_, _) =>
        {
            var svcName = _txtServiceName.Text.Trim();
            if (MessageBox.Show(
                    this,
                    $"Windows 서비스 '{svcName}'와 관련 방화벽 규칙을 제거하시겠습니까?\n(저장소 데이터 파일은 삭제되지 않습니다.)",
                    "서비스 제거 확인",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            await RunBusyAsync("SVN 서비스 제거 중...", async () =>
            {
                SaveUiToConfig();
                var (ok, log) = await _svnService.DeleteAsync(_config.ServiceName, _config.Port);
                if (ok) _logger.Info(log); else _logger.Error(log);
                RefreshSvnStatus();
            }, _btnSvcDelete);
        };

        UiTheme.StyleSuccessButton(_btnSvcStart);
        _btnSvcStart.Click += async (_, _) => await RunBusyAsync("SVN 서비스 시작 중...", async () =>
        {
            var (ok, log) = await _svnService.StartAsync(_txtServiceName.Text.Trim());
            if (ok) _logger.Info(log); else _logger.Error(log);
            RefreshSvnStatus();
        }, _btnSvcStart);

        UiTheme.StyleSecondaryButton(_btnSvcStop);
        _btnSvcStop.Click += async (_, _) => await RunBusyAsync("SVN 서비스 중지 중...", async () =>
        {
            var (ok, log) = await _svnService.StopAsync(_txtServiceName.Text.Trim());
            if (ok) _logger.Info(log); else _logger.Error(log);
            RefreshSvnStatus();
        }, _btnSvcStop);

        UiTheme.StyleSecondaryButton(_btnSvcRestart);
        _btnSvcRestart.Click += async (_, _) => await RunBusyAsync("SVN 서비스 재시작 중...", async () =>
        {
            var name = _txtServiceName.Text.Trim();
            var stopRes = await _svnService.StopAsync(name);
            if (!stopRes.Ok)
            {
                _logger.Error($"재시작 중단 - {stopRes.Log}");
                RefreshSvnStatus();
                return;
            }
            _logger.Info(stopRes.Log);

            var startRes = await _svnService.StartAsync(name);
            if (startRes.Ok) _logger.Info(startRes.Log); else _logger.Error(startRes.Log);
            RefreshSvnStatus();
        }, _btnSvcRestart);

        btnBar.Controls.AddRange(new Control[]
        {
            btnSave, btnRegister, _btnSvcDelete,
            new Label { Text = "  |  ", AutoSize = true, ForeColor = UiTheme.CardBorder, Padding = new Padding(0, 7, 0, 0) },
            _btnSvcStart, _btnSvcStop, _btnSvcRestart
        });

        svcInner.Controls.Add(btnBar);
        svcInner.Controls.Add(grid);
        svcCard.Controls.Add(svcInner);

        // 간편 저장소 도구 카드
        var repoCard = UiTheme.CreateSectionCard("간편 저장소 도구 (생성 · 설정 · 접속 URL)");
        repoCard.Dock = DockStyle.Top;
        repoCard.Height = 140;

        var repoInner = new Panel { Dock = DockStyle.Fill, Font = new Font("Malgun Gothic", 9f, FontStyle.Regular) };

        var rowCreate = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false };
        var btnCreateRepo = new Button { Text = "새 저장소 생성 (svnadmin create)", Width = 220, Height = 28 };
        UiTheme.StyleSecondaryButton(btnCreateRepo);
        btnCreateRepo.Click += async (_, _) => await RunBusyAsync("새 SVN 저장소 생성 중...", async () =>
        {
            SaveUiToConfig();
            var (ok, log) = await _svnService.CreateRepositoryAsync(
                _config.ResolveSvnAdminPath(),
                _config.RepositoryRoot,
                _txtNewRepoName.Text,
                _config.SecureNewRepoDefaults);
            if (ok)
            {
                _logger.Info(log);
                _txtNewRepoName.Clear();
                RefreshRepositoryDropdown();
                UpdateSvnUrlPreview();
            }
            else _logger.Error(log);
        }, btnCreateRepo);
        rowCreate.Controls.AddRange(new Control[] { _txtNewRepoName, btnCreateRepo, _chkSecureNewRepo });

        var rowConf = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 34, WrapContents = false };
        _cmbExistingRepos.SelectedIndexChanged += (_, _) => UpdateSvnUrlPreview();

        var btnOpenConf = new Button { Text = "svnserve.conf", Width = 112, Height = 28 };
        UiTheme.StyleSecondaryButton(btnOpenConf);
        btnOpenConf.Click += (_, _) => OpenSelectedRepoFile("svnserve.conf");

        var btnOpenPasswd = new Button { Text = "passwd 편집", Width = 100, Height = 28 };
        UiTheme.StyleSecondaryButton(btnOpenPasswd);
        btnOpenPasswd.Click += (_, _) => OpenSelectedRepoFile("passwd");

        var btnOpenRepoDir = new Button { Text = "폴더 열기", Width = 84, Height = 28 };
        UiTheme.StyleSecondaryButton(btnOpenRepoDir);
        btnOpenRepoDir.Click += (_, _) =>
        {
            var path = GetSelectedRepositoryPath();
            if (string.IsNullOrEmpty(path) || !Directory.Exists(path))
            {
                _logger.Warn("열 수 있는 저장소를 먼저 선택하세요.");
                return;
            }
            OpenPathInExplorer(path);
        };

        var btnRefreshRepos = new Button { Text = "목록 갱신", Width = 80, Height = 28 };
        UiTheme.StyleSecondaryButton(btnRefreshRepos);
        btnRefreshRepos.Click += (_, _) =>
        {
            RefreshRepositoryDropdown();
            UpdateSvnUrlPreview();
        };

        rowConf.Controls.AddRange(new Control[] { _cmbExistingRepos, btnOpenConf, btnOpenPasswd, btnOpenRepoDir, btnRefreshRepos });

        var urlGrid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, RowCount = 1, Height = 32, Padding = new Padding(0, 4, 0, 0) };
        urlGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
        urlGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        urlGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92));
        _txtSvnUrlPreview.Dock = DockStyle.Fill;
        UiTheme.StyleSecondaryButton(_btnCopyUrl);
        _btnCopyUrl.Dock = DockStyle.Fill;
        _btnCopyUrl.Margin = new Padding(4, 0, 0, 0);
        _btnCopyUrl.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_txtSvnUrlPreview.Text))
            {
                Clipboard.SetText(_txtSvnUrlPreview.Text);
                _logger.Info($"접속 URL 클립보드 복사됨: {_txtSvnUrlPreview.Text}");
            }
        };
        urlGrid.Controls.Add(new Label { Text = "SVN 접속 주소", Anchor = AnchorStyles.Left, AutoSize = true, ForeColor = UiTheme.TextMuted }, 0, 0);
        urlGrid.Controls.Add(_txtSvnUrlPreview, 1, 0);
        urlGrid.Controls.Add(_btnCopyUrl, 2, 0);

        repoInner.Controls.Add(urlGrid);
        repoInner.Controls.Add(rowConf);
        repoInner.Controls.Add(rowCreate);
        repoCard.Controls.Add(repoInner);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = UiTheme.PageBg };

        page.Controls.Add(repoCard);
        page.Controls.Add(spacer);
        page.Controls.Add(svcCard);
        return page;
    }

    private TabPage BuildBackupTab()
    {
        var page = new TabPage("3. 백업 & 자동 스케줄러") { Padding = new Padding(10), AutoScroll = true, BackColor = UiTheme.PageBg };

        var backupCard = UiTheme.CreateSectionCard("백업 대상 및 수동 실행 (svnadmin hotcopy)");
        backupCard.Dock = DockStyle.Top;
        backupCard.Height = 178;

        var backupInner = new Panel { Dock = DockStyle.Fill, Font = new Font("Malgun Gothic", 9f, FontStyle.Regular) };

        var grid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 4, RowCount = 3, Height = 93 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 76));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 31));

        _txtBackupDest.Dock = DockStyle.Fill;
        var btnBrowseBackup = new Button { Text = "폴더...", Dock = DockStyle.Fill, Margin = new Padding(4, 2, 2, 2) };
        UiTheme.StyleSecondaryButton(btnBrowseBackup);
        btnBrowseBackup.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog();
            if (dlg.ShowDialog() == DialogResult.OK) _txtBackupDest.Text = dlg.SelectedPath;
        };

        var btnOpenBackupDir = new Button { Text = "열기", Dock = DockStyle.Fill, Margin = new Padding(2, 2, 0, 2) };
        UiTheme.StyleSecondaryButton(btnOpenBackupDir);
        btnOpenBackupDir.Click += (_, _) =>
        {
            var dest = _txtBackupDest.Text.Trim();
            if (string.IsNullOrWhiteSpace(dest))
            {
                _logger.Warn("백업 저장 경로가 비어 있습니다.");
                return;
            }
            if (!Directory.Exists(dest))
            {
                _logger.Warn($"백업 폴더가 아직 존재하지 않습니다: {dest}");
                return;
            }
            OpenPathInExplorer(dest);
        };

        var retentionFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 2, 0, 0) };
        retentionFlow.Controls.AddRange(new Control[]
        {
            _numRetention,
            new Label { Text = "  타임아웃 (분):", AutoSize = true, Padding = new Padding(12, 5, 4, 0) },
            _numBackupTimeout
        });

        grid.Controls.Add(new Label { Text = "백업 저장 경로", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        grid.Controls.Add(_txtBackupDest, 1, 0);
        grid.Controls.Add(btnBrowseBackup, 2, 0);
        grid.Controls.Add(btnOpenBackupDir, 3, 0);

        grid.Controls.Add(new Label { Text = "최대 보존 개수 (회)", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
        grid.Controls.Add(retentionFlow, 1, 1);
        grid.SetColumnSpan(retentionFlow, 3);

        grid.Controls.Add(new Label { Text = "무결성 옵션", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
        grid.Controls.Add(_chkVerifyBackup, 1, 2);
        grid.SetColumnSpan(_chkVerifyBackup, 3);

        var runBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 42, Padding = new Padding(0, 5, 0, 0), WrapContents = false };
        var btnRunNow = new Button { Text = "지금 즉시 백업 실행 (hotcopy)", Width = 225, Height = 36 };
        UiTheme.StyleSuccessButton(btnRunNow);
        btnRunNow.Click += async (_, _) => await RunManualBackupAsync(btnRunNow);

        var btnSaveBackup = new Button { Text = "백업 설정 저장", Width = 120, Height = 36 };
        UiTheme.StyleSecondaryButton(btnSaveBackup);
        btnSaveBackup.Click += (_, _) =>
        {
            SaveUiToConfig();
            _logger.Info("백업 설정 저장 완료 (config.json)");
        };

        runBar.Controls.AddRange(new Control[] { btnRunNow, btnSaveBackup });

        backupInner.Controls.Add(runBar);
        backupInner.Controls.Add(grid);
        backupCard.Controls.Add(backupInner);

        // 자동 예약 스케줄러 카드
        var schedCard = UiTheme.CreateSectionCard("Windows 작업 스케줄러 (자동 예약 백업)");
        schedCard.Dock = DockStyle.Top;
        schedCard.Height = 192;

        var schedInner = new Panel { Dock = DockStyle.Fill, Font = new Font("Malgun Gothic", 9f, FontStyle.Regular) };

        var schedGrid = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 2, RowCount = 3, Height = 96 };
        schedGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 130));
        schedGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        schedGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
        schedGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        schedGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));

        _cmbFreq.Items.AddRange(new object[] { "DAILY", "WEEKLY" });
        _cmbDayOfWeek.Items.AddRange(new object[] { "MON", "TUE", "WED", "THU", "FRI", "SAT", "SUN" });
        _cmbFreq.SelectedIndexChanged += (_, _) =>
            _cmbDayOfWeek.Enabled = string.Equals(_cmbFreq.SelectedItem?.ToString(), "WEEKLY", StringComparison.OrdinalIgnoreCase);

        var freqFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 2, 0, 0) };
        freqFlow.Controls.AddRange(new Control[]
        {
            _cmbFreq,
            new Label { Text = "  요일:", AutoSize = true, Padding = new Padding(6, 5, 0, 0) },
            _cmbDayOfWeek,
            new Label { Text = "  실행 시간:", AutoSize = true, Padding = new Padding(8, 5, 0, 0) },
            _dtpScheduleTime
        });

        schedGrid.Controls.Add(new Label { Text = "자동 실행 주기", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 0);
        schedGrid.Controls.Add(freqFlow, 1, 0);

        schedGrid.Controls.Add(new Label { Text = "실행 계정", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 1);
        schedGrid.Controls.Add(_chkRunAsSystem, 1, 1);

        schedGrid.Controls.Add(new Label { Text = "등록 상태", Anchor = AnchorStyles.Left, AutoSize = true }, 0, 2);
        schedGrid.Controls.Add(_lblScheduleState, 1, 2);

        var schedBtnBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 4, 0, 0), WrapContents = false };
        var btnRegSched = new Button { Text = "스케줄 등록/갱신", Width = 140, Height = 32 };
        UiTheme.StylePrimaryButton(btnRegSched);
        btnRegSched.Click += async (_, _) => await RunBusyAsync("작업 스케줄러 등록 중...", async () =>
        {
            SaveUiToConfig();
            var (ok, log) = await _backupService.RegisterScheduleAsync(_config);
            if (ok) _logger.Info(log); else _logger.Error(log);
            await RefreshScheduleStatusAsync();
        }, btnRegSched);

        var btnDelSched = new Button { Text = "스케줄 삭제", Width = 104, Height = 32 };
        UiTheme.StyleDangerOutlineButton(btnDelSched);
        btnDelSched.Click += async (_, _) =>
        {
            if (MessageBox.Show(
                    this,
                    $"예약 백업 작업 '{_config.TaskName}'을 삭제하시겠습니까?",
                    "스케줄 삭제 확인",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            await RunBusyAsync("작업 스케줄러 삭제 중...", async () =>
            {
                var (ok, log) = await _backupService.DeleteScheduleAsync(_config.TaskName);
                if (ok) _logger.Info(log); else _logger.Error(log);
                await RefreshScheduleStatusAsync();
            }, btnDelSched);
        };

        var btnQuerySched = new Button { Text = "상태 조회", Width = 92, Height = 32 };
        UiTheme.StyleSecondaryButton(btnQuerySched);
        btnQuerySched.Click += async (_, _) => await RunBusyAsync("스케줄 상태 조회 중...", RefreshScheduleStatusAsync, btnQuerySched);

        schedBtnBar.Controls.AddRange(new Control[] { btnRegSched, btnDelSched, btnQuerySched });

        var noteLbl = new Label
        {
            Dock = DockStyle.Top,
            Height = 26,
            ForeColor = UiTheme.TextMuted,
            Font = new Font("Malgun Gothic", 8.2f),
            Text = "※ 원본 외장 SSD와 다른 물리 드라이브를 지정하세요. 실패·부분 실패 백업은 _FAILED로 격리되어 기존 정상 백업을 보호합니다."
        };

        schedInner.Controls.Add(noteLbl);
        schedInner.Controls.Add(schedBtnBar);
        schedInner.Controls.Add(schedGrid);
        schedCard.Controls.Add(schedInner);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = UiTheme.PageBg };

        page.Controls.Add(schedCard);
        page.Controls.Add(spacer);
        page.Controls.Add(backupCard);
        return page;
    }

    private TabPage BuildLogOptionsTab()
    {
        var page = new TabPage("4. 로그 & 안전 옵션") { Padding = new Padding(10), AutoScroll = true, BackColor = UiTheme.PageBg };

        var optCard = UiTheme.CreateSectionCard("트레이 및 외장 드라이브 자동 보호");
        optCard.Dock = DockStyle.Top;
        optCard.Height = 165;

        var optFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Font = new Font("Malgun Gothic", 9f, FontStyle.Regular),
            Padding = new Padding(2, 4, 0, 0)
        };

        _chkMinimizeToTray.CheckedChanged += (_, _) => SaveUiToConfig();
        _chkMonitorDisconnect.CheckedChanged += (_, _) =>
        {
            _chkAutoRecoverService.Enabled = _chkMonitorDisconnect.Checked;
            SaveUiToConfig();
        };
        _chkAutoRecoverService.CheckedChanged += (_, _) => SaveUiToConfig();
        _chkStartWithWindows.CheckedChanged += async (_, _) => await ToggleStartWithWindowsAsync();

        optFlow.Controls.AddRange(new Control[]
        {
            _chkMinimizeToTray,
            _chkMonitorDisconnect,
            _chkAutoRecoverService,
            _chkStartWithWindows,
            new Label
            {
                Text = "※ 자동 시작은 UAC 차단 없이 실행되도록 Windows 작업 스케줄러(ONLOGON, HIGHEST)를 사용합니다.",
                AutoSize = true,
                ForeColor = UiTheme.TextMuted,
                Font = new Font("Malgun Gothic", 8.2f),
                Padding = new Padding(2, 8, 0, 0)
            }
        });
        optCard.Controls.Add(optFlow);

        var fileCard = UiTheme.CreateSectionCard("로그 및 설정 파일 관리");
        fileCard.Dock = DockStyle.Top;
        fileCard.Height = 152;

        var fileInner = new Panel { Dock = DockStyle.Fill, Font = new Font("Malgun Gothic", 9f, FontStyle.Regular) };

        var pathInfo = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 66,
            ColumnCount = 1,
            RowCount = 3,
            Margin = new Padding(0)
        };
        pathInfo.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathInfo.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        pathInfo.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
        pathInfo.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));

        static Label CreatePathRow(string text) => new()
        {
            Dock = DockStyle.Fill,
            AutoSize = false,
            AutoEllipsis = true,
            UseMnemonic = false,
            TextAlign = ContentAlignment.MiddleLeft,
            ForeColor = UiTheme.TextMuted,
            Font = new Font("Malgun Gothic", 8.5f),
            Text = text
        };

        pathInfo.Controls.Add(CreatePathRow($"실행 기준 경로: {AppContext.BaseDirectory}"), 0, 0);
        pathInfo.Controls.Add(CreatePathRow($"설정 파일: {AppConfig.ConfigPath}"), 0, 1);
        pathInfo.Controls.Add(CreatePathRow($"로그 파일: {_logger.LogFilePath}"), 0, 2);

        var btnPanel = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(0, 8, 0, 0), WrapContents = false };
        var btnOpenLogs = new Button { Text = "로그 폴더 열기", Width = 122, Height = 32 };
        UiTheme.StyleSecondaryButton(btnOpenLogs);
        btnOpenLogs.Click += (_, _) => OpenLogDirectory();

        var btnOpenLogFile = new Button { Text = "manager.log 열기", Width = 132, Height = 32 };
        UiTheme.StyleSecondaryButton(btnOpenLogFile);
        btnOpenLogFile.Click += (_, _) => OpenFileInNotepad(_logger.LogFilePath, "로그 파일이 아직 생성되지 않았습니다.");

        var btnOpenConfig = new Button { Text = "config.json 열기", Width = 130, Height = 32 };
        UiTheme.StyleSecondaryButton(btnOpenConfig);
        btnOpenConfig.Click += (_, _) => OpenFileInNotepad(AppConfig.ConfigPath, "config.json 파일이 아직 생성되지 않았습니다.");

        var btnClearUiLog = new Button { Text = "화면 로그 비우기", Width = 128, Height = 32 };
        UiTheme.StyleSecondaryButton(btnClearUiLog);
        btnClearUiLog.Click += (_, _) =>
        {
            _rtbLog.Clear();
            _logLineCount = 0;
        };

        btnPanel.Controls.AddRange(new Control[] { btnOpenLogs, btnOpenLogFile, btnOpenConfig, btnClearUiLog });

        fileInner.Controls.Add(btnPanel);
        fileInner.Controls.Add(pathInfo);
        fileCard.Controls.Add(fileInner);

        var spacer = new Panel { Dock = DockStyle.Top, Height = 8, BackColor = UiTheme.PageBg };

        page.Controls.Add(fileCard);
        page.Controls.Add(spacer);
        page.Controls.Add(optCard);
        return page;
    }

    private TabPage BuildQuickChecklistTab()
    {
        var page = new TabPage("5. 빠른 체크리스트")
        {
            Padding = new Padding(10),
            AutoScroll = true,
            BackColor = UiTheme.PageBg
        };

        var topBar = new Panel { Dock = DockStyle.Top, Height = 34, Padding = new Padding(2, 0, 2, 4) };
        var lblGuide = new Label
        {
            Text = "PC 이동·장애 복구 시 항목을 클릭해 진행 상황을 체크할 수 있습니다. (체크 상태는 현재 세션에 유지)",
            AutoSize = true,
            ForeColor = UiTheme.TextMuted,
            Font = new Font("Malgun Gothic", 8.6f),
            Location = new Point(2, 7)
        };
        var btnReset = new Button { Text = "체크 초기화", Width = 96, Height = 26, Dock = DockStyle.Right };
        UiTheme.StyleSecondaryButton(btnReset);
        btnReset.Click += (_, _) =>
        {
            foreach (var cb in _checklistBoxes) cb.Checked = false;
        };
        topBar.Controls.Add(lblGuide);
        topBar.Controls.Add(btnReset);

        var container = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1,
            Padding = new Padding(0, 2, 10, 8)
        };
        container.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // 핵심 운영 규칙 카드 (안내 텍스트)
        var ruleCard = UiTheme.CreateSectionCard("핵심 운영 규칙 (PC A ↔ B ↔ C 이동 작업 공통)");
        ruleCard.ForeColor = UiTheme.Primary;
        ruleCard.Dock = DockStyle.Top;
        ruleCard.AutoSize = true;
        ruleCard.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        ruleCard.Margin = new Padding(0, 0, 0, 6);
        var ruleLbl = new Label
        {
            Text = "• 모든 PC에서 접속 주소 통일: svn://127.0.0.1:3690/<저장소명> (PC 이동 시 relocate 불필요)\n" +
                   "• 저장소(S:\\Repositories)는 외장 NVMe SSD에, 작업 사본(C:\\Work\\...)은 각 PC 내장 SSD에 보관\n" +
                   "• 매니저 EXE는 각 PC 내장 드라이브에서 실행 권장 / 외장 SSD 파일시스템은 반드시 NTFS 유지",
            ForeColor = UiTheme.TextPrimary,
            Font = new Font("Malgun Gothic", 8.8f, FontStyle.Regular),
            Dock = DockStyle.Top,
            AutoSize = true,
            UseMnemonic = false
        };
        _checklistWrapControls.Add(ruleLbl);
        ruleCard.Controls.Add(ruleLbl);
        container.Controls.Add(ruleCard);

        container.Controls.Add(CreateInteractiveChecklistCard(
            "1. PC 이동 전 (외장 SSD 분리 전 체크)",
            UiTheme.Danger,
            new[]
            {
                "작업 폴더에서 svn status 확인 후 수정·추가 파일 모두 커밋(svn commit) 완료",
                "(권장) [3. 백업 & 자동 스케줄러] 탭에서 '지금 즉시 백업 실행 (hotcopy)' 완료",
                "[2. SVN 서비스 & 저장소] 탭에서 '중지' 클릭 → 상단 상태바 '중지됨' 확인",
                "Windows 트레이의 '하드웨어 안전하게 제거' 실행 후 USB 케이블 분리"
            }));

        container.Controls.Add(CreateInteractiveChecklistCard(
            "2. 새 PC 연결 후 (외장 SSD 연결 후 체크)",
            UiTheme.Success,
            new[]
            {
                "[1. 드라이브 & USB 전원] 탭에서 드라이브 문자 S: 및 NTFS 확인 (최초 1회: 문자 고정 + 절전 해제)",
                "[2. SVN 서비스 & 저장소] 탭에서 '시작' 클릭 → '실행 중' 확인 (최초 1회: 서비스 등록/갱신)",
                "해당 PC 작업 폴더에서 'svn update' 실행 후 작업 재개 (신규 PC 최초 1회는 svn checkout)",
                "새 저장소를 생성한 경우 'passwd 편집'에서 [users] 계정 등록 확인 (익명 접근 기본 차단)"
            }));

        container.Controls.Add(CreateInteractiveChecklistCard(
            "3. 돌발 분리 · 장애 발생 시 체크",
            UiTheme.Warning,
            new[]
            {
                "USB 케이블 재연결 후 [4. 로그 & 안전 옵션] 자동 복구 로그('서비스 시작 완료') 확인",
                "필요 시 [3. 백업 & 자동 스케줄러]에서 '무결성 검증(verify)' 체크 후 백업으로 저장소 검증",
                "백업 저장 경로는 원본 외장 SSD(S:)와 다른 물리 드라이브(예: D:\\SVN_Backups) 유지"
            }));

        page.SizeChanged += (_, _) =>
        {
            int maxWidth = Math.Max(420, page.ClientSize.Width - 82);
            foreach (var ctrl in _checklistWrapControls)
                ctrl.MaximumSize = new Size(maxWidth, 0);
        };

        page.Controls.Add(container);
        page.Controls.Add(topBar);
        return page;
    }

    private GroupBox CreateInteractiveChecklistCard(string title, Color titleColor, string[] items)
    {
        var group = UiTheme.CreateSectionCard(title);
        group.ForeColor = titleColor;
        group.Dock = DockStyle.Top;
        group.AutoSize = true;
        group.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        group.Margin = new Padding(0, 0, 0, 6);

        var flow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            FlowDirection = FlowDirection.TopDown,
            AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink,
            WrapContents = false,
            Font = new Font("Malgun Gothic", 8.8f, FontStyle.Regular)
        };

        foreach (var text in items)
        {
            var cb = new CheckBox
            {
                Text = text,
                AutoSize = true,
                ForeColor = UiTheme.TextPrimary,
                UseMnemonic = false,
                Margin = new Padding(0, 2, 0, 4),
                MaximumSize = new Size(760, 0)
            };
            _checklistBoxes.Add(cb);
            _checklistWrapControls.Add(cb);
            flow.Controls.Add(cb);
        }

        group.Controls.Add(flow);
        return group;
    }

    private void InitTrayIcon()
    {
        _trayMenu.Items.Add("매니저 열기", null, (_, _) => RestoreFromTray());
        _trayMenu.Items.Add("지금 즉시 백업", null, async (_, _) => await RunManualBackupAsync(null));
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("프로그램 종료", null, (_, _) => { _forceExit = true; Close(); });

        _trayIcon.Icon = _appIcon;
        _trayIcon.Text = "NVMe 외장 SVN 서버 매니저";
        _trayIcon.ContextMenuStrip = _trayMenu;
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

        CleanupResources();
    }

    private void CleanupResources()
    {
        if (_disposedResources) return;
        _disposedResources = true;

        _logger.OnLogWritten -= AppendLogThreadSafe;
        _monitorTimer.Stop();
        _monitorTimer.Dispose();
        _deviceDebounceTimer.Stop();
        _deviceDebounceTimer.Dispose();
        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _trayMenu.Dispose();
        _appIcon.Dispose();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            CleanupResources();
        base.Dispose(disposing);
    }

    private async Task RunBusyAsync(string busyMessage, Func<Task> action, Control? triggerControl = null)
    {
        if (_isBusy)
        {
            _logger.Warn("다른 작업이 진행 중입니다. 잠시 후 다시 시도하세요.");
            return;
        }

        _isBusy = true;
        if (triggerControl != null) triggerControl.Enabled = false;
        _btnHeaderRefresh.Enabled = false;
        _btnModeEasy.Enabled = false;
        _btnModeAdvanced.Enabled = false;
        SetEasyModeButtonsEnabled(false);
        _lblBusyState.Text = $"● {busyMessage}";
        Cursor = Cursors.WaitCursor;

        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger.Error($"작업 처리 중 예외 발생: {ex.Message}");
        }
        finally
        {
            Cursor = Cursors.Default;
            _lblBusyState.Text = "";
            _btnHeaderRefresh.Enabled = true;
            _btnModeEasy.Enabled = true;
            _btnModeAdvanced.Enabled = true;
            if (triggerControl != null && !triggerControl.IsDisposed)
                triggerControl.Enabled = true;
            _isBusy = false;
            SetEasyModeButtonsEnabled(true);
            UpdateSvnActionButtons();
            UpdateSelectedDriveWarning();
            RefreshEasyModeSummary();
        }
    }

    private async Task ChangeSelectedDriveLetterAsync()
    {
        if (_lvDrives.SelectedItems.Count == 0 || _lvDrives.SelectedItems[0].Tag is not DriveItem d)
        {
            _logger.Warn("문자를 변경할 드라이브를 목록에서 먼저 선택하세요.");
            return;
        }

        var target = _cmbTargetLetter.SelectedItem?.ToString() ?? "";
        var curRoot = _txtRepoRoot.Text.Trim();
        bool affectsRepoDrive = !string.IsNullOrEmpty(curRoot) && curRoot.StartsWith(d.Letter, StringComparison.OrdinalIgnoreCase);
        bool svnRunning = _svnService.GetStatus(_txtServiceName.Text.Trim()) == "실행 중";

        string warnMsg = $"드라이브 '{d.Letter}' ({d.Model})의 문자를 '{target}'(으)로 변경하시겠습니까?";
        if (affectsRepoDrive && svnRunning)
            warnMsg += "\n\n⚠ 현재 SVN 서비스가 이 드라이브를 사용하며 실행 중입니다. 먼저 서비스를 중지한 뒤 변경하는 것을 강력히 권장합니다.";

        if (MessageBox.Show(this, warnMsg, "드라이브 문자 변경 확인", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;

        await RunBusyAsync($"드라이브 문자 변경 중 ({d.Letter} → {target})...", async () =>
        {
            var (ok, log) = await _driveService.ChangeDriveLetterAsync(d.Letter, target);
            if (ok)
            {
                _logger.Info(log);
                if (affectsRepoDrive)
                {
                    _txtRepoRoot.Text = target + curRoot[d.Letter.Length..];
                    SaveUiToConfig();
                    _logger.Info($"저장소 루트 경로를 '{_txtRepoRoot.Text}'로 자동 업데이트했습니다. 등록된 SVN 서비스가 있다면 '서비스 등록/갱신'을 실행하세요.");
                }
            }
            else _logger.Error(log);

            await RefreshAllAsync();
        }, _btnAssignLetter);
    }

    private void UseSelectedDriveAsRepoRoot()
    {
        if (_lvDrives.SelectedItems.Count == 0 || _lvDrives.SelectedItems[0].Tag is not DriveItem d)
        {
            _logger.Warn("저장소 루트로 지정할 드라이브를 먼저 선택하세요.");
            return;
        }

        _txtRepoRoot.Text = Path.Combine(d.Letter + "\\", "Repositories");
        SaveUiToConfig();
        RefreshRepositoryDropdown();
        UpdateSvnUrlPreview();
        _logger.Info($"저장소 루트 경로가 '{_txtRepoRoot.Text}'로 지정되었습니다.");
        HighlightConfiguredRepoDrive();
    }

    private async Task CheckDriveHealthTickAsync()
    {
        if (!_chkMonitorDisconnect.Checked || _isCheckingDriveHealth) return;

        _isCheckingDriveHealth = true;
        try
        {
            bool nowAvailable = await Task.Run(() => DrivePowerService.IsPathOnAvailableDrive(_config.RepositoryRoot));
            bool stateChanged = _lastRepoDriveAvailable != nowAvailable;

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

                bool hasService = await Task.Run(() => _svnService.ServiceExists(_config.ServiceName));
                if (_chkAutoRecoverService.Checked && hasService)
                {
                    _logger.Info($"외장 드라이브 재연결 감지 → SVN 서비스 '{_config.ServiceName}' 자동 재시작 시도...");
                    var stopRes = await _svnService.StopAsync(_config.ServiceName);
                    if (!stopRes.Ok)
                        _logger.Warn($"자동 복구 전 중지 경고: {stopRes.Log}");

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
            if (stateChanged && !_isBusy)
                await RefreshDrivesAsync();

            // 백그라운드 예약 백업(--run-backup)이 갱신한 최근 백업 상태 반영
            if (_config.MergeExternalBackupStatus())
                RefreshBackupHeader();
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
        await RunBusyAsync("SVN hotcopy 백업 실행 중...", async () =>
        {
            SaveUiToConfig();
            var (ok, _) = await _backupService.RunBackupAsync(_config);
            _config.LastBackupTime = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
            _config.LastBackupStatus = ok ? "성공" : "실패";
            _config.Save();
            RefreshBackupHeader();
        }, triggerButton);
    }

    private string? GetSelectedRepositoryPath() =>
        (_cmbExistingRepos.SelectedItem as RepoComboItem)?.FullPath;

    private void OpenSelectedRepoFile(string fileName)
    {
        var selected = GetSelectedRepositoryPath();
        if (string.IsNullOrEmpty(selected))
        {
            _logger.Warn("저장소를 먼저 선택하세요.");
            return;
        }

        var (ok, log) = SvnServiceManager.OpenConfFile(selected, fileName);
        if (ok) _logger.Info(log); else _logger.Warn(log);
    }

    private void OpenLogDirectory()
    {
        try
        {
            Directory.CreateDirectory(_logger.LogDirectory);
            OpenPathInExplorer(_logger.LogDirectory);
        }
        catch (Exception ex)
        {
            _logger.Error($"로그 폴더 열기 실패: {ex.Message}");
        }
    }

    private void OpenPathInExplorer(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.Error($"탐색기 실행 실패 ({path}): {ex.Message}");
        }
    }

    private void OpenFileInNotepad(string filePath, string missingMessage)
    {
        if (!File.Exists(filePath))
        {
            _logger.Warn(missingMessage);
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{filePath}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _logger.Error($"편집기 실행 실패 ({filePath}): {ex.Message}");
        }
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

            int fwIdx = 0;
            for (int i = 0; i < _cmbFirewallProfile.Items.Count; i++)
            {
                if (_cmbFirewallProfile.Items[i] is FirewallProfileOption opt &&
                    opt.Value.Equals(_config.FirewallProfile, StringComparison.OrdinalIgnoreCase))
                {
                    fwIdx = i;
                    break;
                }
            }
            _cmbFirewallProfile.SelectedIndex = fwIdx;

            _txtBackupDest.Text = _config.BackupDestination;
            _numRetention.Value = Math.Clamp(_config.RetentionCount, 1, 365);
            _numBackupTimeout.Value = Math.Clamp(_config.BackupTimeoutMinutes, 5, 1440);
            _chkVerifyBackup.Checked = _config.VerifyBackupAfterHotcopy;

            _cmbFreq.SelectedItem = _config.ScheduleFrequency.Equals("WEEKLY", StringComparison.OrdinalIgnoreCase) ? "WEEKLY" : "DAILY";
            _cmbDayOfWeek.SelectedItem = _cmbDayOfWeek.Items.Contains(_config.ScheduleDayOfWeek) ? _config.ScheduleDayOfWeek : "MON";
            _cmbDayOfWeek.Enabled = _cmbFreq.SelectedItem?.ToString() == "WEEKLY";
            if (TimeSpan.TryParse(_config.ScheduleTime, out var ts))
                _dtpScheduleTime.Value = DateTime.Today.Add(ts);
            else
                _dtpScheduleTime.Value = DateTime.Today.AddHours(3);
            _chkRunAsSystem.Checked = _config.RunScheduleAsSystem;

            _chkMinimizeToTray.Checked = _config.MinimizeToTray;
            _chkMonitorDisconnect.Checked = _config.MonitorDriveDisconnect;
            _chkAutoRecoverService.Checked = _config.AutoRecoverServiceOnReconnect;
            _chkAutoRecoverService.Enabled = _config.MonitorDriveDisconnect;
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

        // 예약 백업(--run-backup)이 디스크에 기록한 최신 백업 결과 보존
        _config.MergeExternalBackupStatus();

        _config.ServiceName = _txtServiceName.Text.Trim();
        _config.SvnServePath = _txtSvnServePath.Text.Trim();
        _config.SvnAdminPath = _txtSvnAdminPath.Text.Trim();
        _config.RepositoryRoot = _txtRepoRoot.Text.Trim();
        _config.Port = (int)_numPort.Value;
        _config.AutoFirewall = _chkAutoFirewall.Checked;
        if (_cmbFirewallProfile.SelectedItem is FirewallProfileOption fwOpt)
            _config.FirewallProfile = fwOpt.Value;
        _config.SecureNewRepoDefaults = _chkSecureNewRepo.Checked;

        _config.BackupDestination = _txtBackupDest.Text.Trim();
        _config.RetentionCount = (int)_numRetention.Value;
        _config.BackupTimeoutMinutes = (int)_numBackupTimeout.Value;
        _config.VerifyBackupAfterHotcopy = _chkVerifyBackup.Checked;

        _config.ScheduleFrequency = _cmbFreq.SelectedItem?.ToString() ?? "DAILY";
        _config.ScheduleDayOfWeek = _cmbDayOfWeek.SelectedItem?.ToString() ?? "MON";
        _config.ScheduleTime = _dtpScheduleTime.Value.ToString("HH:mm");
        _config.RunScheduleAsSystem = _chkRunAsSystem.Checked;

        _config.MinimizeToTray = _chkMinimizeToTray.Checked;
        _config.MonitorDriveDisconnect = _chkMonitorDisconnect.Checked;
        _config.AutoRecoverServiceOnReconnect = _chkAutoRecoverService.Checked;
        _config.StartWithWindows = _chkStartWithWindows.Checked;
        _config.Save();
    }

    private async Task RefreshAllAsync()
    {
        _config.MergeExternalBackupStatus();
        await RefreshDrivesAsync();
        await RefreshPowerStatusAsync();
        RefreshSvnStatus();
        RefreshRepositoryDropdown();
        UpdateSvnUrlPreview();
        RefreshBackupHeader();
        await RefreshScheduleStatusAsync();
        await RefreshAutoStartStatusAsync();
        RefreshEasyModeSummary();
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

    private async Task RefreshDrivesAsync()
    {
        bool includeAll = _chkShowAllDrives.Checked;
        var prevSelectedLetter = (_lvDrives.SelectedItems.Count > 0 && _lvDrives.SelectedItems[0].Tag is DriveItem prev)
            ? prev.Letter
            : null;

        var drives = await Task.Run(() => _driveService.GetDrives(includeAll));
        if (IsDisposed) return;

        _lvDrives.BeginUpdate();
        try
        {
            _lvDrives.Items.Clear();
            foreach (var d in drives)
            {
                var item = new ListViewItem(d.Letter) { Tag = d };
                item.SubItems.Add(d.Label);
                item.SubItems.Add(d.FileSystem);
                item.SubItems.Add($"{d.FreeGb:F1} / {d.TotalGb:F1}");
                item.SubItems.Add(d.Model);
                item.SubItems.Add(d.IsUsb ? "USB" : "로컬");
                item.SubItems.Add(d.VolumeGuid);

                _lvDrives.Items.Add(item);
                if (prevSelectedLetter != null && d.Letter.Equals(prevSelectedLetter, StringComparison.OrdinalIgnoreCase))
                    item.Selected = true;
            }
            HighlightConfiguredRepoDrive();
        }
        finally
        {
            _lvDrives.EndUpdate();
        }

        int usbCount = drives.Count(d => d.IsUsb);
        _lastUsbCount = usbCount;
        _lblDriveStatus.Text = usbCount > 0 ? $"외장 USB {usbCount}대 연결" : "외장 USB 미감지";
        var color = usbCount > 0 ? UiTheme.Success : UiTheme.Warning;
        _lblDriveStatus.ForeColor = color;
        _cardDriveAccent.BackColor = color;
        UpdateSelectedDriveWarning();
    }

    private void HighlightConfiguredRepoDrive()
    {
        var repoRoot = _txtRepoRoot.Text.Trim();
        var repoLetter = DrivePowerService.NormalizeDriveLetter(Path.GetPathRoot(repoRoot));

        foreach (ListViewItem item in _lvDrives.Items)
        {
            if (item.Tag is not DriveItem d) continue;

            if (!d.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
                item.BackColor = UiTheme.SoftRedBg;
            else if (repoLetter != null && d.Letter.Equals(repoLetter, StringComparison.OrdinalIgnoreCase))
                item.BackColor = UiTheme.SoftBlueBg;
            else
                item.BackColor = Color.White;
        }
    }

    private void UpdateSelectedDriveWarning()
    {
        if (_lvDrives.SelectedItems.Count == 0 || _lvDrives.SelectedItems[0].Tag is not DriveItem d)
        {
            _btnAssignLetter.Enabled = false;
            _btnUseAsRepoRoot.Enabled = false;
            _pnlFsBanner.BackColor = UiTheme.PageBg;
            _lblFsWarning.Text = "드라이브를 목록에서 선택하면 파일시스템 호환성을 확인하고 문자 고정 또는 저장소 지정을 할 수 있습니다.";
            _lblFsWarning.ForeColor = UiTheme.TextMuted;
            return;
        }

        _btnAssignLetter.Enabled = !_isBusy && !d.Letter.Equals("C:", StringComparison.OrdinalIgnoreCase);
        _btnUseAsRepoRoot.Enabled = !_isBusy;

        if (!d.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
        {
            _pnlFsBanner.BackColor = UiTheme.SoftRedBg;
            _lblFsWarning.Text = $"⚠ 경고: {d.Letter} 드라이브가 {d.FileSystem}입니다. SVN 저장소 손상 방지를 위해 NTFS 포맷을 권장합니다.";
            _lblFsWarning.ForeColor = UiTheme.Danger;
        }
        else
        {
            _pnlFsBanner.BackColor = UiTheme.SoftGreenBg;
            _lblFsWarning.Text = $"✓ {d.Letter} ({d.Model}) - NTFS 확인됨. SVN 저장소 사용에 적합합니다.";
            _lblFsWarning.ForeColor = UiTheme.Success;
        }
    }

    private async Task RefreshPowerStatusAsync()
    {
        var status = await _driveService.GetPowerPolicyStatusAsync();
        if (IsDisposed) return;

        _lblUsbSuspendDetail.Text = status.UsbSuspendDisabled
            ? "● USB 선택적 절전: 해제됨 (안정)"
            : "● USB 선택적 절전: 활성 (해제 권장)";
        _lblUsbSuspendDetail.ForeColor = status.UsbSuspendDisabled ? UiTheme.Success : UiTheme.Danger;

        _lblDiskIdleDetail.Text = status.DiskIdleDisabled
            ? "● 디스크 유휴 끄기: 해제됨 (안정)"
            : "● 디스크 유휴 끄기: 활성 (해제 권장)";
        _lblDiskIdleDetail.ForeColor = status.DiskIdleDisabled ? UiTheme.Success : UiTheme.Danger;

        _lblPowerStatus.Text = status.IsFullyOptimized ? "절전 해제 완료" : "절전 설정 필요";
        var color = status.IsFullyOptimized ? UiTheme.Success : UiTheme.Danger;
        _lblPowerStatus.ForeColor = color;
        _cardPowerAccent.BackColor = color;
    }

    private void RefreshSvnStatus()
    {
        var status = _svnService.GetStatus(_txtServiceName.Text.Trim());
        _lblSvnStatus.Text = status;

        var color = status switch
        {
            "실행 중" => UiTheme.Success,
            "중지됨" => UiTheme.Warning,
            "미등록" => UiTheme.TextMuted,
            _ => UiTheme.TextPrimary
        };
        _lblSvnStatus.ForeColor = color;
        _cardSvnAccent.BackColor = color;
        UpdateSvnActionButtons(status);
    }

    private void UpdateSvnActionButtons(string? status = null)
    {
        status ??= _svnService.GetStatus(_txtServiceName.Text.Trim());
        bool registered = status is not ("미등록" or "미지정" or "확인 불가");

        _btnSvcDelete.Enabled = !_isBusy && registered;
        _btnSvcStart.Enabled = !_isBusy && registered && status != "실행 중";
        _btnSvcStop.Enabled = !_isBusy && registered && status != "중지됨";
        _btnSvcRestart.Enabled = !_isBusy && registered;
    }

    private void RefreshBackupHeader()
    {
        if (string.IsNullOrEmpty(_config.LastBackupTime))
        {
            _lblBackupStatus.Text = "기록 없음";
            _lblBackupStatus.ForeColor = UiTheme.TextMuted;
            _cardBackupAccent.BackColor = UiTheme.TextMuted;
            return;
        }

        string shortTime = _config.LastBackupTime.Length >= 16
            ? _config.LastBackupTime.Substring(5, 11) // MM-dd HH:mm
            : _config.LastBackupTime;

        _lblBackupStatus.Text = $"{_config.LastBackupStatus} ({shortTime})";
        var color = _config.LastBackupStatus == "성공" ? UiTheme.Success : UiTheme.Danger;
        _lblBackupStatus.ForeColor = color;
        _cardBackupAccent.BackColor = color;
    }

    private void RefreshRepositoryDropdown()
    {
        var prevPath = GetSelectedRepositoryPath();
        _cmbExistingRepos.Items.Clear();

        foreach (var repoPath in BackupSchedulerService.DiscoverRepositories(_txtRepoRoot.Text.Trim()))
        {
            var name = Path.GetFileName(repoPath.TrimEnd('\\'));
            var item = new RepoComboItem(string.IsNullOrEmpty(name) ? repoPath : name, repoPath);
            _cmbExistingRepos.Items.Add(item);
            if (prevPath != null && repoPath.Equals(prevPath, StringComparison.OrdinalIgnoreCase))
                _cmbExistingRepos.SelectedItem = item;
        }

        if (_cmbExistingRepos.SelectedIndex < 0 && _cmbExistingRepos.Items.Count > 0)
            _cmbExistingRepos.SelectedIndex = 0;

        SyncEasyReposDropdown();
    }

    private void UpdateSvnUrlPreview()
    {
        int port = (int)_numPort.Value;
        var selectedPath = GetSelectedRepositoryPath();
        var repoName = !string.IsNullOrEmpty(selectedPath)
            ? Path.GetFileName(selectedPath.TrimEnd('\\'))
            : "<저장소명>";

        _txtSvnUrlPreview.Text = string.IsNullOrEmpty(selectedPath)
            ? $"svn://127.0.0.1:{port}/{repoName}"
            : SvnServiceManager.BuildSvnUrl(port, repoName);
    }

    private async Task RefreshScheduleStatusAsync()
    {
        var raw = await _backupService.QueryScheduleStatusAsync(_config.TaskName);
        if (IsDisposed) return;

        var (summary, registered) = BackupSchedulerService.ParseScheduleSummary(raw, _config.TaskName);
        _lblScheduleState.Text = summary;
        _lblScheduleState.ForeColor = registered ? UiTheme.Success : UiTheme.TextMuted;
    }

    private void AppendLogThreadSafe(string line)
    {
        if (IsDisposed || _rtbLog.IsDisposed) return;
        if (InvokeRequired)
        {
            try { BeginInvoke(() => AppendLogThreadSafe(line)); }
            catch { }
            return;
        }

        Color lineColor = line.Contains("[ERROR]", StringComparison.Ordinal)
            ? UiTheme.ConsoleError
            : line.Contains("[WARN]", StringComparison.Ordinal)
                ? UiTheme.ConsoleWarn
                : UiTheme.ConsoleInfo;

        if (_logLineCount >= MaxLogLines)
        {
            int cutIndex = _rtbLog.GetFirstCharIndexFromLine(PruneLogLines);
            if (cutIndex > 0)
            {
                _rtbLog.Select(0, cutIndex);
                _rtbLog.SelectedText = "";
                _logLineCount = Math.Max(0, _logLineCount - PruneLogLines);
            }
        }

        _rtbLog.SelectionStart = _rtbLog.TextLength;
        _rtbLog.SelectionLength = 0;
        _rtbLog.SelectionColor = lineColor;
        _rtbLog.AppendText(line + Environment.NewLine);
        _rtbLog.SelectionColor = UiTheme.ConsoleInfo;
        _rtbLog.ScrollToCaret();
        _logLineCount++;
    }
}
