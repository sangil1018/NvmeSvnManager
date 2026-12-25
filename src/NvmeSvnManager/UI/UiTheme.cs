using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace NvmeSvnManager.UI;

public static class UiTheme
{
    public static readonly Color PageBg = Color.FromArgb(245, 247, 250);
    public static readonly Color CardBg = Color.White;
    public static readonly Color CardBorder = Color.FromArgb(218, 224, 232);
    public static readonly Color HeaderBg = Color.FromArgb(238, 242, 247);

    public static readonly Color Primary = Color.FromArgb(30, 102, 208);
    public static readonly Color PrimaryHover = Color.FromArgb(22, 84, 178);
    public static readonly Color Success = Color.FromArgb(24, 134, 84);
    public static readonly Color SuccessHover = Color.FromArgb(19, 110, 68);
    public static readonly Color Warning = Color.FromArgb(194, 112, 16);
    public static readonly Color Danger = Color.FromArgb(196, 48, 48);

    public static readonly Color TextPrimary = Color.FromArgb(28, 33, 40);
    public static readonly Color TextMuted = Color.FromArgb(95, 106, 120);

    public static readonly Color SoftBlueBg = Color.FromArgb(239, 246, 255);
    public static readonly Color SoftGreenBg = Color.FromArgb(236, 250, 242);
    public static readonly Color SoftRedBg = Color.FromArgb(254, 242, 242);
    public static readonly Color SoftAmberBg = Color.FromArgb(255, 248, 235);

    public static readonly Color ConsoleHeaderBg = Color.FromArgb(30, 35, 43);
    public static readonly Color ConsoleBg = Color.FromArgb(22, 27, 34);
    public static readonly Color ConsoleInfo = Color.FromArgb(218, 226, 236);
    public static readonly Color ConsoleWarn = Color.FromArgb(242, 194, 78);
    public static readonly Color ConsoleError = Color.FromArgb(255, 118, 118);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static void StylePrimaryButton(Button btn)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = PrimaryHover;
        btn.BackColor = Primary;
        btn.ForeColor = Color.White;
        btn.Font = new Font("Malgun Gothic", 9f, FontStyle.Bold);
        btn.Cursor = Cursors.Hand;
    }

    public static void StyleSuccessButton(Button btn)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderSize = 0;
        btn.FlatAppearance.MouseOverBackColor = SuccessHover;
        btn.BackColor = Success;
        btn.ForeColor = Color.White;
        btn.Font = new Font("Malgun Gothic", 9f, FontStyle.Bold);
        btn.Cursor = Cursors.Hand;
    }

    public static void StyleDangerOutlineButton(Button btn)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = Color.FromArgb(225, 150, 150);
        btn.FlatAppearance.MouseOverBackColor = SoftRedBg;
        btn.BackColor = Color.White;
        btn.ForeColor = Danger;
        btn.Cursor = Cursors.Hand;
    }

    public static void StyleSecondaryButton(Button btn)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = CardBorder;
        btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(236, 240, 245);
        btn.BackColor = Color.White;
        btn.ForeColor = TextPrimary;
        btn.Cursor = Cursors.Hand;
    }

    public static void StyleConsoleButton(Button btn)
    {
        btn.FlatStyle = FlatStyle.Flat;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.BorderColor = Color.FromArgb(72, 82, 96);
        btn.FlatAppearance.MouseOverBackColor = Color.FromArgb(52, 60, 72);
        btn.BackColor = Color.FromArgb(39, 46, 56);
        btn.ForeColor = Color.FromArgb(224, 230, 238);
        btn.Font = new Font("Malgun Gothic", 8.2f);
        btn.Cursor = Cursors.Hand;
    }

    public static GroupBox CreateSectionCard(string title)
    {
        return new GroupBox
        {
            Text = title,
            BackColor = CardBg,
            ForeColor = TextPrimary,
            Font = new Font("Malgun Gothic", 9f, FontStyle.Bold),
            Padding = new Padding(12, 8, 12, 10)
        };
    }

    /// <summary>
    /// 외부 .ico 파일 없이 단일 EXE 환경에서 사용할 수 있는 NVMe/SVN 배지 아이콘을 생성합니다.
    /// 반환된 Icon의 수명(Dispose)은 호출자가 관리합니다.
    /// </summary>
    public static Icon CreateAppIcon()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);

            using var bgPath = CreateRoundedRect(new Rectangle(1, 1, 30, 30), 7);
            using var bgBrush = new LinearGradientBrush(
                new Rectangle(0, 0, 32, 32),
                Color.FromArgb(37, 114, 224),
                Color.FromArgb(20, 74, 162),
                LinearGradientMode.ForwardDiagonal);
            g.FillPath(bgBrush, bgPath);

            // 상단 SSD/저장소 상태 표시줄
            using var barBrush = new SolidBrush(Color.FromArgb(74, 222, 128));
            g.FillEllipse(barBrush, 22, 5, 5, 5);

            // 드라이브 라인 심볼
            using var drivePen = new Pen(Color.FromArgb(190, 220, 255), 1.6f);
            g.DrawLine(drivePen, 6, 8, 19, 8);

            // SVN 텍스트 배지
            using var font = new Font("Segoe UI", 9.2f, FontStyle.Bold, GraphicsUnit.Point);
            using var textBrush = new SolidBrush(Color.White);
            var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };
            g.DrawString("SVN", font, textBrush, new RectangleF(1, 10, 30, 18), sf);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using var temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static GraphicsPath CreateRoundedRect(Rectangle bounds, int radius)
    {
        int diameter = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, diameter, diameter, 180, 90);
        path.AddArc(bounds.Right - diameter, bounds.Y, diameter, diameter, 270, 90);
        path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - diameter, diameter, diameter, 90, 90);
        path.CloseFigure();
        return path;
    }
}
