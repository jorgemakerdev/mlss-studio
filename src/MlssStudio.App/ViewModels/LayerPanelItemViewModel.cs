using MlssStudio.Core.Rendering;

namespace MlssStudio.App.ViewModels;

public sealed class LayerPanelItemViewModel : BindableBase
{
    private bool _isVisible;
    private bool _isFocused;

    public LayerPanelItemViewModel(
        RoomRenderChannel channel,
        string name,
        Action<LayerPanelItemViewModel> toggleVisibility,
        Action<LayerPanelItemViewModel> toggleFocus,
        bool isVisible = true)
    {
        Channel = channel;
        Name = name;
        _isVisible = isVisible;

        ToggleVisibilityCommand = new RelayCommand(() => toggleVisibility(this));
        ToggleFocusCommand = new RelayCommand(() => toggleFocus(this));
    }

    public RoomRenderChannel Channel { get; }

    public string Name { get; }

    public bool IsVisible
    {
        get => _isVisible;
        private set
        {
            if (!SetProperty(ref _isVisible, value))
            {
                return;
            }

            RaiseVisualStateChanged();
        }
    }

    public bool IsFocused
    {
        get => _isFocused;
        private set
        {
            if (!SetProperty(ref _isFocused, value))
            {
                return;
            }

            RaiseVisualStateChanged();
        }
    }

    public bool EyeSlashVisible => !IsVisible;

    public bool IsHidden => !IsVisible;

    public RelayCommand ToggleVisibilityCommand { get; }

    public RelayCommand ToggleFocusCommand { get; }

    public void SetVisible(bool visible)
    {
        IsVisible = visible;
    }

    public void SetFocused(bool focused)
    {
        IsFocused = focused;
    }

    private void RaiseVisualStateChanged()
    {
        RaisePropertyChanged(nameof(EyeSlashVisible));
        RaisePropertyChanged(nameof(IsHidden));
    }
}

