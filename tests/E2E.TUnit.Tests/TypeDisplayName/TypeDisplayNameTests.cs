// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

namespace E2E.TUnit.Tests.TypeDisplayName;

/// <summary>
/// .NET-only: the TUnit adapter has no upstream <c>it</c> for the display name of a type, which
/// follows NUnit: a generic type's full name lists each argument with its assembly, so the
/// display name writes each argument by simple name, without its namespace.
/// </summary>
public sealed class TypeDisplayNameTests
{
    [Test]
    public async Task A_non_generic_type_is_written_by_its_full_name()
    {
        await Assert
            .That(E2E.TUnit.TypeDisplayName.GetDisplayName(typeof(Plain)))
            .IsEqualTo("E2E.TUnit.Tests.TypeDisplayName.Plain");
    }

    [Test]
    public async Task A_generic_type_is_written_with_its_arguments_by_simple_name()
    {
        await Assert
            .That(E2E.TUnit.TypeDisplayName.GetDisplayName(typeof(GenericFixture<int>)))
            .IsEqualTo("E2E.TUnit.Tests.TypeDisplayName.GenericFixture<Int32>");
    }

    [Test]
    public async Task A_generic_type_argument_that_is_a_class_is_written_by_its_name()
    {
        await Assert
            .That(E2E.TUnit.TypeDisplayName.GetDisplayName(typeof(GenericFixture<Plain>)))
            .IsEqualTo("E2E.TUnit.Tests.TypeDisplayName.GenericFixture<Plain>");
    }

    [Test]
    public async Task A_generic_type_with_several_arguments_separates_them_with_commas()
    {
        await Assert
            .That(E2E.TUnit.TypeDisplayName.GetDisplayName(typeof(TwoArgumentsFixture<int, string>)))
            .IsEqualTo("E2E.TUnit.Tests.TypeDisplayName.TwoArgumentsFixture<Int32,String>");
    }

    [Test]
    public async Task A_generic_type_of_the_built_in_types_writes_each_argument_by_simple_name()
    {
        await Assert
            .That(E2E.TUnit.TypeDisplayName.GetDisplayName(typeof(List<int>)))
            .IsEqualTo("System.Collections.Generic.List<Int32>");
    }
}

public class Plain { }

public class GenericFixture<T> { }

public class TwoArgumentsFixture<T, U> { }
