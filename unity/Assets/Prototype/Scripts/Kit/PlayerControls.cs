using UnityEngine;
using UnityEngine.InputSystem;

// Our own controls, beside the Starter Assets ones (move, look, jump and
// sprint already work on keyboard, mouse and gamepad). Each action lists
// its keyboard/mouse and gamepad bindings in one place; Xbox and
// PlayStation controllers both map to <Gamepad>.
//
//   Casting with the hands (D16, docs/design/unified-casting.md), everywhere (HandPad):
//   Left hand    thrust, throw, sweep    left click, Q, both     LT, LB, both
//   Right hand   thrust, throw, sweep    right click, E, both    RT, RB, both
//                hold to charge, let go to fire; the same gesture on both hands can merge
//   Cancel cast  B                       B / Circle
//   Kit spells   [ ]   (T casts)         d-pad left / right   (up casts)
//   Hands menu                           hold d-pad down      (each stick points its hand at an element, let go attunes: HandsMenu)
//   Spell list   Tab                     (the Esc menu's Spells) (attune, the table, every spell)
//   Dodge roll   Left Ctrl               click the right stick
//   Punch        F                       B / Circle           (empty-handed and not casting: ItemHolder.Punch.cs)
//   Pick up/sit  E (near a thing)        X / Square
//   In an animal's shape any of the cast buttons changes back.
//
//   F2 swaps to the debug layout below, the spell radial's (ElementPad false):
//
//   Cast spell   left mouse    right trigger
//   Spell radial hold Tab      hold left bumper (L1)   (SpellRadialHud: aim with the
//                                                        mouse / right stick, release to pick;
//                                                        a tap swaps to the previous spell)
//   Cancel radial (release     B / Circle (while it's open; otherwise B throws)
//                 in centre)
//   Next spell   E             right bumper (R1)       (in the current element)
//   Prev spell   Q
//   Element      1-8 (opens that element's spells)  d-pad left / right (steps)
//   Zoom camera  mouse wheel   d-pad up / down
//   Reset        R             View / Share button (calls the dragon; held 3 s, rebuilds at once)
//   Esc menu     Esc / M       Start / Options      (MenuControls, the menu's own;
//                                                    M opens it on the Mods page)
//   Pick up/drop E             X / Square
//   Use item     F             Y / Triangle
//   Dodge roll   Left Ctrl     left trigger (L2)       (DodgeRoll; sprint left it for the stick click)
//   Throw item   G or right    B / Circle      (hold to throw harder)
//                mouse
//
// A mode can take the shoulders (ShouldersTaken: golf, while a club is in hand, docs/design/golf-clubs.md): the
// bumpers, the triggers and both mouse buttons stop casting, sweeping, rolling and throwing, and the mode reads
// them with its own actions. Q and E (the hands' throws) go with them; E still picks up and drops. It can take B too
// (BackTaken: golf, while addressing a ball or aiming a hole, when B steps back): the pad's B stops throwing and B,
// pad or key, stops cancelling a cast while it does.
//
// E is the right hand's throw, "next spell" in the debug layout, and "pick up": while an
// item is in reach or in hand (ItemHolder sets ItemInReach), or a seat is (Sitter sets
// SeatInReach), it picks up, drops, sits or stands, and the hand and the spell stay put.
public class PlayerControls : MonoBehaviour
{
    public const string PadPunch = "<Gamepad>/buttonEast", PadInteract = "<Gamepad>/buttonWest";

    public InputAction Cast { get; private set; }
    public InputAction RadialHold { get; private set; }
    public InputAction RadialCancel { get; private set; }
    public InputAction NextSpell { get; private set; }
    public InputAction PickElement { get; private set; }
    public InputAction NextElement { get; private set; }
    public InputAction PrevElement { get; private set; }
    public InputAction Zoom { get; private set; }
    public InputAction Reset { get; private set; }
    public InputAction Interact { get; private set; }
    public InputAction Use { get; private set; }
    public InputAction Punch { get; private set; }
    public InputAction Throw { get; private set; }
    public InputAction Roll { get; private set; }
    public InputAction CancelCast { get; private set; }
    public InputAction DpadNext { get; private set; }
    public InputAction DpadPrevious { get; private set; }
    public InputAction DpadCast { get; private set; }
    public InputAction OpenSpellList { get; private set; }
    public InputAction ThrustLeft { get; private set; }
    public InputAction ThrustRight { get; private set; }
    public InputAction ThrowLeft { get; private set; }
    public InputAction ThrowRight { get; private set; }

    public bool ElementPad
    {
        get => elementPad;
        set
        {
            elementPad = value;
            ApplyPadLayout();
        }
    }

    public bool HandPad
    {
        get => handPad;
        set
        {
            if (handPad == value) return;
            handPad = value;
            ApplyPadLayout();
        }
    }

    public bool OfferPad
    {
        get => offerPad;
        set
        {
            if (offerPad == value) return;
            offerPad = value;
            ApplyPadLayout();
        }
    }

    public bool ShouldersTaken
    {
        get => shouldersTaken;
        set
        {
            if (shouldersTaken == value) return;
            shouldersTaken = value;
            ApplyPadLayout();
        }
    }

    public bool BackTaken
    {
        get => backTaken;
        set
        {
            if (backTaken == value) return;
            backTaken = value;
            ApplyPadLayout();
        }
    }

    public bool ItemInReach { get; set; }

    public bool SeatInReach { get; set; }

    public bool UsingGamepad { get; private set; }

    InputAction[] all;
    InputAction swapLayout;
    bool elementPad = true, handPad, offerPad, shouldersTaken, backTaken;
    (InputAction action, int binding)[] radialOnly, elementOnly, handsTake, kitDpad, shoulders, back;

    void Awake()
    {
        Cast = Button("Cast", "<Mouse>/leftButton", "<Gamepad>/rightTrigger");
        RadialHold = Button("Spell radial", "<Keyboard>/tab", "<Gamepad>/leftShoulder");
        RadialCancel = Button("Cancel spell radial", "<Gamepad>/buttonEast");
        NextSpell = Button("Next spell", "<Keyboard>/e", "<Gamepad>/rightShoulder");
        PickElement = Button("Pick element", "<Keyboard>/1", "<Keyboard>/2", "<Keyboard>/3", "<Keyboard>/4", "<Keyboard>/5", "<Keyboard>/6", "<Keyboard>/7", "<Keyboard>/8");
        NextElement = Button("Next element", "<Gamepad>/dpad/right", "<Keyboard>/q");
        PrevElement = Button("Previous element", "<Gamepad>/dpad/left");
        Reset = Button("Reset", "<Keyboard>/r", "<Gamepad>/select");
        Interact = Button("Pick up or drop", "<Keyboard>/e", PadInteract);
        Use = Button("Use item", "<Keyboard>/f", "<Gamepad>/buttonNorth");
        Punch = Button("Punch", "<Keyboard>/f", PadPunch);
        Throw = Button("Throw item", "<Keyboard>/g", "<Mouse>/rightButton", "<Gamepad>/buttonEast");
        Roll = Button("Dodge roll", "<Keyboard>/leftCtrl", "<Gamepad>/leftTrigger", "<Gamepad>/rightStickPress");
        CancelCast = Button("Cancel cast", "<Keyboard>/b", "<Gamepad>/buttonEast");
        DpadNext = Button("Next d-pad spell", "<Keyboard>/rightBracket", "<Gamepad>/dpad/right");
        DpadPrevious = Button("Previous d-pad spell", "<Keyboard>/leftBracket", "<Gamepad>/dpad/left");
        DpadCast = Button("Cast d-pad spell", "<Keyboard>/t", "<Gamepad>/dpad/up");
        OpenSpellList = Button("Spell list", "<Gamepad>/dpad/down");
        swapLayout = Button("Swap the controls' layout", "<Keyboard>/f2");
        ThrustLeft = Button("Left hand's thrust", "<Mouse>/leftButton", "<Gamepad>/leftTrigger");
        ThrustRight = Button("Right hand's thrust", "<Mouse>/rightButton", "<Gamepad>/rightTrigger");
        ThrowLeft = Button("Left hand's throw", "<Keyboard>/q", "<Gamepad>/leftShoulder");
        ThrowRight = Button("Right hand's throw", "<Keyboard>/e", "<Gamepad>/rightShoulder");

        Zoom = new InputAction("Zoom", InputActionType.Value);
        Zoom.AddBinding("<Mouse>/scroll/y");
        Zoom.AddCompositeBinding("1DAxis")
            .With("Negative", "<Gamepad>/dpad/up")
            .With("Positive", "<Gamepad>/dpad/down");

        all = new[]
        {
            Cast, RadialHold, RadialCancel, NextSpell, PickElement, NextElement, PrevElement, Zoom, Reset, Interact, Use, Punch, Throw, Roll,
            CancelCast, DpadNext, DpadPrevious, DpadCast, OpenSpellList, swapLayout,
            ThrustLeft, ThrustRight, ThrowLeft, ThrowRight,
        };
        foreach (var a in all) a.performed += Track;

        const int ZoomPadUp = 2, ZoomPadDown = 3;
        radialOnly = new[] { (Cast, 1), (RadialHold, 1), (NextSpell, 1), (NextElement, 0), (PrevElement, 0), (Zoom, ZoomPadUp), (Zoom, ZoomPadDown), (Roll, 1) };
        elementOnly = new[]
        {
            (CancelCast, 1), (DpadNext, 1), (DpadPrevious, 1), (DpadCast, 1), (OpenSpellList, 0), (Roll, 2),
        };
        handsTake = new[]
        {
            (Cast, 0), (Throw, 1), (NextSpell, 0), (NextElement, 1),
            (PickElement, 0), (PickElement, 1), (PickElement, 2), (PickElement, 3), (PickElement, 4), (PickElement, 5), (PickElement, 6), (PickElement, 7),
        };
        kitDpad = new[] { (DpadNext, 1), (DpadPrevious, 1), (DpadCast, 1), (OpenSpellList, 0) };
        shoulders = new[]
        {
            (Cast, 0), (Cast, 1), (RadialHold, 1), (NextSpell, 1), (Throw, 1), (Roll, 1),
            (ThrustLeft, 0), (ThrustLeft, 1), (ThrustRight, 0), (ThrustRight, 1), (ThrowLeft, 0), (ThrowLeft, 1), (ThrowRight, 0), (ThrowRight, 1),
        };
        back = new[] { (Throw, 2), (CancelCast, 0), (CancelCast, 1) };
        ApplyPadLayout();
    }

    void ApplyPadLayout()
    {
        Switch(shoulders, true);
        Switch(back, true);
        Switch(radialOnly, !elementPad && !handPad);
        Switch(elementOnly, elementPad || handPad);
        if (offerPad) Switch(kitDpad, false);
        Switch(handsTake, !handPad);
        if (shouldersTaken) Switch(shoulders, false);
        if (backTaken) Switch(back, false);
    }

    static void Switch((InputAction action, int binding)[] bindings, bool on)
    {
        foreach (var (action, binding) in bindings)
        {
            if (on) action.RemoveBindingOverride(binding);
            else action.ApplyBindingOverride(binding, "");
        }
    }

    static InputAction Button(string name, params string[] bindings)
    {
        var action = new InputAction(name, InputActionType.Button);
        foreach (var b in bindings) action.AddBinding(b);
        return action;
    }

    void Track(InputAction.CallbackContext ctx) => UsingGamepad = ctx.control.device is Gamepad;

    void Update()
    {
        if (swapLayout.WasPressedThisFrame())
        {
            ElementPad = !elementPad;
            EventLog.Add(elementPad ? "Controls: casting with the hands" : "Controls: the spell radial (debug)");
        }
        var pad = Gamepad.current;
        if (pad != null && (pad.leftStick.ReadValue().sqrMagnitude > 0.04f || pad.rightStick.ReadValue().sqrMagnitude > 0.04f || pad.buttonSouth.wasPressedThisFrame))
            UsingGamepad = true;
        else if ((Keyboard.current != null && Keyboard.current.anyKey.wasPressedThisFrame) || (Mouse.current != null && Mouse.current.delta.ReadValue().sqrMagnitude > 1f))
            UsingGamepad = false;
    }

    public bool NextSpellPressed() =>
        NextSpell.WasPressedThisFrame() && !((ItemInReach || SeatInReach) && NextSpell.activeControl?.device is Keyboard);

    public bool ThrowRightPressed() =>
        ThrowRight.WasPressedThisFrame() && !((ItemInReach || SeatInReach) && ThrowRight.activeControl?.device is Keyboard);

    public bool AnyCastPressed()
    {
        if (handPad && (ThrustLeft.WasPressedThisFrame() || ThrustRight.WasPressedThisFrame() || ThrowLeft.WasPressedThisFrame() || ThrowRightPressed())) return true;
        return Cast.WasPressedThisFrame() || DpadCast.WasPressedThisFrame();
    }

    public int PickedElement()
    {
        if (!PickElement.WasPressedThisFrame() || PickElement.activeControl == null) return -1;
        return int.TryParse(PickElement.activeControl.name, out int n) ? n - 1 : -1;
    }

    void OnEnable() { foreach (var a in all) a.Enable(); }
    void OnDisable() { foreach (var a in all) a.Disable(); }

    void OnDestroy()
    {
        foreach (var a in all)
        {
            a.performed -= Track;
            a.Dispose();
        }
    }
}
