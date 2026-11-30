using UnityEngine;
using TMPro;
using UnityEngine.UI;
using System;
using UnityEngine.SceneManagement;

public class NightSkillScreen : MonoBehaviour
{
    [Serializable]
    public class PersonalityCard
    {
        public PersonalityDefinition definition;
        public TMP_Text nameText;
        public TMP_Text levelText;
        public TMP_Text nextUnlockText;
        public Button investButton;
    }

    [SerializeField] private PersonalitySkills skills;
    [SerializeField] private TMP_Text availablePointsText;
    [SerializeField] private PersonalityCard[] cards;

    private void Start()
    {
        OpenNight();
    }

    private void Awake()
    {
        foreach (PersonalityCard card in cards)
        {
            if (card.definition == null || card.investButton == null)
                continue;

            PersonalityDefinition chosen = card.definition;
            card.investButton.onClick.AddListener(() => skills.TryInvest(chosen));
        }
    }

    private void OnEnable()
    {
        skills.Changed += Refresh;
        Refresh();
    }

    private void OnDisable()
    {
        skills.Changed -= Refresh;
        skills.EndNightAllocation();
    }

    public void OpenNight()
    {
        skills.BeginNightAllocation();
        gameObject.SetActive(true);
    }

    public void CloseNight()
    {
        gameObject.SetActive(false);
    }

    private void Refresh()
    {
        availablePointsText.text = $"Available Points: {skills.AvailablePoints}";

        foreach (PersonalityCard card in cards)
        {
            if (card.definition == null)
                continue;

            int level = skills.GetLevel(card.definition.personality);
            int maxLevel = PersonalitySkills.MaxLevel;
            string levelName = ((PersonalityLevel)level).ToString();

            card.nameText.text = card.definition.displayName;
            card.levelText.text = $"{levelName} (Level {level})";

            TMP_Text buttonText = card.investButton != null
                ? card.investButton.GetComponentInChildren<TMP_Text>(true)
                : null;

            if (level < maxLevel && card.definition.levelUnlocks != null &&
                level < card.definition.levelUnlocks.Length)
            {
                int cost = skills.GetNextLevelCost(card.definition.personality);
                string unit = cost == 1 ? "point" : "points";
                card.nextUnlockText.text =
                    $"Next: {(PersonalityLevel)(level + 1)} ({cost} {unit})\n" +
                    card.definition.levelUnlocks[level];

                if (buttonText != null)
                    buttonText.text = $"Use {cost} {unit} to upgrade";
            }
            else
            {
                card.nextUnlockText.text = "Fully Unlocked";

                if (buttonText != null)
                    buttonText.text = "Fully Unlocked";
            }

            // An investment is only possible if there are enough points for the
            // whole level, not merely 1 point.
            if (card.investButton != null)
                card.investButton.interactable = skills.CanInvest(card.definition);
        }
    }

    [SerializeField] private string nextSceneName = "StartScreen";

    public void WakeUp()
    {
        GameManager.EnsureInstance().AdvanceToNextDay();
        CloseNight();
        SceneManager.LoadScene(nextSceneName);
    }
}
