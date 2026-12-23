using System.Collections.Generic;
using MHZE.FirstPersonController;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>The view never jumps: forced looks start and stop softly and keep the player's own turn, effects leave nothing behind.</summary>
public class NoSnapTests
{
    private GameObject root, pivot, eyes;
    private FPCSettings settings;
    private FPCLook look;
    private FPCInput input;

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("Look test");
        pivot = new GameObject("Pivot");
        pivot.transform.SetParent(root.transform);
        eyes = new GameObject("Eyes");
        settings = ScriptableObject.CreateInstance<FPCSettings>();
        settings.inputMultiplier = 1;
        settings.sensitivity = Vector2.one;
        settings.smoothTime = 0;
        look = new FPCLook(new CharacterDriver(root.AddComponent<CharacterController>(), settings), pivot.transform, settings);
        input = new FPCInput();
    }

    [TearDown]
    public void TearDown()
    {
        Object.DestroyImmediate(root);
        Object.DestroyImmediate(eyes);
        Object.DestroyImmediate(settings);
    }

    // One frame; how far the view turned in it.
    private float Frame(float dt, float ownYaw = 0f)
    {
        float before = look.Yaw;
        typeof(FPCInput).GetProperty(nameof(FPCInput.LookInput)).SetValue(input, new Vector2(ownYaw, 0f));
        look.Update(input, dt);
        return Mathf.DeltaAngle(before, look.Yaw);
    }

    private static float Hardest(List<float> steps)
    {
        float hardest = 0f, last = 0f;
        foreach (float step in steps)
        {
            hardest = Mathf.Max(hardest, Mathf.Abs(step - last));
            last = step;
        }

        return Mathf.Max(hardest, Mathf.Abs(last));
    }

    private static Vector3 At(float yaw) => Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * 10f;

    [TestCase(38f)]
    [TestCase(60f)]
    [TestCase(144f)]
    public void ForcedLookStartsAndStopsSoftlyAndArrives(float fps)
    {
        look.ForceLookAt(At(170f), 0.1f);
        var steps = new List<float>();
        for (int i = 0; i < fps * 2f; i++) steps.Add(Frame(1f / fps));
        Assert.That(Mathf.DeltaAngle(look.Yaw, 170f), Is.EqualTo(0f).Within(.01f));
        Assert.That(look.IsForced, Is.False);
        Assert.That(Hardest(steps), Is.LessThan(1.2f));
    }

    [Test]
    public void OwnTurnStaysInATimedForcedLook()
    {
        look.ForceLookAt(At(90f), 0.1f);
        for (int i = 0; i < 120; i++) Frame(1f / 60f, i < 30 ? -1f : 0f);
        Assert.That(Mathf.DeltaAngle(look.Yaw, 60f), Is.EqualTo(0f).Within(.01f));
    }

    [Test]
    public void PlacingHimEndsAnOlderTimedForcedLook()
    {
        look.ForceLookAt(At(150f), 1f); // asked for while the controls are off: it has not turned him yet
        look.SyncWithTransform();       // the scene starts again and says where he looks
        for (int i = 0; i < 60; i++) Assert.That(Frame(1f / 60f), Is.EqualTo(0f).Within(.001f));
        Assert.That(look.IsForced, Is.False);
    }

    [Test]
    public void ForcedLookWithoutDurationHoldsTheViewUntilStopped()
    {
        look.ForceLookAt(At(40f));
        for (int i = 0; i < 90; i++) Frame(1f / 60f, 5f);
        Assert.That(look.Yaw, Is.EqualTo(40f).Within(.01f));
        look.StopForceLook();
        Assert.That(Frame(1f / 60f, 5f), Is.EqualTo(5f).Within(.01f));
    }

    [Test]
    public void StoppedOrSentElsewhereOnItsWayItNeverJumps()
    {
        look.ForceLookAt(At(150f), 1f);
        var steps = new List<float>();
        for (int i = 0; i < 25; i++) steps.Add(Frame(1f / 60f));
        look.ForceLookAt(At(-60f), 1f);
        for (int i = 0; i < 20; i++) steps.Add(Frame(1f / 60f));
        look.StopForceLook();
        for (int i = 0; i < 60; i++) steps.Add(Frame(1f / 60f));
        Assert.That(Hardest(steps), Is.LessThan(1.5f));
        Assert.That(look.IsReturning, Is.False);
    }

    [Test]
    public void EffectCutShortRunsOutAndLeavesNothing()
    {
        settings.landingEffectDuration = 0.7f;
        settings.landingPitchCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.26f, 8f, 0f, 0f), new Keyframe(1f, 0f, 0f, 0f));
        var effects = new FPCCameraEffects(eyes.transform, settings);
        effects.TriggerLanding(5f);
        for (int i = 0; i < 10; i++) { effects.Revert(); effects.Apply(1f / 60f); }
        Quaternion shown = eyes.transform.localRotation;
        Assert.That(Quaternion.Angle(shown, Quaternion.identity), Is.GreaterThan(2f));

        // What the controller does when a scene takes the body or places the player where he is.
        effects.Revert();
        eyes.transform.localRotation = Quaternion.identity;
        effects.Rest();
        effects.Apply(0f);
        Assert.That(Quaternion.Angle(shown, eyes.transform.localRotation), Is.LessThan(.05f));
        for (int i = 0; i < 40; i++) { effects.Revert(); effects.Apply(1f / 60f); }
        Assert.That(Quaternion.Angle(eyes.transform.localRotation, Quaternion.identity), Is.LessThan(.01f));
        Assert.That(effects.IsRunning, Is.False);
    }

    [Test]
    public void ManyLandingsLeaveNoTilt()
    {
        settings.landingEffectDuration = 0.7f;
        settings.landingPitchCurve = new AnimationCurve(new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.26f, 8f, 0f, 0f), new Keyframe(1f, 0f, 0f, 0f));
        var effects = new FPCCameraEffects(eyes.transform, settings);
        for (int landing = 0; landing < 20; landing++)
        {
            effects.TriggerLanding(5f);
            for (int i = 0; i < 60; i++) { effects.Revert(); effects.Apply(1f / 60f); }
        }

        Assert.That(eyes.transform.localRotation.x, Is.EqualTo(0f).Within(1e-6f));
        Assert.That(eyes.transform.localPosition, Is.EqualTo(Vector3.zero));
    }

    [Test]
    public void RevertLeavesAPoseSomebodyElseHasSet()
    {
        settings.landingPitchCurve = AnimationCurve.Constant(0f, 1f, 5f);
        var effects = new FPCCameraEffects(eyes.transform, settings);
        effects.TriggerLanding(5f);
        effects.Apply(1f / 60f);
        eyes.transform.localRotation = Quaternion.Euler(0f, 0f, 80f);
        effects.Revert();
        Assert.That(Quaternion.Angle(eyes.transform.localRotation, Quaternion.Euler(0f, 0f, 80f)), Is.LessThan(.01f));
    }
}
