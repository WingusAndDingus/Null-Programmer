using TMPro;
using UnityEngine;

/// <summary>
/// Clickable 2D SpriteRenderer/Collider button for the sprite-based IDE Window.
/// Place as child of IDE Window; unlike Unity UI Buttons it needs no Canvas.
/// </summary>
public sealed class IdeChallengeSubmitButton : MonoBehaviour
{
    [SerializeField] private DirectCodeTyping codeTyping;
    [Tooltip("SpriteRenderer for the button art; kept visible only during Steve's skill test.")]
    [SerializeField] private SpriteRenderer buttonSprite;
    [SerializeField] private Collider2D buttonCollider;
    [SerializeField] private TMP_Text buttonLabel;

    private void Awake()
    {
        if (codeTyping == null) codeTyping = GetComponentInParent<DirectCodeTyping>(true);
        if (buttonSprite == null) buttonSprite = GetComponent<SpriteRenderer>();
        if (buttonCollider == null) buttonCollider = GetComponent<Collider2D>();
        if (buttonLabel == null) buttonLabel = GetComponentInChildren<TMP_Text>(true);
        RefreshVisibility();
    }

    private void Update() => RefreshVisibility();

    private void RefreshVisibility()
    {
        bool show = codeTyping != null && codeTyping.CanSubmitChallenge;
        if (buttonSprite != null) buttonSprite.enabled = show;
        if (buttonCollider != null) buttonCollider.enabled = show;
        if (buttonLabel != null) buttonLabel.enabled = show;
    }

    private void OnMouseDown()
    {
        if (codeTyping != null) codeTyping.SubmitFromButton();
    }
}
