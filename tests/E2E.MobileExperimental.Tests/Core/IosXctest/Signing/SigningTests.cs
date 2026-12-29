// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Text;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosXctest;
using CoreSigning = E2E.MobileExperimental.Core.IosXctest.Signing;

namespace E2E.MobileExperimental.Tests.Core.IosXctest.Signing;

/// <summary>Upstream's <c>ios_xctest/signing.rs</c> tests.</summary>
public sealed class SigningTests
{
    private const string Phone = "00008150-00AB12CD";
    private const string Team = "E2E_IOS_TEAM_ID";
    private const string BundlePrefix = "E2E_IOS_BUNDLE_PREFIX";
    private const string UpdateProfiles = "E2E_IOS_ALLOW_PROVISIONING_UPDATES";

    private static readonly (string, string)[] Two =
    [
        ("OLDTEAM000", "20240101000000Z"),
        ("NEWTEAM000", "20250101000000Z"),
    ];

    private static CoreSigning Sample() => CoreSigning.New("ABCDE12345", null, false);

    private static string ProfileText(string app, string expires) =>
        $"""
            <?xml version="1.0" encoding="UTF-8"?><plist version="1.0"><dict><key>Name</key><string>iOS Team Profile</string>
            <key>TeamName</key><string>Example</string><key>TeamIdentifier</key><array><string>ABCDE12345</string></array>
            <key>ExpirationDate</key><date>{expires}</date><key>ProvisionedDevices</key><array><string>00008150-00AB12CD</string></array>
            <key>Entitlements</key><dict><key>application-identifier</key><string>ABCDE12345.{app}</string>
            <key>get-task-allow</key><true/></dict></dict></plist>
            """;

    private static byte[] ProfileBytes(string app, string expires) =>
        [
            .. "0\u0082\u00300signed\0"u8,
            .. Encoding.UTF8.GetBytes(ProfileText(app, expires)),
            0,
            0xff,
            .. "signature"u8,
        ];

    private static Profile Parsed(string text) => Profile.Parse(Encoding.UTF8.GetBytes(text))!;

    private static Profile Far() => Parsed(ProfileText("*", "2099-01-01T00:00:00Z"));

    [Fact]
    public void A_profile_is_read_from_inside_its_signature()
    {
        var wildcard = Profile.Parse(ProfileBytes("*", "2099-01-01T00:00:00Z"))!;
        Assert.Equal(("ABCDE12345", "iOS Team Profile"), (wildcard.Team, wildcard.Name));
        Assert.True(wildcard.CoversApp("dev.e2e.abcde12345.runner.xctrunner") && !wildcard.HasExpired());
        Assert.True(wildcard.CoversDevice(Phone) && !wildcard.CoversDevice("00008150-00FFFFFF"));
        var old = Profile.Parse(ProfileBytes("com.example.app", "2020-01-01T00:00:00Z"))!;
        Assert.True(old.HasExpired() && old.CoversApp("com.example.app") && !old.CoversApp("com.example.app.two"));
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(1_577_836_800), old.Expires);
        Assert.Null(Profile.Parse("not a profile"u8));
    }

    [Fact]
    public void The_team_makes_the_bundle_prefix_and_neither_can_carry_a_build_setting()
    {
        Assert.Equal("dev.e2e.abcde12345", Sample().BundlePrefix);
        Assert.Equal("com.example.e2e", CoreSigning.New("ABCDE12345", "com.example.e2e", false).BundlePrefix);
        (string, string?)[] cases =
        [
            ("abc", null),
            ("ABCDE12345", "e2e"),
            ("ABCDE12345", "com.example OTHER=1"),
            ("ABCDE12345", "com..x"),
        ];
        foreach (var (team, prefix) in cases)
        {
            Assert.Equal(DriverErrorCode.InvalidConfig, Fakes.Fails(() => CoreSigning.New(team, prefix, false)).Code);
        }
    }

    private static byte[] Tlv(byte tag, params byte[][] content)
    {
        var all = content.SelectMany(part => part).ToArray();
        byte[] length = all.Length < 0x80 ? [(byte)all.Length] : [0x82, (byte)(all.Length >> 8), (byte)all.Length];
        return [tag, .. length, .. all];
    }

    /// <summary>A certificate as Apple issues one, which the keychain lists under a hash.</summary>
    private static string Certificate(char hash, string team, string issued)
    {
        static byte[] Attribute(byte oid, string value) =>
            Tlv(0x31, Tlv(0x30, Tlv(0x06, [0x55, 0x04, oid]), Tlv(0x0C, Encoding.UTF8.GetBytes(value))));
        static byte[] Name(string unit) =>
            Tlv(
                0x30,
                Attribute(0x03, "Apple Development: Ada (USERID1234)"),
                Attribute(0x0B, unit),
                Attribute(0x0A, "Example")
            );
        var validity = Tlv(0x30, Tlv(0x17, Encoding.ASCII.GetBytes(issued)), Tlv(0x17, "991231235959Z"u8.ToArray()));
        var version = Tlv(0xA0, Tlv(0x02, [2]));
        var serial = Tlv(0x02, Enumerable.Repeat((byte)7, 16).ToArray());
        var algorithm = Tlv(0x30, Tlv(0x06, Enumerable.Repeat((byte)0x2A, 9).ToArray()));
        var signed = Tlv(0x30, version, serial, algorithm, Name("G3"), validity, Name(team), Tlv(0x30, new byte[300]));
        var encoded = Convert.ToBase64String(Tlv(0x30, signed, algorithm, Tlv(0x03, new byte[256])));
        var lines = string.Join('\n', encoded.Chunk(64).Select(line => new string(line)));
        var digest = new string(hash, 40);
        return $"SHA-256 hash: {digest}{digest}\nSHA-1 hash: {digest}\n-----BEGIN CERTIFICATE-----\n{lines}\n-----END CERTIFICATE-----\n";
    }

    private static string Valid(params (char Hash, string Name)[] names)
    {
        var lines = names.Select(
            (identity, at) => $"  {at + 1}) {new string(identity.Hash, 40)} \"{identity.Name}: Ada (USERID1234)\"\n"
        );
        return $"{string.Concat(lines)}     {names.Length} valid identities found\n";
    }

    [Fact]
    public void An_identity_has_the_team_of_its_certificate_and_not_the_id_in_its_name()
    {
        var certificates = string.Concat(
            Certificate('A', "TEAMAAAAAA", "250102030405Z"),
            Certificate('B', "TEAMBBBBBB", "991231000000Z"),
            Certificate('C', "TEAMCCCCCC", "250102030405Z"),
            Certificate('D', "TEAMDDDDDD", "250102030405Z"),
            // The same one, from a second keychain.
            Certificate('A', "TEAMAAAAAA", "250102030405Z")
        );
        // One that distributes signs no test, and D is not valid.
        var listed = Valid(('A', "Apple Development"), ('B', "iPhone Developer"), ('C', "Apple Distribution"));
        Assert.Equal(
            [
                new E2E.MobileExperimental.Core.IosXctest.Identity("TEAMAAAAAA", "20250102030405Z"),
                new E2E.MobileExperimental.Core.IosXctest.Identity("TEAMBBBBBB", "19991231000000Z"),
            ],
            E2E.MobileExperimental.Core.IosXctest.Identity.IdentitiesIn(listed, certificates)
        );
        Assert.Empty(E2E.MobileExperimental.Core.IosXctest.Identity.IdentitiesIn(Valid(), certificates));
        Assert.Empty(
            E2E.MobileExperimental.Core.IosXctest.Identity.IdentitiesIn(
                listed,
                "SHA-1 hash: AAAA\n-----BEGIN CERTIFICATE-----\n!\n-----END CERTIFICATE-----"
            )
        );
        byte[][] cuts =
        [
            [],
            [0x30],
            [0x30, 0x84, 0xFF, 0xFF, 0xFF, 0xFF],
            [0x30, 0x02, 0x30, 0x00],
        ];
        foreach (var cut in cuts)
        {
            Assert.Null(E2E.MobileExperimental.Core.IosXctest.Identity.Parse(cut));
        }
    }

    private sealed class Fake : IKeys
    {
        public (string Name, string Value)[] Variables { get; init; } = [];

        /// <summary>Each team, and when its certificate was issued.</summary>
        public (string Team, string Issued)[] Teams { get; init; } = [];

        public IReadOnlyList<Profile> Known { get; init; } = [];

        public string? Variable(string name) =>
            Variables.Where(known => known.Name == name).Select(known => known.Value).FirstOrDefault();

        public IReadOnlyList<E2E.MobileExperimental.Core.IosXctest.Identity> Identities() =>
            Teams.Select(team => new E2E.MobileExperimental.Core.IosXctest.Identity(team.Team, team.Issued)).ToList();

        public IReadOnlyList<Profile> Profiles() => Known;
    }

    private static Profile ProfileOf(string team, string appId, string[]? devices) =>
        Far() with
        {
            Team = team,
            AppId = appId,
            Devices = devices,
        };

    [Fact]
    public void The_team_whose_profile_fits_the_phone_signs()
    {
        var expired = ProfileOf("OLDTEAM000", "*", [Phone]) with { Expires = DateTime.UnixEpoch };
        static Profile OtherPhone() => ProfileOf("NEWTEAM000", "*", ["00008150-00FFFFFF"]);
        (string Why, Profile[] Profiles, string Team)[] cases =
        [
            ("the newest certificate decides with no profiles", [], "NEWTEAM000"),
            (
                "a profile lists the phone",
                [OtherPhone(), ProfileOf("OLDTEAM000", "com.example.app", [Phone])],
                "OLDTEAM000"
            ),
            ("a profile covers every phone", [OtherPhone(), ProfileOf("OLDTEAM000", "*", null)], "OLDTEAM000"),
            (
                "a listed phone goes first",
                [ProfileOf("NEWTEAM000", "*", null), ProfileOf("OLDTEAM000", "*", [Phone])],
                "OLDTEAM000"
            ),
            (
                "of two that list it, the one that covers the runner",
                [
                    ProfileOf("NEWTEAM000", "com.example.app", [Phone]),
                    ProfileOf("OLDTEAM000", "dev.e2e.oldteam000.*", [Phone]),
                ],
                "OLDTEAM000"
            ),
            ("equals", [ProfileOf("NEWTEAM000", "*", [Phone]), ProfileOf("OLDTEAM000", "*", [Phone])], "NEWTEAM000"),
            ("an expired one counts for nothing", [expired], "NEWTEAM000"),
            (
                "so does one for ad hoc builds",
                [ProfileOf("OLDTEAM000", "*", [Phone]) with { Develops = false }],
                "NEWTEAM000"
            ),
            ("so does one of a team with no certificate", [ProfileOf("NOCERT0000", "*", [Phone])], "NEWTEAM000"),
        ];
        foreach (var (why, profiles, team) in cases)
        {
            var signing = CoreSigning.Resolve(Phone, new Fake { Teams = Two, Known = profiles });
            Assert.True((signing.Team, signing.UpdateProfiles) == (team, false), why);
        }

        // The same team twice, after a certificate was renewed.
        var renewed = new Fake { Teams = [("OLDTEAM000", "1"), ("OLDTEAM000", "2")], Known = [OtherPhone()] };
        Assert.Equal("dev.e2e.oldteam000", CoreSigning.Resolve(Phone, renewed).BundlePrefix);
    }

    [Fact]
    public void The_environment_goes_before_the_keychain()
    {
        var keys = new Fake
        {
            Variables = [(Team, "ENVTEAM000"), (BundlePrefix, "com.example.env"), (UpdateProfiles, "true")],
            Teams = Two,
        };
        Assert.Equal(new CoreSigning("ENVTEAM000", "com.example.env", true), CoreSigning.Resolve(Phone, keys));
        static CoreSigning With(string name, string value) =>
            CoreSigning.Resolve(Phone, new Fake { Variables = [(name, value)], Teams = Two });
        // An empty one is not set.
        Assert.Equal("NEWTEAM000", With(Team, "").Team);
        Assert.Equal(
            [true, true, true],
            new[] { ("1", true), ("0", false), ("", false) }.Select(each =>
                With(UpdateProfiles, each.Item1).UpdateProfiles == each.Item2
            )
        );
        foreach (var (name, value) in new[] { (Team, "team"), (BundlePrefix, "com example"), (UpdateProfiles, "yes") })
        {
            var failure = Fakes.Fails(() => With(name, value));
            Assert.Equal(DriverErrorCode.InvalidConfig, failure.Code);
            Assert.True(
                failure.Message.Contains(name, StringComparison.Ordinal)
                    || failure.Hint!.Contains(name, StringComparison.Ordinal)
            );
        }
    }

    [Fact]
    public void A_mac_that_cannot_sign_says_how_to_change_that()
    {
        var live = Far();
        var expired = live with { Team = "OLD0000000", Expires = DateTime.UnixEpoch };
        var failure = Fakes.Fails(() => CoreSigning.Resolve(Phone, new Fake { Known = [live, expired, live] }));
        Assert.Equal(DriverErrorCode.InvalidConfig, failure.Code);
        var hint = failure.Hint!;
        Assert.Contains("Manage Certificates", hint, StringComparison.Ordinal);
        Assert.Contains(Team, hint, StringComparison.Ordinal);
        Assert.EndsWith("this Mac has profiles of ABCDE12345 (Example)", hint, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_a_profile_that_lets_a_debugger_attach_is_for_development()
    {
        var text = ProfileText("*", "2099-01-01T00:00:00Z");
        bool Develops(string allowed) =>
            Parsed(text.Replace("<key>get-task-allow</key><true/>", allowed, StringComparison.Ordinal)).Develops;
        Assert.Equal(
            [true, false, false],
            new[] { "<key>get-task-allow</key><true/>", "<key>get-task-allow</key><false/>", "" }.Select(Develops)
        );
    }

    [Fact]
    public void A_profile_for_the_app_store_covers_no_phone()
    {
        var text = ProfileText("*", "2099-01-01T00:00:00Z");
        bool Without(string devices) =>
            Parsed(
                    text.Replace(
                        "<key>ProvisionedDevices</key><array><string>00008150-00AB12CD</string></array>",
                        devices,
                        StringComparison.Ordinal
                    )
                )
                .CoversDevice(Phone);
        Assert.True(!Without("") && Without("<key>ProvisionsAllDevices</key><true/>"));
    }

    [Fact]
    public void What_xcode_refuses_is_explained()
    {
        (string Log, string Means)[] cases =
        [
            (
                "error: Signing for \"E2EMobileRunner\" requires a development team. Select a development team",
                "no team to sign"
            ),
            (
                "error: No signing certificate \"iOS Development\" found: No \"iOS Development\" signing certificate matching team ID",
                "no development certificate"
            ),
            (
                "error: Failed Registering Bundle Identifier: The app identifier \"dev.e2e.runner\" cannot be registered to your development team because it is not available.",
                "another Apple team owns"
            ),
            (
                "error: No profiles for 'dev.e2e.runner.xctrunner' were found: Xcode couldn\u2019t find any iOS App Development provisioning profiles",
                "no profile"
            ),
            (
                "error: No Account for Team \"ABCDE12345\". Add a new account in Accounts settings",
                "no account of the team"
            ),
            (
                "error: Provisioning profile \"iOS Team\" doesn't include the currently selected device \"Phone\"",
                "includes this device"
            ),
            ("error: Provisioning profile \"iOS Team\" has expired.", "has expired"),
            (
                "The application could not be launched because the Developer App Certificate is not trusted.",
                "does not trust"
            ),
            ("The operation failed because Developer Mode is disabled.", "Developer Mode is off"),
            ("The developer disk image could not be mounted on this device.", "developer disk image"),
            ("Runner encountered an error (Timed out while enabling automation mode.)", "UI automation"),
            ("Unlock iPhone to Continue", "device is locked"),
            (
                "xcodebuild: error: Unable to find a destination matching the provided destination specifier",
                "cannot be reached"
            ),
            ("Runner.app: errSecInternalComponent", "keychain is locked"),
        ];
        foreach (var (log, means) in cases)
        {
            var failure = CoreSigning.Explain(log, Sample());
            Assert.True(failure is not null, $"not explained: {log}");
            Assert.Contains(means, failure.Message, StringComparison.Ordinal);
            Assert.True(failure.Hint is not null, log);
        }

        Assert.Null(CoreSigning.Explain("error: cannot find 'foo' in scope", Sample()));
    }

    [Fact]
    public void Only_a_session_that_may_change_the_account_is_told_to_check_it()
    {
        static string Hint(bool update) =>
            CoreSigning.Explain("No profiles for 'x' were found", Sample() with { UpdateProfiles = update })!.Hint!;
        Assert.StartsWith("set E2E_IOS_ALLOW_PROVISIONING_UPDATES=1", Hint(false), StringComparison.Ordinal);
        Assert.Contains(Team, Hint(false), StringComparison.Ordinal);
        Assert.StartsWith("check that the account", Hint(true), StringComparison.Ordinal);
    }
}
