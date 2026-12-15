using System;
using System.IO;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using SkiaSharp;

namespace app.ViewModels;

public partial class ImageFileViewModel : ViewModelBase
{
    private readonly Action _close;
    public string FileName { get; }
    [ObservableProperty, NotifyPropertyChangedFor(nameof(Dimensions))]
    private WriteableBitmap _picture;
    public string Dimensions => $"{Picture.PixelSize.Width} × {Picture.PixelSize.Height} px";
    [ObservableProperty] private string _status = "Изменения можно сохранить в отдельный PNG. Оригинал останется без изменений.";

    public ImageFileViewModel(string path, Action close)
    {
        _close = close;
        FileName = Path.GetFileName(path);
        using var stream = File.OpenRead(path);
        using var codec = SKCodec.Create(stream) ?? throw new InvalidDataException("Не удалось распознать изображение.");
        var info = codec.Info;
        if ((long)info.Width * info.Height > 40_000_000)
            throw new InvalidDataException("Изображение слишком велико для просмотра (более 40 Мп).");
        using var pixels = SKBitmap.Decode(codec) ?? throw new InvalidDataException("Не удалось прочитать изображение.");
        _picture = Transform(pixels, codec.EncodedOrigin);
        if (codec.FrameCount > 1) Status = "Просмотр и экспорт первого кадра. Оригинал останется без изменений.";
    }

    private static WriteableBitmap Transform(SKBitmap source, SKEncodedOrigin origin)
    {
        var swap = origin >= SKEncodedOrigin.LeftTop;
        var size = swap ? new PixelSize(source.Height, source.Width) : new PixelSize(source.Width, source.Height);
        var result = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using var buffer = result.Lock();
        using var surface = SKSurface.Create(new SKImageInfo(size.Width, size.Height, SKColorType.Bgra8888,
            SKAlphaType.Premul), buffer.Address, buffer.RowBytes);
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Translate(size.Width / 2f, size.Height / 2f);
        canvas.RotateDegrees(origin switch
        {
            SKEncodedOrigin.BottomRight or SKEncodedOrigin.BottomLeft => 180,
            SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom => 90,
            SKEncodedOrigin.LeftBottom or SKEncodedOrigin.LeftTop => -90,
            _ => 0
        });
        if (origin is SKEncodedOrigin.TopRight or SKEncodedOrigin.BottomLeft or SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightBottom)
            canvas.Scale(-1, 1);
        canvas.DrawBitmap(source, -source.Width / 2f, -source.Height / 2f);
        return result;
    }

    private void Apply(SKEncodedOrigin origin)
    {
        using var previous = Picture;
        using var buffer = previous.Lock();
        using var pixels = new SKBitmap();
        pixels.InstallPixels(new SKImageInfo(buffer.Size.Width, buffer.Size.Height, SKColorType.Bgra8888,
            SKAlphaType.Premul), buffer.Address, buffer.RowBytes);
        Picture = Transform(pixels, origin);
        Status = "Изменения применены к предпросмотру. Сохраните копию, чтобы их оставить.";
    }

    [RelayCommand] private void Rotate() => Apply(SKEncodedOrigin.RightTop);
    [RelayCommand] private void Flip() => Apply(SKEncodedOrigin.TopRight);
    [RelayCommand] private void Close() => _close();

    public void SaveCopy(string destination)
    {
        try
        {
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write);
            Picture.Save(output);
            Status = $"Копия сохранена. {destination}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = File.Exists(destination) ? "Выберите новое имя для копии." : $"Не удалось сохранить копию. {ex.Message}";
        }
    }
}
