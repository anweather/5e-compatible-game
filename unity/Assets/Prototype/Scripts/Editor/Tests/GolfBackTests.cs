using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

// Golf's B (docs/design/golf-clubs.md "The button map"): with a club in hand, the pad's B and the B key step back from the
// ball. While golf has them (PlayerControls.BackTaken: addressing, charging or aiming a hole) they don't throw the item in
// hand or cancel a cast; given back, they do again, and taking the shoulders alone leaves B as it was.
public class GolfBackTests
{
    GameObject go;
    PlayerControls controls;

    [SetUp]
    public void Make()
    {
        go = new GameObject("Golf back test");
        controls = go.AddComponent<PlayerControls>();
        typeof(PlayerControls).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(controls, null);
    }

    [TearDown]
    public void Drop() => Object.DestroyImmediate(go);

    static bool Bound(InputAction action, string path) => action.bindings.Any(b => b.path == path && b.effectivePath == path);

    [Test]
    public void GolfsBackIsThePadsBAndTheBKey()
    {
        Assert.That(GolfClubPlay.BackPad, Is.EqualTo("<Gamepad>/buttonEast"));
        Assert.That(GolfClubPlay.BackKey, Is.EqualTo("<Keyboard>/b"));
        Assert.That(Bound(controls.Throw, GolfClubPlay.BackPad), "the pad's B throws what's in hand");
        Assert.That(Bound(controls.CancelCast, GolfClubPlay.BackKey), "the B key cancels a cast");
    }

    [Test]
    public void TakenBDoesntThrowOrCancel()
    {
        controls.ShouldersTaken = true;
        Assert.That(Bound(controls.Throw, GolfClubPlay.BackPad), "a club in hand, free: B still throws it");
        controls.BackTaken = true;
        Assert.That(Bound(controls.Throw, GolfClubPlay.BackPad), Is.False, "addressing: B doesn't throw the club");
        Assert.That(Bound(controls.CancelCast, GolfClubPlay.BackPad), Is.False);
        Assert.That(Bound(controls.CancelCast, GolfClubPlay.BackKey), Is.False);
        Assert.That(Bound(controls.Throw, "<Keyboard>/g"), "G still throws");
        controls.BackTaken = false;
        Assert.That(Bound(controls.Throw, GolfClubPlay.BackPad), "given back, B throws again");
        Assert.That(Bound(controls.CancelCast, GolfClubPlay.BackKey));
        Assert.That(Bound(controls.CancelCast, GolfClubPlay.BackPad), "the hands' layout cancels a cast with the pad's B");
    }

    [Test]
    public void LBIsUnboundWithAClubInHand()
    {
        controls.ShouldersTaken = true;
        var lb = "<Gamepad>/leftShoulder";
        Assert.That(new[] { controls.RadialHold, controls.ThrowLeft }.Any(a => Bound(a, lb)), Is.False);
    }
}
