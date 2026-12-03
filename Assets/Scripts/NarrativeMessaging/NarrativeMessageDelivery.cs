using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

public static class NarrativeMessageDelivery
{
    public static async Task RunAsync(NarrativeMessageData message, int day, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (message == null || string.IsNullOrWhiteSpace(message.messageId) ||
            string.IsNullOrWhiteSpace(message.contactKey) || string.IsNullOrWhiteSpace(message.text))
            throw new InvalidOperationException("Receive Message needs a contact key and message text. Save the day asset to generate its message ID.");
        if (!IsVisibleContact("narrative_contact_" + message.contactKey.Trim().ToLowerInvariant()))
        {
            Debug.LogWarning("[NarrativeMessageDelivery] Ignoring obsolete contact '" +
                             message.contactKey + "'; only Ashley, Mark and Mom are shown.");
            return;
        }
        if (message.waitForReply && (message.replies == null ||
            !Array.Exists(message.replies, reply => reply != null)))
            throw new InvalidOperationException("Wait For Reply needs at least one reply option.");
        var inbox = NarrativeMessageInbox.Get();
        inbox.Deliver(message, day);
        while (message.waitForReply && !inbox.HasReplied(message.messageId))
        {
            token.ThrowIfCancellationRequested();
            await Task.Yield();
        }
        token.ThrowIfCancellationRequested();
    }

    // NP_CONTACT_ROSTER_ASHLEY_MARK_MOM: the narrative JSON contacts are the
    // only three entries in the player's messaging sidebar (including Day 5).
    private static readonly string[] VisibleContactIds =
    {
        "narrative_contact_ashley",
        "narrative_contact_mark",
        "narrative_contact_mom"
    };

    public static bool IsVisibleContact(string conversationId)
    {
        if (string.IsNullOrWhiteSpace(conversationId)) return false;
        foreach (string id in VisibleContactIds)
            if (string.Equals(id, conversationId, StringComparison.OrdinalIgnoreCase))
                return true;
        return false;
    }

    public static MessageConversation[] GetConversations(MessageConversation[] authored)
    {
        var byId = new Dictionary<string, MessageConversation>(StringComparer.OrdinalIgnoreCase);

        // Prefer the live narrative version, which contains the current day's JSON
        // reply choices, over obsolete ScriptableObject contacts in a scene.
        foreach (MessageConversation conversation in NarrativeMessageInbox.Get().Conversations)
            if (conversation != null && IsVisibleContact(conversation.id) &&
                !byId.ContainsKey(conversation.id))
                byId.Add(conversation.id, conversation);

        foreach (MessageConversation conversation in authored ?? new MessageConversation[0])
            if (conversation != null && IsVisibleContact(conversation.id) &&
                !byId.ContainsKey(conversation.id))
                byId.Add(conversation.id, conversation);

        var visible = new List<MessageConversation>();
        foreach (string id in VisibleContactIds)
            if (byId.TryGetValue(id, out MessageConversation conversation))
                visible.Add(conversation);
        return visible.ToArray();
    }
}

