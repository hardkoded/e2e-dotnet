// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;

namespace E2E.MobileExperimental.Core.IosXctest;

// What signs the runner for a phone, and what Xcode's many refusals mean. Upstream's `ios_xctest/signing.rs`.
//
// A session names no team: the certificates in the keychain and Xcode's own profiles say which one can sign for the phone, and
// the environment can choose another. Nothing here changes an Apple account. Xcode does so only when provisioning updates are
// allowed.

/// <summary>Where the signing comes from. Upstream's <c>Keys</c>.</summary>
internal interface IKeys
{
    string? Variable(string name);

    IReadOnlyList<Identity> Identities();

    IReadOnlyList<Profile> Profiles();
}

internal sealed class ThisMac(Call call) : IKeys
{
    public string? Variable(string name) => Environment.GetEnvironmentVariable(name);

    public IReadOnlyList<Identity> Identities()
    {
        string Security(params string[] arguments)
        {
            var output = Tool.Run(new Command("/usr/bin/security").Args(arguments), call);
            if (output.Ok)
            {
                return output.Text();
            }

            throw new DriverFailureException(
                DriverFailure
                    .Engine($"{call.Label}: the keychain could not be read: {output.Complaint()}")
                    .WithHint($"unlock it, or set {Signing.TeamVariable} to the id of your Apple team")
            );
        }

        var valid = Security("find-identity", "-v", "-p", "codesigning");
        // There may be no certificate at all, which `find-certificate` takes for a failure.
        return Identity.DeveloperHashes(valid).Count == 0
            ? []
            : Identity.IdentitiesIn(valid, Security("find-certificate", "-a", "-Z", "-p"));
    }

    /// <summary>The ones Xcode keeps on this machine.</summary>
    [SlopwatchSuppress("SW003", "As upstream: a folder that cannot be read holds no profile")]
    public IReadOnlyList<Profile> Profiles()
    {
        var home = Environment.GetFolderPath(
            Environment.SpecialFolder.UserProfile,
            Environment.SpecialFolderOption.DoNotVerify
        );
        var profiles = new List<Profile>();
        string[] folders =
        [
            "Library/Developer/Xcode/UserData/Provisioning Profiles",
            "Library/MobileDevice/Provisioning Profiles",
        ];
        foreach (var folder in folders)
        {
            try
            {
                profiles.AddRange(
                    Directory
                        .EnumerateFiles(Path.Combine(home, folder))
                        .Where(path => Path.GetExtension(path) == ".mobileprovision")
                        .Select(Profile.Read)
                        .OfType<Profile>()
                );
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // A folder that is not there, or cannot be read, holds no profile.
            }
        }

        return profiles;
    }
}

/// <summary>A development certificate whose private key is in the keychain.</summary>
/// <param name="Team">The team that it signs for.</param>
/// <param name="Issued">When Apple issued it, as <c>YYYYMMDDHHMMSSZ</c>.</param>
internal sealed record Identity(string Team, string Issued)
{
    /// <summary>
    /// The SHA-1 hashes of the identities that sign for development, out of <c>find-identity -v</c>, which lists no expired
    /// one. The id in their name is the developer's own, and not the team's.
    /// </summary>
    internal static List<string> DeveloperHashes(string valid)
    {
        var hashes = new List<string>();
        foreach (var line in valid.Split('\n'))
        {
            var quote = line.IndexOf(" \"", StringComparison.Ordinal);
            if (quote < 0)
            {
                continue;
            }

            var (before, name) = (line[..quote], line[(quote + 2)..]);
            var hash = before.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            var signs =
                name.StartsWith("Apple Development:", StringComparison.Ordinal)
                || name.StartsWith("iPhone Developer:", StringComparison.Ordinal);
            if (signs && hash?.Length == 40)
            {
                hashes.Add(hash);
            }
        }

        return hashes;
    }

    /// <summary><paramref name="certificates"/> is what <c>find-certificate -a -Z -p</c> prints: the hashes of each certificate, and then the certificate.</summary>
    internal static List<Identity> IdentitiesIn(string valid, string certificates)
    {
        const string Begin = "-----BEGIN CERTIFICATE-----";
        var hashes = DeveloperHashes(valid);
        var found = new List<Identity>();
        foreach (var certificate in certificates.Split("SHA-1 hash: ").Skip(1))
        {
            var first = certificate.Split('\n')[0].Trim();
            var isValid = hashes.Exists(hash => string.Equals(hash, first, StringComparison.OrdinalIgnoreCase));
            var start = certificate.IndexOf(Begin, StringComparison.Ordinal);
            var end =
                start < 0
                    ? -1
                    : certificate.IndexOf("-----END CERTIFICATE-----", start + Begin.Length, StringComparison.Ordinal);
            if (!isValid || end < 0)
            {
                continue;
            }

            var encoded = string.Concat(
                certificate[(start + Begin.Length)..end].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            );
            var der = new byte[encoded.Length];
            if (
                Convert.TryFromBase64String(encoded, der, out var length)
                && Parse(der.AsMemory(0, length)) is { } identity
                && !found.Contains(identity)
            )
            {
                found.Add(identity);
            }
        }

        return found;
    }

    /// <summary>Reads an X.509 certificate, in which Apple puts the team as the subject's organizational unit.</summary>
    internal static Identity? Parse(ReadOnlyMemory<byte> certificate)
    {
        const byte Version = 0xA0;
        const byte UtcTime = 0x17;
        ReadOnlySpan<byte> organizationalUnit = [0x55, 0x04, 0x0B];
        if (First(certificate) is not { } whole || First(whole.Content) is not { } signed)
        {
            return null;
        }

        // The serial number, the algorithm, and the issuer come first.
        var fields = Der(signed.Content)
            .Where(field => field.Tag != Version)
            .Select(field => field.Content)
            .Skip(3)
            .Take(2)
            .ToList();
        if (fields.Count < 2 || First(fields[0]) is not { } from)
        {
            return null;
        }

        var issued = Encoding.UTF8.GetString(from.Content.Span);
        var century =
            from.Tag != UtcTime ? ""
            : string.CompareOrdinal(issued, "5") >= 0 ? "19"
            : "20";
        foreach (var (_, set) in Der(fields[1]))
        {
            foreach (var (_, attribute) in Der(set))
            {
                var parts = Der(attribute).Take(2).ToList();
                if (parts.Count > 0 && parts[0].Content.Span.SequenceEqual(organizationalUnit))
                {
                    if (parts.Count > 1)
                    {
                        return new Identity(Encoding.UTF8.GetString(parts[1].Content.Span), century + issued);
                    }
                }
            }
        }

        return null;
    }

    private static (byte Tag, ReadOnlyMemory<byte> Content)? First(ReadOnlyMemory<byte> bytes)
    {
        foreach (var value in Der(bytes))
        {
            return value;
        }

        return null;
    }

    /// <summary>The values one after another in DER, each with its tag.</summary>
    private static IEnumerable<(byte Tag, ReadOnlyMemory<byte> Content)> Der(ReadOnlyMemory<byte> bytes)
    {
        while (bytes.Length >= 2)
        {
            var tag = bytes.Span[0];
            int length = bytes.Span[1];
            var rest = bytes[2..];
            if (length >= 0x80)
            {
                var digits = length & 0x7f;
                if (digits > 4 || digits > rest.Length)
                {
                    yield break;
                }

                long wide = 0;
                foreach (var digit in rest.Span[..digits])
                {
                    wide = (wide << 8) | digit;
                }

                rest = rest[digits..];
                if (wide > rest.Length)
                {
                    yield break;
                }

                length = (int)wide;
            }

            if (length > rest.Length)
            {
                yield break;
            }

            bytes = rest[length..];
            yield return (tag, rest[..length]);
        }
    }
}

/// <summary>How a runner for a phone is signed.</summary>
/// <param name="Team">The Apple team.</param>
/// <param name="BundlePrefix">The start of the runner's bundle ids. One team alone can own an id, so each team needs its own.</param>
/// <param name="UpdateProfiles">Whether Xcode may change the Apple account.</param>
internal sealed record Signing(string Team, string BundlePrefix, bool UpdateProfiles)
{
    internal const string TeamVariable = "E2E_IOS_TEAM_ID";
    internal const string BundlePrefixVariable = "E2E_IOS_BUNDLE_PREFIX";
    internal const string UpdateProfilesVariable = "E2E_IOS_ALLOW_PROVISIONING_UPDATES";

    public static Signing New(string team, string? bundlePrefix, bool updateProfiles)
    {
        if (team.Length != 10 || !team.All(letter => char.IsAsciiLetterUpper(letter) || char.IsAsciiDigit(letter)))
        {
            throw new DriverFailureException(
                DriverFailure
                    .InvalidConfig($"\"{team}\" is not an Apple team id, which is 10 capital letters and digits")
                    .WithHint($"set {TeamVariable} to the one under Membership details at developer.apple.com/account")
            );
        }

        var prefix = bundlePrefix is null ? DefaultPrefix(team) : ValidPrefix(bundlePrefix);
        return new Signing(team, prefix, updateProfiles);
    }

    /// <summary>Takes what the environment says, and else the team that can sign for the phone.</summary>
    public static Signing Resolve(string? udid, IKeys keys)
    {
        string? Set(string name) => keys.Variable(name) is { Length: > 0 } value ? value : null;
        var prefix = Set(BundlePrefixVariable);
        var updateProfiles = Set(UpdateProfilesVariable) switch
        {
            null or "0" or "false" => false,
            "1" or "true" => true,
            var other => throw new DriverFailureException(
                DriverFailure.InvalidConfig($"{UpdateProfilesVariable} is 1 or true, and not \"{other}\"")
            ),
        };
        var team = Set(TeamVariable) ?? Detect(keys.Identities(), keys.Profiles, prefix, udid);
        return New(team, prefix, updateProfiles);
    }

    /// <summary>The bundle id of the runner on the phone.</summary>
    public string RunnerId() => RunnerId(BundlePrefix);

    public static string RunnerId(string bundlePrefix) => $"{bundlePrefix}.runner.xctrunner";

    /// <summary>Says what a refusal of <c>xcodebuild</c> or <c>devicectl</c> means and what to do about it; null when it is not one of these.</summary>
    public static DriverFailure? Explain(string log, Signing signing)
    {
#pragma warning disable CA1308 // Upstream compares in lower case.
        var plain = log.ToLowerInvariant().Replace('\u2019', '\'');
#pragma warning restore CA1308
        bool Says(params ReadOnlySpan<string> any)
        {
            foreach (var text in any)
            {
                if (plain.Contains(text, StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        var (team, bundlePrefix, updateProfiles) = signing;
        static DriverFailure Device(string message, string hint) => DriverFailure.Engine(message).WithHint(hint);
        static DriverFailure Config(string message, string hint) => DriverFailure.InvalidConfig(message).WithHint(hint);

        if (Says("errsecinternalcomponent", "user interaction is not allowed"))
        {
            return Device(
                "the keychain is locked, so the runner cannot be signed",
                "unlock it: security unlock-keychain ~/Library/Keychains/login.keychain-db"
            );
        }

        if (
            Says(
                "cannot be registered to your development team",
                "failed registering bundle identifier",
                "is not available. please enter a different string"
            )
        )
        {
            return Config(
                $"another Apple team owns the bundle id {bundlePrefix}.runner",
                $"set {BundlePrefixVariable} to one that your team owns"
            );
        }

        if (Says("requires a development team"))
        {
            return Config("the runner has no team to sign it", $"set {TeamVariable}");
        }

        if (Says("no signing certificate", "no signing identity", "no certificate for team"))
        {
            return Config(
                $"this Mac has no development certificate of the team {team}",
                $"create one in Xcode: Settings, Accounts, Manage Certificates, Apple Development; or name another team in {TeamVariable}"
            );
        }

        if (
            Says(
                "doesn't include the currently selected device",
                "doesn't include the device",
                "not registered in your account",
                "device is not registered"
            )
        )
        {
            return Config(
                $"no profile of the team {team} includes this device",
                $"register it at developer.apple.com, set {UpdateProfilesVariable}=1 to let Xcode do so, or name another team in {TeamVariable}"
            );
        }

        if (Says("profile has expired", "provisioning profile is expired", "has expired") && Says("profile"))
        {
            return Config(
                $"the team {team}'s profile has expired",
                $"renew it in Xcode, or set {UpdateProfilesVariable}=1 to let Xcode do so"
            );
        }

        if (Says("no profiles for", "requires a provisioning profile", "no provisioning profile"))
        {
            var hint = updateProfiles
                ? "check that the account in Xcode's settings belongs to the team and may create profiles"
                : $"set {UpdateProfilesVariable}=1 to let Xcode create one in the Apple account, {BundlePrefixVariable} to an app id that a profile covers, or {TeamVariable} to another team";
            return Config($"this Mac has no profile of the team {team} for {signing.RunnerId()}", hint);
        }

        if (Says("no account for team", "no accounts:", "unable to log in with account"))
        {
            return Config(
                $"Xcode has no account of the team {team}",
                $"sign in under Xcode's Settings, Accounts, or name another team in {TeamVariable}"
            );
        }

        if (Says("not been explicitly trusted", "certificate is not trusted", "untrusted developer"))
        {
            return Device(
                "the device does not trust the developer who signed the runner",
                "on the device: Settings, General, VPN & Device Management, then trust the developer"
            );
        }

        if (
            Says(
                "developer mode disabled",
                "developer mode is disabled",
                "developer mode is not enabled",
                "enable developer mode"
            )
        )
        {
            return Device(
                "Developer Mode is off on the device",
                "on the device: Settings, Privacy & Security, Developer Mode, then restart it"
            );
        }

        if (Says("enabling automation mode", "ui automation is not enabled"))
        {
            return Device(
                "the device did not allow UI automation",
                "on the device: Settings, Developer, Enable UI Automation, and keep it unlocked"
            );
        }

        if (Says("developer disk image", "ddiservices", "failed to prepare device for development"))
        {
            return Device(
                "the device has no developer disk image for its iOS version",
                "open Xcode's Devices window with the device connected, or update Xcode"
            );
        }

        if (
            Says(
                "device is locked",
                "because the device was not, or could not be, unlocked",
                "unlock iphone",
                "unlock ipad",
                "kamdmobileimagemounterdevicelocked"
            )
        )
        {
            return DriverFailure
                .Engine("the device is locked")
                .WithHint("unlock it, and turn Auto-Lock off")
                .AsRetryable();
        }

        if (Says("unable to find a destination", "timed out waiting for all destinations", "device is not connected"))
        {
            return DriverFailure
                .Engine("the device cannot be reached")
                .WithHint("connect it with a cable, unlock it, and trust this Mac")
                .AsRetryable();
        }

        return null;
    }

    private static string DefaultPrefix(string team)
    {
#pragma warning disable CA1308 // Upstream writes the id in lower case.
        return $"dev.e2e.{team.ToLowerInvariant()}";
#pragma warning restore CA1308
    }

    /// <summary>The team whose profiles fit the phone best, and among equals the one with the newest certificate.</summary>
    private static string Detect(
        IReadOnlyList<Identity> identities,
        Func<IReadOnlyList<Profile>> profiles,
        string? prefix,
        string? udid
    )
    {
        if (identities.Count == 0)
        {
            throw new DriverFailureException(NoIdentity(profiles()));
        }

        var first = identities[0];
        if (identities.All(identity => identity.Team == first.Team))
        {
            return first.Team;
        }

        var known = profiles();
        // Null sorts below every fit.
        (bool Listed, bool Covers)? Fit(string team)
        {
            var runner = RunnerId(prefix ?? DefaultPrefix(team));
            return known
                .Where(profile => profile.Team == team && !profile.HasExpired())
                .Where(profile => profile.SignsTestsOn(udid))
                .Select(profile => ((bool, bool)?)(profile.Devices is not null, profile.CoversApp(runner)))
                .Max();
        }

        return identities
            .OrderByDescending(identity => Fit(identity.Team))
            .ThenByDescending(identity => identity.Issued, StringComparer.Ordinal)
            .ThenByDescending(identity => identity.Team, StringComparer.Ordinal)
            .First()
            .Team;
    }

    /// <summary>The prefix becomes a build setting and part of a bundle id, so nothing else may be in it.</summary>
    private static string ValidPrefix(string prefix)
    {
        static bool IsPart(string part) =>
            part.Length != 0 && part.All(letter => char.IsAsciiLetterOrDigit(letter) || letter == '-');
        if (prefix.Contains('.') && prefix.Length <= 120 && prefix.Split('.').All(IsPart))
        {
            return prefix;
        }

        throw new DriverFailureException(
            DriverFailure
                .InvalidConfig($"\"{prefix}\" is not the start of a bundle id")
                .WithHint($"set {BundlePrefixVariable} to one such as com.example.e2e")
        );
    }

    /// <summary>The refusal of a phone's session on a Mac that cannot sign, with the teams it has profiles of.</summary>
    private static DriverFailure NoIdentity(IReadOnlyList<Profile> profiles)
    {
        var teams = profiles
            .Where(profile => !profile.HasExpired())
            .Select(profile => $"{profile.Team} ({profile.TeamName})")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();
        var known = teams.Count == 0 ? "" : $"; this Mac has profiles of {string.Join(", ", teams)}";
        return DriverFailure
            .InvalidConfig(
                "an iPhone runs only signed code, and this Mac's keychain has no valid Apple Development certificate"
            )
            .WithHint(
                $"in Xcode's settings, sign in under Accounts, then create one under Manage Certificates; or set {TeamVariable} to a team that Xcode can sign for{known}"
            );
    }
}

internal sealed record Profile
{
    public required string Name { get; init; }

    public required string Team { get; init; }

    public required string TeamName { get; init; }

    /// <summary>The app ids it covers, without the team: <c>dev.e2e.*</c>, or <c>*</c>.</summary>
    public required string AppId { get; init; }

    public required DateTime Expires { get; init; }

    /// <summary>The phones it covers; null for every phone. One for the App Store covers none.</summary>
    public required IReadOnlyList<string>? Devices { get; init; }

    /// <summary>Whether a debugger may attach, as only a development profile allows. An ad hoc one lists phones too, and signs no test.</summary>
    public required bool Develops { get; init; }

    /// <summary>Reads the property list inside the profile's signature.</summary>
    internal static Profile? Parse(ReadOnlySpan<byte> bytes)
    {
        var start = bytes.IndexOf("<?xml"u8);
        var end = bytes.IndexOf("</plist>"u8);
        if (start < 0 || end < start)
        {
            return null;
        }

        if (
            PropertyList.Read(bytes[start..(end + "</plist>"u8.Length)].ToArray())
                is not Dictionary<string, object> plist
            || plist.GetValueOrDefault("TeamIdentifier") is not List<object> teams
            || teams.OfType<string>().FirstOrDefault() is not { } team
            || plist.GetValueOrDefault("Entitlements") is not Dictionary<string, object> entitlements
            || entitlements.GetValueOrDefault("application-identifier") is not string app
            || app.IndexOf('.') is var dot && dot < 0
            || plist.GetValueOrDefault("ExpirationDate") is not DateTime expires
        )
        {
            return null;
        }

        return new Profile
        {
            Name = plist.GetValueOrDefault("Name") as string ?? "",
            TeamName = plist.GetValueOrDefault("TeamName") as string ?? "",
            AppId = app[(dot + 1)..],
            Team = team,
            Expires = expires.Kind == DateTimeKind.Local ? expires.ToUniversalTime() : expires,
            Devices = plist.GetValueOrDefault("ProvisionsAllDevices") is true
                ? null
                : (plist.GetValueOrDefault("ProvisionedDevices") as List<object>)?.OfType<string>().ToList() ?? [],
            Develops = entitlements.GetValueOrDefault("get-task-allow") is true,
        };
    }

    public static Profile? Read(string path)
    {
        try
        {
            return Parse(File.ReadAllBytes(path));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public bool CoversApp(string bundleId) =>
        AppId.EndsWith('*') ? bundleId.StartsWith(AppId[..^1], StringComparison.Ordinal) : AppId == bundleId;

    /// <summary>Whether a test runs with it on the phone, or on any when none is named.</summary>
    public bool SignsTestsOn(string? udid) => Develops && (udid is null || CoversDevice(udid));

    public bool CoversDevice(string udid) =>
        Devices is null || Devices.Any(device => string.Equals(device, udid, StringComparison.OrdinalIgnoreCase));

    public bool HasExpired() => Expires <= DateTime.UtcNow;
}
