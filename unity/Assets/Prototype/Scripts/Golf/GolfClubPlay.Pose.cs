using UnityEngine;

// The club in the wizard's hands (GolfClubPlay.cs), after ItemHolder has put it there (it runs at 120, this at 130):
// the grip in the hand and the shaft hanging down and a little ahead; addressing, its head down by the ball; charging,
// swung back and up with the meter; just after a shot, a quick swing through. Only the local wizard's: on other screens
// a club rides in its holder's hand as any item does.
public partial class GolfClubPlay
{
    const float GripBelowHand = 0.45f, BackSwingDegrees = 150f, ThroughSeconds = 0.25f, ThroughDegrees = 110f;

    float swungAt = float.NegativeInfinity;

    void Pose()
    {
        if (Club == null || holder == null || holder.Held == null) return;
        var club = holder.Held.transform;
        var hand = holder.HandPosition;
        var body = caster.transform;
        var down = (-Vector3.up * 0.9f + AimFlat * 0.35f).normalized;
        if (Now == Stance.Addressing || Now == Stance.Charging)
        {
            var at = grid.CellCenter(Addressed.x, Addressed.y);
            at.y = grid.GroundAt(at);
            var toBall = at - hand;
            if (toBall.sqrMagnitude > 0.01f) down = toBall.normalized;
        }
        var side = Vector3.Cross(Vector3.up, AimFlat);
        if (side.sqrMagnitude < 1e-4f) side = body.right;
        float swing = Now == Stance.Charging ? -Meter * BackSwingDegrees : 0f;
        float since = Time.time - swungAt;
        if (since < ThroughSeconds) swing = Mathf.Lerp(-BackSwingDegrees * 0.5f, ThroughDegrees, since / ThroughSeconds);
        down = Quaternion.AngleAxis(swing, side.normalized) * down;
        club.SetPositionAndRotation(hand + down * GripBelowHand, Quaternion.FromToRotation(Vector3.up, -down) * Quaternion.LookRotation(AimFlat));
    }
}
