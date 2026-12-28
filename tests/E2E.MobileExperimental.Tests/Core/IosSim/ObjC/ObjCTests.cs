// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using CoreObjC = E2E.MobileExperimental.Core.IosSim.ObjC;

namespace E2E.MobileExperimental.Tests.Core.IosSim.ObjC;

/// <summary>Upstream's <c>ios_sim/objc.rs</c> tests.</summary>
public sealed class ObjCTests
{
    [FactMac]
    public void an_exception_becomes_a_failure_that_names_the_call() =>
        CoreObjC.AutoreleasePool(() =>
        {
            var failure = Fakes.Fails(() => CoreObjC.Guard("reading an empty array", () =>
                {
                    var array = CoreObjC.Send(CoreObjC.Class("NSArray"), "array").Id!;
                    return CoreObjC.Send(array, "objectAtIndex:", 3L).Id is not null;
                }));
            Assert.StartsWith("reading an empty array raised an exception", failure.Message, StringComparison.Ordinal);
            Assert.False(failure.Delivered);
            return true;
        });

    [FactMac]
    public void a_panic_goes_through_a_guard_as_a_panic()
    {
        var caught = Assert.Throws<InvalidOperationException>(() =>
            CoreObjC.Guard<bool>("a read", () => throw new InvalidOperationException("a bug"))
        );
        Assert.Equal("a bug", caught.Message);
    }

    [FactMac]
    public void an_error_is_told_with_its_causes_and_no_repeats() =>
        CoreObjC.AutoreleasePool(() =>
        {
            static Id Make(string text, string reason, Id? cause)
            {
                var pairs = new List<(string, Id)>
                {
                    ("NSLocalizedDescription", CoreObjC.Ns(text)),
                    ("NSLocalizedFailureReason", CoreObjC.Ns(reason)),
                };
                if (cause is not null)
                {
                    pairs.Add(("NSUnderlyingError", cause));
                }

                return CoreObjC
                    .Send(
                        CoreObjC.Class("NSError"),
                        "errorWithDomain:code:userInfo:",
                        CoreObjC.Ns("test"),
                        3L,
                        CoreObjC.Dict([.. pairs])
                    )
                    .Id!;
            }

            var cause = Make("The request was denied.", "found nothing to terminate", null);
            var error = Make("The request was denied.", "", cause);
            Assert.Equal("The request was denied: found nothing to terminate", CoreObjC.ErrorText(error));
            return true;
        });
}
