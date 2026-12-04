using System.Runtime.CompilerServices;

internal static class TestEnvironment
{
    /// <summary>Points the app's data dir (log, settings) at a temp folder before any test touches it.</summary>
    [ModuleInitializer]
    internal static void Init() =>
        Environment.SetEnvironmentVariable("NPP_DATA_DIR", Path.Combine(Path.GetTempPath(), "npp-tests"));
}
