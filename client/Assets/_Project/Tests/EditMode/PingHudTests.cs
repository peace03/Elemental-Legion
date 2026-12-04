using ElementalLegion.Client.UI;
using NUnit.Framework;

namespace ElementalLegion.Client.Tests
{
    /// <summary>핑 문구는 측정값이 없을 때 0ms처럼 실측으로 오해할 값을 쓰지 않는다.</summary>
    public sealed class PingHudTests
    {
        [TestCase(-1, "ping --ms")]
        [TestCase(0, "ping 00ms")]
        [TestCase(7, "ping 07ms")]
        [TestCase(42, "ping 42ms")]
        [TestCase(1234, "ping 1234ms")]
        public void FormatsTheRoundTrip(int milliseconds, string expected) =>
            Assert.That(CombatHud.PingText(milliseconds), Is.EqualTo(expected));
    }
}
