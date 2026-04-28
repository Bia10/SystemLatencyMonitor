namespace SystemLatencyMonitor.Domain;

public enum InterruptBucket
{
    Below250Us,
    Between250And500Us,
    Between500And999Us,
    Above1000Us,
}

public static class InterruptBuckets
{
    public static InterruptBucket Classify(double microseconds) =>
        microseconds < InterruptThresholds.Warning250Us ? InterruptBucket.Below250Us
        : microseconds < InterruptThresholds.Warning500Us ? InterruptBucket.Between250And500Us
        : microseconds < InterruptThresholds.Warning1000Us ? InterruptBucket.Between500And999Us
        : InterruptBucket.Above1000Us;
}
