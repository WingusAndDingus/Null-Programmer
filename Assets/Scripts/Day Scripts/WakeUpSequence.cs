using System;
using System.Collections;
using UnityEngine;

public class WakeUpSequence : MonoBehaviour
{
    [Header("Desktop Reference")]
    [SerializeField] private Startbutton desktopButton;
    [SerializeField] private Startbutton sleepButton;

    private void Awake()
    {
        if (desktopButton != null)
        {
            desktopButton.canInteract = false;
        }

        if (sleepButton != null)
        {
            sleepButton.canInteract = false;
        }
    }

    private IEnumerator Start()
    {
        yield return new WaitForSeconds(1.5f);

        yield return StartCoroutine(PlayAndWait(new DialogueLine
        {
            speakerName = "Me",
            text = "Ugh... My head is pounding. Where am I?",
            personality = HeadPersonality.None
        }));

        yield return StartCoroutine(PlayAndWait(new DialogueLine
        {
            speakerName = "The Detective",
            text = "It seems we have no memory of ourselves, how curious...",
            personality = HeadPersonality.Detective
        }));

        yield return StartCoroutine(PlayAndWait(new DialogueLine
        {
            speakerName = "The Grand Architect",
            text = "We should collect our thoughts and think of how best to move forward.",
            personality = HeadPersonality.GrandArchitect
        }));

        yield return StartCoroutine(PlayAndWait(new DialogueLine
        {
            speakerName = "The Pragmatist",
            text = "Oh hey, shouldn't that be our desktop? Let's just go over there.",
            personality = HeadPersonality.Pragmatist
        }));

        yield return StartCoroutine(PlayAndWait(new DialogueLine
        {
            speakerName = "The Detective",
            text = "Perhaps we could find more clues about our past.",
            personality = HeadPersonality.Detective
        }));

        // Re-enable interactions only after ALL dialogue lines have been clicked through
        if (desktopButton != null)
        {
            desktopButton.canInteract = true;
        }

        if (sleepButton != null)
        {
            sleepButton.canInteract = true;
        }
    }

    private IEnumerator PlayAndWait(DialogueLine line)
    {
        if (DialogueManager.Instance == null) yield break;

        yield return DialogueManager.Instance.PlayDialogueLine(line);
    }
}
