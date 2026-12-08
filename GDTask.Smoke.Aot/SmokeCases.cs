using GDTaskTesting;

namespace GDTaskSmoke;

/// <summary>
/// The explicit case registry. Deliberately not reflection based: in a native AOT build reflection
/// discovery is the first thing that silently returns zero cases, which would report a green run.
/// </summary>
internal static class SmokeCases
{
    public static readonly TestCaseInfo[] All =
    [
        .. PlayerLoopCases.All,
        .. DelayCases.All,
        .. WhenCases.All,
        .. CancellationCases.All,
        .. ThreadingCases.All,
        .. FactoryCases.All,
    ];
}
