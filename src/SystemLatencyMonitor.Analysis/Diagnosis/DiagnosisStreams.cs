using R3;
using SystemLatencyMonitor.Domain;

namespace SystemLatencyMonitor.Analysis.Diagnosis;

public static class DiagnosisStreams
{
    public static Observable<DiagnosisEntry> From<TSource>(
        IDiagnosisEvaluator diagnosisEvaluator,
        Observable<TSource> source,
        Func<TSource, DiagnosisInput> createInput
    ) =>
        Observable.Create<
            DiagnosisEntry,
            (
                IDiagnosisEvaluator DiagnosisEvaluator,
                Observable<TSource> Source,
                Func<TSource, DiagnosisInput> CreateInput
            )
        >(
            (DiagnosisEvaluator: diagnosisEvaluator, Source: source, CreateInput: createInput),
            static (observer, state) =>
                state.Source.Subscribe(
                    (Observer: observer, DiagnosisEvaluator: state.DiagnosisEvaluator, CreateInput: state.CreateInput),
                    static (sourceValue, state) =>
                    {
                        var input = state.CreateInput(sourceValue);
                        if (state.DiagnosisEvaluator.TryCreateDiagnosis(input, out var diagnosis))
                        {
                            state.Observer.OnNext(diagnosis);
                        }
                    }
                )
        );
}
