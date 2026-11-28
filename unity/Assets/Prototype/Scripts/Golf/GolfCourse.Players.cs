using System.Collections.Generic;
using Chem;
using UnityEngine;

// The players' part of golf's drawing (GolfCourse.cs): each player's own ball, in their colour, and each dropped hole
// with a flag in its owner's colour, and the beam over every hole: a tall glowing column, faint close by and growing
// wider with distance, so it reads as a few pixels wide out to the edge of the view (from 150 m and on).
public partial class GolfCourse
{
    const float BeamTall = 60f, BeamNear = 12f, BeamFar = 60f, BeamNearAlpha = 0.08f, BeamFarAlpha = 0.9f, BeamWidthPerMetre = 0.008f;

    sealed class Shown
    {
        public Transform Sphere;
        public bool Sunk;
    }

    sealed class HoleShown
    {
        public Transform Cup, Stick, Pennant;
        public Beam Beam;
    }

    readonly Dictionary<string, Shown> balls = new();
    readonly Dictionary<string, HoleShown> holes = new();
    readonly HashSet<string> seen = new();
    readonly List<string> gone = new();
    readonly Dictionary<string, Material> colours = new();

    public static Color ColourOf(string player)
    {
        uint h = 2166136261u;
        foreach (char c in player ?? "") h = (h ^ c) * 16777619u;
        return Color.HSVToRGB(h % 360u / 360f, 0.7f, 0.95f);
    }

    public Vector3? BallOf(string player) => player != null && balls.TryGetValue(player, out var s) ? s.Sphere.position : null;

    public int BallsShown => balls.Count;

    public int HolesShown => holes.Count;

    public float BeamWidthOf(string player) => player != null && holes.TryGetValue(player, out var h) ? h.Beam.Width : 0f;

    Material Colour(string player)
    {
        if (colours.TryGetValue(player, out var m)) return m;
        m = Keep(UrpMaterials.NewLit($"Golf {player}", ColourOf(player), 0.5f, ColourOf(player) * 0.25f));
        colours[player] = m;
        return m;
    }

    void DrawPlayers(GolfState g)
    {
        seen.Clear();
        foreach (var b in g.Balls)
        {
            seen.Add(b.Owner);
            if (!balls.TryGetValue(b.Owner, out var s))
            {
                s = new Shown { Sphere = Part(PrimitiveType.Sphere, $"Golf ball of {b.Owner}", Vector3.one * BallSize, Colour(b.Owner)), Sunk = b.Holed };
                s.Sphere.position = BallSpot(b, b.X, b.Y);
                balls[b.Owner] = s;
            }
            var to = BallSpot(b, b.X, b.Y);
            if (b.Holed) to.y -= BallSize * 0.6f;
            Follow(s.Sphere, to);
            if (b.Holed && !s.Sunk) Holed(s.Sphere.position, Ground(b.X, b.Y));
            s.Sunk = b.Holed;
        }
        Forget(balls, s => Destroy(s.Sphere.gameObject));

        seen.Clear();
        foreach (var h in g.Holes)
        {
            seen.Add(h.Owner);
            if (!holes.TryGetValue(h.Owner, out var s))
            {
                s = new HoleShown
                {
                    Cup = Part(PrimitiveType.Cylinder, $"Hole of {h.Owner}", new Vector3(HoleSize, 0.02f, HoleSize), dark),
                    Stick = Part(PrimitiveType.Cylinder, $"Pole of {h.Owner}", new Vector3(0.07f, PoleTall / 2f, 0.07f), white),
                    Pennant = Part(PrimitiveType.Cube, $"Flag of {h.Owner}", new Vector3(FlagLong, FlagHigh, 0.03f), Colour(h.Owner)),
                    Beam = new Beam(this, ColourOf(h.Owner)),
                };
                holes[h.Owner] = s;
            }
            var at = Ground(h.X, h.Y);
            s.Cup.position = at + Vector3.up * 0.03f;
            s.Stick.position = at + Vector3.up * (PoleTall / 2f);
            s.Pennant.position = at + new Vector3(FlagLong / 2f, PoleTall - FlagHigh / 2f, 0f);
            s.Beam.Show(true, at);
        }
        Forget(holes, s =>
        {
            Destroy(s.Cup.gameObject);
            Destroy(s.Stick.gameObject);
            Destroy(s.Pennant.gameObject);
            s.Beam.Drop();
        });
    }

    void Forget<T>(Dictionary<string, T> shown, System.Action<T> drop)
    {
        gone.Clear();
        foreach (var key in shown.Keys)
            if (!seen.Contains(key)) gone.Add(key);
        foreach (var key in gone)
        {
            drop(shown[key]);
            shown.Remove(key);
        }
    }

    // A hole's beam: an additive column over it, its alpha and width set each frame by how far the camera is.
    sealed class Beam
    {
        readonly Transform column;
        readonly Material glow;
        readonly Color colour;

        public float Width { get; private set; }

        public Beam(GolfCourse on, Color colour)
        {
            this.colour = colour;
            glow = on.Keep(UrpMaterials.NewUnlitParticles("Golf beam", colour, true));
            column = on.Part(PrimitiveType.Cylinder, "Golf beam", new Vector3(0.2f, BeamTall / 2f, 0.2f), glow);
            var renderer = column.GetComponent<Renderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
        }

        public void Show(bool on, Vector3 at)
        {
            column.gameObject.SetActive(on);
            if (!on) return;
            var eye = Camera.main != null ? Camera.main.transform.position : at;
            float metres = Vector3.Distance(eye, at);
            float far = Mathf.InverseLerp(BeamNear, BeamFar, metres);
            Width = Mathf.Max(0.2f, metres * BeamWidthPerMetre);
            column.localScale = new Vector3(Width, BeamTall / 2f, Width);
            column.position = at + Vector3.up * (BeamTall / 2f + PoleTall * 0.5f);
            var c = colour;
            c.a = Mathf.Lerp(BeamNearAlpha, BeamFarAlpha, far);
            glow.SetColor("_BaseColor", c);
        }

        public void Drop() => Object.Destroy(column.gameObject);
    }
}
