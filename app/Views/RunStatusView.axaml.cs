using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using app.ViewModels;

namespace app.Views;

public partial class RunStatusView : UserControl
{
    private CancellationTokenSource? _monitor;
    private bool _attached;

    public RunStatusView()
    {
        InitializeComponent();
        AttachedToVisualTree += (_, _) => { _attached = true; Watch(); };
        DetachedFromVisualTree += (_, _) => { _attached = false; Watch(); };
        DataContextChanged += (_, _) => Watch();
    }

    private void Watch()
    {
        _monitor?.Cancel();
        _monitor?.Dispose();
        _monitor = null;
        if (!_attached || DataContext is not RunInspector inspector) return;
        _monitor = new CancellationTokenSource();
        _ = MonitorAsync(inspector, _monitor.Token);
    }

    // Some volumes coalesce or omit file notifications. Poll inexpensive metadata off the UI
    // thread. Only a change triggers a full digest. Manual and snapshot checks always hash.
    private static async Task MonitorAsync(RunInspector inspector, CancellationToken token)
    {
        try
        {
            var revision = inspector.Revision;
            var files = inspector.Watched;
            while (true)
            {
                await Task.Delay(900, token).ConfigureAwait(false);
                var stamps = files.Select(RunInspector.Stamp).ToArray();
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested) return;
                    if (revision == inspector.Revision && files == inspector.Watched && !stamps.SequenceEqual(inspector.Stamps))
                        _ = inspector.Refresh();
                    revision = inspector.Revision;
                    files = inspector.Watched;
                });
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
    }
}
