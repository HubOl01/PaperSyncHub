using System;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;
using app.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Svg;
using Avalonia.Threading;
using AvaloniaEdit;
using Microsoft.VisualBasic.FileIO;

namespace app.Views;

public sealed class DataPreview : ContentControl
{
    private readonly DispatcherTimer _delay = new() { Interval = TimeSpan.FromMilliseconds(220) };
    private TextEditorViewModel? _editor;
    private TextEditor? _source;
    private int _page;

    public DataPreview()
    {
        HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
        VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
        _delay.Tick += (_, _) => RenderPreview();
    }

    public void SetEditor(TextEditorViewModel? editor, TextEditor source)
    {
        if (_editor != null) _editor.TextDocument.TextChanged -= Schedule;
        _editor = editor is { HasPreview: true, IsMarkdown: false } ? editor : null;
        _source = source;
        _page = 0;
        if (_editor != null) _editor.TextDocument.TextChanged += Schedule;
        RenderPreview();
    }

    private void Schedule(object? sender, EventArgs args)
    {
        _delay.Stop();
        _delay.Start();
    }

    private void RenderPreview()
    {
        _delay.Stop();
        if (_editor == null) { Content = null; return; }
        try
        {
            var text = _editor.TextDocument.Text;
            Content = _editor.Extension switch
            {
                ".svg" => VectorImage(text),
                ".json" => JsonPreview(text),
                _ => Table(text, _editor.Extension == ".tsv")
            };
        }
        catch (Exception ex)
        {
            Content = new TextBlock { Text = $"Проверьте исходный текст. {ex.Message}", TextWrapping = TextWrapping.Wrap };
        }
    }

    private static Image VectorImage(string text)
    {
        using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Ignore, XmlResolver = null
        });
        var root = XElement.Load(reader, LoadOptions.PreserveWhitespace);
        if (root.Name.LocalName != "svg") throw new InvalidDataException("Ожидается элемент svg.");
        // Only allow references to elements inside this document.
        foreach (var element in root.DescendantsAndSelf())
        {
            if (element.Name.LocalName is "script" or "foreignObject")
                throw new InvalidDataException("Активное содержимое SVG отключено.");
            foreach (var attribute in element.Attributes())
                if (attribute.Name.LocalName is "href" or "src" or "base" && !attribute.Value.TrimStart().StartsWith('#'))
                    throw new InvalidDataException("Внешние ссылки SVG отключены.");
        }
        var svg = root.ToString(SaveOptions.DisableFormatting);
        if (svg.Contains("@import", StringComparison.OrdinalIgnoreCase) ||
            System.Text.RegularExpressions.Regex.IsMatch(svg, """(?i)url\s*\((?!\s*['"]?#)"""))
            throw new InvalidDataException("Внешние ресурсы SVG отключены.");
        var image = new SvgImage { Source = SvgSource.LoadFromSvg(svg) };
        return new Image { Source = image, Stretch = Stretch.Uniform };
    }

    private static ScrollViewer JsonPreview(string text)
    {
        using var document = JsonDocument.Parse(text);
        var formatted = JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions
        {
            WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        return new ScrollViewer
        {
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = new SelectableTextBlock { Text = formatted, FontFamily = new FontFamily("Menlo, Consolas, monospace") }
        };
    }

    private static char Separator(string text)
    {
        int commas = 0, semicolons = 0, tabs = 0;
        var quoted = false;
        foreach (var c in text)
        {
            if (c == '"') quoted = !quoted;
            if (quoted) continue;
            if (c is '\r' or '\n') break;
            if (c == ',') commas++;
            if (c == ';') semicolons++;
            if (c == '\t') tabs++;
        }
        return tabs > Math.Max(commas, semicolons) ? '\t' : semicolons > commas ? ';' : ',';
    }

    private Control Table(string text, bool tsv)
    {
        const int maxRows = 100, maxColumns = 24;
        using var parser = new TextFieldParser(new StringReader(text)) { TrimWhiteSpace = false };
        parser.SetDelimiters(tsv ? "\t" : Separator(text).ToString());
        for (var i = 0; i < _page * maxRows; i++)
        {
            if (parser.EndOfData)
            {
                _page = 0;
                return Table(text, tsv);
            }
            parser.ReadFields();
        }
        if (_page > 0 && parser.EndOfData)
        {
            _page = 0;
            return Table(text, tsv);
        }
        var grid = new Grid { RowSpacing = 1, ColumnSpacing = 1 };
        var tint = new SolidColorBrush(Color.Parse("#EEF1FA"));
        var stripe = new SolidColorBrush(Color.Parse("#F7F8FC"));
        var limited = false;
        while (!parser.EndOfData && grid.RowDefinitions.Count < maxRows)
        {
            var line = (int)parser.LineNumber;
            var fields = parser.ReadFields();
            if (fields == null) break;
            limited |= fields.Length > maxColumns;
            var row = grid.RowDefinitions.Count;
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var col = 0; col < Math.Min(fields.Length, maxColumns); col++)
            {
                if (grid.ColumnDefinitions.Count <= col) grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
                var cell = new TextBlock
                {
                    Text = fields[col], Padding = new Thickness(8, 5), MaxWidth = 240, MaxLines = 3,
                    TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13,
                    FontWeight = row == 0 && _page == 0 ? FontWeight.SemiBold : FontWeight.Normal,
                    Background = row == 0 && _page == 0 ? tint : row % 2 == 0 ? stripe : Brushes.Transparent
                };
                cell.PointerPressed += (_, _) =>
                {
                    if (_delay.IsEnabled || _source == null || _source.Document != _editor?.TextDocument || line > _source.Document.LineCount) return;
                    var record = _source.Document.GetLineByNumber(line);
                    _source.Select(record.Offset, record.Length);
                    _source.ScrollToLine(line);
                    _source.TextArea.Focus();
                };
                Grid.SetRow(cell, row);
                Grid.SetColumn(cell, col);
                grid.Children.Add(cell);
            }
        }
        var previous = new Button { Content = "‹", IsEnabled = _page > 0 };
        var next = new Button { Content = "›", IsEnabled = !parser.EndOfData };
        ToolTip.SetTip(previous, "Предыдущие строки");
        ToolTip.SetTip(next, "Следующие строки");
        previous.Click += (_, _) => { _page--; RenderPreview(); };
        next.Click += (_, _) => { _page++; RenderPreview(); };
        var first = _page * maxRows + 1;
        var count = grid.RowDefinitions.Count;
        var label = new TextBlock
        {
            Text = count == 0 ? "Нет данных" : $"Строки {first}–{first + count - 1}" +
                (limited ? $" · первые {maxColumns} столбца" : ""),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, FontSize = 12
        };
        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 6), Children = { previous, next, label } };
        label.Margin = new Thickness(8, 0, 0, 0);
        ToolTip.SetTip(grid, "Нажмите на ячейку, чтобы перейти к строке исходного текста");
        DockPanel.SetDock(toolbar, Dock.Top);
        return new DockPanel { Children = { toolbar, new ScrollViewer
            { Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto } } };
    }
}
