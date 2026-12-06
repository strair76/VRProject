using UnityEngine;

public class RadiationFieldZone : MonoBehaviour
{
    public enum ZoneType { MagneticField, GasModerator }

    public ZoneType zoneType = ZoneType.MagneticField;

    [Header("Настройки магнита")]
    [Tooltip("Положительное/отрицательное значение меняет силу и полярность (+/-)")]
    public float magneticStrength = 1.5f;
    public Vector2 magneticStrengthLimits = new Vector2(-10f, 10f);

    [Tooltip("Локальная ось поля (по умолчанию Forward Z = загибает вверх/вниз в коридоре и крутится вместе с объектом)")]
    public Vector3 localFieldDirection = Vector3.forward;

    [Header("Стрелка полярности (в Game View)")]
    [SerializeField] private bool showPolarityArrowInGame = true;
    [Tooltip("Опционально: своя 3D-стрелка (должна смотреть вдоль +Z). Если пусто — нарисуется сама")]
    [SerializeField] private Transform customPolarityArrow;
    [SerializeField] private Material arrowMaterial;
    [SerializeField] private float arrowLength = 1.2f;
    [SerializeField] private Color positiveColor = new Color(0.15f, 0.7f, 1f, 1f);
    [SerializeField] private Color negativeColor = new Color(1f, 0.35f, 0.15f, 1f);

    [Header("Настройки газового замедлителя")]
    public float gasDragCoefficient = 2f;
    public Vector2 gasDragLimits = new Vector2(0f, 10f);

    [Tooltip("Минимальная скорость, ниже которой газ не тормозит (чтобы частицы не умирали в центре большого куба)")]
    public float minResidualSpeed = 1.5f;

    private LineRenderer _arrowLine;
    private MaterialPropertyBlock _arrowMpb;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        if (zoneType == ZoneType.MagneticField && customPolarityArrow == null)
        {
            CreateArrowLine();
        }
        UpdateArrowVisual();
    }

    private void OnEnable()
    {
        UpdateArrowVisual();
    }

    private void OnDisable()
    {
        if (_arrowLine != null) _arrowLine.enabled = false;
        if (customPolarityArrow != null) customPolarityArrow.gameObject.SetActive(false);
    }

    private void LateUpdate()
    {

        if (zoneType == ZoneType.MagneticField && showPolarityArrowInGame)
        {
            UpdateArrowVisual();
        }
    }



    public void SetMagneticStrength(float value)
    {
        magneticStrength = Mathf.Clamp(value, magneticStrengthLimits.x, magneticStrengthLimits.y);
        UpdateArrowVisual();
    }

    public void SetGasDrag(float value)
    {
        gasDragCoefficient = Mathf.Clamp(value, gasDragLimits.x, gasDragLimits.y);
    }


    public Vector3 GetMagneticVector()
    {
        Vector3 localDir = localFieldDirection.sqrMagnitude > 0.001f
            ? localFieldDirection.normalized
            : Vector3.forward;

        return transform.TransformDirection(localDir) * magneticStrength;
    }



    private void CreateArrowLine()
    {
        GameObject obj = new GameObject("PolarityArrow");
        obj.transform.SetParent(transform, false);

        _arrowLine = obj.AddComponent<LineRenderer>();
        _arrowLine.useWorldSpace = true;
        _arrowLine.positionCount = 5;
        _arrowLine.startWidth = 0.045f;
        _arrowLine.endWidth = 0.045f;
        _arrowLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        _arrowLine.receiveShadows = false;

        Material mat = arrowMaterial != null
            ? arrowMaterial
            : new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        _arrowLine.sharedMaterial = mat;
        _arrowMpb = new MaterialPropertyBlock();
    }

    private void UpdateArrowVisual()
    {
        bool active = enabled && zoneType == ZoneType.MagneticField &&
                      showPolarityArrowInGame && Mathf.Abs(magneticStrength) > 0.001f;

        if (customPolarityArrow != null)
        {
            customPolarityArrow.gameObject.SetActive(active);
            if (active)
            {
                Vector3 dir = GetMagneticVector().normalized;
                Vector3 upHint = Mathf.Abs(Vector3.Dot(dir, transform.up)) < 0.99f ? transform.up : transform.right;
                customPolarityArrow.rotation = Quaternion.LookRotation(dir, upHint);
            }
        }

        if (_arrowLine != null)
        {
            _arrowLine.enabled = active;
            if (!active) return;

            Vector3 dir = GetMagneticVector().normalized;
            Vector3 upHint = Mathf.Abs(Vector3.Dot(dir, transform.up)) < 0.99f ? transform.up : transform.right;
            Vector3 side = Vector3.Cross(dir, upHint).normalized;

            float half = arrowLength * 0.5f;
            float head = arrowLength * 0.25f;

            Vector3 center = transform.position;
            Vector3 tail = center - dir * half;
            Vector3 tip = center + dir * half;
            Vector3 wingL = tip - dir * head + side * (head * 0.65f);
            Vector3 wingR = tip - dir * head - side * (head * 0.65f);

            _arrowLine.SetPosition(0, tail);
            _arrowLine.SetPosition(1, tip);
            _arrowLine.SetPosition(2, wingL);
            _arrowLine.SetPosition(3, tip);
            _arrowLine.SetPosition(4, wingR);

            Color col = magneticStrength >= 0f ? positiveColor : negativeColor;
            _arrowMpb.SetColor(BaseColorId, col);
            _arrowLine.SetPropertyBlock(_arrowMpb);
        }
    }

}