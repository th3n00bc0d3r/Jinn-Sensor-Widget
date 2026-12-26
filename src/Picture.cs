using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SensorWidget;

public static class Picture
{
    /// <summary>Saves what is shown at twice its size.</summary>
    public static void Save(FrameworkElement view, string file)
    {
        var picture = new RenderTargetBitmap((int)(view.ActualWidth * 2), (int)(view.ActualHeight * 2), 192, 192, PixelFormats.Pbgra32);
        picture.Render(view);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        using FileStream stream = File.Create(file);
        png.Save(stream);
    }
}
