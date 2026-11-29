using System.Collections;
using System.Linq;
using Chem;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

// The probe's clubs scenario (docs/design/golf-clubs.md, game-house.md), on whatever map the Editor plays (unity/Temp/map:
// the valley, hills-12x10 or scale-12x10): the game house drawn by the spawn with four sets of golf's clubs standing in
// its rack, each racked in its slot; a wedge taken leaves its slot empty and dropped out by the door lies there; a driver
// taken leaves its slot empty and set down on the rack stands in its slot again; then the wizard takes a driver (the shoulders are golf's, the hints say so), puts a ball down, addresses it and steps back
// with B on a virtual pad (the club stays in hand), addresses it again, fills the shot meter and
// drives it far past the old 64-cell cap for one stroke, the drive's way picked so its line is dry, open ground the
// whole way. Then a hole dropped a few cells on, the putter fetched from the rack and the ball putted in; then a new
// ball nudged by Gust of Wind, which moves it without a stroke, and last the pad's B, free, throws the club. Shots with --shots: the house, the rack from the front
// and one set close up, holding the driver with its hints, the meter mid-charge, the ball in flight, the dropped hole's beam from far off.
public class ClubsProbe : ProbeScenario
{
    const int FarCells = 64, LeastDrive = 90, MostDrive = 190, StopsBy = 150, PuttCells = 6, MostPutts = 6, Headings = 24;
    const float FlightSeconds = 25f, TeeOut = 6f;
    const int Sets = 4;

    Gamepad pad;

    GolfClubPlay play;
    ItemHolder holder;

    string Me => caster.CastPlayer;

    bool going;
    GolfBall ball;
    Vector3 aim;

    protected override IEnumerator Run()
    {
        going = true;
        yield return House();
        if (going) yield return Drive();
        if (going) yield return Putt();
        if (going) yield return Nudge();
        if (going) yield return PadThrows();
    }

    protected override void OnDestroy()
    {
        if (pad != null) InputSystem.RemoveDevice(pad);
        base.OnDestroy();
    }

    bool Stop(bool when)
    {
        if (when) going = false;
        return !when;
    }

    IEnumerator House()
    {
        Metric("map_" + ChemGrid.MapId, 1);
        EventLog.HudVisible = true;
        var house = GameHouse.InPlay;
        play = GolfClubPlay.InPlay;
        holder = caster.GetComponent<ItemHolder>();
        Check("golf_is_played_here", GolfMode.Of(World) != null, ChemGrid.MapId);
        Check("the_game_house_stands", house != null, $"no \"{GameHouse.Key}\" in {ChemGrid.MapId}'s map.json?");
        Check("the_clubs_play", play != null && holder != null, "GolfClubPlay, ItemHolder");
        if (!Stop(house == null || play == null || holder == null)) yield break;
        var spawn = grid.PlayerStart;
        Metric("house_from_spawn_cells", Mathf.Max(Mathf.Abs(World.DeltaX(spawn.x, house.Cell.x)), Mathf.Abs(World.DeltaY(spawn.y, house.Cell.y))));
        var front = house.Front;
        Teleport(new Vector3(front.x, grid.GroundAt(front) + 0.05f, front.z));
        yield return Wait(1.5f);
        var file = GameHouse.Read(ChemGrid.Folders.World);
        var onRack = Carryable.All.Where(c => c.Prop != null && OnRack(file, c)).Select(c => c.Prop.kind).ToList();
        Check("the_rack_has_four_sets", new[] { ItemIds.GolfDriver, ItemIds.GolfWedge, ItemIds.GolfPutter }.All(k => onRack.Count(r => r == k) == Sets), string.Join(", ", onRack));
        var shed = grid.CellCenter(house.Cell.x, house.Cell.y);
        shed.y = grid.GroundAt(shed);
        Cut(front + (front - shed).normalized * 7f + Vector3.up * 3.5f, shed + Vector3.up * 1.2f);
        yield return Wait(0.4f);
        Shot("house");
        yield return null;
        if (!Stop(!Racked(house))) yield break;
        yield return Rack(house, shed, front);

        yield return Take(ItemIds.GolfDriver);
        Check("holding_the_driver", play.Club?.Id == ItemIds.GolfDriver, holder.Held != null ? holder.Held.Prop.kind : "nothing");
        Check("the_shoulders_are_golfs", caster.controls != null && caster.controls.ShouldersTaken);
        Check("the_hints_say_so", play.HintLine().Contains("put your ball down"), play.HintLine());
        Stop(play.Club == null);
    }

    bool Racked(GameHouse house)
    {
        var rack = house.Rack;
        Check("the_rack_is_laid_out", rack != null && rack.Slots.Count == 3 * Sets, rack != null ? $"{rack.Slots.Count} slots" : "no rack");
        if (rack == null) return false;
        var empty = rack.Slots.Where(rack.Empty).Select(s => s.Id.ToString()).ToList();
        Check("every_club_stands_in_its_slot", empty.Count == 0, "empty: " + string.Join(", ", empty));
        return true;
    }

    IEnumerator Rack(GameHouse house, Vector3 shed, Vector3 front)
    {
        var rack = house.Rack;
        var inward = front - shed;
        inward.y = 0f;
        inward.Normalize();
        yield return LookAtTheRack(shed, front, inward);
        Shot("rack-standing");
        yield return null;
        yield return LookAtASet(rack, shed, inward);
        Shot("rack-set");
        yield return null;

        var wedge = Carryable.All.FirstOrDefault(c => c.Prop != null && c.Prop.kind == ItemIds.GolfWedge && c.Prop.Racked);
        yield return Take(ItemIds.GolfWedge, wedge);
        var wedgeSlot = wedge != null ? rack.Slots.FirstOrDefault(s => s.Id == wedge.Prop.Thing) : null;
        Check("a_taken_wedge_leaves_its_slot_empty", holder.Held == wedge && wedgeSlot != null && rack.Empty(wedgeSlot) && !wedge.Prop.Racked);
        Teleport(new Vector3(front.x, grid.GroundAt(front) + 0.05f, front.z) + inward * 1.5f);
        yield return Wait(0.3f);
        holder.Drop();
        yield return Wait(2.5f);
        Check("dropped_by_the_door_it_lies_there", wedge != null && holder.Held == null && !wedge.Prop.Racked && !rack.OnTheRack(wedge.transform.position),
            wedge != null ? $"{wedge.transform.position}" : "no wedge");

        var driver = Carryable.All.FirstOrDefault(c => c.Prop != null && c.Prop.kind == ItemIds.GolfDriver && c.Prop.Racked);
        var stood = driver != null ? driver.transform.position : Vector3.zero;
        yield return Take(ItemIds.GolfDriver, driver);
        var driverSlot = driver != null ? rack.Slots.FirstOrDefault(s => s.Id == driver.Prop.Thing) : null;
        Check("a_taken_driver_leaves_its_slot_empty", holder.Held == driver && driverSlot != null && rack.Empty(driverSlot) && !driver.Prop.Racked);
        yield return LookAtTheRack(shed, front, inward);
        Shot("rack-standing-two-taken");
        yield return null;
        Teleport(new Vector3(stood.x, grid.GroundAt(stood) + 0.05f, stood.z) + inward * 0.8f);
        yield return Wait(0.2f);
        holder.SetDownAt(stood + inward * 0.3f + Vector3.up * 0.4f);
        float waited = 0f;
        for (; waited < 4f && driver != null && !driver.Prop.Racked; waited += Time.deltaTime) yield return null;
        Metric("racked_after_put_back_s", waited);
        Check("put_back_it_stands_in_its_slot_again", driver != null && driver.Prop.Racked && !rack.Empty(driverSlot) && (driver.transform.position - stood).magnitude < 0.05f,
            driver != null ? $"racked {driver.Prop.Racked}, {(driver.transform.position - stood).magnitude:0.000} m from where it stood" : "no driver");
    }

    IEnumerator LookAtTheRack(Vector3 shed, Vector3 front, Vector3 inward)
    {
        var aside = front + Vector3.Cross(Vector3.up, inward) * 5f;
        Teleport(new Vector3(aside.x, grid.GroundAt(aside) + 0.05f, aside.z));
        Cut(shed + inward * 4.4f + Vector3.up * 1.5f, shed - inward * 1.8f + Vector3.up * 0.6f);
        yield return Wait(0.4f);
    }

    IEnumerator LookAtASet(ToyRack rack, Vector3 shed, Vector3 inward)
    {
        var right = Vector3.Cross(Vector3.up, inward);
        float along = rack.Slots.Take(3).Average(s => s.Along);
        var set = shed + right * along - inward * (GameHouse.Deep * grid.cellSize / 2f - 0.3f) + Vector3.up * 0.5f;
        Cut(set + inward * 1.9f + right * 1.3f + Vector3.up * 0.7f, set);
        yield return Wait(0.3f);
    }

    IEnumerator PadBack()
    {
        pad ??= InputSystem.AddDevice<Gamepad>("ProbePad");
        Check("addressed_to_step_back", play.Address(), play.Now.ToString());
        yield return null;
        yield return null;
        var controls = caster.controls;
        Check("b_is_golfs_while_addressing", controls != null && controls.BackTaken && play.BackTaken);
        Press(GamepadButton.East);
        yield return null;
        yield return null;
        Check("pad_b_steps_back", play.Now == GolfClubPlay.Stance.Free, play.Now.ToString());
        Check("b_held_stays_golfs", controls != null && controls.BackTaken);
        Press();
        yield return Wait(0.4f);
        Check("pad_b_keeps_the_club", holder.Held != null && holder.Held.Prop.kind == ItemIds.GolfDriver, holder.Held != null ? holder.Held.Prop.kind : "thrown");
        Check("b_given_back", controls != null && !controls.BackTaken);
    }

    IEnumerator PadThrows()
    {
        Check("free_before_the_throw", play.Now == GolfClubPlay.Stance.Free && !caster.controls.BackTaken, play.Now.ToString());
        Press(GamepadButton.East);
        yield return Wait(0.2f);
        Press();
        for (float t = 0f; t < 2f && holder.Held != null; t += Time.deltaTime) yield return null;
        Check("pad_b_free_throws_the_club", holder.Held == null, holder.Held != null ? holder.Held.Prop.kind : "thrown");
    }

    void Press(params GamepadButton[] held)
    {
        if (pad == null) return;
        var state = new GamepadState();
        foreach (var b in held) state = state.WithButton(b);
        InputSystem.QueueStateEvent(pad, state);
    }

    bool OnRack(GameHouse.File file, Carryable c)
    {
        var at = grid.CellAt(c.transform.position);
        return GameHouse.Covers(file, at.x, at.y);
    }

    IEnumerator Drive()
    {
        var house = GameHouse.InPlay;
        var shed = grid.CellCenter(house.Cell.x, house.Cell.y);
        var way = DriveWay(shed);
        Check("a_dry_way_to_drive", way != null, way != null ? $"{way.Value}" : "nothing in the way and dry ground 90 to 150 cells out on no heading: " + whyNot);
        if (!Stop(way == null)) yield break;
        var (hx, hy) = way.Value;
        aim = new Vector3(hx, 0f, -hy).normalized;
        var tee = shed + aim * (grid.cellSize * TeeOut);
        Teleport(new Vector3(tee.x, grid.GroundAt(tee) + 0.05f, tee.z));
        wizard.transform.rotation = Quaternion.LookRotation(aim);
        play.AimAt = aim;
        yield return Wait(0.3f);
        play.PressBall();
        yield return Wait(0.5f);
        ball = World.Golf()?.BallOf(Me);
        Check("ball_down", ball != null, "a player's ball");
        if (!Stop(ball == null)) yield break;
        StandBehind(ball.X, ball.Y, aim);
        Cut(wizard.transform.position - aim * 4f + Vector3.up * 2.2f + Vector3.Cross(Vector3.up, aim) * 1.5f, wizard.transform.position + aim * 6f);
        yield return Wait(0.6f);
        Shot("holding");
        yield return null;

        yield return PadBack();
        Check("addressed", play.Address() && play.Now == GolfClubPlay.Stance.Addressing, play.Now.ToString());
        play.ShotHeld = true;
        play.StartCharge();
        yield return Wait(GolfClubPlay.MeterSeconds * 0.5f);
        Metric("meter_mid", play.Meter);
        Shot("meter");
        yield return Wait(GolfClubPlay.MeterSeconds * 0.6f);
        Check("meter_full", play.Meter >= 0.99f, $"{play.Meter:0.00}");
        int fromX = ball.X, fromY = ball.Y;
        play.ShotHeld = false;
        yield return null;
        yield return null;
        for (float t = 0f; t < 2f && !ball.Moving; t += Time.deltaTime) yield return null;
        Check("it_flies", ball.Moving, $"strokes {ball.Strokes}");
        yield return Watch();
        int cells = Mathf.Max(Mathf.Abs(World.DeltaX(fromX, ball.X)), Mathf.Abs(World.DeltaY(fromY, ball.Y)));
        Metric("drive_cells", cells);
        Metric("drive_from_x", fromX);
        Metric("drive_to_x", ball.X);
        Metric("drive_wrapped", System.Math.Abs(ball.X - fromX) > cells || System.Math.Abs(ball.Y - fromY) > cells ? 1 : 0);
        Metric("drive_m", new Vector2(World.DeltaX(fromX, ball.X), World.DeltaY(fromY, ball.Y)).magnitude * grid.cellSize);
        Check("one_stroke", ball.Strokes == 1, $"{ball.Strokes} strokes");
        Check("it_went_far", cells > FarCells && !ball.Moving, $"{cells} cells, at {ball.X}, {ball.Y}{(ball.Moving ? ", still moving" : "")}");
        Stop(ball.Moving || ball.Strokes != 1);
    }

    IEnumerator Watch()
    {
        var course = grid.GetComponentInChildren<GolfCourse>();
        if (course == null) yield break;
        for (float t = 0f; t < 3f && ball.Body.Carry > ball.Body.CarryFrom / 2; t += Time.deltaTime) yield return null;
        var side = Vector3.Cross(Vector3.up, aim) * 18f;
        if (course.BallOf(Me) is { } inAir)
        {
            Metric("flight_height_m", inAir.y - grid.GroundAt(inAir));
            Cut(inAir - aim * 45f + Vector3.up * 40f + side, inAir + aim * 40f);
            yield return null;
            Shot("flight");
        }
        for (float t = 0f; t < FlightSeconds && ball.Moving; t += Time.deltaTime)
        {
            if (course.BallOf(Me) is { } at) Cut(at - aim * 45f + Vector3.up * 40f + side, at + aim * 40f);
            yield return null;
        }
    }

    IEnumerator Take(string kind, Carryable which = null)
    {
        if (holder.Held != null && holder.Held.Prop.kind == kind) yield break;
        if (holder.Held != null) holder.Drop();
        yield return Wait(0.3f);
        var item = which != null ? which : Carryable.All.FirstOrDefault(c => c.Prop != null && c.Prop.kind == kind && c.Holder == null);
        Check("found_" + kind, item != null);
        if (item == null) yield break;
        var at = item.transform.position;
        var house = GameHouse.InPlay;
        var outward = house != null && item.Prop.Racked ? house.Front - at : Vector3.back;
        outward.y = 0f;
        Teleport(new Vector3(at.x, grid.GroundAt(at) + 0.05f, at.z) + outward.normalized * 0.8f);
        yield return Wait(0.3f);
        holder.PickUp(item);
        for (float t = 0f; t < 2f && holder.Held != item; t += Time.deltaTime) yield return null;
        yield return null;
        yield return null;
    }

    void StandBehind(int x, int y, Vector3 aim)
    {
        var at = grid.CellCenter(x, y) - aim * (grid.cellSize * 1.2f);
        Teleport(new Vector3(at.x, grid.GroundAt(at) + 0.05f, at.z));
        wizard.transform.rotation = Quaternion.LookRotation(aim);
    }

    (int hx, int hy)? DriveWay(Vector3 shed) => DriveWay(shed, true) ?? DriveWay(shed, false);

    (int hx, int hy)? DriveWay(Vector3 shed, bool strict)
    {
        for (int k = 0; k < Headings; k++)
        {
            float a = k * Mathf.PI * 2f / Headings;
            int hx = Mathf.RoundToInt(Mathf.Cos(a) * 1000f), hy = Mathf.RoundToInt(Mathf.Sin(a) * 1000f);
            var tee = grid.CellAt(shed + new Vector3(hx, 0f, -hy).normalized * (grid.cellSize * TeeOut));
            if (Open(tee, hx, hy, strict)) return (hx, hy);
        }
        return null;
    }

    string whyNot = "";

    bool Open(Vector2Int c, int hx, int hy, bool strict)
    {
        if (!strict) whyNot += $" ({hx},{hy}):";
        for (int d = 2; d <= MostDrive; d++)
        {
            int x = World.FoldX(c.x + Mathf.RoundToInt(hx * d / 1000f)), y = World.FoldY(c.y + Mathf.RoundToInt(hy * d / 1000f));
            if (!World.InBounds(x, y)) return Not(strict, $"out {d}");
            var cell = World.At(x, y);
            if (cell == null)
            {
                if (strict) return false;
                continue;
            }
            if (Stops(cell, d, strict)) return Not(strict, $"{cell.T} {d}");
        }
        return true;
    }

    bool Stops(Cell cell, int d, bool strict)
    {
        bool landing = d >= LeastDrive || d <= 4;
        if (d > StopsBy) return World.InWater(cell);
        return World.IsBlocking(cell) || (landing && (World.InWater(cell) || (strict && cell.T == TerrainIds.Tree)));
    }

    bool Not(bool strict, string why)
    {
        if (!strict) whyNot += why;
        return false;
    }

    bool Dry(int x, int y)
    {
        var cell = World.At(x, y);
        return cell != null && !World.IsBlocking(cell) && !World.InWater(cell) && cell.T != TerrainIds.Tree;
    }

    GolfHole hole;

    (int x, int y)? HoleSpot()
    {
        (int x, int y)? best = null;
        float flattest = float.MaxValue, from = Height(ball.X, ball.Y);
        for (int k = 0; k < 8; k++)
        {
            var turn = Quaternion.AngleAxis(k * 45f, Vector3.up) * aim;
            var cell = grid.CellAt(grid.CellCenter(ball.X, ball.Y) + turn * (PuttCells * grid.cellSize));
            float rise = Mathf.Abs(Height(cell.x, cell.y) - from);
            if (!Dry(cell.x, cell.y) || !World.IsActiveAt(cell.x, cell.y) || rise >= flattest) continue;
            flattest = rise;
            best = (cell.x, cell.y);
        }
        Metric("hole_rise_m", best != null ? flattest : -1f);
        return best;
    }

    float Height(int x, int y) => grid.GroundAt(grid.CellCenter(x, y));

    IEnumerator DropTheHole()
    {
        var spot = HoleSpot();
        Check("a_spot_for_the_hole", spot != null);
        if (!Stop(spot == null)) yield break;
        var (hx, hy) = spot.Value;
        StandBehind(ball.X, ball.Y, aim);
        var toHole = grid.CellCenter(hx, hy) - wizard.transform.position;
        play.AimAt = toHole;
        yield return null;
        play.AimHoleAt(new Vector2(toHole.x, toHole.z).magnitude);
        yield return null;
        play.DropHole();
        yield return Wait(0.5f);
        hole = World.Golf()?.HoleOf(Me);
        Check("hole_dropped", hole != null, hole != null ? $"at {hole.X}, {hole.Y}, aimed {hx}, {hy}" : "none");
        if (!Stop(hole == null)) yield break;
        var course = grid.GetComponentInChildren<GolfCourse>();
        Check("hole_drawn", course != null && course.HolesShown >= 1);
        var holeAt = grid.CellCenter(hole.X, hole.Y);
        holeAt.y = grid.GroundAt(holeAt);
        var away = holeAt - aim * 150f;
        away.y = grid.GroundAt(away) + 12f;
        Cut(away, holeAt + Vector3.up * 8f);
        yield return Wait(0.5f);
        Metric("beam_width_at_150m", course != null ? course.BeamWidthOf(Me) : 0f);
        Shot("hole-from-far");
        yield return null;
    }

    IEnumerator Putt()
    {
        yield return DropTheHole();
        if (!going) yield break;
        yield return Take(ItemIds.GolfPutter);
        Check("holding_the_putter", play.Club?.Id == ItemIds.GolfPutter);
        if (!Stop(play.Club == null)) yield break;
        int putts = 0;
        while (!ball.Holed && putts < MostPutts)
        {
            putts++;
            yield return OnePutt();
        }
        Metric("putts", putts);
        Check("putted_in", ball.Holed, $"{putts} putts, ball at {ball.X}, {ball.Y}, hole {hole.X}, {hole.Y}");
        Check("strokes_counted", ball.Strokes == 1 + putts, $"{ball.Strokes} strokes, {putts} putts");
        var course = grid.GetComponentInChildren<GolfCourse>();
        string line = course != null ? course.HudLine() : "";
        Check("hud_counts_the_strokes", line.Contains($"in, in {ball.Strokes}"), line);
    }

    IEnumerator OnePutt()
    {
        int dx = World.DeltaX(ball.X, hole.X), dy = World.DeltaY(ball.Y, hole.Y);
        int d = Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy));
        var way = new Vector3(dx, 0f, -dy).normalized;
        StandBehind(ball.X, ball.Y, way);
        play.AimAt = way;
        yield return Wait(0.3f);
        if (!play.Address()) yield break;
        int power = Mathf.Clamp(Mathf.CeilToInt((d + 3) * 100f / play.Club.Roll) + stuck * 25, 1, 100);
        int x = ball.X, y = ball.Y;
        play.Send(GolfCommands.Hit(Me, play.Club.Id, ball.X, ball.Y, dx * 100, dy * 100, power));
        play.StepBack();
        yield return Wait(0.3f);
        for (float t = 0f; t < 8f && ball.Moving; t += Time.deltaTime) yield return null;
        yield return Wait(0.3f);
        if (ball.X == x && ball.Y == y) stuck++;
    }

    int stuck;

    IEnumerator Nudge()
    {
        play.AimAt = wizard.transform.forward;
        yield return null;
        play.PressBall();
        yield return Wait(0.5f);
        if (World.Golf()?.BallOf(Me) == null)
        {
            play.PressBall();
            yield return Wait(0.5f);
        }
        var fresh = World.Golf()?.BallOf(Me);
        Check("a_new_ball", fresh != null && !fresh.Holed && fresh.Strokes == 0, fresh != null ? $"at {fresh.X}, {fresh.Y}, {fresh.Strokes} strokes" : "none");
        if (fresh == null) yield break;
        int x = fresh.X, y = fresh.Y;
        int dir = 1;
        for (int k = 0; k < 4; k++)
            if (Dry(fresh.X + World.DirX(k) * 4, fresh.Y + World.DirY(k) * 4) && Dry(fresh.X - World.DirX(k), fresh.Y - World.DirY(k)))
            {
                dir = k;
                break;
            }
        PlaceCellAt(fresh.X - World.DirX(dir) * 2, fresh.Y - World.DirY(dir) * 2);
        yield return Wait(0.3f);
        caster.Cast(SpellIds.GustOfWind, fresh.X - World.DirX(dir), fresh.Y - World.DirY(dir), dir, 1);
        for (float t = 0f; t < 3f && fresh.X == x && fresh.Y == y; t += Time.deltaTime) yield return null;
        for (float t = 0f; t < 6f && fresh.Moving; t += Time.deltaTime) yield return null;
        Check("a_spell_nudges_it", fresh.X != x || fresh.Y != y, $"from {x}, {y} to {fresh.X}, {fresh.Y}");
        Check("a_nudge_isnt_a_stroke", fresh.Strokes == 0, $"{fresh.Strokes} strokes");
    }

    void PlaceCellAt(int x, int y)
    {
        var at = grid.CellCenter(x, y);
        Teleport(new Vector3(at.x, grid.GroundAt(at) + 0.05f, at.z));
    }
}
