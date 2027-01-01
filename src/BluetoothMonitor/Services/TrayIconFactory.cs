using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace BluetoothMonitor.Services;

/// <summary>动态生成托盘图标：图标上用数字显示已连接设备数，异常状态换色。</summary>
internal static class TrayIconFactory
{
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    public static Icon Create(int connectedCount, bool warning)
    {
        const int size = 32;

        using var bitmap = new Bitmap(size, size);
        using (var g = Graphics.FromImage(bitmap))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.Transparent);

            var fill = warning
                ? Color.FromArgb(234, 138, 32)
                : connectedCount == 0
                    ? Color.FromArgb(122, 132, 146)
                    : Color.FromArgb(12, 110, 214);

            using var background = new SolidBrush(fill);
            g.FillEllipse(background, 0, 0, size - 1, size - 1);

            var text = connectedCount > 9 ? "9+" : connectedCount.ToString();
            var fontSize = connectedCount > 9 ? 12f : 17f;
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
