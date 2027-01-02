using NUnit.Framework;

namespace UnityScreenNavigator.Tests.EditMode.Core.Page
{
    public abstract class PagePopContextTest
    {
        public sealed class CalculatePopCount : PagePopContextTest
        {
            [TestCase("lower", 2)]
            public void 指定先がスタックの先頭より下にある_指定先より上にあるページの数を返す(
                string destinationPageId, int expectedPopCount)
            {
                var orderedPageIds = new[] { "bottom", "lower", "upper", "top" };

                var popCount = PagePopContext.CalculatePopCount(orderedPageIds, destinationPageId);

                Assert.That(popCount, Is.EqualTo(expectedPopCount));
            }
        }
    }
}
