namespace SystemLatencyMonitor.Domain.Reactive;

public static class ObservableExtensions
{
    public static IDisposable Subscribe<T>(this IObservable<T> source, Action<T> onNext) =>
        source.Subscribe(new DelegateObserver<T>(onNext, static _ => { }, static () => { }));

    public static IDisposable Subscribe<T>(
        this IObservable<T> source,
        Action<T> onNext,
        Action<Exception> onError,
        Action onCompleted
    ) => source.Subscribe(new DelegateObserver<T>(onNext, onError, onCompleted));

    private sealed class DelegateObserver<T>(Action<T> onNext, Action<Exception> onError, Action onCompleted)
        : IObserver<T>
    {
        public void OnCompleted() => onCompleted();

        public void OnError(Exception error) => onError(error);

        public void OnNext(T value) => onNext(value);
    }
}
