// Local GG_Sly measurements, level460 / Control / 1524. Time in seconds.
using UnityEngine;
namespace GodhomeSage {
internal static class Tuning {
    internal const float FirstDraw = 0.35f;
    internal const float FirstA = 0.05555556f;
    internal const float FirstB = 0.05555556f;
    internal const float FirstEnd = 0.1666667f;
    internal const float SecondDraw = 0.2857143f;
    internal const float SecondA = 0.05555556f;
    internal const float SecondB = 0.05555556f;
    internal const float SecondC = 0.05555556f;
    internal const float SecondEnd = 0.4166667f;
    internal const float StepOne = 25f;
    internal const float StepTwo = 40f;
    internal const float GroundRecover = 0.25f;
    internal const float ThirdX = 50f;
    internal const float ThirdY = 60f;
    internal const float ThirdTime = 0.6f;
    internal const float ThirdDrag = 0.89f;
    internal const float Gravity = 3f;
    internal const float Radius = 3.62f;
    internal const float SpinGravity = 0f;
    internal const float RageSpeed = 55f;
    internal const float RageRange = 6.2f;
    internal const float RageDelay = 0.3333333f;
    internal const float RageSpeedHit = 35f;
    internal const float RageDelayDrag = 0.65f;
    internal const float RageHitDrag = 0.85f;
    internal const float RageAfterDrag = 0.8f;
    internal const float RageHitTime = 0.5f;
    internal const float RageMaxDash = 1f;
    internal const float WallTime = 0.25f;
    internal const float GroundTime = 0.25f;
    internal const float RageBounces = 3f;
    internal const float RageSpread = 5f;
    internal const float RageRoarFirst = 0.2777778f;
    internal const float RageRoarTime = 2.75f;
    internal const float StompJumpY = 70f;
    internal const float StompAim = 3.5f;
    internal const float StompSpeed = -40f;
    internal const float LeapDraw = 0.2f;
    internal const float StompHeight = 10.71f;
    internal const float GreatWait = 0.3f;
    internal const float GreatHold = 0.35f;
    internal const float GreatCut = 0.015f;
    internal const float GreatAfter = 0.4f;
    internal const float GreatDrag = 0.9f;
    internal const float DashWait = 0.5f;
    internal const float DashHold = 0.35f;
    internal const float DashSpeed = 60f;
    internal const float DashDistance = 20.21f;
    internal const float DashJumpY = 70f;
    internal const float DashJumpAim = 1.35f;
    internal const float CycJumpY = 70f;
    internal const float CycWait = 0.4f;
    internal const float CycHold = 0.35f;
    internal const float CycWaitDrag = 0.825f;
    internal const float CycHoldDrag = 0.75f;
    internal const float CycOpen = 0.25f;
    internal const float CycTime = 1.5f;
    internal const float CycSpeed = 15f;
    internal const float CycForce = 40f;
    internal const float CycGravity = 0.5f;
    internal const float CycEnd = 0.5f;
    internal const float CycEndDrag = 0.75f;
    internal const float EvadeSpeed = 30f;
    internal const float EvadeTime = 0.2f;
    internal const float EvadeRecover = 0.1666667f;
    internal const float FirstCatch = 6f;
    internal const float FirstStart = 9f;
    internal const float ChaseSpeed = 20f;
    internal const float ComboRange = 12f;
    internal const float GreatApproach = 20f;
    internal const float GreatCatch = 4f;
    internal const float FollowRange = 9f;
    internal const float CycHeight = 10.01f;
    internal const float AltDashDistance = 19.84f;
    internal const float RageWallArc = 45f;
    internal const float RageFloorArc = 55f;
    internal const float RageOpenArc = 45f;
    internal const float SlashPitch = 0.8f;
    internal const float BackslashPitch = 0.8f;
    internal const float ThirdPitch = 0.8f;
    internal const float RagePitch = 1.25f;
    internal const float RageLoadPitch = 1.25f;
    internal const float RageVoiceLow = 1f;
    internal const float RageVoiceHigh = 1.1f;
    internal const float RageNoiseLow = 0.9f;
    internal const float RageNoiseHigh = 1.1f;
    internal const float LandingPitch = 1.15f;
    internal const float JumpPitch = 1.25f;
    internal const float StabPitch = 1.15f;
    internal const float RushPitch = 1.15f;
    internal const float CycRepeat = 1f;
    // Traced in local units from the visible strokes of #59 / #49 /
    // #52 / #53. Fixed-size cels use HitShape.SweepScale. S2 retains
    // the inward notch for the shared landing and early spacing probes.
    internal static readonly Vector2[] S1 = new Vector2[] {
        new Vector2(-0.4f, 0.35f),
        new Vector2(0.68f, 3.58f),
        new Vector2(1.44f, 3.52f),
        new Vector2(2.65f, 3.29f),
        new Vector2(3.87f, 2.93f),
        new Vector2(4.78f, 2.45f),
        new Vector2(3.39f, 2.04f),
        new Vector2(2.44f, 1.61f),
        new Vector2(1.68f, 0.91f),
        new Vector2(0.83f, 0.22f),
    };
    internal static readonly Vector2[] S2 = new Vector2[] {
        new Vector2(-0.52f, -0.94f),
        new Vector2(-4.47f, -0.96f),
        new Vector2(-4.33f, 0.08f),
        new Vector2(-4.04f, 0.98f),
        new Vector2(-3.58f, 1.84f),
        new Vector2(-2.96f, 2.55f),
        new Vector2(-2.2f, 3.13f),
        new Vector2(-1.29f, 3.54f),
        new Vector2(-0.34f, 3.74f),
        new Vector2(0.55f, 3.74f),
        new Vector2(1.16f, 3.55f),
        new Vector2(0.38f, 2.88f),
        new Vector2(-0.42f, 1.87f),
    };
    internal static readonly Vector2[] S3 = new Vector2[] {
        new Vector2(0.02f, 4.36f),
        new Vector2(1.1f, 4.23f),
        new Vector2(2.11f, 3.87f),
        new Vector2(2.93f, 3.35f),
        new Vector2(3.59f, 2.64f),
        new Vector2(4.1f, 1.89f),
        new Vector2(4.38f, 1.19f),
        new Vector2(0.47f, -0.67f),
        new Vector2(-3.85f, -1.1f),
        new Vector2(-4.11f, -0.34f),
        new Vector2(-4.16f, 0.62f),
        new Vector2(-4.03f, 1.51f),
        new Vector2(-3.65f, 2.39f),
        new Vector2(-3.03f, 3.18f),
        new Vector2(-2.18f, 3.79f),
        new Vector2(-1.14f, 4.21f),
    };
    internal static readonly Vector2[] S4 = new Vector2[] {
        new Vector2(0.46f, -0.71f),
        new Vector2(0.63f, 0.35f),
        new Vector2(1.3f, 1.65f),
        new Vector2(2.08f, 2.48f),
        new Vector2(2.74f, 3.07f),
        new Vector2(3.45f, 2.67f),
        new Vector2(4.03f, 1.88f),
        new Vector2(4.43f, 0.98f),
        new Vector2(4.66f, 0.02f),
        new Vector2(4.65f, -0.8f),
        new Vector2(1.04f, -1.12f),
        new Vector2(.84f, -1.09f),
        new Vector2(.81f, -.73f),
    };
    internal static readonly Vector2[] GS = new Vector2[] {
        new Vector2(4.564851f, -2.302236f),
        new Vector2(-0.6499158f, -4.696563f),
        new Vector2(-4.146914f, -5.184286f),
        new Vector2(-6.947576f, -4.629934f),
        new Vector2(-7.997886f, -3.10863f),
        new Vector2(-7.768619f, -0.9338666f),
        new Vector2(-5.212257f, 2.042223f),
        new Vector2(-2.230376f, 3.790985f),
        new Vector2(-0.3243581f, 4.439747f),
        new Vector2(2.190227f, 4.896153f),
        new Vector2(0.2206612f, -0.2480464f),
    };
    internal static readonly Vector2[] DS = new Vector2[] {
        new Vector2(1.750286f, -1.673014f),
        new Vector2(-6.014034f, -1.550682f),
        new Vector2(-9.431442f, -0.7773174f),
        new Vector2(-10.0755f, 0.3280659f),
        new Vector2(-9.80292f, 1.510742f),
        new Vector2(-6.813209f, 2.529471f),
        new Vector2(-3.221035f, 3.954681f),
        new Vector2(1.587349f, 4.300845f),
        new Vector2(-0.3897133f, 2.399953f),
    };
    internal static readonly Vector2[] Cyclone = new Vector2[] {
        new Vector2(0f, 1.021097f),
        new Vector2(-2.533417f, 0.7942743f),
        new Vector2(-4.849609f, 0.1614981f),
        new Vector2(-2.893757f, -0.8941298f),
        new Vector2(0.03923035f, -1.399766f),
        new Vector2(2.673481f, -1.135418f),
        new Vector2(5.086586f, 0.04373455f),
        new Vector2(2.533417f, 0.7098818f),
    };
}
}
