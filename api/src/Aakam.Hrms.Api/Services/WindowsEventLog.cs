using System.Runtime.Versioning;
using Microsoft.Extensions.Logging.EventLog;

namespace Aakam.Hrms.Api.Services;

/// <summary>When running as the office Windows service, errors go to Event Viewer under "AakamHRMS".</summary>
[SupportedOSPlatform("windows")]
internal static class WindowsEventLog
{
    public const string Source = "AakamHRMS";
    public static void Configure(EventLogSettings settings) => settings.SourceName = Source;
}
