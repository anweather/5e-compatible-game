using System.Collections.Generic;
using Chem;
using UnityEngine;
using UnityEngine.InputSystem;

// Golf with a club in hand (docs/design/golf-clubs.md "The button map"): while the local wizard holds an item whose id
// is one of golf's clubs (GolfClubs, sim.json golf.clubs), the shoulder buttons are golf's (PlayerControls.ShouldersTaken)
// and these do:
//
//   Ball      RB / Q             puts your ball down a cell ahead of you, or picks it up when it lies within reach
//   Shot      RT / left click    addresses the ball within reach (yours, or the course's): aim with the camera, a line
//                                showing where it goes; then held fills the shot meter, let go to hit
//   Hole      hold LT / right    runs a marker out ahead (its distance in metres); let go to drop your hole there
//   Back      B (pad) / B        steps back from the ball, or stops the hole's marker
//
// B is golf's only while you address a ball, charge a shot or aim a hole (PlayerControls.BackTaken, held until B is let
// go): then it doesn't throw the club or cancel a cast. Free, B throws the club as it throws any item. LB is unbound.
//
// What it sends are golf's mode commands (GolfCommands) on the "modes" channel: online asked of the host through
// IPeers.RequestMode, which names the player, solo run on this world between ticks. Addressing and the meter change
// nothing shared. The hints, the meter and the markers are GolfClubPlay.Hud.cs; the club's pose in the hands is
// GolfClubPlay.Pose.cs. A grid add-on, so every grid has one; it does nothing on a world without golf.
[RequireComponent(typeof(ChemGrid))]
[GridAddOn(GridStage.Grid, 60)]
[DefaultExecutionOrder(130)]
public partial class GolfClubPlay : MonoBehaviour
{
    public enum Stance { Free, Addressing, Charging, Aiming }

    public const float MeterSeconds = 1.4f, HoleLeastMetres = 3f, HoleMostMetres = 150f, HoleMetresPerSecond = 35f;
    public const int ReachCells = 3, LeaveCells = 6;
    public const string BackPad = "<Gamepad>/buttonEast", BackKey = "<Keyboard>/b";

    static GolfClubPlay instance;

    ChemGrid grid;
    InputAction ball, shot, hole, back;
    readonly Queue<ModeCommand> solo = new();
    SpellCaster caster;
    ItemHolder holder;
    bool took, backing;
    float chargeFrom;

    public static GolfClubPlay InPlay => instance;

    public Stance Now { get; private set; }

    public GolfClub Club { get; private set; }

    public string ClubName { get; private set; }

    public string ClubKind { get; private set; }

    public float Meter { get; private set; }

    public float HoleMetres { get; private set; }

    public (int x, int y) Addressed { get; private set; }

    public Vector3 AimFlat { get; private set; } = Vector3.forward;

    public int Sent { get; private set; }

    public Vector3? AimAt { get; set; }

    public bool ShotHeld { get; set; }

    public bool HoleHeld { get; set; }

    World World => grid.World;

    GolfClubs Clubs => GolfMode.Of(World)?.Clubs;

    string Player => caster != null ? caster.CastPlayer : Peers.Of(grid).Player;

    void Awake()
    {
        instance = this;
        grid = GetComponent<ChemGrid>();
        ball = Button("Golf: ball", "<Gamepad>/rightShoulder", "<Keyboard>/q");
        shot = Button("Golf: shot", "<Gamepad>/rightTrigger", "<Mouse>/leftButton");
        hole = Button("Golf: hole", "<Gamepad>/leftTrigger", "<Mouse>/rightButton");
        back = Button("Golf: back", BackPad, BackKey);
    }

    static InputAction Button(string name, params string[] bindings)
    {
        var action = new InputAction(name, InputActionType.Button);
        foreach (var b in bindings) action.AddBinding(b);
        action.Enable();
        return action;
    }

    void OnDestroy()
    {
        if (instance == this) instance = null;
        foreach (var a in new[] { ball, shot, hole, back }) a?.Dispose();
        Give();
        DropMarkers();
    }

    void Update()
    {
        if (World == null) return;
        Flush();
        Find();
        var clubs = Clubs;
        var held = holder != null ? holder.Held : null;
        Club = held != null && clubs != null && held.Prop != null ? clubs.Club(held.Prop.kind) : null;
        ClubName = Club != null ? held.Name : null;
        ClubKind = Club != null ? held.Prop.kind : null;
        bool paused = PauseMenu.Instance != null && PauseMenu.Instance.Open;
        if (Club == null || paused)
        {
            if (Club == null) Now = Stance.Free;
            Give();
            return;
        }
        if (caster.controls != null)
        {
            caster.controls.ShouldersTaken = true;
            took = true;
        }
        AimFlat = Flat();
        Play();
        if (caster.controls != null) caster.controls.BackTaken = BackTaken;
    }

    public bool BackTaken => Now != Stance.Free || backing;

    void Find()
    {
        var c = WizardHud.TrackedCaster != null ? WizardHud.TrackedCaster : SpellCaster.InPlay;
        if (c == caster) return;
        Give();
        caster = c;
        holder = c != null ? c.GetComponent<ItemHolder>() : null;
    }

    void Give()
    {
        if (!took) return;
        took = false;
        backing = false;
        if (caster == null || caster.controls == null) return;
        caster.controls.ShouldersTaken = false;
        caster.controls.BackTaken = false;
    }

    Vector3 Flat()
    {
        if (AimAt is { } aim && new Vector2(aim.x, aim.z).sqrMagnitude > 1e-6f) return new Vector3(aim.x, 0f, aim.z).normalized;
        var d = Camera.main != null && caster.controls != null ? Aiming.Ray(caster.controls).direction : caster.transform.forward;
        d.y = 0f;
        if (d.sqrMagnitude < 1e-4f) d = caster.transform.forward;
        d.y = 0f;
        return d.sqrMagnitude < 1e-4f ? Vector3.forward : d.normalized;
    }

    void Play()
    {
        if (back.WasPressedThisFrame())
        {
            backing |= Now != Stance.Free;
            Now = Stance.Free;
        }
        else if (backing && !back.IsPressed()) backing = false;
        if (ball.WasPressedThisFrame()) BallButton();
        switch (Now)
        {
            case Stance.Free:
                if (shot.WasPressedThisFrame()) Address();
                else if (hole.WasPressedThisFrame()) StartHole();
                break;
            case Stance.Addressing:
                Addressing();
                break;
            case Stance.Charging:
                Charging();
                break;
            case Stance.Aiming:
                HoleMetres = Mathf.Min(HoleMostMetres, HoleMetres + HoleMetresPerSecond * Time.deltaTime);
                if (!hole.IsPressed() && !HoleHeld) DropHole();
                break;
        }
    }

    void Addressing()
    {
        if (!StillAddressing()) Now = Stance.Free;
        else if (shot.WasPressedThisFrame()) StartCharge();
        else if (hole.WasPressedThisFrame()) StartHole();
    }

    void Charging()
    {
        if (!StillAddressing())
        {
            Now = Stance.Free;
            return;
        }
        Meter = Mathf.Clamp01((Time.time - chargeFrom) / MeterSeconds);
        if (!shot.IsPressed() && !ShotHeld) Shoot();
    }

    public Vector2Int Feet => grid.CellAt(caster.transform.position);

    int CellsTo(int x, int y)
    {
        var at = Feet;
        return Mathf.Max(Mathf.Abs(World.DeltaX(at.x, x)), Mathf.Abs(World.DeltaY(at.y, y)));
    }

    GolfBall Mine => World.Golf()?.BallOf(Player);

    public void PressBall() => BallButton();

    void BallButton()
    {
        Now = Stance.Free;
        var mine = Mine;
        if (mine != null && !mine.Moving && !mine.Holed && CellsTo(mine.X, mine.Y) <= ReachCells)
        {
            Send(GolfCommands.LiftBall(Player));
            return;
        }
        var ahead = grid.CellAt(caster.transform.position + AimFlat * (grid.cellSize * 1.5f));
        Send(GolfCommands.PlaceBall(Player, ahead.x, ahead.y));
    }

    (int x, int y)? BallToAddress()
    {
        var g = World.Golf();
        if (g == null) return null;
        var mine = g.BallOf(Player);
        if (mine != null && !mine.Moving && !mine.Holed && CellsTo(mine.X, mine.Y) <= ReachCells) return (mine.X, mine.Y);
        if (g.InPlay && !g.Moving && CellsTo(g.X, g.Y) <= ReachCells) return (g.X, g.Y);
        return null;
    }

    public bool Address()
    {
        var at = BallToAddress();
        if (at == null)
        {
            EventLog.Add("No ball within reach: put yours down first");
            return false;
        }
        Addressed = at.Value;
        Meter = 0f;
        Now = Stance.Addressing;
        return true;
    }

    bool StillAddressing()
    {
        var g = World.Golf();
        if (g == null) return false;
        var (x, y) = Addressed;
        var mine = g.BallOf(Player);
        bool there = (mine != null && !mine.Holed && mine.X == x && mine.Y == y && !mine.Moving) || (g.InPlay && g.X == x && g.Y == y && !g.Moving);
        return there && CellsTo(x, y) <= LeaveCells;
    }

    public void StartCharge()
    {
        chargeFrom = Time.time;
        Meter = 0f;
        Now = Stance.Charging;
    }

    public int Power => Mathf.Clamp(Mathf.RoundToInt(Meter * (Clubs?.Power ?? 100)), 1, Clubs?.Power ?? 100);

    public (int hx, int hy) Heading
    {
        get
        {
            int hx = Mathf.RoundToInt(AimFlat.x * 1000f), hy = Mathf.RoundToInt(-AimFlat.z * 1000f);
            return hx == 0 && hy == 0 ? (0, -1000) : (hx, hy);
        }
    }

    public void Shoot()
    {
        var (hx, hy) = Heading;
        Send(GolfCommands.Hit(Player, Club.Id, Addressed.x, Addressed.y, hx, hy, Power));
        swungAt = Time.time;
        Now = Stance.Free;
    }

    public float MetresAt(int power)
    {
        if (Club == null || Clubs == null) return 0f;
        var (carry, roll) = Club.At(power, Clubs.Power);
        return (carry + roll) * grid.cellSize;
    }

    void StartHole()
    {
        HoleMetres = HoleLeastMetres;
        Now = Stance.Aiming;
    }

    public Vector3 HoleSpot => caster.transform.position + AimFlat * HoleMetres;

    public void DropHole()
    {
        var at = grid.CellAt(HoleSpot);
        Send(GolfCommands.DropHole(Player, at.x, at.y));
        Now = Stance.Free;
    }

    public void AimHoleAt(float metres)
    {
        HoleMetres = Mathf.Clamp(metres, HoleLeastMetres, HoleMostMetres);
        Now = Stance.Aiming;
    }

    public void StepBack() => Now = Stance.Free;

    public void Send(ModeCommand command)
    {
        Sent++;
        var peers = Peers.Of(grid);
        if (peers.Online())
        {
            peers.RequestMode(command);
            return;
        }
        solo.Enqueue(command);
        Flush();
    }

    void Flush()
    {
        while (solo.Count > 0 && !World.TickInProgress) World.ApplyMode(solo.Dequeue());
    }
}
