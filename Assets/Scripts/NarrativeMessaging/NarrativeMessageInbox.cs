using System.Collections.Generic;
using UnityEngine;

public sealed class NarrativeMessageInbox : MonoBehaviour
{
    private readonly Dictionary<string, MessageConversation> contacts = new Dictionary<string, MessageConversation>();
    private readonly HashSet<string> delivered = new HashSet<string>();
    private readonly HashSet<string> replied = new HashSet<string>();
    private readonly Dictionary<string, string> activeMessage = new Dictionary<string, string>();
    private MessagingSession session;

    public IEnumerable<MessageConversation> Conversations => contacts.Values;

    public static NarrativeMessageInbox Get()
    {
        var owner = GameManager.EnsureInstance();
        var inbox = owner.GetComponent<NarrativeMessageInbox>();
        return inbox != null ? inbox : owner.gameObject.AddComponent<NarrativeMessageInbox>();
    }

    private void Awake()
    {
        session = MessagingSession.Get();
        session.Changed += TrackReplies;
    }

    // NP_CONTACT_ROSTER_ASHLEY_MARK_MOM: create the three permanent contact threads.
    // A placeholder is system-only and is never treated as an incoming chat or a reply.
    // Real JSON conversations reuse the same thread on later days.
    public void EnsureCoreContact(string contactKey, string contactName, Sprite portrait, int day)
    {
        if (string.IsNullOrWhiteSpace(contactKey) || string.IsNullOrWhiteSpace(contactName))
            return;

        string contactId = "narrative_contact_" + contactKey.Trim().ToLowerInvariant();
        if (!contacts.TryGetValue(contactId, out MessageConversation conversation))
        {
            conversation = ScriptableObject.CreateInstance<MessageConversation>();
            conversation.name = contactName + " (Narrative)";
            conversation.hideFlags = HideFlags.DontSave;
            conversation.id = contactId;
            conversation.contactName = contactName;
            conversation.avatar = portrait;
            conversation.availableFromDay = 1;
            conversation.replies = new MessageConversation.Reply[0];
            contacts.Add(contactId, conversation);
        }
        else if (conversation.avatar == null && portrait != null)
        {
            conversation.avatar = portrait;
        }

        if (session == null) session = MessagingSession.Get();
        // Existing threads survive monitor changes. Never recreate the three
        // Day 1 choices after the player has already sent their one response.
        if (session.GetThread(contactId) != null) return;

        // NP_DAY1_ASHLEY_ONE_TIME_REPLIES: Ashley is visible on Day 1, but has
        // not written to Bjarne yet. The player may send ONE unanswered message.
        // These are normal MessagingSession replies: they appear in history,
        // have no stats/effects, and are marked completed after selection.
        bool isDayOneAshley = day == 1 &&
            string.Equals(contactId, "narrative_contact_ashley",
                          System.StringComparison.OrdinalIgnoreCase);
        if (isDayOneAshley)
        {
            conversation.replies = new MessageConversation.Reply[]
            {
                new MessageConversation.Reply { text = "Hello?" },
                new MessageConversation.Reply { text = "Uhh who is this?" },
                new MessageConversation.Reply { text = "Are you there?" }
            };
        }

        conversation.openingMessage = "(unable to load older messages)";
        session.Unlock(conversation, day, isSystem: true);
        // Mark/Mom remain empty until their JSON conversations begin; Ashley
        // allows a single Day 1 reply with no automated response.
        session.SetAwaitingReply(contactId, isDayOneAshley);
    }

    public bool HasReplied(string messageId) => replied.Contains(messageId);

    public void Deliver(NarrativeMessageData message, int day)
    {
        if (message == null || string.IsNullOrWhiteSpace(message.messageId) ||
            string.IsNullOrWhiteSpace(message.contactKey) || string.IsNullOrWhiteSpace(message.text))
            return;
        if (delivered.Contains(message.messageId)) return;

        string contactId = "narrative_contact_" + message.contactKey.Trim().ToLowerInvariant();
        if (activeMessage.TryGetValue(contactId, out string previous) && !replied.Contains(previous))
        {
            Debug.LogWarning("A new message from " + message.contactName +
                             " replaces that contact's unanswered reply options.");
        }

        if (!contacts.TryGetValue(contactId, out var conversation))
        {
            conversation = ScriptableObject.CreateInstance<MessageConversation>();
            conversation.name = message.contactName + " (Narrative)";
            conversation.hideFlags = HideFlags.DontSave;
            conversation.id = contactId;
            conversation.availableFromDay = 1;
            contacts.Add(contactId, conversation);
        }

        conversation.contactName = message.contactName;
        conversation.avatar = message.portrait;
        conversation.openingMessage = message.text;
        conversation.replies = message.replies ?? new MessageConversation.Reply[0];
        activeMessage[contactId] = message.messageId;
        delivered.Add(message.messageId);

        var thread = session.GetThread(contactId);
        if (thread == null)
        {
            session.Unlock(conversation, day, message.isSystem);
        }
        else
        {
            thread.replied = false;
            thread.replyIndex = -1;
            session.Receive(contactId, message.text, message.isSystem, !message.isSystem);
        }
    }

    private void TrackReplies()
    {
        foreach (var pair in activeMessage)
        {
            var thread = session.GetThread(pair.Key);
            if (thread != null && thread.replied) replied.Add(pair.Value);
        }
    }

    private void OnDestroy()
    {
        if (session != null) session.Changed -= TrackReplies;
        foreach (var conversation in contacts.Values)
            if (conversation != null) Destroy(conversation);
    }
}
