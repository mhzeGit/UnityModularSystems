using MHZE.FirstPersonController;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

/// <summary>Who runs when: the sprint button as ever, and turned round where running is the default. With a real keyboard and gamepad.</summary>
public class RunsByDefaultTests : InputTestFixture
{
    private Keyboard keys;
    private Gamepad pad;
    private InputActionAsset asset;
    private FPCInput input;

    public override void Setup()
    {
        base.Setup();
        keys = InputSystem.AddDevice<Keyboard>();
        pad = InputSystem.AddDevice<Gamepad>();
        asset = ScriptableObject.CreateInstance<InputActionAsset>();
        InputActionMap map = asset.AddActionMap("Player");
        InputAction move = map.AddAction("Move", InputActionType.Value, "<Gamepad>/leftStick");
        move.AddCompositeBinding("2DVector").With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s").With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        InputAction sprint = map.AddAction("Sprint", InputActionType.Button, "<Keyboard>/leftShift");
        sprint.AddBinding("<Gamepad>/leftStickPress");
        InputAction crouch = map.AddAction("Crouch", InputActionType.Button, "<Keyboard>/c");
        crouch.AddBinding("<Gamepad>/buttonEast");
        input = new FPCInput
        {
            moveAction = InputActionReference.Create(move), sprintAction = InputActionReference.Create(sprint), crouchAction = InputActionReference.Create(crouch),
            toggleSprintOnGamepad = true, toggleCrouchOnGamepad = true
        };
        input.Enable();
    }

    public override void TearDown()
    {
        input.Disable();
        Object.DestroyImmediate(asset);
        base.TearDown();
    }

    // One frame of the controller: does he run in it?
    private bool Runs()
    {
        input.Poll();
        input.ConsumeFrame();
        bool runs = input.SprintHeld;
        InputSystem.Update();
        return runs;
    }

    private void Stick(float amount) { Set(pad.leftStick, new Vector2(0f, amount)); }

    [Test]
    public void OffItIsAsItAlwaysWas()
    {
        Assert.That(new FPCInput().runsByDefault, Is.False);
        Press(keys.wKey);
        Assert.That(Runs(), Is.False);
        Press(keys.leftShiftKey);
        Assert.That(Runs(), Is.True);
        Release(keys.leftShiftKey);
        Assert.That(Runs(), Is.False);
        Release(keys.wKey);

        Stick(1f);
        Assert.That(Runs(), Is.False);
        Press(pad.leftStickButton);
        Assert.That(Runs(), Is.True);
        Release(pad.leftStickButton);
        Assert.That(Runs(), Is.True, "the toggle stays");
        Stick(0f);
        Runs();
        Stick(1f);
        Assert.That(Runs(), Is.False, "stopping ended it");
    }

    [Test]
    public void KeyboardRunsWithoutAButtonAndWalksWhileItIsHeld()
    {
        input.runsByDefault = true;
        Press(keys.wKey);
        Assert.That(Runs(), Is.True);
        Press(keys.leftShiftKey);
        Assert.That(Runs(), Is.False);
        Assert.That(Runs(), Is.False);
        Release(keys.leftShiftKey);
        Assert.That(Runs(), Is.True);
    }

    [Test]
    public void GamepadRunsWithoutAButtonAndThePressTogglesWalking()
    {
        input.runsByDefault = true;
        Stick(1f);
        Assert.That(Runs(), Is.True);
        Press(pad.leftStickButton);
        Assert.That(Runs(), Is.False);
        Release(pad.leftStickButton);
        Assert.That(Runs(), Is.False, "he goes on walking");
        Press(pad.leftStickButton);
        Assert.That(Runs(), Is.True, "the second press ends it");
        Release(pad.leftStickButton);
        Press(pad.leftStickButton);
        Runs();
        Release(pad.leftStickButton);
        Runs();
        Stick(0f);
        Runs();
        Stick(1f);
        Assert.That(Runs(), Is.True, "after a stop he runs again");
    }

    [Test]
    public void ASmallPushOfTheStickKeepsItsAmount()
    {
        input.runsByDefault = true;
        Stick(0.5f);
        Runs();
        float small = input.MoveInput.magnitude;
        input.runsByDefault = false;
        Runs();
        Assert.That(small, Is.EqualTo(input.MoveInput.magnitude));
        Assert.That(small, Is.LessThan(0.7f));
    }

    [Test]
    public void BlockedItStopsAndComesBackByItself()
    {
        input.runsByDefault = true;
        Press(keys.wKey);
        Assert.That(Runs(), Is.True);
        input.sprintEnabled = false; // aiming, a reload, a rat on his face
        Assert.That(Runs(), Is.False);
        Press(keys.leftShiftKey);
        Assert.That(Runs(), Is.False);
        Release(keys.leftShiftKey);
        input.sprintEnabled = true;
        Assert.That(Runs(), Is.True);

        input.Disable(); // a death, a cutscene
        Assert.That(input.SprintHeld, Is.False);
        input.Enable();
        Press(keys.sKey);
        Assert.That(Runs(), Is.True);
    }

    [Test]
    public void AButtonHeldAsItChangesMeansNothingUntilItIsLetGo()
    {
        Press(keys.wKey);
        Press(keys.leftShiftKey);
        Assert.That(Runs(), Is.True);
        input.runsByDefault = true; // he gets the gun while he runs with the button held
        Assert.That(Runs(), Is.True);
        Assert.That(Runs(), Is.True);
        Release(keys.leftShiftKey);
        Assert.That(Runs(), Is.True);
        Press(keys.leftShiftKey);
        Assert.That(Runs(), Is.False);
        input.runsByDefault = false; // and loses it while he walks with it
        Assert.That(Runs(), Is.False);
        Release(keys.leftShiftKey);
        Assert.That(Runs(), Is.False);
        Press(keys.leftShiftKey);
        Assert.That(Runs(), Is.True);
    }

    [Test]
    public void AToggledRunDoesNotTurnIntoWalking()
    {
        Stick(1f);
        Runs();
        Press(pad.leftStickButton);
        Runs();
        Release(pad.leftStickButton);
        Assert.That(Runs(), Is.True);
        input.runsByDefault = true;
        Assert.That(Runs(), Is.True);
        input.runsByDefault = false;
        Assert.That(Runs(), Is.False);
    }

    [Test]
    public void WalkingDoesNotEndACrouch()
    {
        input.runsByDefault = true;
        Stick(1f);
        Runs();
        Press(pad.buttonEast);
        Runs();
        Release(pad.buttonEast);
        Runs();
        Assert.That(input.CrouchHeld, Is.True);
        Press(pad.leftStickButton);
        Runs();
        Release(pad.leftStickButton);
        Runs();
        Assert.That(input.CrouchHeld, Is.True);
    }

    [Test]
    public void WithoutASprintButtonHeRunsToo()
    {
        input.sprintAction = null;
        Press(keys.wKey);
        Assert.That(Runs(), Is.False);
        input.runsByDefault = true;
        Assert.That(Runs(), Is.True);
        input.runsByDefault = false;
        Assert.That(Runs(), Is.False);
    }
}
