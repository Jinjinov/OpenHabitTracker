using OpenHabitTracker.Data;

namespace OpenHabitTracker.UnitTests.Data;

[TestFixture]
public class CustomThemeLimitsTests
{
    [TestCase(null, true)]
    [TestCase("", true)]
    [TestCase(" ", false)]
    [TestCase(".oht-row {}", false)]
    public void IsEmpty_OnlyNoTextAtAll(string? css, bool expected)
    {
        Assert.That(CustomThemeLimits.IsEmpty(css), Is.EqualTo(expected));
    }

    // Counted in UTF-8 bytes, so a check mark counts three.
    [TestCase(1_048_576, 'a', false)]
    [TestCase(1_048_577, 'a', true)]
    [TestCase(349_525, '✓', false)]
    [TestCase(349_526, '✓', true)]
    public void IsTooLarge_OverOneMegabyteOfUtf8(int length, char character, bool expected)
    {
        Assert.That(CustomThemeLimits.IsTooLarge(new string(character, length)), Is.EqualTo(expected));
    }
}
