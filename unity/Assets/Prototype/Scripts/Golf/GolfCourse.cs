using System.Collections.Generic;
using System.Text;
using Chem;
using UnityEngine;

// Golf drawn from what the core says (world.Golf(), GolfMode; docs/design/golf-clubs.md): the course's tee, flag,
// hole and ball, every player's own ball (a colour per player) and dropped hole (its flag in the owner's colour), each
// hole with a tall beam you can see from far off, and the HUD's line of strokes. A club-hit ball rises and falls on
// its club's arc (height = loft x 4p(1 - p), p how far through its carry it is). The world starts with the course's ball
// on the tee (ChemGrid.MapWorld), on every machine alike; an act can place a ball and a cup anywhere; a player's ball and
// hole come from the clubs' buttons (GolfClubPlay). A ball going in sets off fireworks over its hole on every machine.
// Presentation only; made by ChemGrid with the first frame of a world with golf in it (ChemGrid.GolfShow), on a child
// of the grid, so a map without a course gets it with the first ball or hole placed.
public partial class GolfCourse : MonoBehaviour
{
    const float BallSize = 0.7f, HoleSize = 1f, TeeSize = 1.3f, PoleTall = 3.2f, FlagLong = 0.9f, FlagHigh = 0.55f;
    const float FlightTop = 2.6f;
    const int NearCells = 16;
    const float HudLineTop = 90f;
    const float FireworksHeight = 6f;
    const float Ease = 14f, SnapMetres = 40f;

    ChemGrid grid;
    Transform ball, teePad, holeMark, pole, flag;
    Beam courseBeam;
    (int, int, int, int) laidAt;
    GUIStyle hudStyle;
    readonly List<Material> materials = new();
    Material white, dark;
    bool wasHoled;

    World World => grid.World;

#if UNITY_EDITOR
    [UnityEditor.InitializeOnLoadMethod]
#endif
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void LayForGrids() => ChemGrid.GolfShow = On;

    public static GolfCourse On(ChemGrid grid)
    {
        var go = new GameObject("Golf course");
        go.transform.SetParent(grid.transform, false);
        var course = go.AddComponent<GolfCourse>();
        course.Lay(grid);
        return course;
    }

    public Vector3 BallAt => ball.position;

    void Lay(ChemGrid on)
    {
        grid = on;
        var g = World.Golf();
        var turf = Keep(UrpMaterials.NewLit("Golf tee", new Color(0.42f, 0.68f, 0.3f), 0.15f));
        dark = Keep(UrpMaterials.NewLit("Golf hole", new Color(0.015f, 0.015f, 0.02f), 0f));
        white = Keep(UrpMaterials.NewLit("Golf ball", new Color(0.93f, 0.93f, 0.9f), 0.55f));
        var red = Keep(UrpMaterials.NewLit("Golf flag", new Color(0.85f, 0.1f, 0.08f), 0.2f));

        teePad = Part(PrimitiveType.Cube, "Tee", new Vector3(TeeSize, 0.08f, TeeSize), turf);
        holeMark = Part(PrimitiveType.Cylinder, "Hole", new Vector3(HoleSize, 0.02f, HoleSize), dark);
        pole = Part(PrimitiveType.Cylinder, "Flag pole", new Vector3(0.07f, PoleTall / 2f, 0.07f), white);
        flag = Part(PrimitiveType.Cube, "Flag", new Vector3(FlagLong, FlagHigh, 0.03f), red);
        ball = Part(PrimitiveType.Sphere, "Golf ball", Vector3.one * BallSize, white);
        courseBeam = new Beam(this, new Color(1f, 0.35f, 0.25f));
        wasHoled = g.Holed;
        Stand(g);
        ball.position = BallSpot(g.Course, g.TeeX, g.TeeY);
    }

    Material Keep(Material m)
    {
        materials.Add(m);
        return m;
    }

    void Stand(GolfState g)
    {
        laidAt = (g.TeeX, g.TeeY, g.HoleX, g.HoleY);
        var tee = Ground(g.TeeX, g.TeeY);
        var hole = Ground(g.HoleX, g.HoleY);
        teePad.position = tee + Vector3.up * 0.03f;
        holeMark.position = hole + Vector3.up * 0.03f;
        pole.position = hole + Vector3.up * (PoleTall / 2f);
        flag.position = hole + new Vector3(FlagLong / 2f, PoleTall - FlagHigh / 2f, 0f);
        teePad.gameObject.SetActive(!g.NoBall);
        holeMark.gameObject.SetActive(!g.NoCup);
        pole.gameObject.SetActive(!g.NoCup);
        flag.gameObject.SetActive(!g.NoCup);
    }

    Vector3 Ground(int x, int y)
    {
        var at = grid.CellCenter(x, y);
        at.y = grid.GroundAt(at);
        return at;
    }

    Vector3 BallSpot(GolfBall b, int x, int y) => Ground(x, y) + Vector3.up * (BallSize / 2f + Height(b));

    // How high a ball is over its cell: a club's arc for a club-hit ball in the air, the old throw's for a nudged one.
    float Height(GolfBall b)
    {
        var body = b.Body;
        if (body.Carry <= 0) return 0f;
        var club = b.Club != null ? GolfMode.Of(World)?.Clubs.Club(b.Club) : null;
        if (club != null && body.CarryFrom > 0)
        {
            float p = 1f - Mathf.Clamp01(body.Carry / (float)body.CarryFrom);
            return club.Loft * grid.stepHeight * 4f * p * (1f - p);
        }
        return FlightTop * Mathf.Sin(Mathf.Clamp01(body.Carry / (World.Rules.Sim.Golf.ThrowCarry * 2f)) * Mathf.PI);
    }

    static void Follow(Transform t, Vector3 to)
    {
        if ((t.position - to).sqrMagnitude > SnapMetres * SnapMetres) t.position = to;
        else t.position = Vector3.Lerp(t.position, to, 1f - Mathf.Exp(-Ease * Time.deltaTime));
    }

    Transform Part(PrimitiveType shape, string name, Vector3 size, Material material)
    {
        var part = GameObject.CreatePrimitive(shape);
        part.name = name;
        part.transform.SetParent(transform, true);
        part.transform.localScale = size;
        Destroy(part.GetComponent<Collider>());
        part.GetComponent<Renderer>().sharedMaterial = material;
        return part.transform;
    }

    void Update()
    {
        var g = World?.Golf();
        if (g == null) return;
        if (laidAt != (g.TeeX, g.TeeY, g.HoleX, g.HoleY)) Stand(g);
        Follow(ball, BallSpot(g.Course, g.X, g.Y));
        ball.gameObject.SetActive(g.InPlay);
        courseBeam.Show(!g.NoCup, Ground(g.HoleX, g.HoleY));
        if (g.Holed && !wasHoled) Holed(ball.position, Ground(g.HoleX, g.HoleY));
        wasHoled = g.Holed;
        DrawPlayers(g);
    }

    static void Holed(Vector3 at, Vector3 hole)
    {
        GameSounds.Play(SoundIds.Splash, at);
        TowerFireworks.Launch(hole + Vector3.up * FireworksHeight);
    }

    public string HudLine()
    {
        var g = World?.Golf();
        if (g == null) return "";
        string players = PlayersLine(g);
        if ((g.NoBall && g.NoCup) || (players.Length > 0 && !NearCourse(g))) return players;
        string course = CourseLine(g);
        return players.Length > 0 ? $"{course}   ·   {players}" : course;
    }

    string CourseLine(GolfState g)
    {
        if (g.Holed) return $"Spell golf: in the hole in {g.Strokes}!";
        if (g.NoCup) return "Spell golf: the ball wants a cup";
        if (g.NoBall) return "Spell golf: the cup wants a ball";
        if (g.Strokes == 0) return "Spell golf: take a club from the game house and hit the ball; a spell only nudges it";
        string strokes = g.Strokes == 1 ? "Spell golf: 1 stroke" : $"Spell golf: {g.Strokes} strokes";
        return World.GolfWaiting(g) ? $"{strokes}. {TriggerDef.PeerOf(g.LastBy)} just played: someone else's shot" : strokes;
    }

    static string PlayersLine(GolfState g)
    {
        if (g.Balls.Count == 0) return "";
        var sb = new StringBuilder();
        foreach (var b in g.Balls)
        {
            if (sb.Length > 0) sb.Append("  ·  ");
            string colour = ColorUtility.ToHtmlStringRGB(ColourOf(b.Owner));
            string strokes = b.Strokes == 1 ? "1 stroke" : $"{b.Strokes} strokes";
            sb.Append($"<color=#{colour}>●</color> {TriggerDef.PeerOf(b.Owner)}: {(b.Holed ? $"in, in {b.Strokes}" : strokes)}");
        }
        return sb.ToString();
    }

    bool Near()
    {
        var g = World?.Golf();
        var wizard = WizardRig.FindLocal();
        if (g == null || wizard == null) return false;
        return g.Balls.Count > 0 || g.Holes.Count > 0 || NearCourse(g);
    }

    bool NearCourse(GolfState g)
    {
        var wizard = WizardRig.FindLocal();
        if (wizard == null || (g.NoBall && g.NoCup)) return false;
        var at = grid.CellAt(wizard.transform.position);
        return at.x >= Mathf.Min(g.TeeX, g.HoleX) - NearCells && at.x <= Mathf.Max(g.TeeX, g.HoleX) + NearCells
            && at.y >= Mathf.Min(g.TeeY, g.HoleY) - NearCells && at.y <= Mathf.Max(g.TeeY, g.HoleY) + NearCells;
    }

    void OnGUI()
    {
        HudScale.Apply();
        if (!EventLog.HudVisible || !Near()) return;
        string line = HudLine();
        if (line.Length == 0) return;
        hudStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 22, alignment = TextAnchor.MiddleCenter, richText = true };
        GUI.Label(new Rect(HudScale.Width / 2f - 600f, HudLineTop, 1200f, 36f), $"<b>{line}</b>", hudStyle);
    }

    void OnDestroy()
    {
        foreach (var material in materials)
            if (material != null) Destroy(material);
    }
}
