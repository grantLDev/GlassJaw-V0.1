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

        void Update()
        {
            // No mouse on a headless or gamepad-only run — leave both fists in guard.
            var mouse = Mouse.current;
            if (mouse == null) return;

            Drive(leftFist, mouse.leftButton);
            Drive(rightFist, mouse.rightButton);
        }

        static void Drive(FistRig fist, ButtonControl button)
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
        }
    }
}
