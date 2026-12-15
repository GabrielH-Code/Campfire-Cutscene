using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Text-only menu entry: lights up and shows its markers while hovered or selected.
[RequireComponent(typeof(Button))]
public class MenuEntry : MonoBehaviour, IPointerEnterHandler, ISelectHandler, IDeselectHandler
{
    public Text label;
    public Graphic[] markers;
    public Color normalColor = new Color(0.78f, 0.73f, 0.65f, 0.85f);
    public Color activeColor = new Color(1f, 0.75f, 0.47f, 1f);

    void OnEnable()
    {
        bool selected = EventSystem.current != null && EventSystem.current.currentSelectedGameObject == gameObject;
        SetActive(selected);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(gameObject);
    }

    public void OnSelect(BaseEventData eventData) => SetActive(true);
    public void OnDeselect(BaseEventData eventData) => SetActive(false);

    void SetActive(bool active)
    {
        if (label != null)
            label.color = active ? activeColor : normalColor;
        if (markers != null)
            foreach (Graphic marker in markers)
                if (marker != null) marker.enabled = active;
    }
}
