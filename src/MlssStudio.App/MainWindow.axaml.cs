using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
#if DEBUG
using Avalonia.Diagnostics;
#endif
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using MlssStudio.App.Services;
using MlssStudio.App.ViewModels;

namespace MlssStudio.App;

public partial class MainWindow : Window
{
    private readonly Cursor _arrowCursor = new(StandardCursorType.Arrow);
    private readonly Cursor _grabCursor = new(StandardCursorType.Hand);
    private readonly Cursor _grabbingCursor = new(StandardCursorType.SizeAll);

    private bool _spacePressed;
    private bool _isPanning;
    private bool _viewportHovered;
    private bool _suppressEditUntilPointerRelease;
    private bool _suppressScrollSync;
    private Point _lastPanPoint;
    private MainWindowViewModel? _attachedViewModel;
    private bool _allowClose;
    private bool _closePromptActive;

    public MainWindow()
    {
        InitializeComponent();
#if DEBUG
        this.AttachDevTools();
#endif

        if (this.FindControl<ScrollViewer>("MapEditorScrollViewer") is { } scrollViewer)
        {
            // Handle the wheel on the scrolling host so Ctrl+Wheel zoom wins over built-in scroll behavior.
            scrollViewer.AddHandler(
                InputElement.PointerWheelChangedEvent,
                MapEditorViewport_PointerWheelChanged,
                RoutingStrategies.Tunnel,
                handledEventsToo: true);
        }

        DataContextChanged += MainWindow_DataContextChanged;
        AttachViewModel(DataContext as MainWindowViewModel);
    }

    private void MainWindow_DataContextChanged(object? sender, EventArgs e)
    {
        AttachViewModel(DataContext as MainWindowViewModel);
    }

    private void AttachViewModel(MainWindowViewModel? viewModel)
    {
        if (ReferenceEquals(_attachedViewModel, viewModel))
        {
            return;
        }

        if (_attachedViewModel is not null)
        {
            _attachedViewModel.PropertyChanged -= ViewModelOnPropertyChanged;
        }

        _attachedViewModel = viewModel;
        if (_attachedViewModel is null)
        {
            RefreshRecentProjectsMenu();
            return;
        }

        _attachedViewModel.PropertyChanged += ViewModelOnPropertyChanged;
        RefreshRecentProjectsMenu();
        if (this.FindControl<ScrollViewer>("MapEditorScrollViewer") is { } scrollViewer)
        {
            _attachedViewModel.OnViewportResized(scrollViewer.Viewport.Width, scrollViewer.Viewport.Height);
            ApplyScrollOffsetFromViewModel(scrollViewer, _attachedViewModel);
        }
    }

    private void ViewModelOnPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.MapScrollOffset))
        {
            ApplyScrollOffsetFromViewModel();
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.RecentProjectPaths))
        {
            RefreshRecentProjectsMenu();
        }
    }

    private enum UnsavedChangesDecision
    {
        Save,
        DontSave,
        Cancel
    }

    private async void OpenRomButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await OpenProjectFromPickerAsync(vm);
        }
    }

    private async void FileNewProjectMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await CreateProjectFromPickerAsync(vm);
        }
    }

    private async void FileOpenMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            await OpenProjectFromPickerAsync(vm);
        }
    }

    private void RefreshRecentProjectsMenu()
    {
        if (this.FindControl<MenuItem>("RecentProjectsMenuItem") is not { } recentMenu)
        {
            return;
        }

        var items = new List<MenuItem>();
        if (_attachedViewModel is not null)
        {
            foreach (var path in _attachedViewModel.RecentProjectPaths)
            {
                var capturedPath = path;
                var item = new MenuItem
                {
                    Header = capturedPath
                };
                item.Classes.Add("topMenuItem");
                item.Click += async (_, _) => await OpenRecentProjectAsync(capturedPath);
                items.Add(item);
            }
        }

        recentMenu.ItemsSource = items;
        recentMenu.IsEnabled = items.Count > 0;
    }

    private async Task OpenRecentProjectAsync(string manifestPath)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (!File.Exists(manifestPath))
        {
            vm.RemoveRecentProject(manifestPath);
            await ShowInfoDialogAsync(
                "Recent Project Not Found",
                $"The project is no longer available and was removed from Recent Projects.\n\n{manifestPath}");
            return;
        }

        if (vm.HasOpenSession && !await ConfirmCloseOrExitAsync(vm))
        {
            return;
        }

        try
        {
            vm.OpenProject(manifestPath);
        }
        catch
        {
            await ShowInfoDialogAsync("Open Project Error", vm.StatusMessage);
        }
    }

    private async void LaunchMgbaButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var result = vm.BeginLaunchMgba();
        if (result.Outcome == MgbaLaunchOutcome.NeedsExecutablePath)
        {
            var selectedPath = await PickMgbaExecutablePathAsync();
            if (string.IsNullOrWhiteSpace(selectedPath))
            {
                vm.CancelMgbaExecutableSelection();
                return;
            }

            result = vm.SetMgbaExecutablePathAndLaunch(selectedPath);
        }

        if (result.Outcome == MgbaLaunchOutcome.NeedsSaveStatePath)
        {
            var selectedPath = await PickMgbaSaveStatePathAsync();
            if (string.IsNullOrWhiteSpace(selectedPath))
            {
                vm.CancelMgbaSaveStateSelection();
                return;
            }

            result = vm.SetMgbaSaveStatePathAndLaunch(selectedPath);
        }

        if (result.Outcome == MgbaLaunchOutcome.Failed)
        {
            await ShowInfoDialogAsync("mGBA Launch Error", result.StatusMessage);
            return;
        }

        if (result.Outcome is not (MgbaLaunchOutcome.Launched or MgbaLaunchOutcome.ActivatedExisting))
        {
            return;
        }

        var gdbResult = await vm.WriteSelectedRoomToMgbaAndContinueAsync();
        if (!gdbResult.Success && !gdbResult.SuppressErrorDialog)
        {
            await ShowInfoDialogAsync("mGBA GDB Error", gdbResult.StatusMessage);
        }
    }

    private async void CopySelectedMapButton_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var result = vm.BuildSelectedMapClipboardPayload();
        if (!result.Success)
        {
            return;
        }

        var top = GetTopLevel(this);
        if (top?.Clipboard is null)
        {
            vm.ReportStatus("Could not access the system clipboard.");
            return;
        }

        try
        {
            await top.Clipboard.SetTextAsync(result.Payload);
            vm.ReportStatus(result.StatusMessage);
        }
        catch (Exception ex)
        {
            vm.ReportStatus($"Failed to copy map data to the clipboard: {ex.Message}");
        }
    }

    private async void FileCloseMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || !vm.HasOpenSession)
        {
            return;
        }

        if (!await ConfirmCloseOrExitAsync(vm))
        {
            return;
        }

        vm.CloseSession();
    }

    private async void FileExitMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            Close();
            return;
        }

        if (!await ConfirmCloseOrExitAsync(vm))
        {
            return;
        }

        _allowClose = true;
        Close();
    }

    private async void Window_KeyDown(object? sender, KeyEventArgs e)
    {
        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control) || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (e.Key == Key.N)
        {
            await CreateProjectFromPickerAsync(vm);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.O)
        {
            await OpenProjectFromPickerAsync(vm);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.W)
        {
            if (!vm.HasOpenSession)
            {
                e.Handled = true;
                return;
            }

            if (await ConfirmCloseOrExitAsync(vm))
            {
                vm.CloseSession();
            }

            e.Handled = true;
        }
    }

    private async Task OpenProjectFromPickerAsync(MainWindowViewModel vm)
    {
        if (vm.HasOpenSession && !await ConfirmCloseOrExitAsync(vm))
        {
            return;
        }

        var top = GetTopLevel(this);
        if (top is null)
        {
            return;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = "Open MLSS Studio Project",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new Avalonia.Platform.Storage.FilePickerFileType("MLSS Studio project")
                {
                    Patterns = ["*.mlssproj"]
                }
            ]
        });

        var picked = files.FirstOrDefault();
        if (picked is null)
        {
            return;
        }

        var path = ResolveLocalFilePath(picked);
        if (!string.IsNullOrWhiteSpace(path))
        {
            try
            {
                vm.OpenProject(path);
            }
            catch
            {
                await ShowInfoDialogAsync("Open Project Error", vm.StatusMessage);
            }
        }
    }

    private async Task CreateProjectFromPickerAsync(MainWindowViewModel vm)
    {
        if (vm.HasOpenSession && !await ConfirmCloseOrExitAsync(vm))
        {
            return;
        }

        var top = GetTopLevel(this);
        if (top is null)
        {
            return;
        }

        var baseRomPath = vm.ConfiguredBaseRomPath;
        if (string.IsNullOrWhiteSpace(baseRomPath) || !File.Exists(baseRomPath))
        {
            var roms = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Select your clean MLSS A88E ROM",
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("GBA ROM") { Patterns = ["*.gba"] }]
            });
            var rom = roms.FirstOrDefault();
            if (rom is null)
            {
                return;
            }

            baseRomPath = ResolveLocalFilePath(rom);
        }

        if (string.IsNullOrWhiteSpace(baseRomPath))
        {
            return;
        }

        bool allowHashMismatch;
        try
        {
            var compatibility = vm.InspectBaseRom(baseRomPath);
            if (!compatibility.IsA88E)
            {
                await ShowInfoDialogAsync("Unsupported ROM", compatibility.Message);
                return;
            }

            allowHashMismatch = !compatibility.IsKnownCleanRom;
            if (allowHashMismatch && !await ShowConfirmationDialogAsync(
                    "ROM Hash Warning",
                    $"{compatibility.Message}\n\nMD5: {compatibility.Md5}\n\nContinue with this ROM?"))
            {
                return;
            }
        }
        catch (Exception ex)
        {
            await ShowInfoDialogAsync("ROM Validation Error", ex.Message);
            return;
        }

        var folders = await top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Choose an empty folder for the MLSS Studio project",
            AllowMultiple = false
        });
        var folder = folders.FirstOrDefault();
        var projectDirectory = folder?.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(projectDirectory))
        {
            return;
        }

        try
        {
            vm.CreateProject(baseRomPath, projectDirectory, allowHashMismatch);
        }
        catch
        {
            await ShowInfoDialogAsync("Create Project Error", vm.StatusMessage);
        }
    }

    private static string ResolveLocalFilePath(IStorageFile picked)
    {
        var direct = picked.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(direct))
        {
            return direct;
        }

        var uri = picked.Path;
        if (uri.IsAbsoluteUri && uri.Scheme.Equals(Uri.UriSchemeFile, StringComparison.OrdinalIgnoreCase))
        {
            return Uri.UnescapeDataString(uri.LocalPath);
        }

        return string.Empty;
    }

    private async void ViewMapDataMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        var result = vm.BuildSelectedMapClipboardPayload();
        if (!result.Success)
        {
            await ShowInfoDialogAsync("View Map Data", result.StatusMessage);
            return;
        }

        var dataBox = new TextBox
        {
            Text = result.Payload,
            IsReadOnly = true,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.NoWrap,
            FontFamily = FontFamily.Parse("Consolas, Cascadia Mono, monospace")
        };
        dataBox.Classes.Add("studioModalData");
        dataBox.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        dataBox.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        var copyIcon = CreateLucideStrokeIcon(
            "M10,8 H20 A2,2 0 0 1 22,10 V20 A2,2 0 0 1 20,22 H10 A2,2 0 0 1 8,20 V10 A2,2 0 0 1 10,8 Z",
            "M4,16 A2,2 0 0 1 2,14 V4 A2,2 0 0 1 4,2 H14 A2,2 0 0 1 16,4");
        var copyButton = new Button
        {
            MinWidth = 110,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 8,
                Children = { copyIcon, new TextBlock { Text = "Copy All", VerticalAlignment = VerticalAlignment.Center } }
            }
        };
        copyButton.Classes.Add("studioModalButton");
        copyButton.Classes.Add("primary");
        var closeButton = new Button { Content = "Close", MinWidth = 88, IsCancel = true };
        closeButton.Classes.Add("studioModalButton");

        var introText = new TextBlock
        {
            Text = "Diagnostic values derived from your local ROM. Ctrl+C copies the current selection.",
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        };
        introText.Classes.Add("studioModalText");

        var actionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Margin = new Thickness(0, 10, 0, 0),
            Children = { copyButton, closeButton }
        };
        var contentGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*,Auto"),
            Children = { introText, dataBox, actionRow }
        };
        Grid.SetRow(dataBox, 1);
        Grid.SetRow(actionRow, 2);

        var modalSurface = new Border
        {
            Child = contentGrid
        };
        modalSurface.Classes.Add("studioModalSurface");

        var dialog = CreateStudioModal(
            $"View Map Data — {vm.WorkspaceRoomText}",
            width: 920,
            height: 700,
            canResize: true,
            content: modalSurface);
        dialog.MinWidth = 620;
        dialog.MinHeight = 420;

        copyButton.Click += async (_, _) =>
        {
            var clipboard = GetTopLevel(this)?.Clipboard;
            if (clipboard is null)
            {
                vm.ReportStatus("Could not access the system clipboard.");
                return;
            }

            try
            {
                await clipboard.SetTextAsync(result.Payload);
                vm.ReportStatus("Copied all visible map data to the clipboard.");
                ((TextBlock)((StackPanel)copyButton.Content!).Children[1]).Text = "Copied";
            }
            catch (Exception ex)
            {
                vm.ReportStatus($"Failed to copy map data: {ex.Message}");
            }
        };
        closeButton.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(this);
    }

    private static Viewbox CreateLucideStrokeIcon(params string[] paths)
    {
        var canvas = new Canvas
        {
            Width = 24,
            Height = 24
        };

        foreach (var pathData in paths)
        {
            canvas.Children.Add(new Avalonia.Controls.Shapes.Path
            {
                Data = StreamGeometry.Parse(pathData),
                Fill = Brushes.Transparent,
                Stroke = Brushes.White,
                StrokeThickness = 2,
                StrokeLineCap = PenLineCap.Round,
                StrokeJoin = PenLineJoin.Round
            });
        }

        return new Viewbox
        {
            Width = 16,
            Height = 16,
            Stretch = Stretch.Uniform,
            Child = canvas
        };
    }

    private static Window CreateStudioModal(
        string title,
        double width,
        double height,
        bool canResize,
        Control content)
    {
        var dialog = new Window
        {
            Title = title,
            Width = width,
            Height = height,
            CanResize = canResize,
            CanMinimize = false,
            CanMaximize = false,
            ShowInTaskbar = false,
            SystemDecorations = SystemDecorations.Full,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = content
        };
        dialog.Classes.Add("studioModal");
        return dialog;
    }

    private static Border CreateStudioModalSurface(Control child)
    {
        var surface = new Border { Child = child };
        surface.Classes.Add("studioModalSurface");
        return surface;
    }

    private static void StyleModalButton(Button button, bool primary = false)
    {
        button.Classes.Add("studioModalButton");
        if (primary)
        {
            button.Classes.Add("primary");
        }
    }

    private static void StyleModalText(TextBlock text)
    {
        text.Classes.Add("studioModalText");
    }

    private void RoomList_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not ListBox listBox || !e.GetCurrentPoint(listBox).Properties.IsRightButtonPressed)
        {
            return;
        }

        if (e.Source is Control source && source.FindAncestorOfType<ListBoxItem>() is { } item)
        {
            listBox.SelectedItem = item.DataContext;
        }
    }

    private async void HelpAboutMenuItem_Click(object? sender, RoutedEventArgs e)
    {
        var version = typeof(MainWindow).Assembly.GetName().Version?.ToString(3) ?? "development";
        await ShowInfoDialogAsync(
            "About MLSS Studio",
            $"MLSS Studio {version}\n\nOpen-source editor for user-supplied Mario & Luigi: Superstar Saga ROMs. No game data is included.\n\nmGBA integration is experimental.");
    }

    private async void Window_Closing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose || _closePromptActive || DataContext is not MainWindowViewModel vm || !vm.IsDirty)
        {
            return;
        }

        e.Cancel = true;
        _closePromptActive = true;
        try
        {
            if (await ConfirmCloseOrExitAsync(vm))
            {
                _allowClose = true;
                Close();
            }
        }
        finally
        {
            _closePromptActive = false;
        }
    }

    private async Task<bool> ShowConfirmationDialogAsync(string title, string message)
    {
        var decision = false;
        var continueButton = new Button { Content = "Continue", MinWidth = 96, IsDefault = true };
        var cancelButton = new Button { Content = "Cancel", MinWidth = 88, IsCancel = true };
        StyleModalButton(continueButton, primary: true);
        StyleModalButton(cancelButton);

        var messageText = new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap };
        StyleModalText(messageText);
        var actionRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8,
            Children = { cancelButton, continueButton }
        };
        var contentGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("*,Auto"),
            Children = { messageText, actionRow }
        };
        Grid.SetRow(actionRow, 1);
        var dialog = CreateStudioModal(
            title,
            width: 520,
            height: 250,
            canResize: false,
            content: CreateStudioModalSurface(contentGrid));
        continueButton.Click += (_, _) => { decision = true; dialog.Close(); };
        cancelButton.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(this);
        return decision;
    }

    private async Task ShowInfoDialogAsync(string title, string message)
    {
        var okButton = new Button { Content = "OK", MinWidth = 88, IsDefault = true };
        StyleModalButton(okButton, primary: true);
        var messageText = new TextBlock
        {
            Text = message,
            TextWrapping = TextWrapping.Wrap
        };
        StyleModalText(messageText);
        var content = new StackPanel
        {
            Spacing = 14,
            Children =
            {
                messageText,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { okButton }
                }
            }
        };
        var dialog = CreateStudioModal(
            title,
            width: 460,
            height: 210,
            canResize: false,
            content: CreateStudioModalSurface(content));

        okButton.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(this);
    }

    private async Task<string> PickMgbaExecutablePathAsync()
    {
        var top = GetTopLevel(this);
        if (top is null)
        {
            return string.Empty;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select mGBA executable",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Executable")
                {
                    Patterns = ["*.exe"]
                },
                new FilePickerFileType("All files")
                {
                    Patterns = ["*.*"]
                }
            ]
        });

        var picked = files.FirstOrDefault();
        return picked is null ? string.Empty : ResolveLocalFilePath(picked);
    }

    private async Task<string> PickMgbaSaveStatePathAsync()
    {
        var top = GetTopLevel(this);
        if (top is null)
        {
            return string.Empty;
        }

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Select mGBA save state",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("mGBA save state")
                {
                    Patterns = ["*.ss*"]
                },
                new FilePickerFileType("All files")
                {
                    Patterns = ["*.*"]
                }
            ]
        });

        var picked = files.FirstOrDefault();
        return picked is null ? string.Empty : ResolveLocalFilePath(picked);
    }

    private async Task<bool> ConfirmCloseOrExitAsync(MainWindowViewModel vm)
    {
        if (!vm.IsDirty)
        {
            return true;
        }

        var decision = await ShowUnsavedChangesDialogAsync();
        switch (decision)
        {
            case UnsavedChangesDecision.Save:
                vm.Save();
                return !vm.IsDirty;
            case UnsavedChangesDecision.DontSave:
                return true;
            default:
                return false;
        }
    }

    private async Task<UnsavedChangesDecision> ShowUnsavedChangesDialogAsync()
    {
        var decision = UnsavedChangesDecision.Cancel;

        var saveButton = new Button { Content = "Save", MinWidth = 88, IsDefault = true };
        var dontSaveButton = new Button { Content = "Don't Save", MinWidth = 88 };
        var cancelButton = new Button { Content = "Cancel", MinWidth = 88, IsCancel = true };
        StyleModalButton(saveButton, primary: true);
        StyleModalButton(dontSaveButton);
        StyleModalButton(cancelButton);

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { saveButton, dontSaveButton, cancelButton }
        };

        var messageText = new TextBlock
        {
            Text = "You have unsaved changes. Save before closing?",
            TextWrapping = TextWrapping.Wrap
        };
        StyleModalText(messageText);
        var content = new StackPanel
        {
            Spacing = 14,
            Children = { messageText, buttonRow }
        };
        var dialog = CreateStudioModal(
            "Unsaved Changes",
            width: 440,
            height: 190,
            canResize: false,
            content: CreateStudioModalSurface(content));

        saveButton.Click += (_, _) =>
        {
            decision = UnsavedChangesDecision.Save;
            dialog.Close();
        };

        dontSaveButton.Click += (_, _) =>
        {
            decision = UnsavedChangesDecision.DontSave;
            dialog.Close();
        };

        cancelButton.Click += (_, _) =>
        {
            decision = UnsavedChangesDecision.Cancel;
            dialog.Close();
        };

        await dialog.ShowDialog(this);
        return decision;
    }
    private void MapEditorViewport_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Control control)
        {
            return;
        }

        control.Focus();
        var pointState = e.GetCurrentPoint(control).Properties;
        if (_spacePressed &&
            control.IsFocused &&
            pointState.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed &&
            !_isPanning &&
            DataContext is MainWindowViewModel vm &&
            !vm.IsMapRightSelecting)
        {
            _isPanning = true;
            _suppressEditUntilPointerRelease = true;
            _lastPanPoint = e.GetPosition(control);
            e.Pointer.Capture(control);
            UpdateMapViewportCursor();
            e.Handled = true;
            return;
        }

        UpdateMapViewportCursor();
    }

    private void MapEditorViewport_PointerEntered(object? sender, PointerEventArgs e)
    {
        _viewportHovered = true;
        UpdateMapViewportCursor();
    }

    private void MapEditorViewport_PointerExited(object? sender, PointerEventArgs e)
    {
        _viewportHovered = false;
        if (!_isPanning)
        {
            UpdateMapViewportCursor();
        }
    }

    private void MapEditorViewport_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isPanning ||
            sender is not Control viewport ||
            this.FindControl<ScrollViewer>("MapEditorScrollViewer") is not { } scrollViewer)
        {
            return;
        }

        var point = e.GetPosition(viewport);
        var delta = point - _lastPanPoint;
        _lastPanPoint = point;

        var maxX = Math.Max(0, scrollViewer.Extent.Width - scrollViewer.Viewport.Width);
        var maxY = Math.Max(0, scrollViewer.Extent.Height - scrollViewer.Viewport.Height);
        var nextX = Math.Clamp(scrollViewer.Offset.X - delta.X, 0, maxX);
        var nextY = Math.Clamp(scrollViewer.Offset.Y - delta.Y, 0, maxY);
        scrollViewer.Offset = new Vector(nextX, nextY);
        e.Handled = true;
    }

    private void MapEditorViewport_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isPanning && !_suppressEditUntilPointerRelease)
        {
            return;
        }

        EndViewportPan(sender as Control, e.Pointer);
        e.Handled = true;
    }

    private void MapEditorViewport_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        EndViewportPan(sender as Control, pointer: null);
    }

    private void MapEditorViewport_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Space)
        {
            return;
        }

        _spacePressed = true;
        UpdateMapViewportCursor();
        e.Handled = true;
    }

    private void MapEditorViewport_KeyUp(object? sender, KeyEventArgs e)
    {
        if (e.Key is not Key.Space)
        {
            return;
        }

        _spacePressed = false;
        if (_isPanning)
        {
            EndViewportPan(sender as Control, pointer: null);
        }

        UpdateMapViewportCursor();
        e.Handled = true;
    }

    private void MapEditorViewport_LostFocus(object? sender, RoutedEventArgs e)
    {
        _spacePressed = false;
        if (_isPanning || _suppressEditUntilPointerRelease)
        {
            EndViewportPan(sender as Control, pointer: null);
        }

        UpdateMapViewportCursor();
    }

    private void MapEditorViewport_SizeChanged(object? sender, SizeChangedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm ||
            this.FindControl<ScrollViewer>("MapEditorScrollViewer") is not { } scrollViewer)
        {
            return;
        }

        vm.OnViewportResized(scrollViewer.Viewport.Width, scrollViewer.Viewport.Height);
        ApplyScrollOffsetFromViewModel(scrollViewer, vm);
    }

    private void MapEditorScrollViewer_ScrollChanged(object? sender, ScrollChangedEventArgs e)
    {
        if (sender is not ScrollViewer scrollViewer || DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        vm.OnViewportResized(scrollViewer.Viewport.Width, scrollViewer.Viewport.Height);

        if (!_suppressScrollSync)
        {
            if (!vm.ConsumePendingScrollFeedbackSuppression())
            {
                vm.SetScrollFromUi(scrollViewer.Offset.X, scrollViewer.Offset.Y);
            }
        }

        ApplyScrollOffsetFromViewModel(scrollViewer, vm);
    }

    private void MapEditorViewport_PointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm)
        {
            return;
        }

        if (!e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            return;
        }

        if (this.FindControl<ScrollViewer>("MapEditorScrollViewer") is not { } scrollViewer)
        {
            return;
        }

        vm.OnViewportResized(scrollViewer.Viewport.Width, scrollViewer.Viewport.Height);

        var pointerInScroll = e.GetPosition(scrollViewer);
        var anchorX = Math.Clamp(pointerInScroll.X, 0, scrollViewer.Viewport.Width);
        var anchorY = Math.Clamp(pointerInScroll.Y, 0, scrollViewer.Viewport.Height);

        vm.ZoomFromWheel(anchorX, anchorY, e.Delta.Y);
        ApplyScrollOffsetFromViewModel(scrollViewer, vm);
        e.Handled = true;
    }

    private void MapEditorImage_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Control control)
        {
            return;
        }

        var viewport = this.FindControl<Control>("MapEditorViewport");
        viewport?.Focus();

        var pointState = e.GetCurrentPoint(control).Properties;
        if (pointState.PointerUpdateKind == PointerUpdateKind.RightButtonPressed)
        {
            if (!TryGetPointInViewport(e, out var viewportPoint))
            {
                return;
            }

            if (vm.BeginMapRightSelection(viewportPoint.X, viewportPoint.Y))
            {
                e.Pointer.Capture(control);
                e.Handled = true;
            }

            return;
        }

        if (vm.IsMapRightSelecting)
        {
            e.Handled = true;
            return;
        }

        if (_spacePressed &&
            pointState.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed)
        {
            return;
        }

        if (pointState.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
        {
            return;
        }

        if (!TryGetPointInViewport(e, out var pointInViewport))
        {
            return;
        }

        vm.BeginMapInteraction(pointInViewport.X, pointInViewport.Y);
        e.Pointer.Capture(control);
    }

    private void MapEditorImage_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Control control)
        {
            return;
        }

        var pointState = e.GetCurrentPoint(control).Properties;
        var hasViewportPoint = TryGetPointInViewport(e, out var viewportPoint);

        if (vm.IsMapRightSelecting || pointState.IsRightButtonPressed)
        {
            if (hasViewportPoint)
            {
                vm.UpdateMapRightSelection(viewportPoint.X, viewportPoint.Y, pointState.IsRightButtonPressed);
            }

            e.Handled = vm.IsMapRightSelecting;
            return;
        }

        if (hasViewportPoint)
        {
            vm.UpdateMapHover(viewportPoint.X, viewportPoint.Y);
        }
        else
        {
            vm.ClearMapHover();
        }


        if (!pointState.IsLeftButtonPressed || _suppressEditUntilPointerRelease || !hasViewportPoint)
        {
            return;
        }

        vm.UpdateMapInteraction(viewportPoint.X, viewportPoint.Y);
    }

    private void MapEditorImage_PointerExited(object? sender, PointerEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.ClearMapHover();
        }
    }

    private void MapEditorImage_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Control control)
        {
            return;
        }

        if (_suppressEditUntilPointerRelease)
        {
            return;
        }

        if (e.InitialPressMouseButton == MouseButton.Right || vm.IsMapRightSelecting)
        {
            if (TryGetPointInViewport(e, out var pointInViewport))
            {
                vm.EndMapRightSelection(pointInViewport.X, pointInViewport.Y);
            }
            else
            {
                vm.EndMapRightSelection(-1, -1);
            }

            e.Pointer.Capture(null);
            e.Handled = true;
            return;
        }

        if (e.InitialPressMouseButton == MouseButton.Left)
        {
            vm.EndMapInteraction();
        }

        e.Pointer.Capture(null);
    }

    private void MarioDebugMarker_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        BeginDebugMarkerDrag(sender, e, DebugSpawnCharacter.Mario);
    }

    private void LuigiDebugMarker_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        BeginDebugMarkerDrag(sender, e, DebugSpawnCharacter.Luigi);
    }

    private void BeginDebugMarkerDrag(
        object? sender,
        PointerPressedEventArgs e,
        DebugSpawnCharacter character)
    {
        if (_spacePressed ||
            sender is not Control marker ||
            DataContext is not MainWindowViewModel vm ||
            e.GetCurrentPoint(marker).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
            !TryGetPointInViewport(e, out var viewportPoint) ||
            !vm.BeginDebugSpawnDrag(character, viewportPoint.X, viewportPoint.Y))
        {
            return;
        }

        this.FindControl<Control>("MapEditorViewport")?.Focus();
        e.Pointer.Capture(marker);
        e.Handled = true;
    }

    private void DebugMarker_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (sender is not Control marker ||
            DataContext is not MainWindowViewModel vm ||
            !vm.IsDebugSpawnDragActive ||
            !e.GetCurrentPoint(marker).Properties.IsLeftButtonPressed ||
            !TryGetPointInViewport(e, out var viewportPoint))
        {
            return;
        }

        vm.UpdateDebugSpawnDrag(viewportPoint.X, viewportPoint.Y);
        e.Handled = true;
    }

    private void DebugMarker_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (sender is not Control marker ||
            DataContext is not MainWindowViewModel vm ||
            !vm.IsDebugSpawnDragActive ||
            e.InitialPressMouseButton != MouseButton.Left)
        {
            return;
        }

        if (TryGetPointInViewport(e, out var viewportPoint))
        {
            vm.UpdateDebugSpawnDrag(viewportPoint.X, viewportPoint.Y);
        }

        vm.EndDebugSpawnDrag();
        e.Pointer.Capture(null);
        e.Handled = true;
    }

    private void DebugMarker_PointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm && vm.IsDebugSpawnDragActive)
        {
            vm.CancelDebugSpawnDrag();
        }
    }

    private void UnifiedTilesetCanvas_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Control control)
        {
            return;
        }

        var point = e.GetPosition(control);
        vm.BeginTilesetSelection(point.X, point.Y, control.Bounds.Width, control.Bounds.Height);
        e.Pointer.Capture(control);
        e.Handled = true;
    }

    private void UnifiedTilesetCanvas_PointerMoved(object? sender, PointerEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Control control)
        {
            return;
        }

        var point = e.GetPosition(control);
        var leftPressed = e.GetCurrentPoint(control).Properties.IsLeftButtonPressed;
        vm.UpdateTilesetSelection(point.X, point.Y, control.Bounds.Width, control.Bounds.Height, leftPressed);
    }

    private void UnifiedTilesetCanvas_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || sender is not Control control)
        {
            return;
        }

        var point = e.GetPosition(control);
        vm.EndTilesetSelection(point.X, point.Y, control.Bounds.Width, control.Bounds.Height);
        e.Pointer.Capture(null);
    }

    private void UnifiedTilesetCanvas_PointerExited(object? sender, PointerEventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
        {
            vm.ClearTilesetHover();
        }
    }

    private bool TryGetPointInViewport(PointerEventArgs e, out Point viewportPoint)
    {
        viewportPoint = default;
        if (this.FindControl<ScrollViewer>("MapEditorScrollViewer") is not { } scrollViewer)
        {
            return false;
        }

        viewportPoint = e.GetPosition(scrollViewer);
        return true;
    }

    private void ApplyScrollOffsetFromViewModel()
    {
        if (DataContext is not MainWindowViewModel vm ||
            this.FindControl<ScrollViewer>("MapEditorScrollViewer") is not { } scrollViewer)
        {
            return;
        }

        ApplyScrollOffsetFromViewModel(scrollViewer, vm);
    }

    private void ApplyScrollOffsetFromViewModel(ScrollViewer scrollViewer, MainWindowViewModel vm)
    {
        var desired = vm.GetClampedScroll();
        if (Math.Abs(scrollViewer.Offset.X - desired.X) < 0.01 && Math.Abs(scrollViewer.Offset.Y - desired.Y) < 0.01)
        {
            return;
        }

        _suppressScrollSync = true;
        scrollViewer.Offset = desired;
        _suppressScrollSync = false;
    }

    private void EndViewportPan(Control? viewport, IPointer? pointer)
    {
        _isPanning = false;
        _suppressEditUntilPointerRelease = false;
        pointer?.Capture(null);
        if (viewport is not null)
        {
            viewport.Cursor = _arrowCursor;
        }

        UpdateMapViewportCursor();
    }
    private void UpdateMapViewportCursor()
    {
        var viewport = this.FindControl<Control>("MapEditorViewport");
        if (viewport is null)
        {
            return;
        }

        if (_isPanning)
        {
            viewport.Cursor = _grabbingCursor;
            return;
        }

        if (_viewportHovered && _spacePressed && viewport.IsFocused)
        {
            viewport.Cursor = _grabCursor;
            return;
        }

        viewport.Cursor = _arrowCursor;
    }
}














