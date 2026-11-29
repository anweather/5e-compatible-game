using NUnit.Framework;

// The game house's rack slots (RackLayout): a toy's slot is in its home cell's stretch of the rack, and toys sharing a
// cell share it evenly in their rows' order.
[Category("Unit")]
public class RackLayoutTests
{
    [Test]
    public void OneToyACellStandsInItsMiddle() =>
        Assert.That(RackLayout.Slots(new[] { -1, 0, 2 }, 1.5f), Is.EqualTo(new[] { -1.5f, 0f, 3f }));

    [Test]
    public void ToysSharingACellShareItEvenlyInOrder()
    {
        var slots = RackLayout.Slots(new[] { 1, -2, 1, 1, -2 }, 1.5f);
        Assert.That(slots, Is.EqualTo(new[] { 1f, -3.375f, 1.5f, 2f, -2.625f }).Within(1e-5f));
    }

    [Test]
    public void FourSetsOfThreeLeaveTheAisleClear()
    {
        var along = new[] { -2, -2, -2, -1, -1, -1, 1, 1, 1, 2, 2, 2 };
        var slots = RackLayout.Slots(along, 1.5f);
        Assert.That(slots, Has.All.Not.InRange(-0.75f, 0.75f), "the middle cell is the aisle");
        for (int i = 1; i < slots.Length; i++) Assert.That(slots[i], Is.GreaterThan(slots[i - 1]));
        Assert.That(slots[1] - slots[0], Is.EqualTo(0.5f).Within(1e-5f));
    }

    [Test]
    public void NoToysNoSlots() => Assert.That(RackLayout.Slots(System.Array.Empty<int>(), 1.5f), Is.Empty);
}
