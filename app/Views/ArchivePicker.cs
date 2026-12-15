using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace app.Views;

internal static class ArchivePicker
{
    private static readonly FilePickerFileType Zip = new("Архив ОргСтатья") { Patterns = ["*.zip"] };

    public static async Task<string?> Save(Window owner, string name)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт данных", SuggestedFileName = name + ".zip",
            FileTypeChoices = [Zip], DefaultExtension = "zip", ShowOverwritePrompt = true
        });
        return file?.TryGetLocalPath();
    }

    public static async Task<string?> Open(Window owner)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Импортировать архив ОргСтатья", FileTypeFilter = [Zip], AllowMultiple = false
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }
}
