using System.Collections.Generic;
using UnityEngine;

public class GridManager : MonoBehaviour
{
    public static GridManager Instance { get; private set; }

    [Header("Параметры 3D-сетки")]
    public float cellSize = 1f;
    public Vector3Int gridSize = new Vector3Int(16, 6, 6);
    public Vector3 gridOrigin = new Vector3(-8f, 0f, -3f);

    [Header("Визуализация сетки на полу (URP Unlit)")]
    public bool showFloorGrid = true;
    public Material gridLineMaterial;
    public Color gridLineColor = new Color(0.75f, 0.75f, 0.75f, 1f);

    [Header("Скрытие объектов (глобально для всех)")]
    [Range(0.02f, 0.9f)]
    public float hiddenObjectAlpha = 0.2f;
    public event System.Action<float> OnHiddenAlphaChanged;

    private void OnValidate()
    {
        if (Application.isPlaying)
            OnHiddenAlphaChanged?.Invoke(hiddenObjectAlpha);
    }

    private readonly Dictionary<Vector3Int, GridObject> _occupiedCells = new Dictionary<Vector3Int, GridObject>();
    private readonly List<Vector3Int> _cleanupKeys = new List<Vector3Int>();
    private GameObject _gridVisualObj;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    public Vector3 GridWorldMin => gridOrigin;
    public Vector3 GridWorldMax => gridOrigin + new Vector3(gridSize.x, gridSize.y, gridSize.z) * cellSize;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        BuildFloorGridVisual();
    }

    public Vector3Int WorldToCell(Vector3 worldPos)
    {
        Vector3 local = worldPos - gridOrigin;
        int x = Mathf.Clamp(Mathf.FloorToInt(local.x / cellSize), 0, gridSize.x - 1);
        int y = Mathf.Clamp(Mathf.FloorToInt(local.y / cellSize), 0, gridSize.y - 1);
        int z = Mathf.Clamp(Mathf.FloorToInt(local.z / cellSize), 0, gridSize.z - 1);
        return new Vector3Int(x, y, z);
    }

    public Vector3Int WorldToCellUnclamped(Vector3 worldPos)
    {
        Vector3 local = worldPos - gridOrigin;
        return new Vector3Int(
            Mathf.FloorToInt(local.x / cellSize),
            Mathf.FloorToInt(local.y / cellSize),
            Mathf.FloorToInt(local.z / cellSize)
        );
    }

    public Vector3 CellToWorld(Vector3Int cell)
    {
        return gridOrigin + new Vector3(
            (cell.x + 0.5f) * cellSize,
            (cell.y + 0.5f) * cellSize,
            (cell.z + 0.5f) * cellSize
        );
    }

    public bool IsInsideGrid(Vector3Int cell)
    {
        return cell.x >= 0 && cell.x < gridSize.x &&
               cell.y >= 0 && cell.y < gridSize.y &&
               cell.z >= 0 && cell.z < gridSize.z;
    }


    public bool IsBoundsInsideGrid(Bounds b)
    {
        const float eps = 0.01f;
        Vector3 min = GridWorldMin;
        Vector3 max = GridWorldMax;

        return b.min.x >= min.x - eps && b.max.x <= max.x + eps &&
               b.min.y >= min.y - eps && b.max.y <= max.y + eps &&
               b.min.z >= min.z - eps && b.max.z <= max.z + eps;
    }


    public void GetCellsFromBounds(Bounds b, List<Vector3Int> result)
    {
        result.Clear();

        float insetX = Mathf.Min(0.02f, b.size.x * 0.25f);
        float insetY = Mathf.Min(0.02f, b.size.y * 0.25f);
        float insetZ = Mathf.Min(0.02f, b.size.z * 0.25f);

        int minX = Mathf.FloorToInt((b.min.x + insetX - gridOrigin.x) / cellSize);
        int maxX = Mathf.FloorToInt((b.max.x - insetX - gridOrigin.x) / cellSize);
        int minY = Mathf.FloorToInt((b.min.y + insetY - gridOrigin.y) / cellSize);
        int maxY = Mathf.FloorToInt((b.max.y - insetY - gridOrigin.y) / cellSize);
        int minZ = Mathf.FloorToInt((b.min.z + insetZ - gridOrigin.z) / cellSize);
        int maxZ = Mathf.FloorToInt((b.max.z - insetZ - gridOrigin.z) / cellSize);

        for (int x = minX; x <= maxX; x++)
        {
            for (int y = minY; y <= maxY; y++)
            {
                for (int z = minZ; z <= maxZ; z++)
                {
                    result.Add(new Vector3Int(x, y, z));
                }
            }
        }
    }

    public bool CanOccupyCells(GridObject obj, Bounds worldBounds, List<Vector3Int> cells)
    {
        if (!IsBoundsInsideGrid(worldBounds)) return false;

        for (int i = 0; i < cells.Count; i++)
        {
            Vector3Int c = cells[i];
            if (!IsInsideGrid(c)) return false;

            if (obj.occupiesSolidCell && _occupiedCells.TryGetValue(c, out GridObject occupant))
            {

                if (occupant == null)
                {
                    _occupiedCells.Remove(c);
                    continue;
                }

                if (occupant != obj)
                    return false;
            }
        }
        return true;
    }

    public void UnregisterObjectCompletely(GridObject obj)
    {
        _cleanupKeys.Clear();
        foreach (var kvp in _occupiedCells)
        {
            if (kvp.Value == obj || kvp.Value == null)
                _cleanupKeys.Add(kvp.Key);
        }

        for (int i = 0; i < _cleanupKeys.Count; i++)
        {
            _occupiedCells.Remove(_cleanupKeys[i]);
        }
    }

    public void RegisterCells(GridObject obj, List<Vector3Int> newCells)
    {
        if (!obj.occupiesSolidCell) return;

        for (int i = 0; i < newCells.Count; i++)
        {
            _occupiedCells[newCells[i]] = obj;
        }
    }

    public void UnregisterCells(GridObject obj, List<Vector3Int> oldCells)
    {
        if (!obj.occupiesSolidCell) return;

        for (int i = 0; i < oldCells.Count; i++)
        {
            Vector3Int c = oldCells[i];
            if (_occupiedCells.TryGetValue(c, out GridObject occupant) && occupant == obj)
            {
                _occupiedCells.Remove(c);
            }
        }
    }

    public void SetGridVisible(bool visible)
    {
        showFloorGrid = visible;
        if (_gridVisualObj != null) _gridVisualObj.SetActive(visible);
    }

    private void BuildFloorGridVisual()
    {
        _gridVisualObj = new GameObject("FloorGridLines");
        _gridVisualObj.transform.SetParent(transform, false);

        MeshFilter mf = _gridVisualObj.AddComponent<MeshFilter>();
        MeshRenderer mr = _gridVisualObj.AddComponent<MeshRenderer>();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        if (gridLineMaterial == null)
            gridLineMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));

        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        mpb.SetColor(BaseColorId, gridLineColor);
        mr.sharedMaterial = gridLineMaterial;
        mr.SetPropertyBlock(mpb);

        List<Vector3> verts = new List<Vector3>();
        List<int> indices = new List<int>();
        float y = gridOrigin.y + 0.015f;

        for (int x = 0; x <= gridSize.x; x++)
        {
            float wx = gridOrigin.x + x * cellSize;
            int idx = verts.Count;
            verts.Add(new Vector3(wx, y, gridOrigin.z));
            verts.Add(new Vector3(wx, y, gridOrigin.z + gridSize.z * cellSize));
            indices.Add(idx);
            indices.Add(idx + 1);
        }

        for (int z = 0; z <= gridSize.z; z++)
        {
            float wz = gridOrigin.z + z * cellSize;
            int idx = verts.Count;
            verts.Add(new Vector3(gridOrigin.x, y, wz));
            verts.Add(new Vector3(gridOrigin.x + gridSize.x * cellSize, y, wz));
            indices.Add(idx);
            indices.Add(idx + 1);
        }

        Mesh mesh = new Mesh();
        mesh.SetVertices(verts);
        mesh.SetIndices(indices, MeshTopology.Lines, 0);
        mf.sharedMesh = mesh;

        _gridVisualObj.SetActive(showFloorGrid);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.35f);
        Vector3 size = new Vector3(gridSize.x * cellSize, gridSize.y * cellSize, gridSize.z * cellSize);
        Gizmos.DrawWireCube(gridOrigin + size * 0.5f, size);
    }
}