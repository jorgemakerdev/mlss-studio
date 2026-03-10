using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using MlssStudio.App.Services;
using MlssStudio.App.ViewModels;
using MlssStudio.Core.Codecs;
using MlssStudio.Core.Rendering;
using MlssStudio.Core.Projects;
using MlssStudio.Core.Repositories;
using MlssStudio.Core.Services;
using MlssStudio.Core.Workflows;

namespace MlssStudio.App;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var roomSessionService = new RoomSessionService(
                new RoomRepository(),
                new WarpRepository(),
                new RoomMapService(),
                new RoomSolidityService(),
                new TileModMetadataService());

            var workflow = new RoomEditorWorkflowService(
                roomSessionService,
                new RoomRenderService(new MlssRoomCodec()));
            var settingsStore = new JsonEditorSettingsStore();
            var mgbaLaunchService = new MgbaLaunchService();
            var mgbaGdbClient = new MgbaGdbClient();

            desktop.MainWindow = new MainWindow
            {
                DataContext = new MainWindowViewModel(
                    workflow,
                    settingsStore,
                    mgbaLaunchService,
                    mgbaGdbClient,
                    new MlssProjectService())
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
