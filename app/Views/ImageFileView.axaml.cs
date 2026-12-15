using System.IO;
using app.ViewModels;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace app.Views;

public partial class ImageFileView : UserControl
{
    public ImageFileView() => InitializeComponent();

    private async void SaveCopy(object? sender, RoutedEventArgs args)
    {
        if (DataContext is not ImageFileViewModel image || TopLevel.GetTopLevel(this) is not { } owner) return;
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Сохранить копию PNG", DefaultExtension = "png",
            SuggestedFileName = Path.GetFileNameWithoutExtension(image.FileName) + "-copy.png",
            FileTypeChoices = [new FilePickerFileType("PNG") { Patterns = ["*.png"] }]
        });
        if (file?.TryGetLocalPath() is { } path)
            image.SaveCopy(Path.ChangeExtension(path, ".png"));
    }
}
