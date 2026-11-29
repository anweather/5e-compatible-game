using NUnit.Framework;
using UnityEngine;

// Golf's clubs' colours (ClubLooks): a colour per kind, far apart and none of them grass, and the HUD's lighter hex.
[Category("Unit")]
public class ClubLooksTests
{
    static readonly string[] Clubs = { ItemIds.GolfDriver, ItemIds.GolfWedge, ItemIds.GolfPutter };

    static float Apart(Color a, Color b) => System.Math.Abs(a.r - b.r) + System.Math.Abs(a.g - b.g) + System.Math.Abs(a.b - b.b);

    [Test]
    public void EachKindHasItsOwnColourFarFromTheOthers()
    {
        for (int i = 0; i < Clubs.Length; i++)
            for (int j = i + 1; j < Clubs.Length; j++)
                Assert.That(Apart(ClubLooks.Of(Clubs[i]), ClubLooks.Of(Clubs[j])), Is.GreaterThan(0.6f), $"{Clubs[i]} and {Clubs[j]}");
    }

    [Test]
    public void NoneIsGreen()
    {
        foreach (var club in Clubs)
        {
            var c = ClubLooks.Of(club);
            Assert.That(c.g, Is.LessThan(System.Math.Max(c.r, c.b)), club);
        }
    }

    [Test]
    public void TheHudsHexIsTheColourLightened()
    {
        Assert.That(ClubLooks.Hex(ItemIds.GolfDriver), Is.EqualTo("#e2544b"));
        Assert.That(ClubLooks.Hex("something-else"), Is.EqualTo("#ffffff"));
    }
}
