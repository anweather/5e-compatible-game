using UnityEngine;

// Golf's clubs' colours (docs/design/golf-clubs.md): one per kind, on its grip and the band above its head (ItemBuilder)
// and on its name in the hint line (GolfClubPlay), so a driver, a wedge and a putter can be told apart on the rack, in a
// hand and on the HUD (Hex: lightened a little, as "#rrggbb"). Red, blue and yellow: none of them grass, and each far from the others.
public static class ClubLooks
{
    public static readonly Color DriverColour = new(0.86f, 0.16f, 0.12f), WedgeColour = new(0.12f, 0.42f, 0.92f),
        PutterColour = new(0.98f, 0.76f, 0.1f), Shaft = new(0.5f, 0.52f, 0.56f);

    static readonly Color White = new(1f, 1f, 1f);

    public static Color Of(string kind) => kind switch
    {
        ItemIds.GolfDriver => DriverColour,
        ItemIds.GolfWedge => WedgeColour,
        ItemIds.GolfPutter => PutterColour,
        _ => White,
    };

    public static string Hex(string kind)
    {
        var c = Color.Lerp(Of(kind), White, 0.2f);
        return $"#{Byte(c.r):x2}{Byte(c.g):x2}{Byte(c.b):x2}";
    }

    static int Byte(float v) => System.Math.Clamp((int)System.Math.Round(v * 255f), 0, 255);
}
