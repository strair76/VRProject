using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SimulationControlsUI : MonoBehaviour
{
    [Header("Кнопки управления симуляцией")]
    [SerializeField] private Button clearAllObjectsButton;
    [SerializeField] private Button pauseResumeButton;
    [SerializeField] private TMP_Text pauseResumeButtonText;
    [SerializeField] private Button restartSimulationButton;

    [Header("Подписи кнопки паузы")]
    [SerializeField] private string pauseLabel = "Pause";
    [SerializeField] private string resumeLabel = "Resume";

    private void Start()
    {
        if (clearAllObjectsButton != null)
            clearAllObjectsButton.onClick.AddListener(OnClearAllClicked);

        if (pauseResumeButton != null)
        {
            if (pauseResumeButtonText == null)
                pauseResumeButtonText = pauseResumeButton.GetComponentInChildren<TMP_Text>();

            pauseResumeButton.onClick.AddListener(OnPauseResumeClicked);
        }

        if (restartSimulationButton != null)
            restartSimulationButton.onClick.AddListener(OnRestartClicked);

        if (RadiationCore.Instance != null)
        {
            RadiationCore.Instance.OnPauseChanged += UpdatePauseButtonVisual;
            UpdatePauseButtonVisual(RadiationCore.Instance.IsPaused);
        }
    }

    private void OnDestroy()
    {
        if (RadiationCore.Instance != null)
            RadiationCore.Instance.OnPauseChanged -= UpdatePauseButtonVisual;
    }

    public void OnClearAllClicked()
    {
        if (GridPlacementController.Instance != null)
            GridPlacementController.Instance.ClearAllSpawnedObjects();
    }

    public void OnPauseResumeClicked()
    {
        if (RadiationCore.Instance != null)
            RadiationCore.Instance.TogglePause();
    }

    public void OnRestartClicked()
    {
        if (RadiationCore.Instance != null)
            RadiationCore.Instance.RestartSimulation();
    }

    private void UpdatePauseButtonVisual(bool isPaused)
    {
        if (pauseResumeButtonText != null)
            pauseResumeButtonText.text = isPaused ? resumeLabel : pauseLabel;
    }
}