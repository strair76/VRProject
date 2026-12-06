using UnityEngine;

public class DosimeterSphere : MonoBehaviour
{
    [Header("Калибровка дозы")]
    public float maxDose = 80f;
    public Vector2 maxDoseLimits = new Vector2(5f, 999f);

    [Range(0.2f, 1.0f)] public float sensitivityPower = 0.5f;
    public Vector2 sensitivityPowerLimits = new Vector2(0.2f, 1.0f);

    [Tooltip("Скорость остывания в секунду (0 = вечное накопление)")]
    public float doseDecayPerSecond = 12f;
    public Vector2 decayRateLimits = new Vector2(0f, 100f);

    public float currentDose { get; private set; }

    [Header("Визуализация")]
    public Gradient doseGradient;
    [Range(0.02f, 1f)] public float minAlpha = 0.08f;
    [Range(0.1f, 1f)] public float maxAlpha = 0.9f;

    [SerializeField] private Renderer _rend;
    private MaterialPropertyBlock _mpb;
    private bool _isDirty = true;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        _mpb = new MaterialPropertyBlock();

        if (doseGradient == null || (doseGradient.colorKeys.Length == 2 &&
            doseGradient.colorKeys[0].color == Color.white &&
            doseGradient.colorKeys[1].color == Color.white))
        {
            SetupDefaultGradient();
        }

        UpdateVisual();
    }

    private void OnEnable() => _isDirty = true;

    private void Update()
    {
        if (doseDecayPerSecond > 0f && currentDose > 0f)
        {
            currentDose = Mathf.Max(0f, currentDose - doseDecayPerSecond * Time.deltaTime);
            _isDirty = true;
        }

        if (_isDirty)
        {
            UpdateVisual();
            _isDirty = false;
        }
    }



    public void SetMaxDose(float value)
    {
        maxDose = Mathf.Clamp(value, maxDoseLimits.x, maxDoseLimits.y);
        _isDirty = true;
        UpdateVisual();
    }

    public void SetSensitivityPower(float value)
    {
        sensitivityPower = Mathf.Clamp(value, sensitivityPowerLimits.x, sensitivityPowerLimits.y);
        _isDirty = true;
        UpdateVisual();
    }

    public void SetDecayRate(float value)
    {
        doseDecayPerSecond = Mathf.Clamp(value, decayRateLimits.x, decayRateLimits.y);
        if (doseDecayPerSecond > 0f)
            currentDose = Mathf.Min(currentDose, maxDose * 1.15f);
    }

    public void RegisterHit(float doseAmount)
    {
        currentDose += doseAmount;

        if (doseDecayPerSecond > 0f)
            currentDose = Mathf.Min(currentDose, maxDose * 1.15f);

        _isDirty = true;
    }

    public void ResetDose()
    {
        currentDose = 0f;
        _isDirty = true;
        UpdateVisual();
    }

    private void UpdateVisual()
    {
        if (_rend == null || _mpb == null) return;

        float linearT = Mathf.Clamp01(currentDose / Mathf.Max(0.01f, maxDose));
        float visualT = Mathf.Pow(linearT, sensitivityPower);

        Color col = doseGradient.Evaluate(visualT);
        col.a = Mathf.Lerp(minAlpha, maxAlpha, visualT);

        _mpb.SetColor(BaseColorId, col);
        _rend.SetPropertyBlock(_mpb);
    }

    private void SetupDefaultGradient()
    {
        doseGradient = new Gradient();
        doseGradient.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(0.1f, 0.9f, 0.2f), 0.0f),
                new GradientColorKey(new Color(1.0f, 0.9f, 0.1f), 0.45f),
                new GradientColorKey(new Color(1.0f, 0.4f, 0.0f), 0.75f),
                new GradientColorKey(new Color(1.0f, 0.05f, 0.05f), 1.0f)
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
        );
    }
}