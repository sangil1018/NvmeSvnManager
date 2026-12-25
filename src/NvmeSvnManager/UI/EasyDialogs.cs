using NvmeSvnManager.Services;

namespace NvmeSvnManager.UI;

/// <summary>
/// 복수 외장 드라이브가 감지되었거나 사용자가 직접 대상 드라이브를 골라야 할 때 띄우는 선택 팝업
/// </summary>
public class EasyDrivePickerDialog : Form
{
    private readonly ListView _lv = new();
    private readonly Button _btnOk = new() { Text = "선택 및 진행", Width = 118, Height = 34 };
    private readonly Button _btnCancel = new() { Text = "취소", Width = 86, Height = 34, DialogResult = DialogResult.Cancel };

    public DriveItem? SelectedDrive { get; private set; }

    public EasyDrivePickerDialog(List<DriveItem> drives, string? preferredRepoRoot, string title, string description)
    {
        Text = title;
        Size = new Size(720, 360);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Malgun Gothic", 9f);
        BackColor = UiTheme.PageBg;

        var lblDesc = new Label
        {
            Dock = DockStyle.Top,
            Height = 46,
            Padding = new Padding(14, 12, 14, 6),
            ForeColor = UiTheme.TextPrimary,
            Text = description
        };

        _lv.Dock = DockStyle.Fill;
        _lv.View = View.Details;
        _lv.FullRowSelect = true;
        _lv.GridLines = true;
        _lv.MultiSelect = false;
        _lv.HideSelection = false;
        _lv.Columns.Add("드라이브", 70);
        _lv.Columns.Add("볼륨 라벨", 120);
        _lv.Columns.Add("파일시스템", 78);
        _lv.Columns.Add("여유 / 전체(GB)", 120);
        _lv.Columns.Add("장치 모델", 220);
        _lv.Columns.Add("구분", 60);

        var preferredLetter = DrivePowerService.NormalizeDriveLetter(
            string.IsNullOrWhiteSpace(preferredRepoRoot) ? null : Path.GetPathRoot(preferredRepoRoot));

        ListViewItem? defaultItem = null;
        foreach (var d in drives)
        {
            var item = new ListViewItem(d.Letter) { Tag = d };
            item.SubItems.Add(d.Label);
            item.SubItems.Add(d.FileSystem);
            item.SubItems.Add($"{d.FreeGb:F1} / {d.TotalGb:F1}");
            item.SubItems.Add(d.Model);
            item.SubItems.Add(d.IsUsb ? "USB" : "로컬");

            if (!d.FileSystem.Equals("NTFS", StringComparison.OrdinalIgnoreCase))
                item.BackColor = UiTheme.SoftRedBg;

            _lv.Items.Add(item);

            bool hasReposFolder = false;
            try { hasReposFolder = Directory.Exists(Path.Combine(d.Letter + "\\", "Repositories")); } catch { }

            if (defaultItem == null && (hasReposFolder || (preferredLetter != null && d.Letter.Equals(preferredLetter, StringComparison.OrdinalIgnoreCase))))
                defaultItem = item;
        }

        if (defaultItem != null) defaultItem.Selected = true;
        else if (_lv.Items.Count > 0) _lv.Items[0].Selected = true;

        _lv.DoubleClick += (_, _) => ConfirmSelection();
        _lv.SelectedIndexChanged += (_, _) => _btnOk.Enabled = _lv.SelectedItems.Count > 0;

        var listWrap = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 0, 14, 10) };
        listWrap.Controls.Add(_lv);

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(14, 8, 14, 8),
            BackColor = UiTheme.HeaderBg
        };
        UiTheme.StylePrimaryButton(_btnOk);
        _btnOk.Enabled = _lv.SelectedItems.Count > 0;
        _btnOk.Click += (_, _) => ConfirmSelection();
        UiTheme.StyleSecondaryButton(_btnCancel);

        footer.Controls.Add(_btnCancel);
        footer.Controls.Add(_btnOk);

        AcceptButton = _btnOk;
        CancelButton = _btnCancel;

        Controls.Add(listWrap);
        Controls.Add(lblDesc);
        Controls.Add(footer);
    }

    private void ConfirmSelection()
    {
        if (_lv.SelectedItems.Count == 0 || _lv.SelectedItems[0].Tag is not DriveItem d)
            return;

        SelectedDrive = d;
        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>
/// 이지 모드 '안전 해제' 클릭 시 백업/검증/서비스 중지/안전 제거 옵션을 한 번에 확인하는 팝업
/// </summary>
public class EasyDisconnectDialog : Form
{
    private readonly string _repoRoot;
    private readonly CheckBox _chkBackup = new() { Text = "분리 전 로컬 백업 실행 (svnadmin hotcopy)", AutoSize = true, Checked = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold) };
    private readonly TextBox _txtBackupDest = new();
    private readonly Button _btnBrowse = new() { Text = "폴더...", Width = 72, Height = 28 };
    private readonly Label _lblWarn = new() { AutoSize = true, ForeColor = UiTheme.Danger, Font = new Font("Malgun Gothic", 8.4f) };
    private readonly CheckBox _chkVerify = new() { Text = "백업 후 무결성 검증 (svnadmin verify, 대용량은 시간 소요)", AutoSize = true };
    private readonly CheckBox _chkStopService = new() { Text = "SVN 서비스 안전 중지 (열린 파일 핸들 해제)", AutoSize = true, Checked = true };
    private readonly CheckBox _chkEject = new() { Text = "완료 후 외장 SSD 안전 제거(Eject) 실행", AutoSize = true, Checked = true };
    private readonly Button _btnProceed = new() { Text = "안전 해제 진행", Width = 132, Height = 36 };
    private readonly Button _btnCancel = new() { Text = "취소", Width = 86, Height = 36, DialogResult = DialogResult.Cancel };

    public bool RunBackup => _chkBackup.Checked;
    public string BackupDestination => _txtBackupDest.Text.Trim();
    public bool VerifyBackup => _chkBackup.Checked && _chkVerify.Checked;
    public bool StopService => _chkStopService.Checked;
    public bool EjectDrive => _chkEject.Checked;

    public EasyDisconnectDialog(string repoRoot, string defaultBackupDest, bool defaultVerify, bool serviceRunning)
    {
        _repoRoot = repoRoot;

        Text = "외장 SSD 안전 해제";
        Size = new Size(560, 404);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Malgun Gothic", 9f);
        BackColor = UiTheme.PageBg;

        var banner = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = UiTheme.SoftAmberBg,
            Padding = new Padding(14, 12, 14, 8)
        };
        banner.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            ForeColor = UiTheme.Warning,
            Font = new Font("Malgun Gothic", 9f, FontStyle.Bold),
            Text = "⚠ 분리 전 작업 폴더에서 변경 사항(svn commit)을 모두 커밋했는지 확인하세요."
        });

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 8) };

        _chkBackup.Location = new Point(16, 12);
        _chkBackup.CheckedChanged += (_, _) => UpdateBackupControls();

        var pathPanel = new TableLayoutPanel
        {
            Location = new Point(34, 38),
            Size = new Size(492, 32),
            ColumnCount = 2
        };
        pathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        pathPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 80));

        _txtBackupDest.Dock = DockStyle.Fill;
        _txtBackupDest.Text = defaultBackupDest;
        _txtBackupDest.TextChanged += (_, _) => ValidateInline();

        UiTheme.StyleSecondaryButton(_btnBrowse);
        _btnBrowse.Dock = DockStyle.Fill;
        _btnBrowse.Margin = new Padding(6, 0, 0, 0);
        _btnBrowse.Click += (_, _) =>
        {
            using var dlg = new FolderBrowserDialog();
            if (Directory.Exists(_txtBackupDest.Text)) dlg.SelectedPath = _txtBackupDest.Text;
            if (dlg.ShowDialog(this) == DialogResult.OK)
                _txtBackupDest.Text = dlg.SelectedPath;
        };

        pathPanel.Controls.Add(_txtBackupDest, 0, 0);
        pathPanel.Controls.Add(_btnBrowse, 1, 0);

        _lblWarn.Location = new Point(36, 72);
        _lblWarn.MaximumSize = new Size(488, 30);

        _chkVerify.Location = new Point(34, 104);
        _chkVerify.Checked = defaultVerify;

        _chkStopService.Location = new Point(16, 134);
        _chkStopService.Checked = true;
        _chkStopService.Text = serviceRunning
            ? "SVN 서비스 안전 중지 (현재 실행 중 — 열린 파일 핸들 해제)"
            : "SVN 서비스 안전 중지 (중지 상태 확인)";

        _chkEject.Location = new Point(16, 164);

        var hint = new Label
        {
            Location = new Point(16, 198),
            Size = new Size(510, 42),
            ForeColor = UiTheme.TextMuted,
            Font = new Font("Malgun Gothic", 8.2f),
            Text = "• 백업 실패 시 진행 여부를 다시 확인하며, 기존 정상 백업은 삭제되지 않습니다.\n" +
                   "• 서비스 중지에 실패하면 데이터 보호를 위해 안전 제거 단계를 자동으로 중단합니다."
        };

        body.Controls.AddRange(new Control[]
        {
            _chkBackup, pathPanel, _lblWarn, _chkVerify, _chkStopService, _chkEject, hint
        });

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 56,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(14, 9, 14, 9),
            BackColor = UiTheme.HeaderBg
        };
        UiTheme.StyleSuccessButton(_btnProceed);
        _btnProceed.Click += (_, _) => OnProceedClicked();
        UiTheme.StyleSecondaryButton(_btnCancel);

        footer.Controls.Add(_btnCancel);
        footer.Controls.Add(_btnProceed);

        AcceptButton = _btnProceed;
        CancelButton = _btnCancel;

        Controls.Add(body);
        Controls.Add(banner);
        Controls.Add(footer);

        UpdateBackupControls();
    }

    private void UpdateBackupControls()
    {
        bool enabled = _chkBackup.Checked;
        _txtBackupDest.Enabled = enabled;
        _btnBrowse.Enabled = enabled;
        _chkVerify.Enabled = enabled;
        ValidateInline();
    }

    private bool ValidateInline()
    {
        if (!_chkBackup.Checked)
        {
            _lblWarn.Text = "";
            return true;
        }

        var dest = _txtBackupDest.Text.Trim();
        if (string.IsNullOrWhiteSpace(dest))
        {
            _lblWarn.Text = "백업 저장 경로를 지정하거나 백업 체크를 해제하세요.";
            return false;
        }

        if (BackupSchedulerService.AreOnSameDrive(_repoRoot, dest))
        {
            _lblWarn.Text = $"원본 외장 드라이브({_repoRoot})와 다른 물리 드라이브를 지정해야 합니다.";
            return false;
        }

        if (!BackupSchedulerService.IsBackupDestinationAccessible(dest))
        {
            _lblWarn.Text = $"백업 대상 드라이브에 접근할 수 없습니다: {dest}";
            return false;
        }

        _lblWarn.Text = "";
        return true;
    }

    private void OnProceedClicked()
    {
        if (!ValidateInline())
        {
            _txtBackupDest.Focus();
            return;
        }

        DialogResult = DialogResult.OK;
        Close();
    }
}

/// <summary>
/// 이지 모드용 간편 새 저장소 생성 팝업
/// </summary>
public class EasyCreateRepoDialog : Form
{
    private readonly TextBox _txtName = new() { PlaceholderText = "예: ProjectA" };
    private readonly CheckBox _chkSecure = new() { Text = "익명 접근 차단 + 계정 인증 강제 (권장)", Checked = true, AutoSize = true };
    private readonly CheckBox _chkOpenPasswd = new() { Text = "생성 직후 passwd 계정 파일 바로 열기", Checked = true, AutoSize = true };
    private readonly Label _lblError = new() { AutoSize = true, ForeColor = UiTheme.Danger, Font = new Font("Malgun Gothic", 8.4f) };
    private readonly Button _btnCreate = new() { Text = "저장소 생성", Width = 112, Height = 34 };
    private readonly Button _btnCancel = new() { Text = "취소", Width = 84, Height = 34, DialogResult = DialogResult.Cancel };

    public string RepoName => _txtName.Text.Trim();
    public bool SecureDefaults => _chkSecure.Checked;
    public bool OpenPasswdAfterCreate => _chkOpenPasswd.Checked;

    public EasyCreateRepoDialog(string repoRoot)
    {
        Text = "새 SVN 저장소 만들기";
        Size = new Size(460, 274);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        Font = new Font("Malgun Gothic", 9f);
        BackColor = UiTheme.PageBg;

        var body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 8) };

        var lblPath = new Label
        {
            Location = new Point(16, 12),
            Size = new Size(412, 20),
            ForeColor = UiTheme.TextMuted,
            Font = new Font("Malgun Gothic", 8.4f),
            AutoEllipsis = true,
            Text = $"생성 위치: {repoRoot}"
        };

        var lblName = new Label
        {
            Location = new Point(16, 40),
            AutoSize = true,
            Text = "저장소 이름"
        };

        _txtName.Location = new Point(16, 62);
        _txtName.Size = new Size(412, 26);

        _lblError.Location = new Point(16, 90);
        _lblError.MaximumSize = new Size(412, 20);

        _chkSecure.Location = new Point(16, 114);
        _chkOpenPasswd.Location = new Point(16, 138);

        body.Controls.AddRange(new Control[] { lblPath, lblName, _txtName, _lblError, _chkSecure, _chkOpenPasswd });

        var footer = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 52,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(14, 8, 14, 8),
            BackColor = UiTheme.HeaderBg
        };
        UiTheme.StylePrimaryButton(_btnCreate);
        _btnCreate.Click += (_, _) =>
        {
            var (valid, _, err) = SvnServiceManager.ValidateRepositoryName(_txtName.Text);
            if (!valid)
            {
                _lblError.Text = err;
                _txtName.Focus();
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        UiTheme.StyleSecondaryButton(_btnCancel);

        footer.Controls.Add(_btnCancel);
        footer.Controls.Add(_btnCreate);

        AcceptButton = _btnCreate;
        CancelButton = _btnCancel;

        Controls.Add(body);
        Controls.Add(footer);
    }
}
