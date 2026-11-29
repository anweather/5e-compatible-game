using NUnit.Framework;

// The game house's rack slots (RackLayout): the toys sharing a home cell are a set, the sets share the rack from the
// first home cell to the last evenly (an empty cell leaves no gap), and a set's toys share its stretch in their rows' order
// from its +x end (the left, facing the rack).
[Category("Unit")]
public class RackLayoutTests
{
    [Test]
    public void OneToyACellStandsInItsMiddle() =>
        Assert.That(RackLayout.Slots(new[] { -1, 0, 1 }, 1.5f), Is.EqualTo(new[] { -1.5f, 0f, 1.5f }));

    [Test]
    public void AnEmptyCellLeavesNoGap() =>
        Assert.That(RackLayout.Slots(new[] { -1, 0, 2 }, 1.5f), Is.EqualTo(new[] { -1.25f, 0.75f, 2.75f }).Within(1e-5f));

    [Test]
    public void ToysSharingACellShareItEvenlyInOrder()
    {
        var slots = RackLayout.Slots(new[] { 1, -2, 1, 1, -2 }, 1.5f);
        Assert.That(slots, Is.EqualTo(new[] { 1.75f, -1.5f, 0.75f, -0.25f, -3f }).Within(1e-5f));
    }

    [Test]
    public void FourSetsOfThreeCloseUpOverTheAisle()
    {
        var along = new[] { -2, -2, -2, -1, -1, -1, 1, 1, 1, 2, 2, 2 };
        var slots = RackLayout.Slots(along, 1.5f);
        System.Array.Sort(slots);
        for (int i = 1; i < slots.Length; i++) Assert.That(slots[i] - slots[i - 1], Is.EqualTo(0.625f).Within(1e-5f), "evenly, no gap");
        Assert.That(slots[0], Is.EqualTo(-3.4375f).Within(1e-5f));
        Assert.That(RackLayout.SetEdges(along, 1.5f), Is.EqualTo(new[] { -1.875f, 0f, 1.875f }).Within(1e-5f), "a set between each pair of edges");
    }

    [Test]
    public void OneSetHasNoEdges() => Assert.That(RackLayout.SetEdges(new[] { 3, 3 }, 1.5f), Is.Empty);

    [Test]
    public void NoToysNoSlots() => Assert.That(RackLayout.Slots(System.Array.Empty<int>(), 1.5f), Is.Empty);
}
