using System;
using System.Text;
using TMPro;
using Unity.Profiling;
using UnityEngine;

public class PerformanceMonitorUI : MonoBehaviour
{
    [Header("UI (3 отдельных текстовых блока)")]
    [Tooltip("Блок 1: FPS, CPU и GPU (3 строки)")]
    [SerializeField] private TMP_Text performanceText;

    [Tooltip("Блок 2: Видимые рендереры, объекты на сцене и пул (3 строки)")]
    [SerializeField] private TMP_Text objectsText;
    [SerializeField] private TMP_Text pullText;

    [Tooltip("Блок 3: Draw Calls, Batches и Triangles (3 строки)")]
    [SerializeField] private TMP_Text renderStatsText;

    [Header("Настройки обновления")]
    [Tooltip("Как часто обновлять текст FPS, CPU, GPU, рендера и пула (в секундах)")]
    [SerializeField] private float uiUpdateInterval = 0.25f;

    [Tooltip("Как часто пересчитывать объекты и рендереры на сцене (в секундах)")]
    [SerializeField] private float sceneScanInterval = 0.5f;

    [Tooltip("Включить общий подсчёт объектов и видимых рендереров на сцене")]
    [SerializeField] private bool scanSceneObjects = true;

    [Header("Отслеживание объекта из пула")]
    [Tooltip("Родительский объект (контейнер), внутри которого пул хранит свои копии")]
    [SerializeField] private Transform poolContainer;


    private float _uiTimer;
    private float _scanTimer;
    private int _frameCount;
    private float _accumulatedTime;

    private float _currentFps;
    private float _currentFrameMs;


    private readonly FrameTiming[] _frameTimings = new FrameTiming[1];
    private double _cpuMs;
    private double _gpuMs;


    private ProfilerRecorder _drawCallsRecorder;
    private ProfilerRecorder _batchesRecorder;
    private ProfilerRecorder _trianglesRecorder;


    private int _activeObjectsCount;
    private int _totalObjectsCount;
    private int _activeRenderersCount;
    private int _visibleRenderersCount;


    private int _trackedActiveCount;
    private int _trackedTotalCount;

    private readonly StringBuilder _sb = new StringBuilder(256);

    private void OnEnable()
    {
        _drawCallsRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count");
        _batchesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Batches Count");
        _trianglesRecorder = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count");

        if (scanSceneObjects && objectsText != null)
        {
            ScanSceneObjects();
        }
    }

    private void OnDisable()
    {
        _drawCallsRecorder.Dispose();
        _batchesRecorder.Dispose();
        _trianglesRecorder.Dispose();
    }

    private void Update()
    {
        if (performanceText == null && objectsText == null && renderStatsText == null)
            return;


        FrameTimingManager.CaptureFrameTimings();


        float dt = Time.unscaledDeltaTime;
        _frameCount++;
        _accumulatedTime += dt;
        _uiTimer += dt;


        if (scanSceneObjects && objectsText != null)
        {
            _scanTimer += dt;
            if (_scanTimer >= sceneScanInterval)
            {
                _scanTimer = 0f;
                ScanSceneObjects();
            }
        }


        if (_uiTimer >= uiUpdateInterval)
        {
            _currentFps = _accumulatedTime > 0f ? _frameCount / _accumulatedTime : 0f;
            _currentFrameMs = _currentFps > 0f ? 1000f / _currentFps : 0f;

            if (performanceText != null)
            {
                ReadFrameTimings();
            }

            if (objectsText != null)
            {
                UpdateTrackedPool();
            }

            UpdateUI();

            _frameCount = 0;
            _accumulatedTime = 0f;
            _uiTimer = 0f;
        }
    }

    private void ReadFrameTimings()
    {
        uint count = FrameTimingManager.GetLatestTimings((uint)_frameTimings.Length, _frameTimings);
        if (count == 0) return;

        FrameTiming timing = _frameTimings[0];

        double activeCpuMs = Math.Max(timing.cpuMainThreadFrameTime, timing.cpuRenderThreadFrameTime);
        _cpuMs = activeCpuMs > 0 ? activeCpuMs : timing.cpuFrameTime;
        _gpuMs = timing.gpuFrameTime;
    }

    private void UpdateTrackedPool()
    {
        if (poolContainer == null)
        {
            _trackedActiveCount = 0;
            _trackedTotalCount = 0;
            return;
        }

        int childCount = poolContainer.childCount;
        int active = 0;

        for (int i = 0; i < childCount; i++)
        {
            if (poolContainer.GetChild(i).gameObject.activeInHierarchy)
            {
                active++;
            }
        }

        _trackedActiveCount = active;
        _trackedTotalCount = childCount;
    }

    private void ScanSceneObjects()
    {
        Transform[] allTransforms = FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        _totalObjectsCount = allTransforms.Length;

        int activeObjects = 0;
        for (int i = 0; i < allTransforms.Length; i++)
        {
            if (allTransforms[i].gameObject.activeInHierarchy)
            {
                activeObjects++;
            }
        }
        _activeObjectsCount = activeObjects;

        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        _activeRenderersCount = renderers.Length;

        int visible = 0;
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i].isVisible)
            {
                visible++;
            }
        }
        _visibleRenderersCount = visible;
    }

    private void UpdateUI()
    {

        if (performanceText != null)
        {
            double targetBudgetMs = GetTargetFrameBudgetMs();
            double cpuLoadPercent = targetBudgetMs > 0 ? (_cpuMs / targetBudgetMs) * 100.0 : 0.0;
            double gpuLoadPercent = targetBudgetMs > 0 ? (_gpuMs / targetBudgetMs) * 100.0 : 0.0;

            _sb.Clear();

            _sb.Append("FPS: ").Append(_currentFps.ToString("F0"))
               .Append(" (").Append(_currentFrameMs.ToString("F1")).Append(" ms)\n");

            _sb.Append("CPU: ");
            if (_cpuMs > 0)
            {
                _sb.Append(_cpuMs.ToString("F2")).Append(" ms (")
                   .Append(cpuLoadPercent.ToString("F0")).Append("%)\n");
            }
            else
            {
                _sb.Append("N/A\n");
            }

            _sb.Append("GPU: ");
            if (_gpuMs > 0)
            {
                _sb.Append(_gpuMs.ToString("F2")).Append(" ms (")
                   .Append(gpuLoadPercent.ToString("F0")).Append("%)");
            }
            else
            {
                _sb.Append("N/A");
            }

            performanceText.SetText(_sb);
        }


        if (objectsText != null)
        {
            _sb.Clear();

            if (scanSceneObjects)
            {
                _sb.Append("Visible / Renderer: ").Append(_visibleRenderersCount)
                   .Append(" / ").Append(_activeRenderersCount).Append('\n');
                _sb.Append("Calculable / Total: ").Append(_activeObjectsCount)
                   .Append(" / ").Append(_totalObjectsCount);
            }

            objectsText.SetText(_sb);
        }
        if (pullText != null)
        {
            _sb.Clear();

            if (poolContainer != null)
            {
                if (_sb.Length > 0) _sb.Append('\n');

                int inactiveInPool = Mathf.Max(0, _trackedTotalCount - _trackedActiveCount);
                _sb.Append("Active: ").Append(_trackedActiveCount).Append("\n")
                   .Append("Reserve: ").Append(inactiveInPool).Append("\n")
                   .Append("Total: ").Append(_trackedTotalCount);
            }

            pullText.SetText(_sb);
        }


        if (renderStatsText != null)
        {
            long drawCalls = _drawCallsRecorder.Valid ? _drawCallsRecorder.LastValue : 0;
            long batches = _batchesRecorder.Valid ? _batchesRecorder.LastValue : 0;
            long triangles = _trianglesRecorder.Valid ? _trianglesRecorder.LastValue : 0;

            _sb.Clear();
            _sb.Append("Draw Calls: ").Append(drawCalls).Append('\n');
            _sb.Append("Batches: ").Append(batches).Append('\n');
            _sb.Append("Triangles: ").Append((triangles / 1000f).ToString("F1")).Append('k');

            renderStatsText.SetText(_sb);
        }
    }

    private double GetTargetFrameBudgetMs()
    {
        double targetFps = Application.targetFrameRate > 0
            ? Application.targetFrameRate
            : Screen.currentResolution.refreshRateRatio.value;

        if (targetFps <= 0) targetFps = 60.0;

        if (Application.targetFrameRate <= 0 && QualitySettings.vSyncCount > 0)
        {
            targetFps /= QualitySettings.vSyncCount;
        }

        return 1000.0 / targetFps;
    }
}