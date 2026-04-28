using System.Diagnostics;
using SystemLatencyMonitor.Contracts;
using SystemLatencyMonitor.UI.ViewModels;

namespace SystemLatencyMonitor.App.Tests;

public sealed class DiagnosisSummaryTrackerTests
{
    [Test]
    public async Task CreateSnapshot_PrefersHighestSeverityWithinWindow()
    {
        var tracker = new DiagnosisSummaryTracker(TimeSpan.FromSeconds(5));
        var warningTimestamp = Stopwatch.GetTimestamp();
        var criticalTimestamp = warningTimestamp + (Stopwatch.Frequency / 2L);

        tracker.Add(new SessionDiagnosis(SessionDiagnosisLevel.Warning, warningTimestamp, "warning"));
        tracker.Add(new SessionDiagnosis(SessionDiagnosisLevel.Critical, criticalTimestamp, "critical"));

        var snapshot = tracker.CreateSnapshot(criticalTimestamp + 1L, "healthy");

        await Assert.That(snapshot.Level).IsEqualTo(SessionDiagnosisLevel.Critical);
        await Assert.That(snapshot.Message).IsEqualTo("critical");
        await Assert.That(snapshot.WindowText).Contains("1 critical spikes and 1 warnings observed.");
    }

    [Test]
    public async Task CreateSnapshot_DropsExpiredDiagnosesAndReturnsHealthy()
    {
        var tracker = new DiagnosisSummaryTracker(TimeSpan.FromSeconds(2));
        var timestamp = Stopwatch.GetTimestamp();
        tracker.Add(new SessionDiagnosis(SessionDiagnosisLevel.Warning, timestamp, "warning"));

        var expiredTimestamp = timestamp + (Stopwatch.Frequency * 3L);
        var snapshot = tracker.CreateSnapshot(expiredTimestamp, "healthy");

        await Assert.That(snapshot.Level).IsEqualTo(SessionDiagnosisLevel.Ok);
        await Assert.That(snapshot.Message).IsEqualTo("healthy");
        await Assert.That(snapshot.WindowText).Contains("no elevated interrupt diagnoses are active");
    }
}
