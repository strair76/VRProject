using System;
using UnityEngine;

[RequireComponent(typeof(RadiationEmitter))]
public class CriticalObject : MonoBehaviour
{
    [Header("Критическая доза")]
    public float criticalDose = 150f;
    public Vector2 criticalDoseLimits = new Vector2(10f, 999f);
    public bool BlocksParticles = true;

    public float currentDose { get; private set; }
    public bool isActivated { get; private set; }

    [Header("Визуал и HDR-свечение при активации")]
    public Color idleColor = Color.gray;
    public Color activeColor = Color.red;
    [Tooltip("Брать цвет свечения от типа частиц, которыми объект зарядился")]
    public bool glowWithParticleColor = true;
    [Range(1f, 6f)] public float activeGlowIntensity = 3.0f;

    public event Action OnStateChanged;

    private RadiationEmitter _secondaryEmitter;
    [SerializeField] private Renderer _rend;
    private MaterialPropertyBlock _mpb;

    private readonly float[] _doseByType = new float[4];
    private RadiationEmitter.ParticleType _dominantType = RadiationEmitter.ParticleType.Beta;
    private bool _hasReceivedAnyHit;

    private float _customCharge, _customMass, _customSpeed, _customEnergy;
    private Color _customHdrColor;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        _secondaryEmitter = GetComponent<RadiationEmitter>();
        _secondaryEmitter.mode = RadiationEmitter.EmissionMode.Omnidirectional;
        _secondaryEmitter.SetActive(false);

        _mpb = new MaterialPropertyBlock();
        UpdateVisual();
    }

    private void OnEnable()
    {
        UpdateVisual();
    }

    public void SetCriticalDose(float value)
    {
        if (isActivated) return;

        criticalDose = Mathf.Clamp(value, criticalDoseLimits.x, criticalDoseLimits.y);

        if (currentDose >= criticalDose)
        {
            ActivateSecondaryEmitter();
        }

        UpdateVisual();
        OnStateChanged?.Invoke();
    }

    public void RegisterHit(float doseAmount, RadiationEmitter.ParticleType hitType,
        float charge, float mass, float speed, float energy, Color hdrColor)
    {
        if (isActivated) return;

        currentDose += doseAmount;
        _doseByType[(int)hitType] += doseAmount;

        if (hitType == RadiationEmitter.ParticleType.Custom)
        {
            _customCharge = charge;
            _customMass = mass;
            _customSpeed = speed;
            _customEnergy = energy;
            _customHdrColor = hdrColor;
        }

        UpdateDominantType();

        if (currentDose >= criticalDose)
        {
            ActivateSecondaryEmitter();
        }

        UpdateVisual();
        OnStateChanged?.Invoke();
    }

    private void ActivateSecondaryEmitter()
    {
        isActivated = true;
        ApplyDominantTypeToEmitter();
        _secondaryEmitter.mode = RadiationEmitter.EmissionMode.Omnidirectional;
        _secondaryEmitter.SetActive(true);
    }

    private void UpdateDominantType()
    {
        int bestIdx = 0;
        float bestDose = -1f;
        for (int i = 0; i < _doseByType.Length; i++)
        {
            if (_doseByType[i] > bestDose)
            {
                bestDose = _doseByType[i];
                bestIdx = i;
            }
        }

        RadiationEmitter.ParticleType newDominant = (RadiationEmitter.ParticleType)bestIdx;
        if (!_hasReceivedAnyHit || newDominant != _dominantType)
        {
            _hasReceivedAnyHit = true;
            _dominantType = newDominant;
            ApplyDominantTypeToEmitter();
        }
    }

    private void ApplyDominantTypeToEmitter()
    {
        if (_dominantType == RadiationEmitter.ParticleType.Custom)
            _secondaryEmitter.ApplyCustomProfile(_customCharge, _customMass, _customSpeed, _customEnergy, _customHdrColor);
        else
            _secondaryEmitter.SetParticleType(_dominantType);
    }

    public void ResetObject()
    {
        currentDose = 0f;
        isActivated = false;
        _hasReceivedAnyHit = false;
        for (int i = 0; i < _doseByType.Length; i++) _doseByType[i] = 0f;

        _secondaryEmitter.SetActive(false);
        UpdateVisual();
        OnStateChanged?.Invoke();
    }

    private void UpdateVisual()
    {
        if (_rend == null || _mpb == null) return;

        float t = Mathf.Clamp01(currentDose / Mathf.Max(0.01f, criticalDose));
        Color baseCol = Color.Lerp(idleColor, activeColor, t);

        bool hasEmission = _rend.sharedMaterial != null && _rend.sharedMaterial.HasProperty(EmissionColorId);

        if (isActivated)
        {
            Color glowSource = glowWithParticleColor && _secondaryEmitter != null
                ? _secondaryEmitter.particleColor
                : activeColor;

            Color hdrGlow = new Color(
                glowSource.r * activeGlowIntensity,
                glowSource.g * activeGlowIntensity,
                glowSource.b * activeGlowIntensity,
                1f
            );

            if (hasEmission)
            {
                _mpb.SetColor(BaseColorId, baseCol);
                _mpb.SetColor(EmissionColorId, hdrGlow);
            }
            else
            {
                _mpb.SetColor(BaseColorId, hdrGlow);
            }
        }
        else
        {
            _mpb.SetColor(BaseColorId, baseCol);
            if (hasEmission)
                _mpb.SetColor(EmissionColorId, Color.black);
        }

        _rend.SetPropertyBlock(_mpb);
    }
}