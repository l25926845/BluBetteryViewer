using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace BluetoothMonitor.Services;

/// <summary>
/// 动态生成托盘图标。
/// 有电量数据时图标直接显示最低电量百分比（按电量分级配色），
/// 无电量数据时退回显示已连接设备数，蓝牙异常时统一橙色。
/// </summary>
internal static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    private static readonly Color ColorNormal = Color.FromArgb(12, 110, 214);
    private static readonly Color ColorWarn = Color.FromArgb(234, 138, 32);
    private static readonly Color ColorLow = Color.FromArgb(220, 53, 69);
    private static readonly Color ColorIdle = Color.FromArgb(122, 132, 146);

    public static Icon Create(int deviceCount, int? batteryPercent, bool warning)
    {
        const int size = 32;

        var fill = ColorIdle;
        string text;

        if (warning)
        {
            fill = ColorWarn;
            text = deviceCount > 9 ? "9+" : deviceCount.ToString();
        }
        else if (batteryPercent.HasValue)
        {
            var percent = Math.Clamp(batteryPercent.Value, 0, 100);
            fill = percent >= 50 ? ColorNormal : percent >= 20 ? ColorWarn : ColorLow;
            text = percent.ToString();
        }
        else
        {
            text = deviceCount > 9 ? "9+" : deviceCount.ToString();
        }

        var fontSize = text.Length switch
        {
            >= 3 => 10f,
            2 => 13f,
            _ => 16f
        };

        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.Transparent);

            using var background = new SolidBrush(fill);
            g.FillEllipse(background, 0, 0, size - 1, size - 1);

            using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
            using var textBrush = new SolidBrush(Color.White);
            using var format = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };

            g.DrawString(text, font, textBrush, new RectangleF(0f, 0.5f, size, size), format);
        }

        var handle = bitmap.GetHicon();
        try
        {
            // Clone 得到独立句柄，原句柄立即销毁，避免 GDI 句柄泄漏
            using var temporary = Icon.FromHandle(handle);
            return (Icon)temporary.Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }
}
