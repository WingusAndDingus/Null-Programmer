using UnityEngine;
using System;

/// <summary>
/// Public API and night-allocation controller for personality skills.
///
/// Skill progression is intentionally session-only: GameManager owns the current run's
/// unspent points, rewarded milestone IDs, and invested levels. Nothing in this class
/// persists personality progression to PlayerPrefs, so a new game cannot inherit skill
/// state from a previous run.
/// </summary>
public class PersonalitySkills : MonoBehaviour
{
    public const int MaxLevel = (int)PersonalityLevel.Expert;

    // Older builds stored personality progression here. The new run-scoped system never
    // reads it; remove it when encountered so stale development/test data cannot linger.
    private const string LegacySaveKey = "NullProgrammer.PersonalitySkills";

    [Header("Level-up cost balancing (all personalities)")]
    [Tooltip("Points needed to go from Novice (0) to Beginner (1). Default: 1.")]
    [SerializeField, Min(1)] private int firstLevelCost = 1;

    [Tooltip("Extra points added to the cost for EACH higher level. Default: 2. " +
             "With a starting cost of 1, the level costs are 1, 3, 5, 7.")]
    [SerializeField, Min(0)] private int additionalCostPerLevel = 2;

    private bool nightAllocationOpen;

    public int AvailablePoints => GameManager.Instance != null
        ? GameManager.Instance.UnspentSkillPoints
        : 0;

    public event Action Changed;

    private void Awake()
    {
        GameManager.EnsureInstance();

        if (PlayerPrefs.HasKey(LegacySaveKey))
        {
            PlayerPrefs.DeleteKey(LegacySaveKey);
            PlayerPrefs.Save();
            Debug.Log("[PersonalitySkills] Removed legacy persisted personality-skill data.");
        }
    }

    // Kept under the existing public name so dialogue/weekend code does not need a
    // broad refactor. The value now comes from the current GameManager session only.
    public static int GetSavedLevel(Personality personality)
    {
        return GameManager.EnsureInstance().GetPersonalitySkillLevel(personality);
    }

    /// <summary>
    /// Awards a generic point to the current run even when the Night scene (and therefore
    /// no PersonalitySkills component) is loaded. This is the normal daytime reward path.
    /// </summary>
    public static bool TryAwardMilestone(string milestoneID)
    {
        if (string.IsNullOrWhiteSpace(milestoneID)) return false;
        return GameManager.EnsureInstance().TryAwardSkillPoint(milestoneID);
    }

    public int GetLevel(Personality personality)
    {
        return GameManager.EnsureInstance().GetPersonalitySkillLevel(personality);
    }

    public bool HasLevel(Personality personality, int requiredLevel)
    {
        return GetLevel(personality) >= requiredLevel;
    }

    /// <summary>
    /// Cost to buy the NEXT level, based on the current level (0-3).
    /// For example: firstLevelCost=1, additionalCostPerLevel=2 -> 1 / 3 / 5 / 7.
    /// Returns 0 if the personality is already Expert (level 4).
    /// </summary>
    public int GetNextLevelCost(Personality personality)
    {
        int currentLevel = GetLevel(personality);
        if (currentLevel >= MaxLevel) return 0;

        // Use long to avoid integer overflow if designers enter large Inspector values.
        long cost = (long)Math.Max(1, firstLevelCost) +
                    (long)Math.Max(0, additionalCostPerLevel) * Math.Max(0, currentLevel);
        return (int)Math.Min(cost, int.MaxValue);
    }

    public void AwardPoint(string milestoneID)
    {
        if (TryAwardMilestone(milestoneID))
        {
            Changed?.Invoke();
        }
    }

    public void BeginNightAllocation()
    {
        nightAllocationOpen = true;
        Changed?.Invoke();
    }

    public void EndNightAllocation()
    {
        nightAllocationOpen = false;
    }

    public bool CanInvest(PersonalityDefinition definition)
    {
        return nightAllocationOpen && definition != null && definition.levelUnlocks != null
            && GetLevel(definition.personality) < MaxLevel
            && GetLevel(definition.personality) < definition.levelUnlocks.Length
            && AvailablePoints >= GetNextLevelCost(definition.personality);
    }

    public bool TryInvest(PersonalityDefinition definition)
    {
        if (!CanInvest(definition))
        {
            return false;
        }

        GameManager manager = GameManager.EnsureInstance();
        int cost = GetNextLevelCost(definition.personality);
        if (cost <= 0 || manager.UnspentSkillPoints < cost) return false;

        // GameManager atomically raises the level and spends its existing 1-point
        // investment. After the successful investment, consume the remainder.
        // All of this runs synchronously on Unity's main thread; players cannot
        // purchase another level in the middle of the operation.
        bool invested = manager.TryInvestPersonalitySkill(definition.personality);
        if (invested)
        {
            for (int i = 1; i < cost; i++)
                manager.SpendSkillPoint();

            Debug.Log($"[PersonalitySkills] Invested {cost} points into {definition.personality}. " +
                      $"Now level {GetLevel(definition.personality)}; remaining {AvailablePoints}.");
            Changed?.Invoke();
        }

        return invested;
    }

    internal void RefreshShowcaseLevels() => Changed?.Invoke();

    [ContextMenu("Reset Skill Progress")]
    private void ResetSkillProgress()
    {
        GameManager.EnsureInstance().ResetPersonalitySkillsForCurrentRun();
        nightAllocationOpen = false;
        Changed?.Invoke();
    }
}
