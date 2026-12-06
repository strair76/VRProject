using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

public class GridPlacementController : MonoBehaviour
{
    public static GridPlacementController Instance { get; private set; }

    [Header("Ссылки")]
    [SerializeField] private Camera mainCamera;
    [SerializeField] private Material outlineMaterial;
    [SerializeField] private LayerMask selectableLayers = ~0;

    [Header("Подсветка клеток на полу (URP Unlit)")]
    [SerializeField] private Material highlightMaterial;
    [SerializeField] private Color highlightColor = new Color(1f, 0.65f, 0.1f, 1f);
    [SerializeField] private Color validSpawnColor = new Color(0.2f, 0.95f, 0.3f, 1f);
    [SerializeField] private Color invalidSpawnColor = new Color(1f, 0.2f, 0.2f, 1f);
    [SerializeField] private float frameBorderThickness = 0.06f;

    public GridObject SelectedObject { get; private set; }
    public event Action<GridObject> OnSelectionChanged;


    private GridObject _spawningObject;
    private Vector3Int _resolvedSpawnCell;
    private bool _canDropSpawn;

    private Material _sharedHighlightMat;
    private MaterialPropertyBlock _highlightMpb;
    private Mesh _cellFrameMesh;
    private readonly List<GameObject> _cellFramePool = new List<GameObject>();
    private readonly List<MeshRenderer> _cellFrameRenderers = new List<MeshRenderer>();
    private readonly HashSet<Vector2Int> _uniqueFloorCells = new HashSet<Vector2Int>();
    private LineRenderer _heightDropLine;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        if (mainCamera == null) mainCamera = Camera.main;
    }

    private void Start()
    {
        CreateHighlightResources();
    }

    private void Update()
    {
        if (_spawningObject != null)
        {
            UpdateSpawnDrag();
        }
        else
        {
            HandleSceneSelectionInput();
            HandleArrowKeys();
        }

        UpdateHighlightVisuals();
    }

    private void OnApplicationFocus(bool hasFocus)
    {
        if (!hasFocus && _spawningObject != null)
            CancelSpawnDrag();
    }



    public void StartSpawnDrag(GridObject prefab)
    {
        bool isCritOrEmitter = prefab.GetComponent<RadiationEmitter>() != null || prefab.GetComponent<CriticalObject>() != null;
        if (isCritOrEmitter && RadiationCore.Instance != null && RadiationCore.Instance.IsPaused) return;

        if (prefab == null || GridManager.Instance == null) return;

        if (_spawningObject != null)
            CancelSpawnDrag();

        SelectObject(null);

        _spawningObject = Instantiate(prefab);
        _spawningObject.SetPreviewMode(true);
        _spawningObject.gameObject.SetActive(false);
        _canDropSpawn = false;
    }

    private void UpdateSpawnDrag()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null)
        {
            CancelSpawnDrag();
            return;
        }


        if (mouse.rightButton.wasPressedThisFrame ||
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame))
        {
            CancelSpawnDrag();
            return;
        }

        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        Vector2 mousePos = mouse.position.ReadValue();

        if (!overUI)
        {
            float groundCenterY = GridManager.Instance.gridOrigin.y + GridManager.Instance.cellSize * 0.5f;
            Plane floorPlane = new Plane(Vector3.up, new Vector3(0f, groundCenterY, 0f));
            Ray ray = mainCamera.ScreenPointToRay(mousePos);

            if (floorPlane.Raycast(ray, out float enter) && enter > 0f)
            {
                Vector3 hitWorld = ray.GetPoint(enter);
                Vector3Int rawCell = GridManager.Instance.WorldToCellUnclamped(hitWorld);
                bool insideXZ = rawCell.x >= 0 && rawCell.x < GridManager.Instance.gridSize.x &&
                                rawCell.z >= 0 && rawCell.z < GridManager.Instance.gridSize.z;

                Vector3Int clampedCell = GridManager.Instance.WorldToCell(hitWorld);
                clampedCell.y = 0;

                _spawningObject.gameObject.SetActive(true);
                bool validPlacement = _spawningObject.PreviewAtCell(clampedCell, out _resolvedSpawnCell);
                _canDropSpawn = insideXZ && validPlacement;
            }
            else
            {
                _spawningObject.gameObject.SetActive(false);
                _canDropSpawn = false;
            }
        }
        else
        {
            _spawningObject.gameObject.SetActive(false);
            _canDropSpawn = false;
        }


        if (!mouse.leftButton.isPressed || mouse.leftButton.wasReleasedThisFrame)
        {
            FinishSpawnDrag();
        }
    }

    private void FinishSpawnDrag()
    {
        if (_spawningObject == null) return;

        GridObject placed = _spawningObject;
        _spawningObject = null;

        if (_canDropSpawn)
        {
            placed.gameObject.SetActive(true);
            placed.ConfirmPlacement(_resolvedSpawnCell);
            SelectObject(placed);
        }
        else
        {
            Destroy(placed.gameObject);
        }

        _canDropSpawn = false;
    }

    private void CancelSpawnDrag()
    {
        if (_spawningObject != null)
        {
            Destroy(_spawningObject.gameObject);
            _spawningObject = null;
        }
        _canDropSpawn = false;
    }



    private void HandleSceneSelectionInput()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null) return;

        if (mouse.rightButton.wasPressedThisFrame ||
            (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame))
        {
            SelectObject(null);
            return;
        }

        if (mouse.leftButton.wasPressedThisFrame)
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return;

            Ray ray = mainCamera.ScreenPointToRay(mouse.position.ReadValue());
            if (Physics.Raycast(ray, out RaycastHit hit, 200f, selectableLayers, QueryTriggerInteraction.Collide))
            {
                GridObject gridObj = hit.collider.GetComponentInParent<GridObject>();
                if (gridObj != null)
                {
                    SelectObject(gridObj);
                    return;
                }
            }

            SelectObject(null);
        }
    }

    private void HandleArrowKeys()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || SelectedObject == null || SelectedObject.IsSimulationLocked()) return;

        Vector2Int inputDir = Vector2Int.zero;
        if (kb.leftArrowKey.wasPressedThisFrame)  inputDir.x -= 1;
        if (kb.rightArrowKey.wasPressedThisFrame) inputDir.x += 1;
        if (kb.upArrowKey.wasPressedThisFrame)    inputDir.y += 1;
        if (kb.downArrowKey.wasPressedThisFrame)  inputDir.y -= 1;

        if (inputDir == Vector2Int.zero) return;

        Vector3 camRight = mainCamera.transform.right;
        camRight.y = 0f;
        Vector3Int stepRight = SnapToAxis(camRight);

        Vector3 camFwd = mainCamera.transform.forward;
        camFwd.y = 0f;
        Vector3Int stepForward = SnapToAxis(camFwd);

        SelectedObject.TryMoveByDelta(stepRight * inputDir.x + stepForward * inputDir.y);
    }

    public void SelectObject(GridObject obj)
    {
        if (SelectedObject == obj) return;

        if (SelectedObject != null)
            SelectedObject.SetSelected(false, outlineMaterial);

        SelectedObject = obj;

        if (SelectedObject != null)
            SelectedObject.SetSelected(true, outlineMaterial);

        OnSelectionChanged?.Invoke(SelectedObject);
    }

    public void DeleteSelectedObject()
    {
        if (SelectedObject == null) return;
        GridObject objToDelete = SelectedObject;
        SelectObject(null);
        objToDelete.ReleaseFromGrid();
        Destroy(objToDelete.gameObject);
    }

    private Vector3Int SnapToAxis(Vector3 v)
    {
        if (Mathf.Abs(v.x) >= Mathf.Abs(v.z))
            return new Vector3Int(v.x >= 0 ? 1 : -1, 0, 0);
        return new Vector3Int(0, 0, v.z >= 0 ? 1 : -1);
    }



    private void CreateHighlightResources()
    {
        _sharedHighlightMat = highlightMaterial != null
            ? highlightMaterial
            : new Material(Shader.Find("Universal Render Pipeline/Unlit"));

        _highlightMpb = new MaterialPropertyBlock();
        _highlightMpb.SetColor(BaseColorId, highlightColor);

        _cellFrameMesh = BuildFlatFrameMesh();

        GameObject lineObj = new GameObject("SelectedHeightDropLine");
        lineObj.transform.SetParent(transform, false);
        _heightDropLine = lineObj.AddComponent<LineRenderer>();
        _heightDropLine.useWorldSpace = true;
        _heightDropLine.positionCount = 2;
        _heightDropLine.startWidth = 0.025f;
        _heightDropLine.endWidth = 0.025f;
        _heightDropLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _heightDropLine.receiveShadows = false;
        _heightDropLine.sharedMaterial = _sharedHighlightMat;
        _heightDropLine.SetPropertyBlock(_highlightMpb);
    }

    private GameObject GetOrCreateFrameAt(int index)
    {
        while (_cellFramePool.Count <= index)
        {
            GameObject frame = new GameObject($"CellHighlight_{_cellFramePool.Count}");
            frame.transform.SetParent(transform, false);
            MeshFilter mf = frame.AddComponent<MeshFilter>();
            MeshRenderer mr = frame.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.sharedMaterial = _sharedHighlightMat;
            mf.sharedMesh = _cellFrameMesh;
            _cellFramePool.Add(frame);
            _cellFrameRenderers.Add(mr);
        }
        return _cellFramePool[index];
    }

    private Mesh BuildFlatFrameMesh()
    {
        float cs = GridManager.Instance != null ? GridManager.Instance.cellSize : 1f;
        float outer = cs * 0.5f;
        float inner = Mathf.Max(0.05f, outer - frameBorderThickness);

        Vector3[] verts =
        {
            new Vector3(-outer, 0f, -outer),
            new Vector3( outer, 0f, -outer),
            new Vector3( outer, 0f,  outer),
            new Vector3(-outer, 0f,  outer),
            new Vector3(-inner, 0f, -inner),
            new Vector3( inner, 0f, -inner),
            new Vector3( inner, 0f,  inner),
            new Vector3(-inner, 0f,  inner),
        };

        Vector3[] normals = new Vector3[8];
        for (int i = 0; i < 8; i++) normals[i] = Vector3.up;

        int[] tris =
        {
            0, 4, 1,  1, 4, 5,
            1, 5, 2,  2, 5, 6,
            2, 6, 3,  3, 6, 7,
            3, 7, 0,  0, 7, 4
        };

        return new Mesh { vertices = verts, normals = normals, triangles = tris };
    }

    private void UpdateHighlightVisuals()
    {
        GridObject target = (_spawningObject != null && _spawningObject.gameObject.activeSelf)
            ? _spawningObject
            : SelectedObject;

        bool active = target != null && GridManager.Instance != null;
        _heightDropLine.enabled = active;

        if (!active)
        {
            for (int i = 0; i < _cellFramePool.Count; i++)
                _cellFramePool[i].SetActive(false);
            return;
        }

        Color activeColor = _spawningObject != null
            ? (_canDropSpawn ? validSpawnColor : invalidSpawnColor)
            : highlightColor;

        _highlightMpb.SetColor(BaseColorId, activeColor);
        _heightDropLine.SetPropertyBlock(_highlightMpb);

        float floorY = GridManager.Instance.gridOrigin.y + 0.03f;
        _uniqueFloorCells.Clear();

        List<Vector3Int> occupied = target.OccupiedCells;
        for (int i = 0; i < occupied.Count; i++)
        {
            _uniqueFloorCells.Add(new Vector2Int(occupied[i].x, occupied[i].z));
        }

        int frameIndex = 0;
        foreach (Vector2Int xz in _uniqueFloorCells)
        {
            GameObject frame = GetOrCreateFrameAt(frameIndex);
            _cellFrameRenderers[frameIndex].SetPropertyBlock(_highlightMpb);
            Vector3 center = GridManager.Instance.CellToWorld(new Vector3Int(xz.x, 0, xz.y));
            frame.transform.position = new Vector3(center.x, floorY, center.z);
            frame.SetActive(true);
            frameIndex++;
        }

        for (int i = frameIndex; i < _cellFramePool.Count; i++)
        {
            _cellFramePool[i].SetActive(false);
        }

        Vector3 objPos = target.transform.position;
        _heightDropLine.SetPosition(0, new Vector3(objPos.x, floorY, objPos.z));
        _heightDropLine.SetPosition(1, objPos);
    }

    public void ClearAllSpawnedObjects()
    {
        if (_spawningObject != null) CancelSpawnDrag();

        GridObject[] allObjects = FindObjectsByType<GridObject>(FindObjectsSortMode.None);
        for (int i = 0; i < allObjects.Length; i++)
        {
            GridObject obj = allObjects[i];
            if (obj == null || !obj.canBeDeleted) continue;

            if (SelectedObject == obj)
                SelectObject(null);

            obj.ReleaseFromGrid();
            Destroy(obj.gameObject);
        }

        if (GridManager.Instance != null)
            GridManager.Instance.UnregisterObjectCompletely(null);
    }
}