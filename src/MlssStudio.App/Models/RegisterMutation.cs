namespace MlssStudio.App.Models;

public delegate void RegisterMutation(Action undo, Action redo, string? coalesceKey = null);
