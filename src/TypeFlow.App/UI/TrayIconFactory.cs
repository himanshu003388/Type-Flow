using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace TypeFlow.App.UI;

internal static partial class TrayIconFactory
{
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);

    public enum TrayVisualState
    {
        Ready,
        Listening,
        Processing,
        Paused
    }

    public static Icon CreateIcon(TrayVisualState state)
    {
        using var bmp = new Bitmap(32, 32);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        Color tile = state switch
        {
            TrayVisualState.Listening => Color.FromArgb(32, 93, 232),
            TrayVisualState.Processing => Color.FromArgb(50, 76, 122),
            TrayVisualState.Paused => Color.FromArgb(79, 91, 111),
            _ => Color.FromArgb(16, 36, 73)
        };
        StudioTheme.DrawRoundedCard(g, new Rectangle(1, 1, 30, 30), 8, tile, Color.Transparent);
        Color ink = state == TrayVisualState.Paused ? Color.White : Color.FromArgb(153, 198, 255);
        float[] heights = [6, 13, 20, 11, 7];
        for (int i = 0; i < heights.Length; i++)
            DrawBar(g, 6 + i * 4.4f, (32 - heights[i]) / 2, 2.8f, heights[i], ink);

        nint hIcon = bmp.GetHicon();
        try
        {
            using var tempIcon = Icon.FromHandle(hIcon);
            return (Icon)tempIcon.Clone();
        }
        finally
        {
            DestroyIcon(hIcon);
        }
    }

    private static void DrawBar(Graphics g, float x, float y, float w, float h, Color color)
    {
        using var path = StudioTheme.CreateRoundedRect(new RectangleF(x, y, w, h), w / 2f);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }
}
