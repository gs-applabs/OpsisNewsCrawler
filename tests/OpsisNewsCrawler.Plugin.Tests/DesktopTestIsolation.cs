using System.Runtime.CompilerServices;
using Xunit;

// The WinForms tests share the same Windows desktop, global theme and language,
// registry and plugin registries. Parallel classes can cover each other's HWNDs
// or modify static state while a screen sample or contract assertion is running.
// Core tests remain parallel; only this desktop test assembly is serialized.
[assembly: CollectionBehavior(DisableTestParallelization = true)]

internal static class DesktopTestEnvironment
{
    // A host created by a test must never read the family feed file of the signed-in user (Chronikologio writes it):
    // a bridged feed of the real profile changed what the history page lists.
    [ModuleInitializer]
    internal static void IsolateFamilyFeeds() => Environment.SetEnvironmentVariable(
        "OPSIS_FEEDS_DIR", Path.Combine(Path.GetTempPath(), "opsis-test-feeds-" + Environment.ProcessId));
}
