using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using System.Collections.Generic;
using Avalonia.Data.Core;
using Avalonia.Data.Core.Plugins;
using System.Linq;
using app.Repositories;
using app.Services;
using Avalonia.Markup.Xaml;
using app.ViewModels;
using app.Views;
using Microsoft.EntityFrameworkCore;

namespace app;

public partial class App : Application
{
    // Markdown inline code requests Consolas even on systems without that font.
    public static FontManagerOptions EditorFonts => new()
    {
        FontFamilyMappings = new Dictionary<string, FontFamily>(System.StringComparer.OrdinalIgnoreCase)
        {
            ["Consolas"] = new FontFamily("Menlo, DejaVu Sans Mono, Courier New, monospace")
        }
    };

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var db = new ApplicationDbContext();
        // db.Database.EnsureCreated();
        db.Database.Migrate();
        

        var projectRepo = new ProjectRepository(db);
        var artifactRepo = new ArtifactRepository(db);
        var taskRepo = new TaskRepository(db);
        var bibliographyRepo = new BibliographyRepository(db);
        var gitCommitRepo = new GitCommitRepository(db);
        var artifactDependencyRepo = new ArtifactDependencyRepository(db);
        var executionLogRepo = new ExecutionLogRepository(db);

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var mainWindow = new MainWindow();

            mainWindow.DataContext = new MainWindowViewModel(
                projectRepo,
                artifactRepo,
                taskRepo,
                bibliographyRepo,
                gitCommitRepo,
                artifactDependencyRepo,
                executionLogRepo
            );

            desktop.MainWindow = mainWindow;
        }

        base.OnFrameworkInitializationCompleted();
    }
}