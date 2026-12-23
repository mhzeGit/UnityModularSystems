using System.Reflection;
using MHZE.FirstPersonController;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// The whole controller, frame by frame: what it adds to the view sits on the object that carries the camera, so a script may push
/// the camera itself for a while (a shot, a blow) or pose it, at any moment of the frame, and nothing is ever left behind.
/// </summary>
public class CameraCarrierTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    private GameObject root;
    private Transform pivot, eyes;
    private FirstPersonController body;
    private FPCSettings settings;

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("Player");
        root.SetActive(false);
        root.AddComponent<CharacterController>();
        pivot = new GameObject("CameraPivot").transform;
        pivot.SetParent(root.transform, false);
        pivot.localPosition = new Vector3(0f, 1.65f, 0f);
        eyes = new GameObject("Eyes", typeof(Camera)).transform;
        eyes.SetParent(pivot, false);
        settings = ScriptableObject.CreateInstance<FPCSettings>();
        settings.landingEffectDuration = settings.jumpEffectDuration = 0.7f;
        settings.landingPitchCurve = AnimationCurve.Constant(0f, 1f, 8f); // shows from the first moment on
        settings.landingPositionCurve = AnimationCurve.Constant(0f, 1f, -0.2f);
        settings.landingVelocityMultiplier = settings.landingVelocityMaxMultiplier = 1f;
        body = root.AddComponent<FirstPersonController>();
        Set("settings", settings);
        Set("playerCamera", eyes.GetComponent<Camera>());
        Set("cameraPivot", pivot);
        root.SetActive(true);
        Call("Awake");
        Call("Start");
        body.HoldBody(this); // or he would fall: there is no floor here
    }

    [TearDown]
    public void TearDown()
    {
        Transform carrier = eyes != null ? eyes.parent : null;
        Object.DestroyImmediate(root);
        if (carrier != null) Object.DestroyImmediate(carrier.gameObject);
        Object.DestroyImmediate(settings);
    }

    private FieldInfo Field(string name) => typeof(FirstPersonController).GetField(name, Any);
    private void Set(string field, object value) => Field(field).SetValue(body, value);
    private void Call(string method) => typeof(FirstPersonController).GetMethod(method, Any, null, System.Type.EmptyTypes, null).Invoke(body, null);
    private FPCCameraEffects Effects => (FPCCameraEffects)Field("cameraEffects").GetValue(body);
    private void Lands() => Effects.TriggerLanding(1f);
    private void EffectsOver() { Effects.Snap(); Call("Update"); }

    private void InPlace()
    {
        Assert.That(eyes.localPosition, Is.EqualTo(Vector3.zero));
        Assert.That(Quaternion.Angle(eyes.localRotation, Quaternion.identity), Is.LessThan(.01f));
        Assert.That(eyes.position.y, Is.EqualTo(pivot.position.y).Within(.001f));
        Assert.That(Quaternion.Angle(eyes.rotation, pivot.rotation), Is.LessThan(.05f));
    }

    [Test]
    public void LandingShowsAndNeverTouchesTheCameraItself()
    {
        Lands();
        Call("Update");
        Assert.That(eyes.localPosition, Is.EqualTo(Vector3.zero));
        Assert.That(eyes.position.y, Is.EqualTo(pivot.position.y - 0.2f).Within(.02f));
        Assert.That(Quaternion.Angle(eyes.rotation, pivot.rotation), Is.EqualTo(8f).Within(.1f));
        EffectsOver();
        InPlace();
    }

    [TestCase(false)] // taken off before the controller runs
    [TestCase(true)]  // taken off after it
    public void PushedByABlowAtEveryLandingNothingIsLeft(bool late)
    {
        Vector3 blow = Vector3.zero;
        Quaternion tilt = Quaternion.identity;
        void Off() { eyes.localPosition -= blow; eyes.localRotation *= Quaternion.Inverse(tilt); blow = Vector3.zero; tilt = Quaternion.identity; }
        void On(float share) { blow = new Vector3(0f, 0.02f, -0.3f) * share; tilt = Quaternion.Euler(-6f * share, 0f, 0f); eyes.localPosition += blow; eyes.localRotation *= tilt; }
        for (int landing = 0; landing < 20; landing++)
        {
            Lands();
            for (int frame = 0; frame < 12; frame++)
            {
                if (!late) Off();
                Call("Update");
                if (late) Off();
                On(1f - frame / 12f);
            }

            Off();
            EffectsOver();
            Assert.That(eyes.localPosition.magnitude, Is.LessThan(1e-4f), "after landing " + landing);
            Assert.That(Quaternion.Angle(eyes.localRotation, Quaternion.identity), Is.LessThan(.1f), "after landing " + landing);
        }
    }

    [Test]
    public void TakenOrPlacedWhileABlowIsOnTheCameraNothingIsLeft()
    {
        Vector3 blow = new Vector3(0f, 0f, -0.3f);
        var owner = new object();
        System.Action[] scenes =
        {
            () => body.SetPosition(root.transform.position), () => body.SetPositionAndRotation(root.transform.position, Quaternion.Euler(0f, 30f, 0f)),
            () => body.SetPosition(root.transform.position + Vector3.right * 5f), () => body.HoldBody(owner), () => body.ReleaseBody(owner),
            () => body.DisableControls(), () => body.EnableControls(),
        };
        body.ReleaseBody(this);
        foreach (System.Action scene in scenes)
        {
            Lands();
            Call("Update");
            eyes.localPosition += blow;
            scene();
            eyes.localPosition -= blow;
            Assert.That(eyes.localPosition.magnitude, Is.LessThan(1e-5f));
        }

        body.HoldBody(this);
        EffectsOver();
        for (int i = 0; i < 20; i++) Call("Update"); // he has fallen a little: the eyes catch up
        InPlace();
    }

    [Test]
    public void CameraPosedByASceneStaysWhereItIs()
    {
        Lands();
        Call("Update");
        body.DisableControls(); // the landing still shows, and runs out now
        Assume.That(Effects.IsRunning, Is.True);
        var at = new Vector3(3f, 7f, -2f);
        Quaternion to = Quaternion.Euler(10f, 200f, 4f);
        eyes.SetPositionAndRotation(at, to);
        for (int i = 0; i < 20; i++) Call("Update");
        Assert.That((eyes.position - at).magnitude, Is.LessThan(.001f));
        Assert.That(Quaternion.Angle(eyes.rotation, to), Is.LessThan(.05f));
    }

    [Test]
    public void LandingRunsOutToTheLastBitWithoutControls()
    {
        Lands();
        Call("Update");
        body.DisableControls();
        for (int i = 0; i < 200 && Effects.IsRunning; i++)
        {
            Field("cameraEffects").GetValue(body).GetType().GetField("leftTimer", Any).SetValue(Effects, Mathf.Max(0f, 0.2f - i * 0.002f)); // a hundred small steps
            Call("Update");
        }

        for (int i = 0; i < 20; i++) Call("Update");
        Assert.That(eyes.rotation.x, Is.EqualTo(pivot.rotation.x).Within(1e-5f));
        Assert.That(eyes.position.y, Is.EqualTo(pivot.position.y).Within(1e-3f));
    }

    [Test]
    public void TurnedWithoutControlsThePictureTurnsToo()
    {
        Call("Update");
        body.DisableControls();
        Call("Update");
        for (int i = 0; i < 30; i++) { Call("Update"); body.TurnView(4f, 0.5f); }
        Assert.That(Quaternion.Angle(eyes.rotation, pivot.rotation), Is.LessThan(.05f));
        Assert.That(Mathf.DeltaAngle(0f, eyes.eulerAngles.y), Is.EqualTo(120f).Within(.1f));
    }
}
