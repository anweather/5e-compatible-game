using UnityEngine;

// How a toy sits in a game house's rack (docs/design/game-house.md): its prefab's say, read by ToyRack as it lays the
// rack out. Standing (a club: on its foot on the base board, leaning back on the rail between two dividers), in a
// cradle (lying along the rack on a shelf: a bowling ball, a bat) or on a peg (hung from the back wall: a frisbee, a
// hoop). ItemBuilder adds it to a toy's prefab; a toy without one lies in a cradle.
public class RackSeat : MonoBehaviour
{
    public enum Sits
    {
        Standing,
        Cradle,
        Peg,
    }

    public Sits sits = Sits.Cradle;
    [Tooltip("Standing: how far it leans back against the rail, in degrees.")]
    public float lean = 8f;
}
