using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DiskScope.App.Helpers;

/// <summary>Pencerenin başlık çubuğunu koyu temaya uydurur (Windows 10/11). Desteklenmiyorsa sessizce geçer.</summary>
internal static class DarkTitleBar
{
    private const int UseImmersiveDarkMode = 20;
    private const int BorderColor = 34;
    private const int CaptionColor = 35;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <param name="dark">true: koyu başlık çubuğu, false: açık başlık çubuğu.</param>
    public static void Apply(Window window, bool dark = true)
    {
        try
        {
            var handle = new WindowInteropHelper(window).EnsureHandle();

            var immersiveDark = dark ? 1 : 0;
            DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref immersiveDark, sizeof(int));

            // Renkler 0x00BBGGRR biçimindedir. #0A0D17 ve #222A4A.
            // Açık mod: #F2F4FA ve #D3DAEA.
            var caption = dark ? 0x00170D0A : 0x00FAF4F2;
            DwmSetWindowAttribute(handle, CaptionColor, ref caption, sizeof(int));

            var border = dark ? 0x004A2A22 : 0x00EADAD3;
            DwmSetWindowAttribute(handle, BorderColor, ref border, sizeof(int));
        }
        catch (Exception)
        {
            // Görünüm iyileştirmesi; başarısız olursa uygulama çalışmaya devam eder.
        }
    }
}
