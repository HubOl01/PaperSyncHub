using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using app.Services;
using app.ViewModels;

namespace app.Views;

public partial class MainWindow : Window
{
    private MainWindowViewModel Main => (MainWindowViewModel)DataContext!;
    private bool CanNavigate() => Main.ProjectPage?.CanLeaveEditor() != false;

    public MainWindow()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.F1 || e.KeyModifiers != KeyModifiers.None) return;
            e.Handled = true;
            Help(ShortcutHelp, e);
        }, RoutingStrategies.Tunnel);
        Closing += (_, e) =>
        {
            if (DataContext is MainWindowViewModel) e.Cancel = !IsEnabled || !CanNavigate();
        };
    }

    private void Home(object? sender, RoutedEventArgs e)
    {
        if (CanNavigate()) Main.CurrentPage = new HomePageViewModel(Main);
    }

    private async void Projects(object? sender, RoutedEventArgs e)
    {
        if (CanNavigate()) Main.CurrentPage = new ProjectListViewModel(await Main.ProjectRepo.GetAllAsync(), Main);
    }

    private async void NewProject(object? sender, RoutedEventArgs e)
    {
        if (CanNavigate()) await new HomePageViewModel(Main).CreateProjectCommand.ExecuteAsync(null);
    }

    private void Exit(object? sender, RoutedEventArgs e) => Close();
    private void Dismiss(object? sender, RoutedEventArgs e) => Notification.IsVisible = false;

    private void Notify(string message)
    {
        Message.Text = message;
        Notification.IsVisible = true;
    }

    private void Edit(object? sender, RoutedEventArgs e)
    {
        var editor = this.GetVisualDescendants().OfType<AvaloniaEdit.TextEditor>().FirstOrDefault(v => v.IsEffectivelyVisible);
        if (editor == null || sender is not MenuItem { Tag: string action }) return;
        editor.TextArea.Focus();
        switch (action)
        {
            case "undo" when !editor.IsReadOnly: editor.Undo(); break;
            case "redo" when !editor.IsReadOnly: editor.Redo(); break;
            case "cut" when !editor.IsReadOnly: editor.Cut(); break;
            case "copy": editor.Copy(); break;
            case "paste" when !editor.IsReadOnly: editor.Paste(); break;
            case "all": editor.SelectAll(); break;
            case "find": editor.SearchPanel.Open(); editor.SearchPanel.Reactivate(); break;
        }
    }

    private async void ExportProject(object? sender, RoutedEventArgs e)
    {
        if (Main.ProjectPage is { } page) await Export(page.ProjectId);
    }

    private async void ExportAll(object? sender, RoutedEventArgs e) => await Export(null);

    private async Task Export(int? id)
    {
        if (!CanNavigate()) return;
        try
        {
            var path = await ArchivePicker.Save(this, id == null ? "ОргСтатья-все-данные" : $"Проект-{id}");
            if (path == null) return;
            IsEnabled = false;
            Notify("Экспорт данных…");
            await ProjectArchive.ExportAsync(path, id);
            Notify($"Архив сохранён — {path}");
        }
        catch (Exception ex) { Notify($"Не удалось экспортировать данные. {ex.Message}"); }
        finally { IsEnabled = true; }
    }

    internal async void Import(object? sender, RoutedEventArgs e)
    {
        if (!CanNavigate()) return;
        try
        {
            var path = await ArchivePicker.Open(this);
            if (path == null) return;
            IsEnabled = false;
            Notify("Проверка и импорт архива…");
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ОргСтатья", "Импорт");
            var ids = await ProjectArchive.ImportAsync(path, root);
            if (ids.Length == 1 && await Main.ProjectRepo.GetByIdAsync(ids[0]) is { } project)
                Main.NavigateToProject(project);
            else Main.CurrentPage = new ProjectListViewModel(await Main.ProjectRepo.GetAllAsync(), Main);
            Notify($"Импорт завершён. Новых проектов — {ids.Length}. Файлы — {root}");
        }
        catch (Exception ex) { Notify($"Не удалось импортировать архив. {ex.Message}"); }
        finally { IsEnabled = true; }
    }

    private async void Help(object? sender, RoutedEventArgs e)
    {
        if (sender is not MenuItem item) return;
        var text = (item.Tag as string) switch
        {
            "keys" => """
                Используйте ⌘ на macOS или Ctrl на Windows и Linux.

                S    Сохранить файл или шаблон
                W    Закрыть файл
                F    Найти в тексте
                Z / Shift + Z    Отменить / повторить

                Markdown и шаблоны
                B / I / Shift + X    Полужирный / курсив / зачёркнутый
                K    Ссылка
                E / Shift + K    Встроенный код / блок кода
                1–6    Уровень заголовка
                Shift + 7 / 8 / 9    Нумерация / маркеры / цитата

                Python
                Ctrl или ⌘ + /    Переключить комментарий
                F5 / Shift + F5    Запустить / остановить

                Перед запуском укажите входы и выходы в скрипте, по одному соседнему файлу на строку.
                # input: hours.txt
                # output: plot.png
                «Детали» показывают схему расчёта и версию Python. «Проверить» сравнивает файлы на диске с последним запуском.
                """,
            "transfer" => """
                Для передачи одной версии откройте «Версии → История, сравнение и экспорт» и нажмите «Поделиться» рядом со снимком.

                В меню «Файл» можно сохранить проект со всей историей или все проекты вместе с пользовательскими шаблонами. В архив входят добавленные в проект файлы. Добавьте нужные рисунки и таблицы перед созданием снимка.

                В ZIP одного снимка папка review содержит обычные файлы для просмотра, а README.txt — сведения о расчётах. Для восстановления используйте исходный архив.

                ZIP не зашифрован. Проверьте файлы, историю и журналы перед отправкой. В старых снимках сохранялись только файлы.

                Получателю нужно открыть «Файл → Импортировать архив». Программа создаст отдельные проекты. Импортированные скрипты не запускаются автоматически.
                """,
            _ => "ОргСтатья · PaperSyncHub\n\nЛокальная рабочая среда для научных проектов, документов Markdown, вычислений Python и истории Git."
        };
        var dialog = new Window
        {
            Title = item.Header?.ToString(), Width = 530, Height = item.Tag as string == "about" ? 205 : 480,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = new SelectableTextBlock
                { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(22), FontSize = 14 } }
        };
        await dialog.ShowDialog(this);
    }
}
