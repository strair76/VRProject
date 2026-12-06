using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public class GridObject : MonoBehaviour
{
    [Header("Идентификация и правила сетки")]
    public string displayName = "Объект";
    public bool occupiesSolidCell = true;
    public bool rotationAffectsGridBounds = true;
    [Tooltip("Снимите галочку с главного Ядра, чтобы кнопка очистки сцены его не удаляла")]
    public bool canBeDeleted = true;
    public bool IsEmitterOrCritical { get; private set; }

    [Header("Ограничения трансформации")]
    public bool canChangeY = true;
    public bool canRotate = true;
    public Vector2 pitchLimits = new Vector2(-85f, 85f);

    public bool canScale = true;
    public bool allowSeparateAxisScale = false;
    public Vector2 scaleLimits = new Vector2(0.5f, 6.0f);
    public Vector2 scaleLimitsX = new Vector2(0.5f, 6.0f);
    public Vector2 scaleLimitsY = new Vector2(0.5f, 6.0f);
    public Vector2 scaleLimitsZ = new Vector2(0.5f, 6.0f);
    [Min(0.1f)] public float scaleStep = 0.5f;

    [Header("Рендереры для обводки, скрытия и габаритов")]
    [SerializeField] private MeshRenderer[] targetRenderers;

    public Vector3Int CurrentCell { get; private set; }
    public List<Vector3Int> OccupiedCells { get; } = new List<Vector3Int>();
    public Vector3 CurrentScaleMultiplier => _scaleMultiplier;
    public float CurrentUniformScale => _scaleMultiplier.x;
    public Vector2 HeightYLimits => new Vector2(0f, GridManager.Instance != null ? GridManager.Instance.gridSize.y - 1 : 5f);
    public bool IsHidden { get; private set; }

    public event Action<GridObject> OnTransformUpdated;

    private MeshFilter[] _targetMeshFilters;
    private Mesh[] _originalMeshes;

    private Vector3 _initialScale;
    private Vector3 _scaleMultiplier = Vector3.one;
    private Material[][] _originalMaterials;
    private Material[][] _hiddenMaterials;
    private Material _currentOutlineMat;
    private Collider[] _colliders;
    private MonoBehaviour[] _radiationBehaviours;
    private bool _isSelected;
    private bool _isPreviewMode;
    private bool _isPlacedOnGrid;

    private readonly List<Vector3Int> _testCellsBuffer = new List<Vector3Int>();
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        _initialScale = transform.localScale;
        _scaleMultiplier = Vector3.one;

        if (targetRenderers == null || targetRenderers.Length == 0)
            targetRenderers = GetComponentsInChildren<MeshRenderer>();

        _colliders = GetComponentsInChildren<Collider>();

        IsEmitterOrCritical = GetComponent<RadiationEmitter>() != null || GetComponent<CriticalObject>() != null;


        var behaviours = new List<MonoBehaviour>();
        behaviours.AddRange(GetComponentsInChildren<RadiationEmitter>());
        behaviours.AddRange(GetComponentsInChildren<RadiationBarrier>());
        behaviours.AddRange(GetComponentsInChildren<RadiationFieldZone>());
        behaviours.AddRange(GetComponentsInChildren<DosimeterSphere>());
        behaviours.AddRange(GetComponentsInChildren<CriticalObject>());
        _radiationBehaviours = behaviours.ToArray();

        _originalMaterials = new Material[targetRenderers.Length][];
        _targetMeshFilters = new MeshFilter[targetRenderers.Length];
        _originalMeshes = new Mesh[targetRenderers.Length];

        for (int i = 0; i < targetRenderers.Length; i++)
        {
            if (targetRenderers[i] == null) continue;

            _originalMaterials[i] = targetRenderers[i].sharedMaterials;

            if (targetRenderers[i].TryGetComponent(out MeshFilter mf))
            {
                _targetMeshFilters[i] = mf;
                _originalMeshes[i] = mf.sharedMesh;
            }
        }
    }

    private void Start()
    {
        if (GridManager.Instance == null || _isPreviewMode || _isPlacedOnGrid) return;

        GridManager.Instance.OnHiddenAlphaChanged += HandleGlobalHiddenAlphaChanged;

        Vector3Int startCell = GridManager.Instance.WorldToCell(transform.position);
        if (!TryApplyTransform(startCell, transform.rotation, _scaleMultiplier, allowAutoNudge: true))
        {
            CurrentCell = startCell;
            transform.position = GridManager.Instance.CellToWorld(CurrentCell);
            MeasureCurrentTransform(transform.position, transform.rotation, transform.localScale, OccupiedCells);
            GridManager.Instance.RegisterCells(this, OccupiedCells);
        }
    }

    public bool IsSimulationLocked()
    {
        return IsHidden || (IsEmitterOrCritical && RadiationCore.Instance != null && RadiationCore.Instance.IsPaused);
    }

    private void OnDestroy()
    {
        if (GridManager.Instance != null)
        {
            GridManager.Instance.OnHiddenAlphaChanged -= HandleGlobalHiddenAlphaChanged;
            if (_isPreviewMode)
            {   GridManager.Instance.UnregisterCells(this, OccupiedCells);
                ReleaseFromGrid();
            }    
        }

        if (_hiddenMaterials != null)
        {
            for (int i = 0; i < _hiddenMaterials.Length; i++)
            {
                if (_hiddenMaterials[i] == null) continue;
                for (int j = 0; j < _hiddenMaterials[i].Length; j++)
                    if (_hiddenMaterials[i][j] != null) Destroy(_hiddenMaterials[i][j]);
            }
        }
    }



    public void SetHidden(bool hidden)
    {
        if (IsHidden == hidden) return;
        IsHidden = hidden;


        for (int i = 0; i < _radiationBehaviours.Length; i++)
        {
            if (_radiationBehaviours[i] != null)
                _radiationBehaviours[i].enabled = !hidden;
        }

        if (hidden)
        {
            EnsureHiddenMaterials();
            float alpha = GridManager.Instance != null ? GridManager.Instance.hiddenObjectAlpha : 0.2f;
            ApplyHiddenAlpha(alpha);


            for (int i = 0; i < targetRenderers.Length; i++)
                if (targetRenderers[i] != null) targetRenderers[i].SetPropertyBlock(null);
        }

        RefreshAppliedMaterials();
    }

    private void HandleGlobalHiddenAlphaChanged(float newAlpha)
    {
        if (IsHidden) ApplyHiddenAlpha(newAlpha);
    }

    private void EnsureHiddenMaterials()
    {
        if (_hiddenMaterials != null) return;

        _hiddenMaterials = new Material[targetRenderers.Length][];
        for (int i = 0; i < targetRenderers.Length; i++)
        {
            Material[] orig = _originalMaterials[i];
            _hiddenMaterials[i] = new Material[orig.Length];

            for (int j = 0; j < orig.Length; j++)
            {
                if (orig[j] == null) continue;
                Material m = new Material(orig[j]);
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 0f);
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                m.SetInt("_ZWrite", 0);
                m.DisableKeyword("_ALPHATEST_ON");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.SetOverrideTag("RenderType", "Transparent");
                m.renderQueue = (int)RenderQueue.Transparent;
                _hiddenMaterials[i][j] = m;
            }
        }
    }

    private void ApplyHiddenAlpha(float targetAlpha)
    {
        if (_hiddenMaterials == null) return;

        for (int i = 0; i < _hiddenMaterials.Length; i++)
        {
            if (_hiddenMaterials[i] == null) continue;
            for (int j = 0; j < _hiddenMaterials[i].Length; j++)
            {
                Material m = _hiddenMaterials[i][j];
                Material orig = _originalMaterials[i][j];
                if (m == null || orig == null || !m.HasProperty(BaseColorId)) continue;

                Color c = orig.GetColor(BaseColorId);

                c.a = c.a <= targetAlpha ? c.a * 0.4f : targetAlpha;
                m.SetColor(BaseColorId, c);
            }
        }
    }

    private void RefreshAppliedMaterials()
    {
        Material[][] baseSet = IsHidden ? _hiddenMaterials : _originalMaterials;
        if (baseSet == null) return;

        for (int i = 0; i < targetRenderers.Length; i++)
        {
            if (targetRenderers[i] == null) continue;

            Material[] baseMats = baseSet[i];
            if (_isSelected && _currentOutlineMat != null)
            {
                Material[] withOutline = new Material[baseMats.Length + 1];
                baseMats.CopyTo(withOutline, 0);
                withOutline[baseMats.Length] = _currentOutlineMat;
                targetRenderers[i].sharedMaterials = withOutline;
            }
            else
            {
                targetRenderers[i].sharedMaterials = baseMats;
            }
        }
    }

     public void SetSelected(bool selected, Material outlineMaterial)
    {
        _isSelected = selected;
        _currentOutlineMat = selected ? outlineMaterial : null;

        if (_targetMeshFilters != null)
        {
            for (int i = 0; i < _targetMeshFilters.Length; i++)
            {
                MeshFilter mf = _targetMeshFilters[i];
                Mesh origMesh = _originalMeshes[i];
                if (mf == null || origMesh == null) continue;

                mf.sharedMesh = selected
                    ? OutlineMeshHelper.GetOutlineReadyMesh(origMesh)
                    : origMesh;
            }
        }

        RefreshAppliedMaterials();
    }



    public bool TryMoveToCell(Vector3Int targetCell)
    {
        if (IsHidden) return false;
        return TryApplyTransform(targetCell, transform.rotation, _scaleMultiplier, allowAutoNudge: false);
    }

    public bool TryMoveByDelta(Vector3Int delta) => TryMoveToCell(CurrentCell + delta);

    public void SetCellY(float yValue)
    {
        if (!canChangeY || IsSimulationLocked()) return;
        int targetY = Mathf.RoundToInt(Mathf.Clamp(yValue, HeightYLimits.x, HeightYLimits.y));
        TryMoveToCell(new Vector3Int(CurrentCell.x, targetY, CurrentCell.z));
    }

    public void SetYaw(float angleY)
    {
        if (!canRotate || IsSimulationLocked()) return;
        Vector3 euler = transform.eulerAngles;
        Quaternion targetRot = Quaternion.Euler(euler.x, Mathf.Repeat(angleY, 360f), euler.z);
        TryApplyTransform(CurrentCell, targetRot, _scaleMultiplier, allowAutoNudge: false);
    }

    public void SetPitch(float angleX)
    {
        if (!canRotate || IsSimulationLocked()) return;
        float clamped = Mathf.Clamp(angleX, pitchLimits.x, pitchLimits.y);
        Vector3 euler = transform.eulerAngles;
        Quaternion targetRot = Quaternion.Euler(clamped, euler.y, euler.z);
        TryApplyTransform(CurrentCell, targetRot, _scaleMultiplier, allowAutoNudge: false);
    }

    public Vector2 GetAxisScaleLimits(int axis)
    {
        return axis switch
        {
            0 => scaleLimitsX,
            1 => scaleLimitsY,
            _ => scaleLimitsZ
        };
    }


    public Vector2 GetUniformScaleLimits()
    {
        float min = Mathf.Max(scaleLimitsX.x, Mathf.Max(scaleLimitsY.x, scaleLimitsZ.x));
        float max = Mathf.Min(scaleLimitsX.y, Mathf.Min(scaleLimitsY.y, scaleLimitsZ.y));
        if (max < min) max = min;
        return new Vector2(min, max);
    }

    public void SetUniformScale(float rawMultiplier)
    {
        if (!canScale || IsSimulationLocked()) return;
        float snapped = SnapAndClampScale(rawMultiplier, GetUniformScaleLimits());
        Vector3 targetMult = Vector3.one * snapped;
        TryApplyTransform(CurrentCell, transform.rotation, targetMult, allowAutoNudge: true);
    }

    public void SetScaleAxis(int axis, float rawMultiplier)
    {
        if (!canScale || IsSimulationLocked()) return;

        if (!allowSeparateAxisScale)
        {
            SetUniformScale(rawMultiplier);
            return;
        }

        Vector3 targetMult = _scaleMultiplier;
        targetMult[axis] = SnapAndClampScale(rawMultiplier, GetAxisScaleLimits(axis));
        TryApplyTransform(CurrentCell, transform.rotation, targetMult, allowAutoNudge: true);
    }

    private float SnapAndClampScale(float rawMultiplier, Vector2 limits)
    {
        float min = limits.x;
        float max = Mathf.Max(min, limits.y);
        float step = Mathf.Max(0.01f, scaleStep);

        float clamped = Mathf.Clamp(rawMultiplier, min, max);
        float steps = Mathf.Round((clamped - min) / step);
        float snapped = min + steps * step;

        snapped = Mathf.Round(snapped * 1000f) / 1000f;
        return Mathf.Clamp(snapped, min, max);
    }

    private bool TryApplyTransform(Vector3Int targetCell, Quaternion targetRot, Vector3 targetMult, bool allowAutoNudge)
    {
        if (GridManager.Instance == null) return false;

        Vector3 oldPos = transform.position;
        Quaternion oldRot = transform.rotation;
        Vector3 oldScale = transform.localScale;

        Vector3 testLocalScale = Vector3.Scale(_initialScale, targetMult);
        Quaternion boundsRot = rotationAffectsGridBounds ? targetRot : Quaternion.identity;

        Vector3 testPos = GridManager.Instance.CellToWorld(targetCell);
        Bounds worldBounds = MeasureCurrentTransform(testPos, boundsRot, testLocalScale, _testCellsBuffer);

        if (GridManager.Instance.CanOccupyCells(this, worldBounds, _testCellsBuffer))
        {
            CommitTransform(targetCell, testPos, targetRot, targetMult, testLocalScale, _testCellsBuffer);
            return true;
        }

        if (allowAutoNudge && TryFindNudgedCell(targetCell, boundsRot, testLocalScale, out Vector3Int nudgedCell, out Bounds nudgedBounds))
        {
            GridManager.Instance.GetCellsFromBounds(nudgedBounds, _testCellsBuffer);
            Vector3 nudgedPos = GridManager.Instance.CellToWorld(nudgedCell);
            CommitTransform(nudgedCell, nudgedPos, targetRot, targetMult, testLocalScale, _testCellsBuffer);
            return true;
        }

        transform.SetPositionAndRotation(oldPos, oldRot);
        transform.localScale = oldScale;
        return false;
    }

    private bool TryFindNudgedCell(Vector3Int originCell, Quaternion boundsRot, Vector3 testLocalScale,
        out Vector3Int validCell, out Bounds validBounds)
    {
        validCell = originCell;
        validBounds = default;

        Vector3 testPos = GridManager.Instance.CellToWorld(originCell);
        Bounds b = MeasureCurrentTransform(testPos, boundsRot, testLocalScale, _testCellsBuffer);

        Vector3 gridMin = GridManager.Instance.GridWorldMin;
        Vector3 gridMax = GridManager.Instance.GridWorldMax;
        float cs = GridManager.Instance.cellSize;

        Vector3Int shift = Vector3Int.zero;
        if (b.min.x < gridMin.x) shift.x = Mathf.CeilToInt((gridMin.x - b.min.x) / cs);
        else if (b.max.x > gridMax.x) shift.x = -Mathf.CeilToInt((b.max.x - gridMax.x) / cs);

        if (b.min.y < gridMin.y) shift.y = Mathf.CeilToInt((gridMin.y - b.min.y) / cs);
        else if (b.max.y > gridMax.y) shift.y = -Mathf.CeilToInt((b.max.y - gridMax.y) / cs);

        if (b.min.z < gridMin.z) shift.z = Mathf.CeilToInt((gridMin.z - b.min.z) / cs);
        else if (b.max.z > gridMax.z) shift.z = -Mathf.CeilToInt((b.max.z - gridMax.z) / cs);

        if (shift == Vector3Int.zero) return false;

        Vector3Int candidate = originCell + shift;
        Vector3 candidatePos = GridManager.Instance.CellToWorld(candidate);
        validBounds = MeasureCurrentTransform(candidatePos, boundsRot, testLocalScale, _testCellsBuffer);

        if (GridManager.Instance.CanOccupyCells(this, validBounds, _testCellsBuffer))
        {
            validCell = candidate;
            return true;
        }
        return false;
    }

    private Bounds MeasureCurrentTransform(Vector3 pos, Quaternion rot, Vector3 scale, List<Vector3Int> outCells)
    {
        transform.SetPositionAndRotation(pos, rot);
        transform.localScale = scale;

        Bounds combined = new Bounds(pos, Vector3.zero);
        bool hasBounds = false;

        for (int i = 0; i < targetRenderers.Length; i++)
        {
            if (targetRenderers[i] == null || !targetRenderers[i].enabled) continue;
            if (!hasBounds) { combined = targetRenderers[i].bounds; hasBounds = true; }
            else combined.Encapsulate(targetRenderers[i].bounds);
        }

        if (!hasBounds && _colliders != null)
        {
            Physics.SyncTransforms();
            for (int i = 0; i < _colliders.Length; i++)
            {
                if (_colliders[i] == null || !_colliders[i].enabled) continue;
                if (!hasBounds) { combined = _colliders[i].bounds; hasBounds = true; }
                else combined.Encapsulate(_colliders[i].bounds);
            }
        }

        GridManager.Instance.GetCellsFromBounds(combined, outCells);
        return combined;
    }

    private void CommitTransform(Vector3Int newCell, Vector3 newPos, Quaternion newRot,
        Vector3 newMult, Vector3 newLocalScale, List<Vector3Int> newCells)
    {
        GridManager.Instance.UnregisterCells(this, OccupiedCells);

        CurrentCell = newCell;
        _scaleMultiplier = newMult;
        _isPlacedOnGrid = true;


        transform.SetPositionAndRotation(newPos, newRot);
        transform.localScale = newLocalScale;

        OccupiedCells.Clear();
        OccupiedCells.AddRange(newCells);
        GridManager.Instance.RegisterCells(this, OccupiedCells);


        Physics.SyncTransforms();
        OnTransformUpdated?.Invoke(this);
    }

    public void ReleaseFromGrid()
    {
        if (GridManager.Instance != null)
            GridManager.Instance.UnregisterObjectCompletely(this);

        OccupiedCells.Clear();
    }



    public void SetPreviewMode(bool preview)
    {
        _isPreviewMode = preview;

        if (_colliders != null)
        {
            for (int i = 0; i < _colliders.Length; i++)
                if (_colliders[i] != null) _colliders[i].enabled = !preview;
        }

        if (_radiationBehaviours != null)
        {
            for (int i = 0; i < _radiationBehaviours.Length; i++)
            {
                if (_radiationBehaviours[i] == null) continue;
                _radiationBehaviours[i].enabled = !preview && !IsHidden;
            }
        }
    }

    public bool PreviewAtCell(Vector3Int targetCell, out Vector3Int resolvedCell)
    {
        resolvedCell = targetCell;
        if (GridManager.Instance == null) return false;

        Vector3 testLocalScale = Vector3.Scale(_initialScale, _scaleMultiplier);
        Quaternion boundsRot = rotationAffectsGridBounds ? transform.rotation : Quaternion.identity;
        Vector3 testPos = GridManager.Instance.CellToWorld(targetCell);

        Bounds worldBounds = MeasureCurrentTransform(testPos, boundsRot, testLocalScale, _testCellsBuffer);
        if (GridManager.Instance.CanOccupyCells(this, worldBounds, _testCellsBuffer))
        {
            CurrentCell = targetCell;
            OccupiedCells.Clear();
            OccupiedCells.AddRange(_testCellsBuffer);
            return true;
        }

        if (TryFindNudgedCell(targetCell, boundsRot, testLocalScale, out Vector3Int nudgedCell, out Bounds nudgedBounds))
        {
            GridManager.Instance.GetCellsFromBounds(nudgedBounds, _testCellsBuffer);
            Vector3 nudgedPos = GridManager.Instance.CellToWorld(nudgedCell);
            transform.SetPositionAndRotation(nudgedPos, transform.rotation);
            resolvedCell = nudgedCell;
            CurrentCell = nudgedCell;
            OccupiedCells.Clear();
            OccupiedCells.AddRange(_testCellsBuffer);
            return true;
        }

        transform.SetPositionAndRotation(testPos, transform.rotation);
        CurrentCell = targetCell;
        OccupiedCells.Clear();
        OccupiedCells.AddRange(_testCellsBuffer);
        return false;
    }

    public void ConfirmPlacement(Vector3Int finalCell)
    {
        SetPreviewMode(false);
        TryApplyTransform(finalCell, transform.rotation, _scaleMultiplier, allowAutoNudge: true);
    }
}