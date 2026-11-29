using UnityEngine;

// What holding a club shows (GolfClubPlay.cs): the buttons' hints under the cast bar's place (the club's name in its
// colour, ClubLooks), the shot meter while it fills (drawn like a cast's bar: a dark frame, a gold fill with a bright
// edge, the power and the metres it would go), the aim line on the ground from the addressed ball as far as the shot
// would go, and the hole's marker with its distance in metres while the hole button is held.
public partial class GolfClubPlay
{
    const float HintTop = 0.79f, MeterWidth = 320f, MeterHeight = 16f, EdgeWidth = 3f;
    const float LineLeast = 3f, MarkerSize = 1.4f, LineWidth = 0.12f;

    static readonly Color Shade = new(0f, 0f, 0f, 0.55f), Gold = new(1f, 0.82f, 0.3f), Edge = new(1f, 0.96f, 0.8f);

    GUIStyle hintStyle, meterStyle;
    LineRenderer line;
    Transform marker;
    Material lineMaterial, markerMaterial;

    public string HintLine()
    {
        if (Club == null) return "";
        bool pad = caster != null && caster.controls != null && caster.controls.UsingGamepad;
        string ballKey = pad ? "{RB}" : "Q", shotKey = pad ? "{RT}" : "left click", holeKey = pad ? "{LT}" : "right click", backKey = pad ? "{East}" : "B";
        var mine = Mine;
        bool lift = mine != null && !mine.Moving && !mine.Holed && CellsTo(mine.X, mine.Y) <= ReachCells;
        string text = Now switch
        {
            Stance.Addressing => $"aim with the camera  ·  hold {shotKey}: the shot meter, let go to hit  ·  {backKey} step back",
            Stance.Charging => $"let go of {shotKey} to hit",
            Stance.Aiming => $"let go of {holeKey} to drop your hole  ·  {backKey} stop",
            _ => $"{ballKey} {(lift ? "pick up your ball" : "put your ball down")}  ·  {shotKey} address the ball  ·  hold {holeKey} drop a hole",
        };
        return $"<color={ClubLooks.Hex(ClubKind)}><b>{ClubName}</b></color>   " + (pad ? PadGlyphs.Text(text) : text);
    }

    void OnGUI()
    {
        if (Club == null || !EventLog.HudVisible) return;
        HudScale.Apply();
        hintStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 18, alignment = TextAnchor.MiddleCenter, richText = true };
        meterStyle ??= new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter, richText = true };
        float cx = HudScale.Width / 2f, y = HudScale.Height * HintTop;
        GUI.Label(new Rect(cx - 600f, y, 1200f, 30f), HintLine(), hintStyle);
        if (Now == Stance.Charging) DrawMeter(cx, y - 44f);
        if (Now == Stance.Aiming) Distance(HoleSpot, $"<b>{HoleMetres:0} m</b>");
    }

    void DrawMeter(float cx, float top)
    {
        var frame = new Rect(cx - MeterWidth / 2f, top, MeterWidth, MeterHeight);
        Fill(frame, Shade);
        float fill = (frame.width - 4f) * Meter;
        Fill(new Rect(frame.x + 2f, frame.y + 2f, fill, frame.height - 4f), Gold);
        Fill(new Rect(frame.x + 2f + Mathf.Max(0f, fill - EdgeWidth), frame.y + 2f, Mathf.Min(fill, EdgeWidth), frame.height - 4f), Edge);
        GUI.Label(new Rect(cx - 200f, top - 24f, 400f, 22f), $"<b>{Power}%  ·  {MetresAt(Power):0} m</b>", meterStyle);
    }

    void Distance(Vector3 at, string text)
    {
        var cam = Camera.main;
        if (cam == null) return;
        var screen = cam.WorldToScreenPoint(at + Vector3.up * 1.5f);
        if (screen.z <= 0f) return;
        float s = HudScale.Factor;
        GUI.Label(new Rect(screen.x / s - 60f, (Screen.height - screen.y) / s - 14f, 120f, 28f), text, meterStyle);
    }

    static void Fill(Rect r, Color colour)
    {
        GUI.color = colour;
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void LateUpdate()
    {
        Pose();
        Markers();
    }

    void Markers()
    {
        bool aiming = Club != null && (Now == Stance.Addressing || Now == Stance.Charging);
        bool holing = Club != null && Now == Stance.Aiming;
        if (!aiming && !holing)
        {
            if (line != null) line.enabled = false;
            if (marker != null) marker.gameObject.SetActive(false);
            return;
        }
        MakeMarkers();
        line.enabled = aiming;
        marker.gameObject.SetActive(holing);
        if (aiming)
        {
            var from = Ground(grid.CellCenter(Addressed.x, Addressed.y));
            float metres = Mathf.Max(LineLeast, MetresAt(Now == Stance.Charging ? Power : 1));
            const int Points = 16;
            line.positionCount = Points;
            for (int i = 0; i < Points; i++) line.SetPosition(i, Ground(from + AimFlat * (metres * i / (Points - 1))) + Vector3.up * 0.12f);
        }
        if (holing) marker.position = Ground(HoleSpot) + Vector3.up * 0.05f;
    }

    Vector3 Ground(Vector3 at)
    {
        at.y = grid.GroundAt(at);
        return at;
    }

    void MakeMarkers()
    {
        if (line != null) return;
        lineMaterial = UrpMaterials.NewUnlitParticles("Golf aim", new Color(1f, 0.9f, 0.4f, 0.8f), false);
        markerMaterial = UrpMaterials.NewUnlitParticles("Golf hole marker", new Color(1f, 1f, 1f, 0.6f), false);
        var go = new GameObject("Golf aim line");
        go.transform.SetParent(transform, false);
        line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = lineMaterial;
        line.widthMultiplier = LineWidth;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "Golf hole marker";
        Destroy(ring.GetComponent<Collider>());
        ring.transform.SetParent(transform, false);
        ring.transform.localScale = new Vector3(MarkerSize, 0.02f, MarkerSize);
        ring.GetComponent<Renderer>().sharedMaterial = markerMaterial;
        marker = ring.transform;
    }

    void DropMarkers()
    {
        if (lineMaterial != null) Destroy(lineMaterial);
        if (markerMaterial != null) Destroy(markerMaterial);
    }
}
