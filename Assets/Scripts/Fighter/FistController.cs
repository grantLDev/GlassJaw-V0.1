using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace GlassJaw
{
    /// <summary>
    /// V0.1 — player input layer for the physics fist rig. Left mouse drives the left fist,
    /// right mouse the right, and the two are fully independent: nothing here blocks one fist
    /// because the other is mid-strike, since a left jab thrown while the right is cocking is
    /// ordinary boxing rhythm, not an edge case (02-punch-system.md).
    ///
    /// Deliberately thin. It reads buttons and calls Activate/Release on a FistRig — that is
    /// the whole seam AIController drives through in V0.6, without simulating a mouse.
    ///
    /// Buttons are read straight off Mouse.current rather than through InputSystem_Actions:
    /// the shared asset has a single "Attack" action, and per-fist input plus the raw pointer
    /// delta the next slice needs both want unmediated mouse state anyway.
    /// </summary>
    public class FistController : MonoBehaviour
    {
        [SerializeField] FistRig leftFist;
        [SerializeField] FistRig rightFist;

        public FistRig LeftFist { get { return leftFist; } }
        public FistRig RightFist { get { return rightFist; } }

        /// <summary>Whether either fist is mid-strike — the flag 04-camera-system.md wants the
        /// camera to check before it reads mouse delta as free-aim, rather than both systems
        /// consuming the same input.</summary>
        public bool AnyFistActive
        {
            get
            {
                return (leftFist != null && leftFist.State == FistRig.FistState.Active) ||
                       (rightFist != null && rightFist.State == FistRig.FistState.Active);
            }
        }

        void Update()
        {
            // No mouse on a headless or gamepad-only run — leave both fists in guard.
            var mouse = Mouse.current;
            if (mouse == null) return;

            // Pointer delta, not cursor position: unbounded, high-frequency, and not clamped at
            // the edge of the screen, so a long sweep stays a long sweep (02-punch-system.md).
            // Read once and handed to both fists — there is one mouse, and while both buttons
            // are held both arms are being swung by the same hand. They stay independent
            // because each integrates it from its own guard, in its own state, with its own
            // recovery timer; nothing here couples them.
            Vector2 delta = mouse.delta.ReadValue();

            Drive(leftFist, mouse.leftButton, delta);
            Drive(rightFist, mouse.rightButton, delta);
        }

        static void Drive(FistRig fist, ButtonControl button, Vector2 delta)
        {
            if (fist == null) return;

            // Press and release are read as level, not as edge events: if a press lands during a
            // Recovering window the fist picks it up the moment recovery ends, instead of the
            // input being silently eaten.
            if (button.isPressed)
            {
                if (fist.CanActivate) fist.Activate();
            }
            else if (fist.State == FistRig.FistState.Active)
            {
                fist.Release();
            }

            // Every frame the button is held, without exception or interpretation. Windup,
            // hesitation and mid-swing correction are not cases handled here — they are just
            // more delta.
            fist.AddInputDelta(delta);
        }
    }
}
