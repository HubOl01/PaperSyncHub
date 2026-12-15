using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Collections.ObjectModel;
using System.Linq;
using app.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace app.ViewModels;

public partial class TemplatesPageViewModel : ViewModelBase
{
    private const string Store = Services.ProjectArchive.TemplatesPath;
    private readonly Action _back;
    private readonly TextEditorViewModel? _editor;
    private ArticleTemplate? _original;
    private bool _loadFailed;
    public bool CanApply => _editor?.IsMarkdown == true;
    [ObservableProperty] private bool _editing;
    [ObservableProperty] private string _draftTitle = "";
    [ObservableProperty] private string _draftBody = "";
    [ObservableProperty] private string _status = "";

    [ObservableProperty] private string _searchTerm = "";
    [ObservableProperty] private string _activeFilter = "all"; // all, blank, scientific, academic
    [ObservableProperty] private ArticleTemplate? _selectedTemplate;

    public ObservableCollection<ArticleTemplate> AllTemplates { get; } = new(new[]
    {
        new ArticleTemplate { Id=1, Title="ГОСТ Р 7.0.11-2011", Description="Диссертации и авторефераты", Format="blank", Examples=["Диссертация","Автореферат"] },
        new ArticleTemplate { Id=2, Title="ГОСТ 7.32-2017",     Description="Отчёт о НИР",              Format="blank", Examples=["НИР","Технический отчёт"] },
        new ArticleTemplate { Id=3, Title="APA 7th Edition",    Description="Психология, соц.науки",     Format="scientific", Examples=["Research Paper","Journal Article"] },
        new ArticleTemplate { Id=4, Title="IEEE Conference",    Description="Технические конференции",  Format="scientific", Examples=["Conference Proceedings"] },
        new ArticleTemplate { Id=5, Title="Vancouver Style",    Description="Медицина и биология",      Format="scientific", Examples=["Medical Journal","Case Study"] },
        new ArticleTemplate { Id=6, Title="MLA 9th Edition",    Description="Гуманитарные науки",       Format="academic",   Examples=["Essay","Literature Review"] },
        new ArticleTemplate { Id=7, Title="Harvard Style",      Description="Университетские работы",   Format="academic",   Examples=["Bachelor Thesis","Master Thesis"] },
        new ArticleTemplate { Id=8, Title="Chicago Style",      Description="История и социология",     Format="academic",   Examples=["Book Chapter","Historical Paper"] },
    });

    public IEnumerable<ArticleTemplate> FilteredTemplates => AllTemplates
        .Where(t => (ActiveFilter == "all" || t.Format == ActiveFilter)
                 && (string.IsNullOrWhiteSpace(SearchTerm)
                     || t.Title.Contains(SearchTerm, StringComparison.OrdinalIgnoreCase)
                     || t.Description.Contains(SearchTerm, StringComparison.OrdinalIgnoreCase)));

    public TemplatesPageViewModel(Action back, TextEditorViewModel? editor = null)
    {
        _back = back;
        _editor = editor;
        foreach (var template in AllTemplates)
        {
            var sections = template.Id switch
            {
                1 => "Введение|Обзор литературы|Результаты исследования|Заключение|Список литературы",
                2 => "Реферат|Введение|Основная часть|Заключение|Список использованных источников",
                3 => "Abstract|Method|Results|Discussion|References",
                4 => "Abstract|I. Introduction|II. Methods|III. Results|IV. Conclusion|References",
                5 => "Abstract|Introduction|Patients and methods|Results|Discussion|References",
                6 => "Introduction|Analysis|Conclusion|Works Cited",
                7 => "Abstract|Introduction|Literature review|Discussion|References",
                _ => "Introduction|Main argument|Conclusion|Notes|Bibliography"
            };
            var headings = sections.Split('|');
            headings[headings.Length / 2] += "\n\n{{content}}";
            template.Body = "# {{title}}\n\n## " + string.Join("\n\n## ", headings);
        }
        try
        {
            if (File.Exists(Store))
                foreach (var t in JsonSerializer.Deserialize<ArticleTemplate[]>(File.ReadAllText(Store))!)
                    AllTemplates.Add(t);
        }
        catch (Exception ex)
        {
            _loadFailed = true;
            Status = $"Не удалось прочитать шаблоны. {ex.Message}";
        }
    }

    [RelayCommand]
    private void NewTemplate() => BeginEdit(null);

    [RelayCommand]
    private void EditTemplate() => BeginEdit(SelectedTemplate);

    private void BeginEdit(ArticleTemplate? template)
    {
        if (_loadFailed) return;
        _original = template?.Format == "Мои" ? template : null;
        DraftTitle = template == null ? "" : template.Title + (_original == null ? " (копия)" : "");
        DraftBody = template?.Body ?? "# {{title}}\n\n{{content}}";
        Status = "";
        Editing = true;
    }

    [RelayCommand]
    private void CancelEdit()
    {
        Editing = false;
        Status = "";
    }

    [RelayCommand]
    private void SaveTemplate()
    {
        if (string.IsNullOrWhiteSpace(DraftTitle) || string.IsNullOrWhiteSpace(DraftBody))
        {
            Status = "Введите название и текст шаблона.";
            return;
        }
        var item = new ArticleTemplate
        {
            Id = _original?.Id ?? AllTemplates.Max(t => t.Id) + 1,
            Format = "Мои", Title = DraftTitle.Trim(), Body = DraftBody, Description = "Markdown"
        };
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Store)!);
            var custom = AllTemplates.Where(t => t.Format == "Мои" && t != _original).Append(item);
            File.WriteAllText(Store + ".tmp", JsonSerializer.Serialize(custom));
            File.Move(Store + ".tmp", Store, true);
        }
        catch (Exception ex)
        {
            Status = $"Не удалось сохранить шаблон. {ex.Message}";
            return;
        }
        if (_original != null) AllTemplates.Remove(_original);
        AllTemplates.Insert(0, item);
        SearchTerm = "";
        ActiveFilter = "all";
        UpdateResults();
        SelectedTemplate = item;
        CancelEdit();
    }

    [RelayCommand]
    private void Apply()
    {
        if (!CanApply || SelectedTemplate == null) return;
        _editor!.ApplyTemplate(SelectedTemplate.Body);
        _back();
    }

    public bool IsEmpty => !FilteredTemplates.Any();

    [RelayCommand] private void SetFilter(string filter) => ActiveFilter = filter;
    [RelayCommand] private void GoBack() => _back();

    partial void OnSearchTermChanged(string value) => UpdateResults();
    partial void OnActiveFilterChanged(string value) => UpdateResults();

    private void UpdateResults()
    {
        if (SelectedTemplate != null && !FilteredTemplates.Contains(SelectedTemplate)) SelectedTemplate = null;
        OnPropertyChanged(nameof(FilteredTemplates));
        OnPropertyChanged(nameof(IsEmpty));
    }
}