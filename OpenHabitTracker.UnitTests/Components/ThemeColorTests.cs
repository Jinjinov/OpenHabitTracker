using OpenHabitTracker.Blazor;

namespace OpenHabitTracker.UnitTests.Components;

[TestFixture]
public class ThemeColorTests
{
    // The twelve colors the color picker offers, as an item stores them.
    [TestCase("bg-transparent", "oht-color-transparent")]
    [TestCase("bg-body", "oht-color-body")]
    [TestCase("bg-body-secondary", "oht-color-body-secondary")]
    [TestCase("bg-body-tertiary", "oht-color-body-tertiary")]
    [TestCase("bg-primary-subtle", "oht-color-primary")]
    [TestCase("bg-secondary-subtle", "oht-color-secondary")]
    [TestCase("bg-success-subtle", "oht-color-success")]
    [TestCase("bg-danger-subtle", "oht-color-danger")]
    [TestCase("bg-warning-subtle", "oht-color-warning")]
    [TestCase("bg-info-subtle", "oht-color-info")]
    [TestCase("bg-light-subtle", "oht-color-light")]
    [TestCase("bg-dark-subtle", "oht-color-dark")]
    public void ClassOf_StoredColor_IsItsThemeClass(string color, string expected)
    {
        Assert.That(ThemeColor.ClassOf(color), Is.EqualTo(expected));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("bg-primary")]
    [TestCase("BG-PRIMARY-SUBTLE")]
    public void ClassOf_NoOrUnknownColor_IsEmpty(string? color)
    {
        Assert.That(ThemeColor.ClassOf(color), Is.Empty);
    }
}
