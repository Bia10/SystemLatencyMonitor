using CommunityToolkit.Mvvm.ComponentModel;

namespace SystemLatencyMonitor.UI.ViewModels;

/// <summary>
/// Base class for all view models in the UI layer. Inherits from
/// <see cref="ObservableObject"/> so derived view models can use the
/// <c>[ObservableProperty]</c> source generator and the standard
/// <c>SetProperty</c>/<c>OnPropertyChanged</c> helpers without rolling their own.
/// </summary>
public abstract class ViewModelBase : ObservableObject { }
