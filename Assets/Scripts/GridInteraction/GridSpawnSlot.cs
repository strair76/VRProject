using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;

public class GridSpawnSlot : MonoBehaviour, IPointerDownHandler
{
    [Tooltip("Префаб объекта (должен иметь компонент GridObject)")]
    [SerializeField] private GridObject prefabToSpawn;
    [SerializeField] private TMP_Text labelText;

    private void OnValidate()
    {
        if (labelText != null && prefabToSpawn != null)
            labelText.text = prefabToSpawn.displayName;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData.button != PointerEventData.InputButton.Left) return;
        if (prefabToSpawn == null || GridPlacementController.Instance == null) return;

        GridPlacementController.Instance.StartSpawnDrag(prefabToSpawn);
    }
}