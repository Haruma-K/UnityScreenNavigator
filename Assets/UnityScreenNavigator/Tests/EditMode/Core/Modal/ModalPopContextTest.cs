using NUnit.Framework;

namespace UnityScreenNavigator.Tests.EditMode.Core.Modal
{
    public abstract class ModalPopContextTest
    {
        public sealed class CalculatePopCount : ModalPopContextTest
        {
            [TestCase("lower", 2)]
            public void 指定先がスタックの先頭より下にある_指定先より上にあるモーダルの数を返す(
                string destinationModalId, int expectedPopCount)
            {
                var orderedModalIds = new[] { "bottom", "lower", "upper", "top" };

                var popCount = ModalPopContext.CalculatePopCount(orderedModalIds, destinationModalId);

                Assert.That(popCount, Is.EqualTo(expectedPopCount));
            }
        }
    }
}
