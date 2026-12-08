using System.Linq;
using app.Models;
using Avalonia.Controls;
using Avalonia.Data.Converters;

namespace app.Views;

public partial class ProjectPageView : UserControl
{
    public static readonly IMultiValueConverter IsSelectedFile =
        new FuncMultiValueConverter<object?, bool>(values =>
            values.FirstOrDefault() is Artifact file && ReferenceEquals(file, values.LastOrDefault()));

    public ProjectPageView() => InitializeComponent();
}
