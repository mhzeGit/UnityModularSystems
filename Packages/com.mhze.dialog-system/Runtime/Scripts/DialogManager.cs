// Central dialog controller. Plays a DialogSequence on a Canvas DialogView, reveals text with an optional typewriter effect, advances on input or after each line's duration, and raises started/finished/line-changed events. Ask puts a question in the bubble with numbered answer buttons above it (DialogChoiceView) and reports the answer picked. Access the active instance through DialogManager.Instance, or call Play from any script with a sequence reference.

using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace MHZE.DialogSystem
{
[DisallowMultipleComponent]
public class DialogManager : MonoBehaviour
{
    [Header("UI")]
    [SerializeField] private DialogView view;

    [Header("Input")]
    [Tooltip("Optional advance action. When empty, Space, Enter, left mouse button and the gamepad's south button (A / Cross) advance the dialog.")]
    [SerializeField] private InputActionReference advanceAction;

    [Header("Behaviour")]
    [Tooltip("Keep the manager and its canvas alive when a new scene loads.")]
    [SerializeField] private bool keepAcrossScenes;

    [Tooltip("Characters revealed per second. 0 shows every line instantly.")]
    [Min(0f)]
    [SerializeField] private float charactersPerSecond = 45f;

    [Tooltip("Advance a line automatically once its duration has elapsed.")]
    [SerializeField] private bool autoAdvance = true;

    [Tooltip("Optional audio source used to play a line's voice-over clip.")]
    [SerializeField] private AudioSource voiceSource;

    [Header("Choices")]
    [Tooltip("The answer buttons of a question (Ask). Empty = built at runtime above the speech bubble, in the line's font.")]
    [SerializeField] private DialogChoiceView choiceView;

    [Tooltip("Optional sound when another answer is highlighted.")]
    [SerializeField] private AudioClip choiceMoveSound;

    [Tooltip("Optional sound when an answer is picked.")]
    [SerializeField] private AudioClip choicePickSound;

    [Tooltip("Optional sound when the player tries to pick a disabled answer.")]
    [SerializeField] private AudioClip choiceDeniedSound;

    private readonly List<DialogLine> runtimeLines = new();

    private DialogSequence currentSequence;
    private DialogSequence runtimeSequence;
    private string speakerOverride;
    private int currentIndex = -1;
    private string currentSpeaker;
    private string fullText = string.Empty;
    private float revealedCharacters;
    private float lineTimer;
    private bool lineRevealed;
    private bool choosing;
    private Action<int> choiceCallback;
    private readonly List<DialogChoice> choices = new();
    private AudioSource uiSource;

    /// <summary>The active manager, or null when none exists in the scene.</summary>
    public static DialogManager Instance { get; private set; }

    public event Action<DialogSequence> DialogStarted;

    /// <summary>Raised when a conversation ends, whether it completed or was stopped.</summary>
    public event Action<DialogSequence> DialogFinished;

    /// <summary>Raised for every line with its speaker name and full (not typed-out) text.</summary>
    public event Action<string, string> LineChanged;

    public bool IsPlaying { get; private set; }

    /// <summary>A question asked with <see cref="Ask"/> is waiting for its answer.</summary>
    public bool IsChoosing => choosing;

    /// <summary>The answers of the question waiting now (empty when none is).</summary>
    public IReadOnlyList<DialogChoice> CurrentChoices => choices;

    /// <summary>Raised with the index of the answer picked (after the bubble is hidden, before the Ask callback).</summary>
    public event Action<int> ChoiceMade;

    /// <summary>Raised when a waiting question is dropped without an answer (CancelChoice, Play or Stop over it, disabling).</summary>
    public event Action ChoiceCancelled;

    /// <summary>The answer buttons in use (built on first need when none is assigned).</summary>
    public DialogChoiceView ChoiceView => EnsureChoiceView();

    public DialogSequence CurrentSequence => currentSequence;

    /// <summary>The zero-based line currently shown, or -1 when no line is active.</summary>
    public int CurrentLineIndex => IsPlaying ? currentIndex : -1;

    public DialogView View => view;

    /// <summary>Refreshes the visible line after its sequence asset has been edited.</summary>
    public void RefreshCurrentLineFromSequence()
    {
        if (!IsPlaying || currentSequence == null || currentIndex < 0)
        {
            return;
        }

        DialogLine line = currentSequence.GetLine(currentIndex);
        if (line == null)
        {
            return;
        }

        currentSpeaker = !string.IsNullOrWhiteSpace(speakerOverride)
            ? speakerOverride
            : (!string.IsNullOrWhiteSpace(line.Speaker) ? line.Speaker : currentSequence.DefaultSpeaker);
        fullText = line.Text ?? string.Empty;
        revealedCharacters = fullText.Length;
        lineRevealed = true;
        lineTimer = line.Duration;

        if (view != null)
        {
            view.SetSpeaker(currentSpeaker);
            view.SetText(fullText);
            view.SetContinueVisible(WaitsForPlayer(line));
        }

        LineChanged?.Invoke(currentSpeaker, fullText);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[DialogManager] More than one DialogManager exists; destroying the duplicate on '" + name + "'.", this);
            Destroy(gameObject);
            return;
        }

        Instance = this;
        IsPlaying = false;
        currentIndex = -1;
        currentSequence = null;

        if (keepAcrossScenes)
        {
            DontDestroyOnLoad(gameObject);
        }

        if (view != null)
        {
            view.Hide();
            view.SetContinueVisible(false);
        }
    }

    private void OnDisable()
    {
        if (choosing)
        {
            DropChoice();
        }

        IsPlaying = false;
        currentIndex = -1;
        currentSequence = null;

        if (voiceSource != null)
        {
            voiceSource.Stop();
        }

        DestroyRuntimeSequence();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>Starts the sequence from its first line. Replaces any conversation already playing.</summary>
    public void Play(DialogSequence sequence, string speaker = null)
    {
        if (sequence == null || sequence.LineCount == 0)
        {
            Stop();
            return;
        }

        if (choosing)
        {
            DropChoice();
        }

        if (runtimeSequence != null && runtimeSequence != sequence)
        {
            DestroyRuntimeSequence();
        }

        speakerOverride = string.IsNullOrWhiteSpace(speaker) ? null : speaker;
        currentSequence = sequence;
        currentIndex = -1;
        IsPlaying = true;

        if (view != null)
        {
            view.Show();
        }

        DialogStarted?.Invoke(sequence);
        NextLine();
    }

    /// <summary>Convenience overload for quick runtime dialog: Play("Girlfriend", "Hello!", "Welcome!").</summary>
    public void Play(string speaker, params string[] lines)
    {
        if (lines == null || lines.Length == 0)
        {
            Stop();
            return;
        }

        DialogSequence sequence = ScriptableObject.CreateInstance<DialogSequence>();
        sequence.name = "RuntimeDialog";

        runtimeLines.Clear();
        for (int i = 0; i < lines.Length; i++)
        {
            runtimeLines.Add(new DialogLine(speaker, lines[i]));
        }

        sequence.SetLines(runtimeLines);
        DestroyRuntimeSequence(); // the one this replaces
        runtimeSequence = sequence;
        Play(sequence, speaker);
    }

    /// <summary>Reveals the rest of the current line, or moves to the next line when it is already revealed.</summary>
    public void Advance()
    {
        if (!IsPlaying)
        {
            return;
        }

        if (!lineRevealed)
        {
            RevealAll();
            return;
        }

        NextLine();
    }

    /// <summary>Ends the conversation immediately and hides the dialog UI.</summary>
    public void Stop()
    {
        if (choosing)
        {
            DropChoice();
            End();
        }

        if (!IsPlaying && currentSequence == null)
        {
            return;
        }

        DialogSequence stopped = currentSequence;
        DialogSequence made = TakeRuntimeSequence();
        End();
        if (stopped != null)
        {
            DialogFinished?.Invoke(stopped);
        }

        DestroySequence(made);
    }

    private void Update()
    {
        TrackInputDevice();

        // The game stands still (a pause menu): the conversation waits with it. It runs on real time otherwise. The frame in which
        // the game goes on has no time in it either: the press that closed the menu does not skip a line.
        if (Time.timeScale <= 0f || Time.deltaTime <= 0f)
        {
            return;
        }

        if (choosing)
        {
            UpdateQuestion();
            return;
        }

        if (!IsPlaying)
        {
            return;
        }

        if (WasAdvancePressed())
        {
            Advance();
            return;
        }

        if (!lineRevealed)
        {
            Reveal();
            return;
        }

        DialogLine line = currentSequence != null ? currentSequence.GetLine(currentIndex) : null;
        if (autoAdvance && line != null && line.Duration > 0f)
        {
            lineTimer -= Time.unscaledDeltaTime;
            if (lineTimer <= 0f)
            {
                NextLine();
            }
        }
    }

    /// <summary>
    /// Asks the player a question: the bubble shows <paramref name="speaker"/> and <paramref name="question"/> (typed out like a
    /// line) and, once it is fully shown, the answers appear above it as buttons numbered from 1. The mouse cursor is freed
    /// while they are up. Picking an enabled answer hides everything and calls <paramref name="onChosen"/> with its index;
    /// a disabled answer is greyed out, struck through and cannot be picked. Replaces any conversation or question already
    /// showing. The question stays until it is answered, <see cref="CancelChoice"/> is called, or another sequence is played
    /// over it (which raises <see cref="ChoiceCancelled"/>: ask again if the answer is still needed).
    /// </summary>
    public void Ask(string speaker, string question, IList<DialogChoice> options, Action<int> onChosen)
    {
        if (options == null || options.Count == 0)
        {
            Debug.LogWarning("[DialogManager] Ask needs at least one answer.", this);
            return;
        }

        if (IsPlaying || currentSequence != null)
        {
            Stop();
        }
        else if (choosing)
        {
            DropChoice();
        }

        choices.Clear();
        choices.AddRange(options);
        choiceCallback = onChosen;
        choosing = true;
        speakerOverride = null;
        currentSpeaker = speaker ?? string.Empty;
        fullText = question ?? string.Empty;
        revealedCharacters = 0f;
        lineRevealed = charactersPerSecond <= 0f || fullText.Length == 0;

        if (view != null)
        {
            view.Show();
            view.SetSpeaker(currentSpeaker);
            view.SetText(lineRevealed ? fullText : string.Empty);
            view.SetContinueVisible(false);
        }

        if (voiceSource != null)
        {
            voiceSource.Stop();
        }

        LineChanged?.Invoke(currentSpeaker, fullText);
        if (lineRevealed)
        {
            ShowChoices();
        }
    }

    /// <summary>Picks an answer of the waiting question as if the player had (tools, tests). False when it is not available.</summary>
    public bool Choose(int index)
    {
        if (!choosing || index < 0 || index >= choices.Count || !choices[index].Enabled)
        {
            return false;
        }

        Action<int> callback = choiceCallback;
        choosing = false;
        choiceCallback = null;
        PlayUi(choicePickSound);
        if (choiceView != null)
        {
            choiceView.Hide();
        }

        End();
        choices.Clear();
        ChoiceMade?.Invoke(index);
        callback?.Invoke(index);
        return true;
    }

    /// <summary>Drops the waiting question without an answer and hides the bubble.</summary>
    public void CancelChoice()
    {
        if (!choosing)
        {
            return;
        }

        DropChoice();
        End();
    }

    private void DropChoice()
    {
        choosing = false;
        choiceCallback = null;
        choices.Clear();
        if (choiceView != null)
        {
            choiceView.Hide();
        }

        ChoiceCancelled?.Invoke();
    }

    private void UpdateQuestion()
    {
        if (lineRevealed)
        {
            if (choiceView != null && !choiceView.IsShown)
            {
                ShowChoices();
            }

            return;
        }

        if (WasAdvancePressed())
        {
            RevealAll();
            return;
        }

        Reveal();
    }

    private void ShowChoices()
    {
        DialogChoiceView buttons = EnsureChoiceView();
        if (buttons == null)
        {
            Debug.LogWarning("[DialogManager] No DialogView to show the answers on.", this);
            return;
        }

        buttons.Show(choices, i => Choose(i), _ => PlayUi(choiceMoveSound), _ => PlayUi(choiceDeniedSound));
    }

    private DialogChoiceView EnsureChoiceView()
    {
        if (choiceView != null || view == null)
        {
            return choiceView;
        }

        Transform parent = view.PanelRoot != null ? view.PanelRoot.transform : view.transform;
        var go = new GameObject("DialogChoices", typeof(RectTransform));
        go.transform.SetParent(parent, false);
        choiceView = go.AddComponent<DialogChoiceView>();
        choiceView.MatchText(view.DialogText);
        return choiceView;
    }

    private void PlayUi(AudioClip clip)
    {
        if (clip == null)
        {
            return;
        }

        if (uiSource == null)
        {
            uiSource = gameObject.AddComponent<AudioSource>();
            uiSource.playOnAwake = false;
            uiSource.spatialBlend = 0f;
        }

        uiSource.PlayOneShot(clip);
    }

    private void NextLine()
    {
        while (true)
        {
            currentIndex++;
            if (currentSequence == null || currentIndex >= currentSequence.LineCount)
            {
                Finish();
                return;
            }

            DialogLine line = currentSequence.GetLine(currentIndex);
            if (line != null && !string.IsNullOrWhiteSpace(line.Text))
            {
                Show(line);
                return;
            }
        }
    }

    private void Show(DialogLine line)
    {
        currentSpeaker = !string.IsNullOrWhiteSpace(speakerOverride)
            ? speakerOverride
            : (!string.IsNullOrWhiteSpace(line.Speaker) ? line.Speaker : currentSequence.DefaultSpeaker);

        fullText = line.Text;
        revealedCharacters = 0f;
        lineRevealed = charactersPerSecond <= 0f || fullText.Length == 0;
        lineTimer = line.Duration;

        if (view != null)
        {
            view.SetSpeaker(currentSpeaker);
            view.SetText(lineRevealed ? fullText : string.Empty);
            view.SetContinueVisible(lineRevealed && WaitsForPlayer(line));
        }

        if (voiceSource != null)
        {
            voiceSource.Stop();
            if (line.VoiceOver != null)
            {
                voiceSource.clip = line.VoiceOver;
                voiceSource.Play();
            }
        }

        LineChanged?.Invoke(currentSpeaker, fullText);
    }

    private void Reveal()
    {
        revealedCharacters += Mathf.Max(charactersPerSecond, 0f) * Time.unscaledDeltaTime;
        int count = Mathf.Clamp(Mathf.FloorToInt(revealedCharacters), 0, fullText.Length);
        if (count >= fullText.Length)
        {
            RevealAll();
            return;
        }

        if (view != null)
        {
            view.SetText(fullText.Substring(0, count));
        }
    }

    private void RevealAll()
    {
        lineRevealed = true;
        if (view != null)
        {
            view.SetText(fullText);
            view.SetContinueVisible(!choosing && WaitsForPlayer(currentSequence != null ? currentSequence.GetLine(currentIndex) : null));
        }

        if (choosing)
        {
            ShowChoices();
        }
    }

    private void Finish()
    {
        DialogSequence finished = currentSequence;
        DialogSequence made = TakeRuntimeSequence();
        End();
        if (finished != null)
        {
            DialogFinished?.Invoke(finished);
        }

        DestroySequence(made);
    }

    private void End()
    {
        IsPlaying = false;
        currentIndex = -1;
        currentSequence = null;

        if (voiceSource != null)
        {
            voiceSource.Stop();
        }

        if (view != null)
        {
            view.SetContinueVisible(false);
            view.Hide();
        }
    }

    private void DestroyRuntimeSequence() => DestroySequence(TakeRuntimeSequence());

    // Taken before the finished event, so that new text started by a listener is not destroyed with the old.
    private DialogSequence TakeRuntimeSequence()
    {
        DialogSequence made = runtimeSequence;
        runtimeSequence = null;
        return made;
    }

    private static void DestroySequence(DialogSequence sequence)
    {
        if (sequence == null)
        {
            return;
        }

        if (Application.isPlaying)
        {
            Destroy(sequence);
        }
        else
        {
            DestroyImmediate(sequence);
        }
    }

    /// <summary>A line that advances by itself shows no continue hint, so it does not read as "press to go on".</summary>
    private bool WaitsForPlayer(DialogLine line) => !(autoAdvance && line != null && line.Duration > 0f);

    // Which device the player used last, so the continue hint names the right button.
    private bool usingGamepad;
    private bool usingPlayStation;

    private void TrackInputDevice()
    {
        bool gamepad = usingGamepad;
        bool wasPlayStation = usingPlayStation;
        Gamepad pad = Gamepad.current;
        if (pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame
                            || pad.buttonWest.wasPressedThisFrame || pad.buttonNorth.wasPressedThisFrame
                            || pad.startButton.wasPressedThisFrame
                            || pad.leftStick.ReadValue().sqrMagnitude > 0.16f
                            || pad.rightStick.ReadValue().sqrMagnitude > 0.16f))
        {
            gamepad = true;
            usingPlayStation = pad is UnityEngine.InputSystem.DualShock.DualShockGamepad;
        }
        else
        {
            Keyboard keyboard = Keyboard.current;
            Mouse mouse = Mouse.current;
            if ((keyboard != null && keyboard.anyKey.wasPressedThisFrame)
                || (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.delta.ReadValue().sqrMagnitude > 9f)))
            {
                gamepad = false;
            }
        }

        if (gamepad == usingGamepad && usingPlayStation == wasPlayStation)
        {
            return;
        }

        usingGamepad = gamepad;
        if (view != null)
        {
            view.SetContinueForGamepad(usingGamepad, usingPlayStation);
        }
    }

    private bool WasAdvancePressed()
    {
        if (advanceAction != null && advanceAction.action != null)
        {
            return advanceAction.action.WasPressedThisFrame();
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.spaceKey.wasPressedThisFrame || keyboard.enterKey.wasPressedThisFrame))
        {
            return true;
        }

        Gamepad pad = Gamepad.current;
        if (pad != null && pad.buttonSouth.wasPressedThisFrame)
        {
            return true;
        }

        Mouse mouse = Mouse.current;
        return mouse != null && mouse.leftButton.wasPressedThisFrame;
    }
}
}
