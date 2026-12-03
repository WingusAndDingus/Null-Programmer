using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

/// <summary>
/// Loads every daily JSON conversation from Resources and runs each contact's
/// branching dialogue through the existing NarrativeMessageInbox/MessagingSession.
/// Attach this to the same GameObject as MonitorMessagingApp.
/// </summary>
public sealed class JsonMessageDialogueController : MonoBehaviour
{
    [Header("Automatic JSON Loading")]
    [Tooltip("Place the JSON files in Assets/Resources/Messages Data. Do not include 'Resources/' here.")]
    [SerializeField] private string resourcesFolder = "Messages Data";
    [Tooltip("Optional alternative to Resources: assign all conversation JSON TextAssets here once.")]
    [SerializeField] private TextAsset[] dialogueFileOverrides;

    [Header("Presentation")]
    [Min(0f)][SerializeField] private float messageIntervalSeconds = 1f;
    [SerializeField] private JsonMessageContactPortrait[] contactPortraits;

    [Header("Day 3 Testing Only")]
    [Tooltip("Temporarily sets C02_Birthday before Day 3 conversations start.")]
    [SerializeField] private bool debugBirthdayAlreadyKnown;
    [Tooltip("Temporarily sets C06_Intoxicated before Day 3 conversations start.")]
    [SerializeField] private bool debugIntoxicationAlreadyKnown;

    private sealed class RuntimeConversation
    {
        public JsonMessageDialogueFile data;
        public JsonMessageNode currentNode;
        public MessageConversation contact;
        public string contactId;
        public List<JsonMessageChoice> visibleChoices = new List<JsonMessageChoice>();
        public bool processing;
        public bool finished;
    }

    private readonly Dictionary<string, RuntimeConversation> activeConversations =
        new Dictionary<string, RuntimeConversation>(StringComparer.Ordinal);
    private readonly HashSet<string> startedConversationIds =
        new HashSet<string>(StringComparer.Ordinal);

    private List<JsonMessageDialogueFile> loadedFiles;
    private MessagingSession session;
    private int lastRequestedDay = -1;

    // Internal thoughts belong to the conversation currently open on the monitor.
    // If the player switches contacts while a thought is displayed, dismiss it.
    private string selectedContactId;
    private string activeInternalDialogueContactId;

    public void SetSelectedConversation(string contactId)
    {
        selectedContactId = contactId;

        if (!string.IsNullOrEmpty(activeInternalDialogueContactId) &&
            !string.Equals(activeInternalDialogueContactId, selectedContactId, StringComparison.Ordinal))
        {
            if (DialogueManager.Instance != null)
                DialogueManager.Instance.HideDialogueUI();

            activeInternalDialogueContactId = null;
        }
    }

    private void Awake()
    {
        session = MessagingSession.Get();
        LoadDialogueFiles();
    }

    public bool HandlesConversation(string conversationId)
    {
        return !string.IsNullOrEmpty(conversationId) &&
               activeConversations.ContainsKey(conversationId);
    }
    /// <summary>True only after this JSON conversation has reached a terminal node for today.</summary>
    public bool IsConversationFinished(string conversationId)
    {
        return !string.IsNullOrEmpty(conversationId) &&
            activeConversations.TryGetValue(conversationId, out RuntimeConversation state) &&
            state.finished && !state.processing && state.visibleChoices.Count == 0;
    }


    /// <summary>Called by MonitorMessagingApp when the current in-game day is known/changes.</summary>
    public void TryStartForDay(int currentDay)
    {
        // NP_CONTACT_ROSTER_ASHLEY_MARK_MOM: Ashley is visible starting Day 1,
        // even when she has not yet sent a message; Mark and Mom use the same
        // permanent threads. No message SFX or story stats are applied here.
        EnsureCoreContactRoster(currentDay);
        if (lastRequestedDay == currentDay)
            return;

        lastRequestedDay = currentDay;
        LoadDialogueFiles();

        List<JsonMessageDialogueFile> todaysFiles = loadedFiles
            .Where(file => file != null && file.day == currentDay)
            .OrderBy(file => Mathf.Max(0f, file.delaySeconds))
            .ThenBy(file => file.contact, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (JsonMessageDialogueFile file in todaysFiles)
        {
            string id = GetConversationRunId(file, currentDay);

            if (!startedConversationIds.Add(id))
                continue;

            MessagingSession.JsonConversationProgress progress =
                session.GetJsonConversationProgress(id);

            // If this daily conversation already started before the right-monitor
            // scene was unloaded, restore its exact checkpoint instead of starting it
            // over. Finished conversations are restored as finished; active ones
            // resume from the next undelivered line or the exact reply choices.
            if (progress != null && progress.initialized)
            {
                RestoreConversation(file, progress);
                continue;
            }

            // A conversation that was only waiting on its initial delay keeps the
            // original scheduled arrival time rather than restarting the delay.
            StartCoroutine(StartConversationAfterDelay(file, currentDay));
        }

        Debug.Log("[JsonMessageDialogueController] Scheduled " + todaysFiles.Count +
                  " conversation(s) for Day " + currentDay + ".", this);
    }

    private void EnsureCoreContactRoster(int currentDay)
    {
        if (currentDay < 1) return;
        NarrativeMessageInbox inbox = NarrativeMessageInbox.Get();
        foreach (string contact in new[] { "Ashley", "Mark", "Mom" })
            inbox.EnsureCoreContact(contact.ToLowerInvariant(), contact,
                                    FindPortrait(contact), currentDay);
    }

    private void LoadDialogueFiles()
    {
        if (loadedFiles != null)
            return;

        loadedFiles = new List<JsonMessageDialogueFile>();
        TextAsset[] assets = dialogueFileOverrides != null && dialogueFileOverrides.Length > 0
            ? dialogueFileOverrides
            : Resources.LoadAll<TextAsset>(resourcesFolder);

        if (assets == null || assets.Length == 0)
        {
            Debug.LogError("[JsonMessageDialogueController] No JSON TextAssets found. Move the dialogue files to " +
                           "Assets/Resources/" + resourcesFolder + " or assign Dialogue File Overrides.", this);
            return;
        }

        foreach (TextAsset asset in assets)
        {
            if (asset == null || string.IsNullOrWhiteSpace(asset.text) ||
                !asset.text.Contains("\"conversationId\""))
                continue;

            try
            {
                JsonMessageDialogueFile parsed = JsonUtility.FromJson<JsonMessageDialogueFile>(asset.text);
                // manifest.json and the secret-ending file are intentionally skipped here:
                // they do not represent a normal day/contact conversation.
                if (parsed == null || parsed.day < 1 || parsed.day > 5 ||
                    string.IsNullOrWhiteSpace(parsed.contact) ||
                    string.IsNullOrWhiteSpace(parsed.startNode) || parsed.nodes == null || parsed.nodes.Length == 0 ||
                    (!string.IsNullOrWhiteSpace(parsed.conversationId) &&
                     parsed.conversationId.StartsWith("SecretEnding_", StringComparison.OrdinalIgnoreCase)))
                    continue;

                loadedFiles.Add(parsed);
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[JsonMessageDialogueController] Skipping '" + asset.name + "': " +
                                 exception.Message, asset);
            }
        }

        Debug.Log("[JsonMessageDialogueController] Loaded " + loadedFiles.Count +
                  " day/contact dialogue file(s).", this);
    }

    private IEnumerator StartConversationAfterDelay(JsonMessageDialogueFile data, int currentDay)
    {
        string runId = GetConversationRunId(data, currentDay);
        MessagingSession.JsonConversationProgress progress =
            session.GetOrCreateJsonConversationProgress(runId);

        if (progress == null)
            yield break;

        // delaySeconds is the target arrival time of the first actual contact message.
        // On a brand-new thread, the system banner appears one message interval earlier,
        // so the first contact message still arrives at the requested timestamp.
        if (!progress.scheduled)
        {
            float delay = Mathf.Max(0f, data.delaySeconds);
            string contactId = "narrative_contact_" + NormalizeContactKey(data.contact);
            bool newThreadNeedsBanner = session.GetThread(contactId) == null &&
                !string.IsNullOrWhiteSpace(NormalizeSystemBanner(data.systemBanner));
            bool hasChatOpening = data.openingMessages != null &&
                data.openingMessages.Any(opening => opening != null &&
                    !string.IsNullOrWhiteSpace(opening.text) && IsChatChannel(opening.channel));

            if (newThreadNeedsBanner && hasChatOpening)
                delay = Mathf.Max(0f, delay - messageIntervalSeconds);

            progress.scheduled = true;
            progress.scheduledDeliveryRealtime = Time.realtimeSinceStartup + delay;
        }

        float remainingDelay = Mathf.Max(
            0f, progress.scheduledDeliveryRealtime - Time.realtimeSinceStartup);

        if (remainingDelay > 0f)
            yield return new WaitForSecondsRealtime(remainingDelay);

        // Do not deliver a delayed message if the player has already advanced to another day.
        if (GameManager.EnsureInstance().CurrentDay != currentDay)
            yield break;

        // Another controller instance should never coexist for this side scene, but
        // guard against a duplicate start if one somehow does.
        if (progress.initialized)
        {
            RestoreConversation(data, progress);
            yield break;
        }

        yield return StartCoroutine(StartConversation(data, currentDay, progress));
    }

    private IEnumerator StartConversation(
        JsonMessageDialogueFile data,
        int currentDay,
        MessagingSession.JsonConversationProgress progress)
    {
        session = MessagingSession.Get();
        string contactKey = NormalizeContactKey(data.contact);
        string contactId = "narrative_contact_" + contactKey;
        bool threadAlreadyExists = session.GetThread(contactId) != null;

        JsonMessageOpening[] openings = data.openingMessages ?? new JsonMessageOpening[0];
        int firstChatOpeningIndex = Array.FindIndex(openings, opening => opening != null &&
            !string.IsNullOrWhiteSpace(opening.text) && IsChatChannel(opening.channel));

        string firstChatText = firstChatOpeningIndex >= 0
            ? openings[firstChatOpeningIndex].text
            : "";
        string banner = NormalizeSystemBanner(data.systemBanner);
        bool showSystemBanner = !threadAlreadyExists && !string.IsNullOrWhiteSpace(banner);

        string firstDeliveredText = showSystemBanner
            ? banner
            : (!string.IsNullOrWhiteSpace(firstChatText) ? firstChatText : "...");

        string messageId = GetConversationRunId(data, currentDay) + "_opening";

        var openingMessage = new NarrativeMessageData
        {
            messageId = messageId,
            contactKey = contactKey,
            contactName = data.contact,
            portrait = FindPortrait(data.contact),
            text = firstDeliveredText,
            isSystem = showSystemBanner,
            replies = new MessageConversation.Reply[0],
            waitForReply = false
        };

        // The first delivered item creates/unlocks the persistent contact thread.
        // From this point onward, progress is checkpointed in MessagingSession so a
        // side-monitor unload can never make this conversation start over.
        NarrativeMessageInbox inbox = NarrativeMessageInbox.Get();
        inbox.Deliver(openingMessage, currentDay);

        MessageConversation runtimeContact = inbox.Conversations.FirstOrDefault(c =>
            c != null && string.Equals(c.id, contactId, StringComparison.Ordinal));

        if (runtimeContact == null)
        {
            Debug.LogError("[JsonMessageDialogueController] Could not create contact '" + contactId + "'.", this);
            yield break;
        }

        var state = new RuntimeConversation
        {
            data = data,
            contactId = contactId,
            contact = runtimeContact
        };
        activeConversations[contactId] = state;

        GameManager game = GameManager.EnsureInstance();
        if (currentDay == 3)
        {
            if (debugBirthdayAlreadyKnown) game.SetStoryFlag("C02_Birthday", true);
            if (debugIntoxicationAlreadyKnown) game.SetStoryFlag("C06_Intoxicated", true);
        }

        state.currentNode = FindNode(state, data.startNode);
        if (state.currentNode == null)
        {
            Debug.LogError("[JsonMessageDialogueController] Start node '" + data.startNode +
                           "' was not found in " + data.conversationId + ".", this);
            yield break;
        }

        // There is no yield between applying these effects and saving the checkpoint,
        // so they cannot be replayed by a monitor switch.
        ApplyEffects(state, state.currentNode.onEnter);

        progress.initialized = true;
        progress.currentNodeId = state.currentNode.id;
        progress.isInitialSequence = true;
        progress.initialUsedSystemBanner = showSystemBanner;
        progress.nextLineIndex = 0;
        progress.awaitingChoice = false;
        progress.finished = false;
        progress.visibleChoiceIndices.Clear();

        List<JsonMessageLine> linesToPlay =
            BuildInitialLineSequence(data, showSystemBanner);

        yield return StartCoroutine(PlayLines(state, linesToPlay, progress));

        CaptureVisibleChoices(state, state.currentNode, progress);
        state.finished = state.visibleChoices.Count == 0;
        state.processing = false;
        progress.awaitingChoice = state.visibleChoices.Count > 0;
        progress.finished = state.finished;
        session.SetAwaitingReply(contactId, progress.awaitingChoice);

        if (state.finished)
            session.MarkJsonConversationFinished(GetConversationRunId(data, currentDay));

        Debug.Log("[JsonMessageDialogueController] Started '" + data.conversationId +
                  "' for " + data.contact + " on Day " + currentDay + ".", this);
    }

    /// <summary>Called by MonitorMessagingApp instead of MessagingSession.Reply for JSON contacts.</summary>
    public bool TrySelectChoice(string conversationId, int choiceIndex)
    {
        if (!activeConversations.TryGetValue(conversationId, out RuntimeConversation state) ||
            state.finished || state.processing || choiceIndex < 0 ||
            choiceIndex >= state.visibleChoices.Count)
            return false;

        JsonMessageChoice choice = state.visibleChoices[choiceIndex];
        if (choice == null)
            return false;

        string runId = GetConversationRunId(state.data, state.data.day);
        MessagingSession.JsonConversationProgress progress =
            session.GetOrCreateJsonConversationProgress(runId);

        state.processing = true;
        state.visibleChoices.Clear();
        state.contact.replies = new MessageConversation.Reply[0];

        if (progress != null)
        {
            progress.awaitingChoice = false;
            progress.visibleChoiceIndices.Clear();
        }

        session.AppendPlayerMessage(conversationId, choice.text);
        session.SetAwaitingReply(conversationId, false);

        // Choice effects and the next node's on-enter effects are applied synchronously,
        // before the next paced line coroutine begins. The checkpoint written below
        // therefore represents a fully committed transition and prevents either effect
        // block from running a second time after a monitor switch.
        ApplyEffects(state, choice.effects);
        JsonMessageNode nextNode = FindNode(state, choice.nextNode);

        if (nextNode == null)
        {
            Debug.LogError("[JsonMessageDialogueController] Choice points to missing node '" +
                           choice.nextNode + "' in " + state.data.conversationId + ".", this);
            state.finished = true;
            state.processing = false;
            session.SetAwaitingReply(conversationId, false);
            session.MarkJsonConversationFinished(runId);
            return true;
        }

        state.currentNode = nextNode;
        ApplyEffects(state, state.currentNode.onEnter);

        if (progress != null)
        {
            progress.initialized = true;
            progress.currentNodeId = state.currentNode.id;
            progress.isInitialSequence = false;
            progress.nextLineIndex = 0;
            progress.awaitingChoice = false;
            progress.finished = false;
            progress.visibleChoiceIndices.Clear();
        }

        StartCoroutine(ContinueAfterChoice(state, progress));
        return true;
    }

    private IEnumerator ContinueAfterChoice(
        RuntimeConversation state,
        MessagingSession.JsonConversationProgress progress)
    {
        yield return StartCoroutine(
            PlayLines(state, ToList(state.currentNode.lines), progress));

        CaptureVisibleChoices(state, state.currentNode, progress);
        state.finished = state.visibleChoices.Count == 0;
        state.processing = false;

        if (progress != null)
        {
            progress.awaitingChoice = state.visibleChoices.Count > 0;
            progress.finished = state.finished;
        }

        session.SetAwaitingReply(state.contactId, state.visibleChoices.Count > 0);

        if (state.finished)
            session.MarkJsonConversationFinished(
                GetConversationRunId(state.data, state.data.day));
    }

    /// <summary>
    /// Reconstructs a JSON conversation from the persistent checkpoint kept by
    /// MessagingSession. No previously delivered message, player response, node effect,
    /// or completed internal line is replayed.
    /// </summary>
    private void RestoreConversation(
        JsonMessageDialogueFile data,
        MessagingSession.JsonConversationProgress progress)
    {
        if (data == null || progress == null)
            return;

        string contactId = "narrative_contact_" + NormalizeContactKey(data.contact);
        MessageConversation runtimeContact = NarrativeMessageInbox.Get().Conversations.FirstOrDefault(c =>
            c != null && string.Equals(c.id, contactId, StringComparison.Ordinal));

        if (runtimeContact == null)
        {
            Debug.LogError("[JsonMessageDialogueController] Cannot restore '" +
                           GetConversationRunId(data, data.day) +
                           "' because its persistent contact thread is missing.", this);
            return;
        }

        var state = new RuntimeConversation
        {
            data = data,
            contactId = contactId,
            contact = runtimeContact,
            processing = false,
            finished = progress.finished
        };

        state.currentNode = FindNode(state, progress.currentNodeId);
        if (state.currentNode == null)
        {
            Debug.LogError("[JsonMessageDialogueController] Cannot restore '" +
                           GetConversationRunId(data, data.day) + "': node '" +
                           progress.currentNodeId + "' no longer exists.", this);
            return;
        }

        activeConversations[contactId] = state;

        if (progress.finished)
        {
            runtimeContact.replies = new MessageConversation.Reply[0];
            Debug.Log("[JsonMessageDialogueController] Restored completed conversation '" +
                      GetConversationRunId(data, data.day) + "' without replaying messages.", this);
            return;
        }

        if (progress.awaitingChoice)
        {
            RestoreVisibleChoices(state, state.currentNode, progress);
            state.processing = false;
            Debug.Log("[JsonMessageDialogueController] Restored reply checkpoint for '" +
                      GetConversationRunId(data, data.day) + "'.", this);
            return;
        }

        // Let MonitorMessagingApp finish restoring the selected contact before an
        // internal-thought line is resumed.
        StartCoroutine(ResumeConversationAfterRestore(state, progress));
    }

    private IEnumerator ResumeConversationAfterRestore(
        RuntimeConversation state,
        MessagingSession.JsonConversationProgress progress)
    {
        yield return null;

        List<JsonMessageLine> lines = progress.isInitialSequence
            ? BuildInitialLineSequence(state.data, progress.initialUsedSystemBanner)
            : ToList(state.currentNode.lines);

        state.processing = true;
        yield return StartCoroutine(PlayLines(state, lines, progress));

        CaptureVisibleChoices(state, state.currentNode, progress);
        state.finished = state.visibleChoices.Count == 0;
        state.processing = false;
        progress.awaitingChoice = state.visibleChoices.Count > 0;
        progress.finished = state.finished;

        session.SetAwaitingReply(state.contactId, progress.awaitingChoice);

        if (state.finished)
            session.MarkJsonConversationFinished(
                GetConversationRunId(state.data, state.data.day));

        Debug.Log("[JsonMessageDialogueController] Resumed conversation '" +
                  GetConversationRunId(state.data, state.data.day) +
                  "' from line checkpoint " + progress.nextLineIndex + ".", this);
    }

    private List<JsonMessageLine> BuildInitialLineSequence(
        JsonMessageDialogueFile data,
        bool usedSystemBanner)
    {
        var lines = new List<JsonMessageLine>();
        JsonMessageOpening[] openings = data.openingMessages ?? new JsonMessageOpening[0];

        int firstChatOpeningIndex = Array.FindIndex(openings, opening => opening != null &&
            !string.IsNullOrWhiteSpace(opening.text) && IsChatChannel(opening.channel));

        // If the first delivered item was the first real chat line, that line already
        // entered MessagingSession through NarrativeMessageInbox.Deliver and must not
        // appear again in the paced sequence. If a system banner was delivered first,
        // every authored opening chat line still belongs in the sequence.
        for (int i = 0; i < openings.Length; i++)
        {
            JsonMessageOpening opening = openings[i];
            if (opening == null || string.IsNullOrWhiteSpace(opening.text))
                continue;

            if (!usedSystemBanner && i == firstChatOpeningIndex)
                continue;

            lines.Add(new JsonMessageLine
            {
                speaker = opening.speaker,
                text = opening.text,
                channel = opening.channel
            });
        }

        JsonMessageNode startNode = data.nodes.FirstOrDefault(node =>
            node != null && string.Equals(node.id, data.startNode, StringComparison.Ordinal));

        if (startNode != null)
            AddLines(lines, startNode.lines);

        return lines;
    }

    private static string GetConversationRunId(JsonMessageDialogueFile data, int currentDay)
    {
        if (data == null)
            return "";

        return string.IsNullOrWhiteSpace(data.conversationId)
            ? "Day" + currentDay + "_" + data.contact
            : data.conversationId;
    }

    private IEnumerator PlayLines(
        RuntimeConversation state,
        List<JsonMessageLine> lines,
        MessagingSession.JsonConversationProgress progress)
    {
        if (lines == null)
            yield break;

        int startIndex = progress != null ? Mathf.Max(0, progress.nextLineIndex) : 0;

        for (int i = startIndex; i < lines.Count; i++)
        {
            JsonMessageLine line = lines[i];

            if (line == null || string.IsNullOrWhiteSpace(line.text))
            {
                if (progress != null)
                    progress.nextLineIndex = i + 1;
                continue;
            }

            string channel = (line.channel ?? "chat").Trim().ToLowerInvariant();

            // Internal thoughts are immediate. Once one begins displaying, advance the
            // checkpoint immediately so unloading the right monitor cannot cause that
            // thought to replay from the beginning on return.
            if (channel == "internal")
            {
                if (!string.Equals(selectedContactId, state.contactId, StringComparison.Ordinal))
                {
                    if (progress != null)
                        progress.nextLineIndex = i + 1;
                    continue;
                }

                DialogueManager manager = DialogueManager.Instance;
                if (manager == null)
                {
                    Debug.LogWarning("[JsonMessageDialogueController] Internal line skipped because DialogueManager.Instance is null: " + line.text, this);
                    if (progress != null)
                        progress.nextLineIndex = i + 1;
                    continue;
                }

                var dialogueLine = new DialogueLine
                {
                    speakerName = string.IsNullOrWhiteSpace(line.speaker) ? "Inner Voice" : line.speaker,
                    personality = ParsePersonality(line.speaker),
                    text = line.text,
                    displayDuration = 3.5f
                };

                activeInternalDialogueContactId = state.contactId;
                Task playback = manager.DisplayLineAndWaitAsync(dialogueLine);

                if (progress != null)
                    progress.nextLineIndex = i + 1;

                while (!playback.IsCompleted &&
                       string.Equals(selectedContactId, state.contactId, StringComparison.Ordinal))
                {
                    yield return null;
                }

                if (!playback.IsCompleted &&
                    !string.Equals(selectedContactId, state.contactId, StringComparison.Ordinal))
                {
                    manager.HideDialogueUI();
                }

                if (playback.IsFaulted)
                    Debug.LogException(playback.Exception, this);

                if (string.Equals(activeInternalDialogueContactId, state.contactId, StringComparison.Ordinal))
                    activeInternalDialogueContactId = null;

                continue;
            }

            // Chat and system messages are paced. If the monitor is unloaded during
            // this wait, nextLineIndex still points at this line, so it will be the
            // first (and only) line delivered when the conversation resumes.
            if (messageIntervalSeconds > 0f)
                yield return new WaitForSecondsRealtime(messageIntervalSeconds);

            if (channel == "system")
            {
                session.ReceiveSystem(state.contactId, StripSystemPrefix(line.text));
            }
            else
            {
                // MessagingSession plays the global Message SFX here. AudioDirector is
                // persistent and is not tied to which monitor is currently selected.
                session.Receive(state.contactId, line.text);
            }

            // Advance only after delivery. Unity cannot unload this component between
            // these synchronous statements, so an already-delivered line cannot replay.
            if (progress != null)
                progress.nextLineIndex = i + 1;
        }
    }

    private void CaptureVisibleChoices(
        RuntimeConversation state,
        JsonMessageNode node,
        MessagingSession.JsonConversationProgress progress)
    {
        state.visibleChoices.Clear();

        if (progress != null)
            progress.visibleChoiceIndices.Clear();

        if (node != null && node.choices != null)
        {
            for (int i = 0; i < node.choices.Length; i++)
            {
                JsonMessageChoice choice = node.choices[i];
                if (choice == null || !EvaluateConditions(choice.conditions))
                    continue;

                state.visibleChoices.Add(choice);

                if (progress != null)
                    progress.visibleChoiceIndices.Add(i);
            }
        }

        ApplyVisibleChoicesToContact(state);
    }

    private void RestoreVisibleChoices(
        RuntimeConversation state,
        JsonMessageNode node,
        MessagingSession.JsonConversationProgress progress)
    {
        state.visibleChoices.Clear();

        if (node != null && node.choices != null && progress != null)
        {
            foreach (int index in progress.visibleChoiceIndices)
            {
                if (index < 0 || index >= node.choices.Length)
                    continue;

                JsonMessageChoice choice = node.choices[index];
                if (choice != null)
                    state.visibleChoices.Add(choice);
            }
        }

        ApplyVisibleChoicesToContact(state);
    }

    private void ApplyVisibleChoicesToContact(RuntimeConversation state)
    {
        if (state == null || state.contact == null)
            return;

        state.contact.replies = state.visibleChoices.Select(choice => new MessageConversation.Reply
        {
            text = choice.text,
            response = "",
            connectednessDelta = 0,
            suspicionDelta = 0
        }).ToArray();
    }

    private bool EvaluateConditions(JsonMessageCondition[] conditions)
    {
        if (conditions == null || conditions.Length == 0)
            return true;

        GameManager game = GameManager.EnsureInstance();
        foreach (JsonMessageCondition condition in conditions)
        {
            if (condition == null) continue;
            bool passed;
            switch ((condition.type ?? "").Trim().ToLowerInvariant())
            {
                case "flag":
                    passed = game.HasStoryFlag(condition.key) == condition.boolValue;
                    break;
                default:
                    Debug.LogWarning("[JsonMessageDialogueController] Unsupported condition type '" +
                                     condition.type + "'. Choice hidden.", this);
                    passed = false;
                    break;
            }
            if (!passed) return false;
        }
        return true;
    }

    private void ApplyEffects(RuntimeConversation state, JsonMessageEffect[] effects)
    {
        if (effects == null) return;
        GameManager game = GameManager.EnsureInstance();
        foreach (JsonMessageEffect effect in effects)
        {
            if (effect == null || string.IsNullOrWhiteSpace(effect.type)) continue;
            switch (effect.type.Trim().ToLowerInvariant())
            {
                case "setflag":
                    game.SetStoryFlag(effect.key, effect.boolValue);
                    break;
                case "addstat":
                    game.AddStoryStat(effect.key, effect.intValue);
                    break;
                default:
                    Debug.LogWarning("[JsonMessageDialogueController] Unsupported effect type '" + effect.type + "'.", this);
                    break;
            }
        }
    }

    private static JsonMessageNode FindNode(RuntimeConversation state, string nodeId)
    {
        if (state == null || state.data == null || state.data.nodes == null || string.IsNullOrWhiteSpace(nodeId))
            return null;
        return state.data.nodes.FirstOrDefault(node => node != null &&
            string.Equals(node.id, nodeId, StringComparison.Ordinal));
    }

    private static List<JsonMessageLine> ToList(JsonMessageLine[] lines)
    {
        return lines == null ? new List<JsonMessageLine>() : lines.Where(line => line != null).ToList();
    }

    private static void AddLines(List<JsonMessageLine> destination, JsonMessageLine[] lines)
    {
        if (lines == null) return;
        destination.AddRange(lines.Where(line => line != null));
    }

    private Sprite FindPortrait(string contact)
    {
        if (contactPortraits == null) return null;
        JsonMessageContactPortrait match = contactPortraits.FirstOrDefault(entry => entry != null &&
            string.Equals(entry.contact, contact, StringComparison.OrdinalIgnoreCase));
        return match != null ? match.portrait : null;
    }

    private static bool IsChatChannel(string channel)
    {
        string value = (channel ?? "chat").Trim().ToLowerInvariant();
        return value != "internal" && value != "system";
    }

    private static string NormalizeContactKey(string contact)
    {
        return (contact ?? "contact").Trim().ToLowerInvariant().Replace(" ", "_");
    }

    private static string NormalizeSystemBanner(string banner)
    {
        return StripSystemPrefix(banner);
    }

    private static string StripSystemPrefix(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        string value = text.Trim();
        if (value.StartsWith("System:", StringComparison.OrdinalIgnoreCase))
            value = value.Substring("System:".Length).Trim();
        return value;
    }

    private static HeadPersonality ParsePersonality(string speaker)
    {
        string key = new string((speaker ?? "").Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        switch (key)
        {
            case "grandarchitect": return HeadPersonality.GrandArchitect;
            case "pragmatist": return HeadPersonality.Pragmatist;
            case "detective": return HeadPersonality.Detective;
            case "sentinel": return HeadPersonality.Sentinel;
            case "genius": return HeadPersonality.Genius;
            default: return HeadPersonality.InternalMonologue;
        }
    }
}
