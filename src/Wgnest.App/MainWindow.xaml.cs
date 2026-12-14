using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;
using Wgnest.App.Ipc;
using Wgnest.App.Profiles;
using Wgnest.App.Threading;
using Wgnest.App.ViewModels;
using Windows.Graphics;

namespace Wgnest.App;

public sealed partial class MainWindow : Window
{
    private readonly MainWindowViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();

        var dispatcherQueue = DispatcherQueue.GetForCurrentThread()
            ?? throw new InvalidOperationException("The WinUI dispatcher queue is unavailable.");

        _viewModel = new MainWindowViewModel(
            WgnestIpcClient.Create,
            new WinUiDispatcher(dispatcherQueue),
            ProfileCatalog.Load());

        Title = "Wgnest";
        AppWindow.Resize(new SizeInt32(640, 480));
        Closed += MainWindow_Closed;
    }

    public MainWindowViewModel ViewModel => _viewModel;

    private async void RootGrid_Loaded(object sender, RoutedEventArgs e)
        => await _viewModel.InitializeAsync();

    private async void MainWindow_Closed(object sender, WindowEventArgs args)
        => await _viewModel.DisposeAsync();
}
