using UnityEngine;
using UnityEngine.InputSystem;

namespace GlassJaw.DebugTools
{
    /// <summary>
    /// V0.1 slice 6 — "Debug HUD: fist velocity, limb-target tension, applied force."
    ///
    /// Per 01-version-roadmap.md this exists "to tune the rig by feel, not just by code review".
    /// So it is a readout and nothing else: it reads public state off FistRig and draws it. It
    /// never writes to the rig, never touches tuning, and holds no state the game can see —
    /// deleting this file would change nothing about how the fighter behaves.
    ///
    /// Two things it does beyond printing the three required numbers, both because the live
    /// values move far too fast to read at 50Hz:
    ///
    /// 1. **Peak-hold per strike.** The fist's speed at the moment of contact is the number V0.3
    ///    resolves damage from, and it exists for about two physics steps. Peaks accumulate
    ///    while Active and freeze on release, so you can throw a punch and then look.
    ///
    /// 2. **Force saturation.** Applied force is clamped to PunchTuning.fistFollowMaxForce, and
    ///    an arm pinned at that cap is no longer being shaped by the player's input — it is
    ///    being dragged by a constant. That is invisible on screen and reads as "the spring
    ///    needs tuning". The share of the strike spent clipped says so directly.
    ///
    /// Not a UI element. CLAUDE.md's no-bars rule is about what the *game* communicates —
    /// fatigue and damage stay on vignette and physics. This is IMGUI, editor/dev-build only
    /// (it deletes itself in a release build), and toggles off with F1 so the V0.1 milestone
    /// check can be run against the "zero UI" screen it asks for.
    /// </summary>
    public class FistDebugHud : MonoBehaviour
    {
        [Tooltip("Where the fists are read from. Left empty, the HUD finds the one in the scene " +
                 "at Awake — V0.5 adds an opponent, at which point this wants pointing at the " +
                 "player's controller explicitly.")]
        [SerializeField] FistController controller;

        [Tooltip("The fighter whose facing 'forward speed' is measured along. Falls back to the " +
                 "controller's own root.")]
        [SerializeField] Transform stanceRoot;

        [Tooltip("Shown on start. On by default because the slice this belongs to is a tuning " +
                 "pass; F1 turns it off for a feel playtest.")]
        [SerializeField] bool visibleOnStart = true;

        [Tooltip("Toggles the readout. The V0.1 milestone check asks for zero UI on screen, so " +
                 "it has to be possible to get rid of this without leaving play mode.")]
        [SerializeField] Key toggleKey = Key.F1;

        [Tooltip("Which corner the readout sits in. Bottom-left keeps it out of the centre of " +
                 "the screen, where the fists actually are.")]
        [SerializeField] ScreenCorner corner = ScreenCorner.BottomLeft;

        [Tooltip("Distance from that corner, in pixels.")]
        [SerializeField] Vector2 margin = new Vector2(8f, 8f);

        [Tooltip("Width of one fist's column, in pixels.")]
        [SerializeField] float columnWidth = 132f;

        [Tooltip("Font size. Small on purpose — this is a glanceable readout sitting beside the " +
                 "fight, not something to read while it is happening.")]
        [SerializeField] int fontSize = 10;

        public enum ScreenCorner { TopLeft, TopRight, BottomLeft, BottomRight }

        Readout left, right;
        bool visible;
        GUIStyle panelStyle, headerStyle, labelStyle, valueStyle, quietStyle;
        Texture2D panelTexture;
        bool stylesBuilt;

        void Awake()
        {
#if !UNITY_EDITOR && !DEVELOPMENT_BUILD
            // A shipping build has no debug HUD in it at all, whatever the scene was saved with.
            Destroy(this);
#else
            if (controller == null) controller = FindFirstObjectByType<FistController>();
            if (controller == null)
            {
                Debug.LogWarning("[GlassJaw] FistDebugHud found no FistController in the scene — " +
                                 "nothing to read. Disabling.", this);
                enabled = false;
                return;
            }

            if (stanceRoot == null) stanceRoot = controller.transform.root;

            left = new Readout("LEFT", controller.LeftFist, stanceRoot);
            right = new Readout("RIGHT", controller.RightFist, stanceRoot);

            visible = visibleOnStart;
#endif
        }

        void OnDestroy()
        {
            if (panelTexture != null) Destroy(panelTexture);
        }

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard[toggleKey].wasPressedThisFrame) visible = !visible;
        }

        /// <summary>
        /// Peaks are gathered here rather than in OnGUI. OnGUI runs once per event and not at all
        /// on a frame the screen is not redrawn, and everything being sampled is written by the
        /// rig in FixedUpdate — sampling anywhere else would miss the spike that matters.
        ///
        /// Runs whether or not the HUD is visible, so hiding it to judge feel does not also throw
        /// away the measurement of the punch you just threw.
        /// </summary>
        void FixedUpdate()
        {
            if (left != null) left.Sample();
            if (right != null) right.Sample();
        }

        // Ten text rows and two bars per column. Fixed, so the panel's height is known before
        // it is drawn — which is what lets it sit against the bottom of the screen instead of
        // growing down from the top.
        const int RowCount = 10;

        float LineHeight { get { return fontSize + 3f; } }

        float PanelHeight
        {
            get { return 8f + RowCount * LineHeight + 2f * (BarHeight + 2f) + 6f + 8f; }
        }

        const float BarHeight = 2f;

        void OnGUI()
        {
            if (!visible || left == null) return;

            BuildStyles();

            float width = columnWidth * 2f + 4f;
            float height = PanelHeight;

            bool right_ = corner == ScreenCorner.TopRight || corner == ScreenCorner.BottomRight;
            bool bottom = corner == ScreenCorner.BottomLeft || corner == ScreenCorner.BottomRight;

            float x = right_ ? Screen.width - width - margin.x : margin.x;
            float y = bottom ? Screen.height - height - margin.y : margin.y;

            DrawColumn(x, y, height, left);
            DrawColumn(x + columnWidth + 4f, y, height, right);
        }

        void DrawColumn(float x, float y, float height, Readout r)
        {
            if (r == null || r.Rig == null) return;

            GUILayout.BeginArea(new Rect(x, y, columnWidth, height), panelStyle);

            var tuning = r.Rig.Tuning;
            float armLength = Mathf.Max(r.Rig.ArmLength, 1e-4f);
            float cap = tuning != null ? Mathf.Max(tuning.fistFollowMaxForce, 1e-4f) : 1f;
            float tension = r.Rig.TargetTension;
            float force = r.Rig.AppliedForce.magnitude;

            GUILayout.Label(r.Name + " " + Short(r.Rig.State), headerStyle);

            // ---- the three readouts the slice asks for, live ----------------------------
            Row("vel", r.Rig.FistVelocity.magnitude.ToString("0.00"), Signed(r.ForwardSpeed));
            Row("ten", tension.ToString("0.00"), Percent(tension / armLength));
            Bar(tension / armLength);
            Row("force", force.ToString("0"), Percent(force / cap));
            Bar(force / cap);

            // ---- what the input and the footwork are doing to it ------------------------
            GUILayout.Space(3f);
            Row("in", r.Rig.InputVelocity.magnitude.ToString("0"),
                Percent(r.Rig.TargetOffset.z / armLength));
            Row("body", r.Rig.BodySpeed.ToString("0.00"),
                r.Rig.CarryDeltaV.magnitude.ToString("0.00"));

            // ---- the strike that just happened ------------------------------------------
            GUILayout.Space(3f);
            if (r.HasStrike)
            {
                GUILayout.Label(r.Live ? "strike" : "last", headerStyle);
                Row("peak", r.PeakSpeed.ToString("0.00"), Signed(r.PeakForward));
                Row("pkF", r.PeakForce.ToString("0"),
                    r.ClippedShare > 0.005f ? Percent(r.ClippedShare) + " clip" : "-");
                Row("dur", r.Duration.ToString("0.00"), "");
            }
            else
            {
                GUILayout.Label("no strike yet", quietStyle);
            }

            GUILayout.EndArea();
        }

        void Row(string label, string value, string note)
        {
            GUILayout.BeginHorizontal(GUILayout.Height(LineHeight));
            GUILayout.Label(label, labelStyle, GUILayout.Width(30f));
            GUILayout.Label(value, valueStyle, GUILayout.Width(40f));
            if (!string.IsNullOrEmpty(note)) GUILayout.Label(note, quietStyle);
            GUILayout.EndHorizontal();
        }

        /// <summary>Signed, so a strike thrown while backing away reads as the minus it is.</summary>
        static string Signed(float v)
        {
            return (v >= 0f ? "+" : "") + v.ToString("0.00");
        }

        static string Short(FistRig.FistState state)
        {
            switch (state)
            {
                case FistRig.FistState.Active: return "act";
                case FistRig.FistState.Recovering: return "rec";
                default: return "idle";
            }
        }

        /// <summary>A proportion bar. Turns red at saturation, which is the reading that matters.</summary>
        void Bar(float fraction)
        {
            var rect = GUILayoutUtility.GetRect(columnWidth - 16f, BarHeight);
            if (Event.current.type != EventType.Repaint) return;

            var previous = GUI.color;

            GUI.color = new Color(1f, 1f, 1f, 0.14f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);

            GUI.color = fraction >= 0.999f ? new Color(1f, 0.35f, 0.30f, 0.95f)
                      : fraction >= 0.75f ? new Color(1f, 0.78f, 0.25f, 0.90f)
                                          : new Color(0.45f, 0.85f, 1f, 0.85f);
            GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width * Mathf.Clamp01(fraction), rect.height),
                            Texture2D.whiteTexture);

            GUI.color = previous;
        }

        static string Percent(float f) { return Mathf.RoundToInt(f * 100f) + "%"; }

        void BuildStyles()
        {
            if (stylesBuilt) return;
            stylesBuilt = true;

            panelTexture = new Texture2D(1, 1);
            panelTexture.SetPixel(0, 0, new Color(0.04f, 0.05f, 0.07f, 0.72f));
            panelTexture.Apply();

            panelStyle = new GUIStyle(GUI.skin.box);
            panelStyle.normal.background = panelTexture;
            panelStyle.padding = new RectOffset(6, 6, 4, 4);

            // Every style is built from a bare GUIStyle rather than GUI.skin.label so the tight
            // row height is not fighting the skin's own margins at this font size.
            headerStyle = Text(new Color(0.75f, 0.88f, 1f), FontStyle.Bold);
            labelStyle = Text(new Color(0.60f, 0.64f, 0.70f), FontStyle.Normal);
            valueStyle = Text(Color.white, FontStyle.Bold);
            quietStyle = Text(new Color(0.55f, 0.58f, 0.64f), FontStyle.Normal);
        }

        GUIStyle Text(Color colour, FontStyle style)
        {
            var s = new GUIStyle();
            s.fontSize = fontSize;
            s.fontStyle = style;
            s.normal.textColor = colour;
            s.margin = new RectOffset(0, 0, 0, 0);
            s.padding = new RectOffset(0, 0, 0, 0);
            s.clipping = TextClipping.Clip;
            return s;
        }

        /// <summary>
        /// One fist's peak-hold. Knows only how to watch a FistRig — it cannot influence one.
        /// </summary>
        class Readout
        {
            public readonly string Name;
            public readonly FistRig Rig;
            readonly Transform stance;

            public float PeakSpeed, PeakForward, PeakForce, PeakTension, Duration, ClippedShare;
            public bool HasStrike, Live;

            float forwardSpeed;
            int steps, clippedSteps;
            bool wasActive;

            public Readout(string name, FistRig rig, Transform stanceRoot)
            {
                Name = name;
                Rig = rig;
                stance = stanceRoot;
            }

            /// <summary>Signed speed along the fighter's facing. A strike thrown while backing away
            /// reads negative, which is exactly what the body-momentum slice predicts.</summary>
            public float ForwardSpeed { get { return forwardSpeed; } }

            public void Sample()
            {
                if (Rig == null) return;

                Vector3 velocity = Rig.FistVelocity;
                float speed = velocity.magnitude;
                forwardSpeed = stance != null ? Vector3.Dot(velocity, stance.forward) : velocity.z;

                bool active = Rig.State == FistRig.FistState.Active;

                // Rising edge: a new strike wipes the last one rather than merging into it.
                if (active && !wasActive)
                {
                    PeakSpeed = PeakForward = PeakForce = PeakTension = Duration = ClippedShare = 0f;
                    steps = clippedSteps = 0;
                    HasStrike = true;
                    Live = true;
                }

                if (active)
                {
                    float force = Rig.AppliedForce.magnitude;
                    float tension = Rig.TargetTension;
                    var tuning = Rig.Tuning;

                    if (speed > PeakSpeed) PeakSpeed = speed;
                    // Signed, so the biggest *forward* number wins rather than the biggest
                    // magnitude — a punch thrown while retreating should not report a peak.
                    if (forwardSpeed > PeakForward) PeakForward = forwardSpeed;
                    if (force > PeakForce) PeakForce = force;
                    if (tension > PeakTension) PeakTension = tension;

                    steps++;
                    if (tuning != null && force >= tuning.fistFollowMaxForce * 0.999f) clippedSteps++;
                    ClippedShare = (float)clippedSteps / steps;

                    Duration += Time.fixedDeltaTime;
                }
                else if (wasActive)
                {
                    Live = false;
                }

                wasActive = active;
            }
        }
    }
}
