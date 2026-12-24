using MHZE.FirstPersonController;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Crouch held on every device for a part of the game, the game keeping him down, and a sprint button that does nothing. With a real keyboard and gamepad.</summary>
public class HoldToCrouchTests : InputTestFixture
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

    // One frame of the controller: is he down in it?
    private bool Down()
    {
        input.Poll();
        bool down = input.CrouchHeld;
        input.ConsumeFrame();
        InputSystem.Update();
        return down;
    }

    private bool Runs()
    {
        input.Poll();
        input.ConsumeFrame();
        InputSystem.Update();
        return input.SprintHeld;
    }

    [Test]
    public void OffTheGamepadTogglesAndTheKeyboardHolds()
    {
        Assert.That(new FPCInput().holdToCrouch, Is.False);
        Assert.That(new FPCInput().keepCrouched, Is.False);
        Assert.That(new FPCInput().sprintButtonWalks, Is.True);
        Press(pad.buttonEast);
        Assert.That(Down(), Is.True);
        Release(pad.buttonEast);
        Assert.That(Down(), Is.True, "the toggle stays");
        Press(pad.buttonEast);
        Assert.That(Down(), Is.False, "the second press ends it");
        Release(pad.buttonEast);
        Press(keys.cKey);
        Assert.That(Down(), Is.True);
        Release(keys.cKey);
        Assert.That(Down(), Is.False);
    }

    [Test]
    public void OnBothDevicesHold()
    {
        input.holdToCrouch = true;
        for (int i = 0; i < 3; i++)
        {
            Press(pad.buttonEast);
            Assert.That(Down(), Is.True);
            Assert.That(Down(), Is.True);
            Release(pad.buttonEast);
            Assert.That(Down(), Is.False);
            Press(keys.cKey);
            Assert.That(Down(), Is.True);
            Release(keys.cKey);
            Assert.That(Down(), Is.False);
        }
    }

    [Test]
    public void AToggleThatIsOnEndsWhenHoldingBegins()
    {
        Press(pad.buttonEast);
        Down();
        Release(pad.buttonEast);
        Assert.That(Down(), Is.True);
        input.holdToCrouch = true;
        Assert.That(Down(), Is.False);

        input.holdToCrouch = false;
        Press(pad.buttonEast);
        Down();
        input.holdToCrouch = true;
        Assert.That(Down(), Is.True, "the button is still down");
        Release(pad.buttonEast);
        Assert.That(Down(), Is.False);
    }

    [Test]
    public void AReleaseWhileCrouchIsOffDoesNotKeepHimDown()
    {
        input.holdToCrouch = true;
        Press(keys.cKey);
        Assert.That(Down(), Is.True);
        input.crouchEnabled = false;
        Release(keys.cKey);
        Down();
        input.crouchEnabled = true;
        Assert.That(Down(), Is.False);
    }

    [Test]
    public void TheGameKeepsHimDownAndLetsGo()
    {
        input.holdToCrouch = true;
        input.keepCrouched = true;
        Assert.That(Down(), Is.True);
        Assert.That(input.CrouchButton, Is.False, "it is not the player who wants it");
        input.keepCrouched = false;
        Assert.That(Down(), Is.False);
    }

    [Test]
    public void ATapShorterThanAFrameIsSeen()
    {
        input.holdToCrouch = true;
        Down();
        Press(pad.buttonEast, queueEventOnly: true);
        Release(pad.buttonEast, queueEventOnly: true);
        InputSystem.Update();
        Assert.That(input.CrouchButton, Is.False);
        Assert.That(input.CrouchButtonPressed, Is.True);
        Down();
        Assert.That(input.CrouchButtonPressed, Is.False);
    }

    [Test]
    public void MostOfTheStickCanBeAllOfIt()
    {
        input.fullStickAt = 0.55f;
        Set(pad.leftStick, new Vector2(0f, 0.7f));
        input.Poll();
        Assert.That(input.MoveInput.magnitude, Is.EqualTo(1f).Within(1e-4f));
        Set(pad.leftStick, new Vector2(0f, 0.3f));
        input.Poll();
        Assert.That(input.MoveInput.magnitude, Is.InRange(0.1f, 0.7f), "a small push is still slower");
        Set(pad.leftStick, Vector2.zero);
        Press(keys.wKey);
        input.Poll();
        Assert.That(input.MoveInput, Is.EqualTo(Vector2.up));
        Release(keys.wKey);
        input.fullStickAt = 1f;
        Set(pad.leftStick, new Vector2(0f, 0.7f));
        input.Poll();
        Assert.That(input.MoveInput.magnitude, Is.InRange(0.5f, 0.9f), "as pushed");
    }

    [Test]
    public void TheSprintButtonCanDoNothing()
    {
        input.runsByDefault = true;
        input.sprintButtonWalks = false;
        Press(keys.wKey);
        Assert.That(Runs(), Is.True);
        Press(keys.leftShiftKey);
        Assert.That(Runs(), Is.True);
        Assert.That(Runs(), Is.True);
        Release(keys.leftShiftKey);
        Assert.That(Runs(), Is.True);
        Release(keys.wKey);
        Set(pad.leftStick, new Vector2(0f, 1f));
        for (int i = 0; i < 3; i++)
        {
            Press(pad.leftStickButton);
            Assert.That(Runs(), Is.True);
            Release(pad.leftStickButton);
            Assert.That(Runs(), Is.True);
        }

        // Given back in the middle of a press: that press means nothing until it is let go.
        Press(pad.leftStickButton);
        Runs();
        input.runsByDefault = false;
        input.sprintButtonWalks = true;
        Assert.That(Runs(), Is.False);
        Release(pad.leftStickButton);
        Assert.That(Runs(), Is.False);
        Press(pad.leftStickButton);
        Assert.That(Runs(), Is.True, "the toggle works as ever");
    }
}
