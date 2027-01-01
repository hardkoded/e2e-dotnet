// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Xml.Linq;

namespace E2E.Cli.Tests.InitVersions;

/// <summary>.NET-only: upstream reads the packages released with the runner from its <c>package.json</c>; here they are a list.</summary>
public sealed class SiblingPackagesTests
{
    [Fact]
    public void Sibling_packages_are_the_packable_projects()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "E2E.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        var packable = Directory
            .GetFiles(Path.Combine(directory.FullName, "src"), "*.csproj", SearchOption.AllDirectories)
            .Where(file => XDocument.Load(file).Descendants("IsPackable").Any(element => element.Value == "true"))
            .Select(Path.GetFileNameWithoutExtension)
            .Order(StringComparer.Ordinal);

        Assert.Equal(packable, Versions.SiblingPackages.Order(StringComparer.Ordinal));
    }
}
