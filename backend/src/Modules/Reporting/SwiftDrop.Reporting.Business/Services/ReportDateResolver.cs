namespace SwiftDrop.Reporting.Business.Services;

internal interface IReportDateResolver
{
    DateOnly FromUtc(DateTimeOffset timestamp);
}

internal sealed class ReportDateResolver : IReportDateResolver
{
    private static readonly TimeZoneInfo ReportingTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Asia/Colombo");

    public DateOnly FromUtc(DateTimeOffset timestamp) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(timestamp, ReportingTimeZone).DateTime);
}
