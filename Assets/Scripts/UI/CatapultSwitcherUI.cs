using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Left/right arrows + "current / total" counter. Wrap-around means the arrows are
// never disabled at the ends — only when there is exactly one catapult.
public class CatapultSwitcherUI : MonoBehaviour
{
    public CatapultManager manager;
    public Button leftButton;
    public Button rightButton;
    public TMP_Text counterText;

    private void OnEnable()
    {
        if (manager)
        {
            manager.OnActiveCatapultChanged += HandleActiveCatapultChanged;
            if (leftButton) leftButton.onClick.AddListener(manager.PreviousCatapult);
            if (rightButton) rightButton.onClick.AddListener(manager.NextCatapult);
        }
        Refresh();
    }

    private void OnDisable()
    {
        if (manager)
        {
            manager.OnActiveCatapultChanged -= HandleActiveCatapultChanged;
            if (leftButton) leftButton.onClick.RemoveListener(manager.PreviousCatapult);
            if (rightButton) rightButton.onClick.RemoveListener(manager.NextCatapult);
        }
    }

    private void HandleActiveCatapultChanged(Catapult catapult) => Refresh();

    private void Refresh()
    {
        if (!manager || counterText == null) return;

        int count = manager.Catapults.Count;
        int index = manager.ActiveCatapult ? manager.ActiveCatapult.Index : 0;
        counterText.text = $"{index + 1} / {count}";

        // Only a single-catapult level gets non-interactable arrows — wrap-around
        // makes the ends safe (1/3 → left → 3/3), so never grey them out mid-ring.
        bool multiple = count > 1;
        if (leftButton) leftButton.interactable = multiple;
        if (rightButton) rightButton.interactable = multiple;
    }
}
