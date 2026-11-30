using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class DirectCodeTyping : MonoBehaviour
{
    [Header("Your Existing Text Component")]
    [SerializeField] private TMP_Text codeTextComponent;

    [Header("Optional Unity UI Submit Button")]
    [Tooltip("Optional: use only if your IDE has a Unity UI Button. If it uses sprites, add IdeChallengeSubmitButton to a sprite/collider instead.")]
    [SerializeField] private Button submitChallengeButton;

    private bool isEditingActive = false;
    private string currentCodeContent = "";
    private int cursorIndex = 0;
    private bool isSubscribed = false;

    public string CurrentCode => currentCodeContent;
    public int CursorIndex => cursorIndex;

    // Shared by Ctrl+Enter, a standard UI Button, or IdeChallengeSubmitButton.
    public bool CanSubmitChallenge =>
        isEditingActive && SteveScreenShareManager.HasPendingChallenge &&
        !NullProgrammer.Showcase.ShowcasePanel.IsOpen;

    private void Awake()
    {
        if (submitChallengeButton != null)
        {
            submitChallengeButton.onClick.AddListener(SubmitFromButton);
            submitChallengeButton.gameObject.SetActive(false);
        }
    }

    public void RestoreEditing(string code, int cursor)
    {
        StartEditing(code);
        cursorIndex = Mathf.Clamp(cursor, 0, currentCodeContent.Length);
        UpdateDisplay();
    }

    private void Update()
    {
        if (isEditingActive && !isSubscribed && Keyboard.current != null)
        {
            Keyboard.current.onTextInput += OnTextInput;
            isSubscribed = true;
        }

        // A Unity UI Button is supported, though this game's IDE is sprite based.
        if (submitChallengeButton != null)
        {
            bool visible = isEditingActive && SteveScreenShareManager.HasPendingChallenge;
            if (submitChallengeButton.gameObject.activeSelf != visible)
                submitChallengeButton.gameObject.SetActive(visible);
            submitChallengeButton.interactable = CanSubmitChallenge;
        }

        if (!isEditingActive || Keyboard.current == null ||
            NullProgrammer.Showcase.ShowcasePanel.IsOpen) return;

        // Handle Arrow Keys for Navigation
        if (Keyboard.current.leftArrowKey.wasPressedThisFrame)
        {
            if (cursorIndex > 0) cursorIndex--;
            UpdateDisplay();
        }
        else if (Keyboard.current.rightArrowKey.wasPressedThisFrame)
        {
            if (cursorIndex < currentCodeContent.Length) cursorIndex++;
            UpdateDisplay();
        }
        else if (Keyboard.current.upArrowKey.wasPressedThisFrame)
        {
            MoveCursorVertical(-1);
            UpdateDisplay();
        }
        else if (Keyboard.current.downArrowKey.wasPressedThisFrame)
        {
            MoveCursorVertical(1);
            UpdateDisplay();
        }

        if (Keyboard.current.backspaceKey.wasPressedThisFrame && cursorIndex > 0)
        {
            currentCodeContent = currentCodeContent.Remove(cursorIndex - 1, 1);
            cursorIndex--;
            UpdateDisplay();
        }

        if (Keyboard.current.deleteKey.wasPressedThisFrame && cursorIndex < currentCodeContent.Length)
        {
            currentCodeContent = currentCodeContent.Remove(cursorIndex, 1);
            UpdateDisplay();
        }

        if (Keyboard.current.enterKey.wasPressedThisFrame ||
            Keyboard.current.numpadEnterKey.wasPressedThisFrame)
        {
            if (Keyboard.current.ctrlKey.isPressed)
            {
                SubmitFromButton(); // Identical validated path as the on-screen button.
                return;
            }

            currentCodeContent = currentCodeContent.Insert(cursorIndex, "\n");
            cursorIndex++;
            UpdateDisplay();
        }
    }

    private void OnDisable()
    {
        UnsubscribeInput();
        if (submitChallengeButton != null)
            submitChallengeButton.gameObject.SetActive(false);
    }

    private void OnDestroy()
    {
        if (submitChallengeButton != null)
            submitChallengeButton.onClick.RemoveListener(SubmitFromButton);
    }

    private void OnTextInput(char c)
    {
        if (!isEditingActive || NullProgrammer.Showcase.ShowcasePanel.IsOpen) return;
        if (Keyboard.current != null && Keyboard.current.ctrlKey.isPressed) return;
        if (c == '\b' || c == 127) return;
        if (c == '\r') c = '\n';

        currentCodeContent = currentCodeContent.Insert(cursorIndex, c.ToString());
        cursorIndex++;
        UpdateDisplay();
    }

    public void StartEditing(string initialCode)
    {
        isEditingActive = true;
        currentCodeContent = string.IsNullOrEmpty(initialCode) ? "" : initialCode;
        cursorIndex = currentCodeContent.Length;
        UpdateDisplay();

        if (!isSubscribed && Keyboard.current != null)
        {
            Keyboard.current.onTextInput += OnTextInput;
            isSubscribed = true;
        }
        if (submitChallengeButton != null)
            submitChallengeButton.gameObject.SetActive(SteveScreenShareManager.HasPendingChallenge);
    }

    private void UnsubscribeInput()
    {
        if (isSubscribed && Keyboard.current != null)
        {
            Keyboard.current.onTextInput -= OnTextInput;
            isSubscribed = false;
        }
    }

    private void MoveCursorVertical(int direction)
    {
        int currentLineStart = currentCodeContent.LastIndexOf('\n', Mathf.Max(0, cursorIndex - 1)) + 1;
        int column = cursorIndex - currentLineStart;

        if (direction < 0)
        {
            if (currentLineStart > 0)
            {
                int prevLineEnd = currentLineStart - 2;
                int prevLineStart = currentCodeContent.LastIndexOf('\n', Mathf.Max(0, prevLineEnd)) + 1;
                int prevLineLength = (prevLineEnd - prevLineStart) + 1;
                cursorIndex = prevLineStart + Mathf.Min(column, prevLineLength);
            }
        }
        else
        {
            int nextLineStart = currentCodeContent.IndexOf('\n', cursorIndex);
            if (nextLineStart != -1)
            {
                nextLineStart++;
                int nextLineEnd = currentCodeContent.IndexOf('\n', nextLineStart);
                if (nextLineEnd == -1) nextLineEnd = currentCodeContent.Length;
                int nextLineLength = nextLineEnd - nextLineStart;
                cursorIndex = nextLineStart + Mathf.Min(column, nextLineLength);
            }
        }
    }

    private void UpdateDisplay()
    {
        if (codeTextComponent != null)
        {
            string displayString = currentCodeContent;
            if (cursorIndex <= displayString.Length)
                displayString = displayString.Insert(cursorIndex, "_");
            else
                displayString += "_";

            codeTextComponent.text = displayString;
        }
    }

    /// <summary>Call from a Unity UI Button's OnClick, or from a sprite button.</summary>
    public void SubmitFromButton()
    {
        if (!CanSubmitChallenge) return;
        SubmitCode();
    }

    private void SubmitCode()
    {
        if (!CanSubmitChallenge || SteveScreenShareManager.Instance == null) return;

        isEditingActive = false;
        UnsubscribeInput();
        if (submitChallengeButton != null)
            submitChallengeButton.gameObject.SetActive(false);

        if (codeTextComponent != null)
            codeTextComponent.text = currentCodeContent;

        // Same path/validation for both submission mechanisms.
        SteveScreenShareManager.Instance.SubmitPlayerCode(currentCodeContent.Trim());
    }
}
