// Copyright 2026 TesterArmy.
// Modified by Dario Kondratiuk.
// SPDX-License-Identifier: Apache-2.0

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using E2E.MobileExperimental.Core;
using E2E.MobileExperimental.Core.IosSim;
using E2E.MobileExperimental.Tests.Core.IosXctest;
using CoreAccessibility = E2E.MobileExperimental.Core.IosSim.Accessibility;
using CoreObjC = E2E.MobileExperimental.Core.IosSim.ObjC;

namespace E2E.MobileExperimental.Tests.Core.IosSim.Accessibility;

/// <summary>Upstream's <c>ios_sim/ax.rs</c> tests.</summary>
public sealed class AccessibilityTests
{
    [FactMac]
    public void a_notification_of_the_simulator_is_not_kept_for_a_main_queue_that_never_runs()
    {
        CoreObjC.Load(CoreAccessibility.Framework);
        CoreAccessibility.DropNotifications();
        var data = Id.Own(CoreObjC.Send(CoreObjC.Class("NSObject"), "new").Object)!;
        try
        {
            var translator = CoreObjC.Send(CoreObjC.Class("AXPTranslator"), "sharedInstance").Id!;
            CoreObjC.AutoreleasePool(() =>
            {
                CoreObjC.Send(translator, "handleNotification:data:associatedObject:", 4UL, data, (nint)0);
                return true;
            });
            Assert.Equal(1UL, CoreObjC.Send(data, "retainCount").ULong);
        }
        finally
        {
            GC.KeepAlive(data);
        }
    }

    [Fact]
    public void only_the_service_of_the_dock_gives_way_to_the_home_screen()
    {
        Assert.True(CoreAccessibility.ServesTheDock("DockFolderViewService"));
        Assert.DoesNotContain(
            new[] { "SpringBoard", "Preferences", "SafariViewService" },
            CoreAccessibility.ServesTheDock
        );
    }

    [FactMac]
    public void an_activation_point_at_zero_is_none_also_in_a_frame_that_starts_there()
    {
        Point? Read(double x, double y)
        {
            var attributes = CoreObjC.Send(CoreObjC.Class("NSMutableDictionary"), "dictionary").Id!;
            CoreObjC.Send(
                attributes,
                "setObject:forKey:",
                ValueRect(new Rect(0.0, 0.0, 100.0, 40.0)),
                CoreObjC.Number(CoreAccessibility.Attribute.Frame)
            );
            CoreObjC.Send(
                attributes,
                "setObject:forKey:",
                ValuePoint(new Point(x, y)),
                CoreObjC.Number(CoreAccessibility.Attribute.ActivationPoint)
            );
            return CoreAccessibility.ReadElement(attributes, 0).Activation;
        }

        Assert.Equal(
            new Point?[] { null, new Point(20.0, 0.0), null },
            new[] { Read(0.0, 0.0), Read(20.0, 0.0), Read(200.0, 0.0) }
        );
    }

    [Fact]
    public void only_the_layer_of_a_drag_may_have_no_tree()
    {
        Assert.True(CoreAccessibility.DrawsDrags("druid"));
        Assert.DoesNotContain(
            new[] { "com.apple.WebKit.WebContent", "WidgetRenderer_Default" },
            CoreAccessibility.DrawsDrags
        );
    }

    [FactMac]
    public void a_method_of_another_shape_is_not_taken_for_the_one_that_gets_notifications()
    {
        CoreObjC.Load(CoreAccessibility.Framework);
        var translator = CoreObjC.Class("AXPTranslator");
        Assert.True(
            CoreAccessibility.TakesANotification(
                CoreObjC.InstanceMethod(translator, "handleNotification:data:associatedObject:")
            )
        );
        var nsObject = CoreObjC.Class("NSObject");
        foreach (
            var name in (string[])["isEqual:", "doesNotRecognizeSelector:", "performSelector:withObject:withObject:"]
        )
        {
            Assert.False(CoreAccessibility.TakesANotification(CoreObjC.InstanceMethod(nsObject, name)), name);
        }
    }

    private static Id ValueRect(Rect rect)
    {
        var bytes = new byte[32];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(0), rect.X);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8), rect.Y);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(16), rect.Width);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(24), rect.Height);
        return Value(bytes, "{CGRect={CGPoint=dd}{CGSize=dd}}");
    }

    private static Id ValuePoint(Point point)
    {
        var bytes = new byte[16];
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(0), point.X);
        BinaryPrimitives.WriteDoubleLittleEndian(bytes.AsSpan(8), point.Y);
        return Value(bytes, "{CGPoint=dd}");
    }

    private static Id Value(byte[] bytes, string type)
    {
        var buffer = Marshal.AllocHGlobal(bytes.Length);
        var name = Marshal.StringToHGlobalAnsi(type);
        try
        {
            Marshal.Copy(bytes, 0, buffer, bytes.Length);
            return CoreObjC.Send(CoreObjC.Class("NSValue"), "valueWithBytes:objCType:", buffer, name).Id!;
        }
        finally
        {
            Marshal.FreeHGlobal(name);
            Marshal.FreeHGlobal(buffer);
        }
    }
}
