using System.Text.Json;

namespace MobileBenchmark;

/// <summary>
/// Upstream's <c>readLaunchArguments</c> of <c>ControlInventory.tsx</c>: the named launch arguments the app's user defaults hold
/// (<c>-name value</c> lands in their argument domain on iOS), or <see langword="null"/> when none is set. Android has no user
/// defaults to read.
/// </summary>
internal static class LaunchArgumentsReader
{
#if IOS
    private static readonly string[] LaunchArgumentNames = ["e2eQuoted", "e2eFlag", "e2eCount", "e2eList"];

    public static string? Read()
    {
        var defaults = Foundation.NSUserDefaults.StandardUserDefaults;
        var found = new List<string>();
        foreach (var name in LaunchArgumentNames)
        {
            var value = defaults.ValueForKey(new Foundation.NSString(name));
            if (value is null)
            {
                continue;
            }

            found.Add($"{name}={JsonSerializer.Serialize(ToJson(value))}");
        }

        return found.Count == 0 ? null : string.Join(' ', found);
    }

    private static object ToJson(Foundation.NSObject value) =>
        value is Foundation.NSArray array
            ? Foundation.NSArray.FromArray<Foundation.NSObject>(array).Select(ToJson).ToArray()
            : value.ToString() ?? "";
#else
    public static string? Read() => null;
#endif
}
