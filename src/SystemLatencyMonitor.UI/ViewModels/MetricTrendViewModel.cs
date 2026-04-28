namespace SystemLatencyMonitor.UI.ViewModels;

public sealed class MetricTrendViewModel : ViewModelBase, IDisposable
{
    public const int HistoryCapacity = MetricTrendState.HistoryCapacity;

    private readonly bool _showDetailText;
    private readonly MetricTrendState _state;
    private PooledTrendBars? _activeBarsLease;
    private IReadOnlyList<TrendBarViewModel> _bars = Array.Empty<TrendBarViewModel>();

    private string _caption = string.Empty;
    private string _currentValueText = "-";
    private string _detailText = string.Empty;
    private string _meanValueText = "-";
    private string _medianValueText = "-";
    private string _minimumValueText = "-";
    private string _peakValueText = "-";
    private string _percentile95ValueText = "-";
    private string _percentile99ValueText = "-";
    private string _scaleText = string.Empty;
    private string _sampleCountText = "n = 0";
    private string _standardDeviationValueText = "-";
    private string _windowBudgetText = string.Empty;

    public MetricTrendViewModel(
        string title,
        string unitSuffix,
        string emptyCaption,
        string sampleLabelPlural,
        double minScale,
        bool showDetailText = true,
        TrendBarSeverityProfile severityProfile = TrendBarSeverityProfile.RelativeScale
    )
    {
        Title = title;
        _showDetailText = showDetailText;
        _state = new MetricTrendState(
            unitSuffix,
            emptyCaption,
            sampleLabelPlural,
            minScale,
            showDetailText,
            severityProfile
        );
        ApplySnapshot(_state.CreateDisplaySnapshot(showDetailText ? emptyCaption : string.Empty));
    }

    public string Title { get; }

    public IReadOnlyList<TrendBarViewModel> Bars
    {
        get => _bars;
        private set => SetProperty(ref _bars, value);
    }

    public string Caption
    {
        get => _caption;
        private set => SetProperty(ref _caption, value);
    }

    public string DetailText
    {
        get => _detailText;
        private set => SetProperty(ref _detailText, value);
    }

    public bool ShowDetailText => _showDetailText;

    public string CurrentValueText
    {
        get => _currentValueText;
        private set => SetProperty(ref _currentValueText, value);
    }

    public string MeanValueText
    {
        get => _meanValueText;
        private set => SetProperty(ref _meanValueText, value);
    }

    public string MedianValueText
    {
        get => _medianValueText;
        private set => SetProperty(ref _medianValueText, value);
    }

    public string MinimumValueText
    {
        get => _minimumValueText;
        private set => SetProperty(ref _minimumValueText, value);
    }

    public string Percentile95ValueText
    {
        get => _percentile95ValueText;
        private set => SetProperty(ref _percentile95ValueText, value);
    }

    public string Percentile99ValueText
    {
        get => _percentile99ValueText;
        private set => SetProperty(ref _percentile99ValueText, value);
    }

    public string PeakValueText
    {
        get => _peakValueText;
        private set => SetProperty(ref _peakValueText, value);
    }

    public string ScaleText
    {
        get => _scaleText;
        private set => SetProperty(ref _scaleText, value);
    }

    public string SampleCountText
    {
        get => _sampleCountText;
        private set => SetProperty(ref _sampleCountText, value);
    }

    public string WindowBudgetText
    {
        get => _windowBudgetText;
        private set => SetProperty(ref _windowBudgetText, value);
    }

    public void CycleWindowBudget()
    {
        ApplySnapshot(_state.CycleWindowBudget(DetailText));
    }

    public void ToggleScaleMode()
    {
        ApplySnapshot(_state.ToggleScaleMode(DetailText));
    }

    public string StandardDeviationValueText
    {
        get => _standardDeviationValueText;
        private set => SetProperty(ref _standardDeviationValueText, value);
    }

    internal void AppendSample(double value)
    {
        _state.AppendSample(value);
    }

    internal MetricTrendSnapshot CreateDisplaySnapshot(string detailText) => _state.CreateDisplaySnapshot(detailText);

    internal MetricTrendSnapshot PrepareNextSample(double value, string detailText) =>
        _state.PrepareNextSample(value, detailText);

    internal void ApplySnapshot(MetricTrendSnapshot snapshot)
    {
        if (!_state.IsCurrentConfiguration(snapshot.ConfigurationVersion))
        {
            snapshot.BarsLease.Dispose();
            return;
        }

        var previousBarsLease = _activeBarsLease;
        Caption = snapshot.Caption;
        DetailText = _showDetailText ? snapshot.DetailText : string.Empty;
        CurrentValueText = snapshot.CurrentValueText;
        MinimumValueText = snapshot.MinimumValueText;
        MeanValueText = snapshot.MeanValueText;
        MedianValueText = snapshot.MedianValueText;
        StandardDeviationValueText = snapshot.StandardDeviationValueText;
        Percentile95ValueText = snapshot.Percentile95ValueText;
        Percentile99ValueText = snapshot.Percentile99ValueText;
        PeakValueText = snapshot.PeakValueText;
        ScaleText = snapshot.ScaleText;
        SampleCountText = snapshot.SampleCountText;
        WindowBudgetText = snapshot.WindowBudgetText;
        _activeBarsLease = snapshot.BarsLease;
        Bars = snapshot.Bars;
        previousBarsLease?.Dispose();
    }

    public void Dispose()
    {
        _activeBarsLease?.Dispose();
        _activeBarsLease = null;
    }
}
