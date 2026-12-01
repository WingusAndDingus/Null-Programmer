using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NullProgrammer.Day2;
using UnityEngine;
using UnityEngine.SceneManagement;

public class DayNarrativeExecutor : MonoBehaviour
{
    private static DayNarrativeExecutor monitorExecutor;

    [Header("Day Sequences Config")]
    [Tooltip("Assign day assets here in order: Index 0 = Day 1, Index 1 = Day 2, etc.")]
    [SerializeField] private List<DaySequenceData> daySequences = new List<DaySequenceData>();

    private DaySequenceData currentDayData;
    private string lastExecutedStepID = null;
    private SceneSwitcher sceneSwitch;
    private readonly CancellationTokenSource lifetime = new CancellationTokenSource();
    private CancellationToken cancellationToken;
    private CancellationTokenSource dayLifetime;
    private bool wasOnCenterMonitor;

    private void Awake()
    {
        cancellationToken = lifetime.Token;
        if (gameObject.scene.name != SceneSwitcher.CenterMonitorScene) return;

        if (monitorExecutor != null)
        {
            enabled = false;
            Destroy(gameObject);
            return;
        }

        monitorExecutor = this;
        wasOnCenterMonitor = true;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnMonitorSceneLoaded;
    }

    private void OnDestroy()
    {
        if (monitorExecutor == this)
        {
            SceneManager.sceneLoaded -= OnMonitorSceneLoaded;
            monitorExecutor = null;
        }
        if (dayLifetime != null) { dayLifetime.Cancel(); dayLifetime.Dispose(); }
        lifetime.Cancel();
        lifetime.Dispose();
    }

    private void OnMonitorSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode != LoadSceneMode.Single) return;

        bool isCenterMonitor = scene.name == SceneSwitcher.CenterMonitorScene;
        bool hasPendingDialogue = DialogueManager.Instance != null && DialogueManager.Instance.HasPendingDialogue;
        bool hasPendingCodeChallenge = SteveScreenShareManager.HasPendingChallenge;
        bool hasPendingCodingChallenge = SteveScreenShareManager.HasPendingChallenge;
        // Keep the live narrative await while dialogue OR an IDE challenge is pending.
        // Otherwise a monitor switch destroys the executor mid-challenge.
        if (!SceneSwitcher.IsMonitorScene(scene.name) ||
            (wasOnCenterMonitor && !isCenterMonitor &&
             !hasPendingDialogue && !hasPendingCodingChallenge))
        {
            Destroy(gameObject);
            return;
        }

        wasOnCenterMonitor = isCenterMonitor;
        sceneSwitch = FindAnyObjectByType<SceneSwitcher>();
    }

    private async Task WaitForCenterMonitorAsync(CancellationToken token)
    {
        if (monitorExecutor != this) return;
        while (SceneManager.GetActiveScene().name != SceneSwitcher.CenterMonitorScene ||
            (ZoomScreenShareController.Instance != null && !ZoomScreenShareController.Instance.IsReady))
        {
            token.ThrowIfCancellationRequested();
            await Task.Yield();
        }
        token.ThrowIfCancellationRequested();
    }

    private void Start()
    {
        GameManager.EnsureInstance();
        sceneSwitch = FindAnyObjectByType<SceneSwitcher>();
        int currentDay = GameManager.Instance != null ? GameManager.Instance.CurrentDay : 1;
        Debug.Log($"[DayNarrativeExecutor] GameManager CurrentDay is currently: {(GameManager.Instance != null ? GameManager.Instance.CurrentDay : -1)}");
        LoadAndExecuteDay(currentDay);
    }

    public void LoadAndExecuteDay(int dayNumber)
    {
        int targetIndex = dayNumber - 1;
        if (targetIndex < 0 || targetIndex >= daySequences.Count)
        {
            Debug.LogError($"[DayNarrativeExecutor] No DaySequenceData assigned for Day {dayNumber}.");
            return;
        }

        if (dayLifetime != null) { dayLifetime.Cancel(); dayLifetime.Dispose(); }
        dayLifetime = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
        cancellationToken = dayLifetime.Token;
        lastExecutedStepID = null;
        currentDayData = daySequences[targetIndex];
        _ = RunCurrentStepSafelyAsync(cancellationToken);
    }

    private async Task RunCurrentStepSafelyAsync(CancellationToken cancellationToken)
    {
        try { await RunCurrentStepAsync(cancellationToken); }
        catch (OperationCanceledException) { }
        catch (Exception exception) { Debug.LogException(exception); }
    }

    private void ApplySuspicion(int amount)
    {
        if (amount == 0 || GameManager.Instance == null) return;
        GameManager.Instance.ChangeSteveSuspicion(amount);
    }

    private async Task RunCurrentStepAsync(CancellationToken cancellationToken)
    {
        if (currentDayData == null || cancellationToken.IsCancellationRequested) return;

        string currentStepID = GameManager.Instance.CurrentStep;
        Debug.Log($"[DayNarrativeExecutor] Attempting to run step: '{currentStepID}'");

        if (currentStepID == lastExecutedStepID && DialogueManager.Instance != null && DialogueManager.Instance.IsTypingComplete)
        {
            return;
        }

        NarrativeStep stepData = currentDayData.GetStep(currentStepID);
        if (stepData == null)
        {
            Debug.LogWarning($"[DayNarrativeExecutor] Step '{currentStepID}' not found in Day {currentDayData.dayNumber} data.");
            return;
        }

        // First-run safety net: if the Day 1 Start step is still the original
        // dialogue step rather than the new tutorial enum, display the guide
        // before it. When the explicit tutorial step is present, this is skipped.
        if (currentDayData.dayNumber == 1 &&
            string.Equals(currentStepID, "Start", StringComparison.OrdinalIgnoreCase) &&
            stepData.stepType != NarrativeStepType.DesktopTutorialOverlay)
        {
            Debug.Log("[Day1Tutorial] Day 1 Start has no tutorial step; displaying the introductory guide automatically.");
            await DesktopTutorialOverlay.ShowAndWaitAsync(cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
        }

        lastExecutedStepID = currentStepID;
        NullProgrammer.Audio.GameAudio.Step(stepData.musicCue, stepData.soundCue);
        // 1. Play Dialogue Line if this step has one. Personality advice can select
        //    a level-dependent line without turning those lines into player choices.
        DialogueLine line = ResolveDialogueLine(stepData);
        if (!string.IsNullOrEmpty(line.text))
        {

            if (DialogueManager.Instance != null)
            {
                await DialogueManager.Instance.DisplayLineAndWaitAsync(line, SceneSwitcher.CenterMonitorScene);
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        // 2. Handle Skill Rewards
        if (!string.IsNullOrEmpty(stepData.awardSkillKey))
        {
            PersonalitySkills.TryAwardMilestone(stepData.awardSkillKey);
        }

        // 3. WAIT FOR / TRIGGER GAMEPLAY EVENTS
        switch (stepData.stepType)
        {
            case NarrativeStepType.DesktopTutorialOverlay:
                // The Day 1 desktop guide must not wait for the Zoom call system.
                Debug.Log("[Day1Tutorial] Explicit tutorial step started; waiting for X.");
                await DesktopTutorialOverlay.ShowAndWaitAsync(cancellationToken);
                Debug.Log("[Day1Tutorial] Explicit tutorial step completed.");
                break;

            case NarrativeStepType.Day3BoardExercise:
                await NullProgrammer.Day3Workshop.WorkshopSession.RunAsync(stepData.exerciseIndex, cancellationToken);
                break;

            case NarrativeStepType.Day3BoardEmail:
                await NullProgrammer.Day3Workshop.WorkshopSession.WaitForMailAsync(cancellationToken);
                break;

            case NarrativeStepType.ReceiveMessage:
                await NarrativeMessageDelivery.RunAsync(stepData.message, currentDayData.dayNumber, cancellationToken);
                break;

            case NarrativeStepType.DelaySeconds:
                float waitTime = stepData.delayDuration > 0 ? stepData.delayDuration : 5f;
                Debug.Log($"[DayNarrativeExecutor] Delaying for {waitTime} seconds on step '{stepData.stepID}'...");

                float elapsed = 0f;
                while (elapsed < waitTime)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    elapsed += Time.deltaTime;
                    await Task.Yield();
                }
                break;

            case NarrativeStepType.WaitUntilZoomCall:
                await WaitForCenterMonitorAsync(cancellationToken);
                Task callStarted = NarrativeWaitHelpers.WaitForZoomCall(cancellationToken);
                if (ZoomScreenShareController.Instance != null)
                {
                    ZoomScreenShareController.Instance.TriggerIncomingCall();
                }
                await callStarted;
                break;

            case NarrativeStepType.StartScreenShare:
                await WaitForCenterMonitorAsync(cancellationToken);
                if (ZoomScreenShareController.Instance != null)
                {
                    ZoomScreenShareController.Instance.StartScreenShare();
                }
                break;

            case NarrativeStepType.WaitUntilScreenShareEnd:
                await NarrativeWaitHelpers.WaitForScreenShareEnd(cancellationToken);
                break;

            case NarrativeStepType.WaitUntilCodeCompiled:
                await NarrativeWaitHelpers.WaitForCodeCompilation(cancellationToken);
                break;

            case NarrativeStepType.WaitUntilNarrativeEvent:
                await NarrativeWaitHelpers.WaitForNarrativeEvent(stepData.narrativeEventKey, cancellationToken);
                break;

            case NarrativeStepType.WaitUntilEmailRead:
                Debug.Log($"[DayNarrativeExecutor] Waiting for the Day {currentDayData.dayNumber} email to be read on step '{stepData.stepID}'...");
                await NarrativeWaitHelpers.WaitForEmailRead(cancellationToken);
                Debug.Log($"[DayNarrativeExecutor] Day {currentDayData.dayNumber} email has been read; continuing.");
                break;

            case NarrativeStepType.EndScreenShare:
                await WaitForCenterMonitorAsync(cancellationToken);
                if (ZoomScreenShareController.Instance != null)
                {
                    ZoomScreenShareController.Instance.EndScreenShare();
                }
                break;

            case NarrativeStepType.EndZoomCall:
                await WaitForCenterMonitorAsync(cancellationToken);
                if (ZoomScreenShareController.Instance != null)
                {
                    ZoomScreenShareController.Instance.EndZoomCall();
                }
                break;

            case NarrativeStepType.Day2Exercise:
                await Day2ExerciseWindow.RunAsync(stepData.exerciseIndex, cancellationToken);
                break;

            case NarrativeStepType.TriggerGameEnd:
                await WaitForCenterMonitorAsync(cancellationToken);
                Debug.Log("[DayNarrativeExecutor] Triggering Final Evaluation...");
                GameEndEvaluator evaluator = FindAnyObjectByType<GameEndEvaluator>();
                if (evaluator != null)
                {
                    evaluator.TriggerFinalEvaluation();
                }
                break;
            case NarrativeStepType.SetSteveExpression:
                await WaitForCenterMonitorAsync(cancellationToken);
                if (ZoomScreenShareController.Instance != null)
                {
                    ZoomScreenShareController.Instance.SetSteveExpression(stepData.NewSteveExpression);
                }
                break;
            case NarrativeStepType.SwitchToNightScene:
                string sceneToLoad = !string.IsNullOrEmpty(stepData.targetSceneName) ? stepData.targetSceneName : "NightScene";
                Debug.Log($"[DayNarrativeExecutor] Transitioning to night scene: '{sceneToLoad}'");

                if (sceneSwitch != null)
                {
                    sceneSwitch.LoadScene(sceneToLoad);
                }
                else
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(sceneToLoad);
                }
                break;
            case NarrativeStepType.SteveCodingChallenge:
                if (stepData.steveChallenge != null)
                {
                    NullProgrammer.Audio.GameAudio.BeginActivity(this);
                    try { await RunSteveChallengeAsync(stepData.steveChallenge, cancellationToken); }
                    finally { NullProgrammer.Audio.GameAudio.EndActivity(this); }
                }
                else
                {
                    Debug.LogWarning($"[DayNarrativeExecutor] Step '{stepData.stepID}' is set to SteveCodingChallenge, but no SteveChallengeData asset was assigned!");
                }
                break;
            case NarrativeStepType.DialogueLine:
            case NarrativeStepType.PresentChoices:
                break;

            case NarrativeStepType.WaitUntilRefactoFightCompleted:
                if (DialogueManager.Instance != null) DialogueManager.Instance.HideDialogueUI();

                // Pause the story infinitely until the player clicks the desktop icon and finishes the game
                bool playerWon = await RefactoFightApp.WaitForBattleCompletionAsync(cancellationToken);

                if (!playerWon && !string.IsNullOrEmpty(stepData.alternateNextStepID))
                {
                    stepData.nextStepID = stepData.alternateNextStepID;
                }
                break;
        }

        if (cancellationToken.IsCancellationRequested) return;

        // Apply suspicion shift after the step condition resolves.
        ApplySuspicion(stepData.suspicionChange);

        // 4. Present Choices or Auto-Advance
        if (stepData.choices != null && stepData.choices.Count > 0)
        {
            var levelCache = new Dictionary<HeadPersonality, int>();
            List<DialogueStepChoice> availableChoices = NarrativeChoiceFilter.GetAvailableChoices(
                stepData.choices, personality =>
                {
                    if (!levelCache.TryGetValue(personality, out int level))
                    {
                        level = GetPersonalityLevel(personality);
                        levelCache.Add(personality, level);
                    }
                    return level;
                });

            if (availableChoices.Count == 0)
            {
                Debug.LogError($"[DayNarrativeExecutor] No unlocked choices for '{stepData.stepID}'. Add a Novice fallback.");
                return;
            }

            Debug.Log($"[DayNarrativeExecutor] Step '{stepData.stepID}' has {availableChoices.Count} unlocked choices.");

            (string text, HeadPersonality personality)[] choiceArray = new (string, HeadPersonality)[availableChoices.Count];
            for (int i = 0; i < availableChoices.Count; i++)
            {
                choiceArray[i] = (availableChoices[i].choiceText, availableChoices[i].personality);
            }

            int selectedIndex = await PresentChoicesAsync(choiceArray);
            if (cancellationToken.IsCancellationRequested) return;

            if (selectedIndex >= 0 && selectedIndex < availableChoices.Count)
            {
                DialogueStepChoice chosen = availableChoices[selectedIndex];

                // Personality progression is handled exclusively by milestone skill points
                // and night-time investment. Legacy personalityStatChange values are no
                // longer applied to the old GameManager personality counters.

                // This field already existed in DialogueStepChoice; apply it now.
                ApplySuspicion(chosen.suspicionChange);

                if (!string.IsNullOrEmpty(chosen.targetStepOnClick))
                {
                    GameManager.Instance.setStep(chosen.targetStepOnClick);
                    _ = RunCurrentStepSafelyAsync(cancellationToken);
                }
            }
        }
        else if (!string.IsNullOrEmpty(stepData.nextStepID))
        {
            GameManager.Instance.setStep(stepData.nextStepID);
            _ = RunCurrentStepSafelyAsync(cancellationToken);
        }
    }

    private DialogueLine ResolveDialogueLine(NarrativeStep stepData)
    {
        return NarrativeDialogueAudio.Resolve(stepData, GetPersonalityLevel(stepData.personality));
    }

    private int GetPersonalityLevel(HeadPersonality personality)
    {
        Personality skill;
        switch (personality)
        {
            case HeadPersonality.GrandArchitect: skill = Personality.Architect; break;
            case HeadPersonality.Pragmatist: skill = Personality.Pragmatist; break;
            case HeadPersonality.Sentinel: skill = Personality.Sentinel; break;
            case HeadPersonality.Genius: skill = Personality.Genius; break;
            case HeadPersonality.Detective: skill = Personality.Detective; break;
            default: return 0;
        }

        PersonalitySkills skills = FindAnyObjectByType<PersonalitySkills>();
        return skills != null ? skills.GetLevel(skill) : PersonalitySkills.GetSavedLevel(skill);
    }

    private async Task<int> PresentChoicesAsync((string text, HeadPersonality personality)[] choices)
    {
        if (DialogueManager.Instance == null)
        {
            Debug.LogError("[DayNarrativeExecutor] DialogueManager.Instance is NULL! Cannot present choice bubbles.");
            return -1;
        }

        DialogueChoiceOption[] options = new DialogueChoiceOption[choices.Length];
        for (int i = 0; i < choices.Length; i++)
        {
            options[i] = new DialogueChoiceOption
            {
                text = choices[i].text,
                personality = choices[i].personality
            };
        }

        return await DialogueManager.Instance.PresentChoices(options, SceneSwitcher.CenterMonitorScene);
    }

    public async Task RunSteveChallengeAsync(SteveChallengeData challenge, CancellationToken cancellationToken = default)
    {
        // 1. Display Steve's initial dialogue prompt
        if (DialogueManager.Instance != null && !string.IsNullOrEmpty(challenge.steveDialoguePrompt))
        {
            DialogueLine promptLine = new DialogueLine
            {
                speakerName = "Steve",
                personality = HeadPersonality.None,
                text = challenge.steveDialoguePrompt,
                displayDuration = 4f
            };
            await DialogueManager.Instance.DisplayLineAndWaitAsync(promptLine, SceneSwitcher.CenterMonitorScene);
        }

        // 1.5 Display any configured internal voices using the standard personality color system
        if (challenge.internalVoices != null && challenge.internalVoices.Length > 0 && DialogueManager.Instance != null)
        {
            foreach (var voice in challenge.internalVoices)
            {
                DialogueLine voiceLine = new DialogueLine
                {
                    speakerName = voice.speakerName,
                    personality = voice.personality, // Uses the exact personality config from DialogueManager
                    text = voice.dialogueText,
                    displayDuration = 3.5f
                };

                await DialogueManager.Instance.DisplayLineAndWaitAsync(voiceLine, SceneSwitcher.CenterMonitorScene);
            }
        }

        // 2. Prompt player for code via the IDE interface
        await WaitForCenterMonitorAsync(cancellationToken);

        Debug.Log(
            $"[SkillTest] Scene: {SceneManager.GetActiveScene().name} | " +
            $"Step: {GameManager.Instance?.CurrentStep} | " +
            $"Manager: {SteveScreenShareManager.Instance != null} | " +
            $"IDE Controller: {SteveIdeWindowController.Instance != null} | " +
            $"Pending Challenge: {SteveScreenShareManager.HasPendingChallenge}"
        );

        string playerCode = await SteveScreenShareManager.Instance.PromptPlayerForCodeAsync(challenge);
        // CLOSE THE IDE WINDOW NOW THAT INPUT IS SUBMITTED
        if (SteveIdeWindowController.Instance != null)
        {
            SteveIdeWindowController.Instance.CloseIde();
        }
        bool success = ValidatePlayerCode(playerCode, challenge);
        NullProgrammer.Audio.GameAudio.Play(success ? NullProgrammer.Audio.SfxCue.Pass : NullProgrammer.Audio.SfxCue.Fail);

        if (success)
        {
            // SUCCESS BRANCH
            if (ZoomScreenShareController.Instance != null)
            {
                ZoomScreenShareController.Instance.SetSteveExpression(SteveExpression.ImpressedSteve);
            }

            if (DialogueManager.Instance != null)
            {
                DialogueLine successLine = new DialogueLine
                {
                    speakerName = "Steve",
                    personality = HeadPersonality.None,
                    text = "Ok cool, you can stop sharing your screen",
                    displayDuration = 3.5f
                };
                await DialogueManager.Instance.DisplayLineAndWaitAsync(successLine, SceneSwitcher.CenterMonitorScene);
            }

            await WaitForCenterMonitorAsync(cancellationToken);
            if (ZoomScreenShareController.Instance != null)
            {
                ZoomScreenShareController.Instance.EndScreenShare();
            }

            Debug.Log("Steve coding challenge passed successfully.");
        }
        else
        {
            // FAILURE BRANCH
            if (GameManager.Instance != null)
            {
                GameManager.Instance.ChangeSteveSuspicion(10);
            }

            if (ZoomScreenShareController.Instance != null)
            {
                ZoomScreenShareController.Instance.SetSteveExpression(SteveExpression.SuspiciousSteve);
            }

            string expectedExample = (challenge.acceptedAnswers != null && challenge.acceptedAnswers.Length > 0)
                ? challenge.acceptedAnswers[0]
                : "the correct syntax";

            if (DialogueManager.Instance != null)
            {
                DialogueLine failLine1 = new DialogueLine
                {
                    speakerName = "Steve",
                    personality = HeadPersonality.None,
                    text = $"Hmm, that doesn't seem right. Shouldn't it be something like:\n{expectedExample}",
                    displayDuration = 4.5f
                };
                await DialogueManager.Instance.DisplayLineAndWaitAsync(failLine1, SceneSwitcher.CenterMonitorScene);

                DialogueLine playerRecoveryLine = new DialogueLine
                {
                    speakerName = "You",
                    personality = HeadPersonality.None,
                    text = "Oh yeah you're right, I was just testing you. haha",
                    displayDuration = 3.5f
                };
                await DialogueManager.Instance.DisplayLineAndWaitAsync(playerRecoveryLine, SceneSwitcher.CenterMonitorScene);
            }

            await WaitForCenterMonitorAsync(cancellationToken);
            if (ZoomScreenShareController.Instance != null)
            {
                ZoomScreenShareController.Instance.SetSteveExpression(SteveExpression.DefaultSteve);
            }

            if (DialogueManager.Instance != null)
            {
                DialogueLine failLine2 = new DialogueLine
                {
                    speakerName = "Steve",
                    personality = HeadPersonality.None,
                    text = "Uh ok",
                    displayDuration = 2.5f
                };
                await DialogueManager.Instance.DisplayLineAndWaitAsync(failLine2, SceneSwitcher.CenterMonitorScene);
            }

            Debug.Log("Steve coding challenge failed; recovery dialogue executed.");
        }
    }

    public bool ValidatePlayerCode(string playerInput, SteveChallengeData challengeData)
    {
        if (string.IsNullOrEmpty(playerInput) || challengeData == null || challengeData.acceptedAnswers == null)
            return false;

        // Only the Day 1 entry-point task gets the flexible structural check.
        // Other challenges keep their authored acceptedAnswers behavior.
        if (challengeData.name == "Day1_SteveChallenge" &&
            BattleshipEntryPointValidator.IsValid(playerInput))
            return true;

        string cleanPlayerInput = playerInput.Trim();

        foreach (string accepted in challengeData.acceptedAnswers)
        {
            if (string.IsNullOrEmpty(accepted)) continue;

            string cleanAccepted = accepted.Trim();
            if (cleanPlayerInput == cleanAccepted)
            {
                return true;
            }
        }

        return false;
    }
}
