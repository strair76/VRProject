using System;
using UnityEngine;

public class RadiationEmitter : MonoBehaviour
{
    public enum EmissionMode { Omnidirectional, Cone, Beam }
    public enum ParticleType { Alpha, Beta, Gamma, Custom }

    private struct EmitterSnapshot
    {
        public EmissionMode mode;
        public ParticleType particleType;
        public float coneHalfAngle, particlesPerSecond;
        public float particleSpeed, baseLifetime, lifetimeSpread;
        public float particleCharge, particleMass, particleEnergy;
        public Color particleColor, customColor;
        public float glowIntensity, customGlowIntensity;
    }

    private EmitterSnapshot _initialSnapshot;

    [Header("Режим и тип излучения")]
    public bool isActive = true;
    public EmissionMode mode = EmissionMode.Omnidirectional;
    public ParticleType particleType = ParticleType.Beta;

    [Range(1f, 89f)] public float coneHalfAngle = 25f;
    [Range(1f, 300f)] public float particlesPerSecond = 60f;

    [Header("Активные параметры частиц")]
    public float particleSpeed = 14f;
    public float baseLifetime = 4f;
    public float lifetimeSpread = 1.2f;
    public float particleCharge = -1f;
    [Min(0.1f)] public float particleMass = 0.2f;
    public float particleEnergy = 10f;

    [Header("Активный цвет свечения (HDR)")]
    [ColorUsage(false, true)]
    public Color particleColor = new Color(0.05f, 0.75f, 1f, 1f);
    [Range(1f, 6f)] public float glowIntensity = 3.5f;

    [Header("Отдельный цвет для Custom-режима")]
    [ColorUsage(false, true)]
    public Color customColor = new Color(1.0f, 0.55f, 0.05f, 1f);
    [Range(1f, 6f)] public float customGlowIntensity = 3.0f;

    [Header("Перекрашивание меша (только в Play Mode)")]
    [SerializeField] private Renderer[] coloredRenderers;
    [Tooltip("Менять ли основной цвет (_BaseColor) во время игры")]
    public bool affectBaseColor = true;
    [Tooltip("Менять ли свечение (_EmissionColor) во время игры")]
    public bool affectEmission = true;

    [Header("Неизменная Альфа меша")]
    [Tooltip("Вкл = брать альфу с самого материала; Выкл = использовать Fixed Alpha ниже")]
    public bool useMaterialAlpha = true;
    [Range(0f, 1f)] public float fixedAlpha = 0.5f;

    [Header("Яркость меша и притухание")]
    [Range(0.1f, 2f)] public float meshGlowMultiplier = 0.85f;
    public bool dimMeshWhenInactive = true;
    [Range(0f, 1f)] public float inactiveBrightness = 0.2f;

    [Header("Ограничения параметров (Min / Max)")]
    public Vector2 rateLimits = new Vector2(1f, 300f);
    public Vector2 coneAngleLimits = new Vector2(1f, 89f);
    public Vector2 lifetimeLimits = new Vector2(0.2f, 30f);
    public Vector2 spreadLimits = new Vector2(0f, 15f);
    public Vector2 speedLimits = new Vector2(0.5f, 50f);
    public Vector2 chargeLimits = new Vector2(-10f, 10f);
    public Vector2 massLimits = new Vector2(0.1f, 50f);
    public Vector2 energyLimits = new Vector2(1f, 500f);

    [SerializeField, HideInInspector] private ParticleType _lastAppliedType = ParticleType.Beta;

    public event Action OnParametersChanged;

    private float _spawnAccumulator;
    private MaterialPropertyBlock _meshMpb;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private void Awake()
    {
        CaptureInitialSnapshot();
        if (Application.isPlaying)
            UpdateEmitterVisuals();
    }

    private void OnEnable()
    {
        if (Application.isPlaying)
            UpdateEmitterVisuals();
    }

    private void OnDisable()
    {
        ClearEmitterPropertyBlocks();
    }

    private void OnValidate()
    {
        particleMass = Mathf.Max(0.1f, particleMass);
        particleSpeed = Mathf.Max(0.5f, particleSpeed);

        if (particleType != _lastAppliedType)
        {
            ApplyTypePreset(particleType);
            _lastAppliedType = particleType;
        }
        else if (particleType == ParticleType.Custom)
        {
            customColor = particleColor;
            customGlowIntensity = glowIntensity;
        }


        if (!Application.isPlaying)
        {
            ClearEmitterPropertyBlocks();
        }
        else
        {
            UpdateEmitterVisuals();
        }
    }

    private void CaptureInitialSnapshot()
    {
        _initialSnapshot = new EmitterSnapshot
        {
            mode = mode,
            particleType = particleType,
            coneHalfAngle = coneHalfAngle,
            particlesPerSecond = particlesPerSecond,
            particleSpeed = particleSpeed,
            baseLifetime = baseLifetime,
            lifetimeSpread = lifetimeSpread,
            particleCharge = particleCharge,
            particleMass = particleMass,
            particleEnergy = particleEnergy,
            particleColor = particleColor,
            customColor = customColor,
            glowIntensity = glowIntensity,
            customGlowIntensity = customGlowIntensity
        };
    }

    public void ResetToInitialParameters(bool turnOffFlow)
    {
        mode = _initialSnapshot.mode;
        particleType = _initialSnapshot.particleType;
        _lastAppliedType = _initialSnapshot.particleType;
        coneHalfAngle = _initialSnapshot.coneHalfAngle;
        particlesPerSecond = _initialSnapshot.particlesPerSecond;
        particleSpeed = _initialSnapshot.particleSpeed;
        baseLifetime = _initialSnapshot.baseLifetime;
        lifetimeSpread = _initialSnapshot.lifetimeSpread;
        particleCharge = _initialSnapshot.particleCharge;
        particleMass = _initialSnapshot.particleMass;
        particleEnergy = _initialSnapshot.particleEnergy;
        particleColor = _initialSnapshot.particleColor;
        customColor = _initialSnapshot.customColor;
        glowIntensity = _initialSnapshot.glowIntensity;
        customGlowIntensity = _initialSnapshot.customGlowIntensity;

        isActive = !turnOffFlow;
        UpdateEmitterVisuals();
        OnParametersChanged?.Invoke();
    }



    public void SetActive(bool active)
    {
        isActive = active;
        UpdateEmitterVisuals();
    }

    public void SetParticleTypeByIndex(int index)
    {
        SetParticleType((ParticleType)Mathf.Clamp(index, 0, 3));
    }

    public void SetParticleType(ParticleType newType)
    {
        particleType = newType;
        _lastAppliedType = newType;
        ApplyTypePreset(newType);
        UpdateEmitterVisuals();
        OnParametersChanged?.Invoke();
    }

    public void SetEmissionModeByIndex(int index)
    {
        mode = (EmissionMode)Mathf.Clamp(index, 0, 2);
        OnParametersChanged?.Invoke();
    }

    public void SetCustomCharge(float charge) { if (particleType == ParticleType.Custom) particleCharge = Mathf.Clamp(charge, chargeLimits.x, chargeLimits.y); }
    public void SetCustomMass(float mass)     { if (particleType == ParticleType.Custom) particleMass = Mathf.Clamp(mass, massLimits.x, massLimits.y); }
    public void SetCustomSpeed(float speed)   { if (particleType == ParticleType.Custom) particleSpeed = Mathf.Clamp(speed, speedLimits.x, speedLimits.y); }
    public void SetCustomEnergy(float energy) { if (particleType == ParticleType.Custom) particleEnergy = Mathf.Clamp(energy, energyLimits.x, energyLimits.y); }

    public void SetCustomColor(Color newColor)
    {
        if (particleType != ParticleType.Custom) return;
        customColor = newColor;
        particleColor = newColor;
        UpdateEmitterVisuals();
    }

    public void ApplyCustomProfile(float charge, float mass, float speed, float energy, Color hdrColor)
    {
        particleType = ParticleType.Custom;
        _lastAppliedType = ParticleType.Custom;
        particleCharge = charge;
        particleMass = Mathf.Max(0.1f, mass);
        particleSpeed = Mathf.Max(0.5f, speed);
        particleEnergy = Mathf.Max(0.1f, energy);

        customColor = hdrColor;
        customGlowIntensity = 1f;
        particleColor = hdrColor;
        glowIntensity = 1f;

        UpdateEmitterVisuals();
        OnParametersChanged?.Invoke();
    }

    public void SetParticlesPerSecond(float rate)  => particlesPerSecond = Mathf.Clamp(rate, rateLimits.x, rateLimits.y);
    public void SetConeAngle(float halfAngle)      => coneHalfAngle = Mathf.Clamp(halfAngle, coneAngleLimits.x, coneAngleLimits.y);
    public void SetBaseLifetime(float life)        => baseLifetime = Mathf.Clamp(life, lifetimeLimits.x, lifetimeLimits.y);
    public void SetLifetimeSpread(float spread)    => lifetimeSpread = Mathf.Clamp(spread, spreadLimits.x, spreadLimits.y);

    private void ApplyTypePreset(ParticleType type)
    {
        switch (type)
        {
            case ParticleType.Alpha:
                particleCharge = 2f;
                particleMass = 4.0f;
                particleSpeed = 7f;
                particleEnergy = 20f;
                particleColor = new Color(0.55f, 0.15f, 1.0f, 1f);
                glowIntensity = 2.5f;
                break;

            case ParticleType.Beta:
                particleCharge = -1f;
                particleMass = 0.2f;
                particleSpeed = 14f;
                particleEnergy = 10f;
                particleColor = new Color(0.05f, 0.75f, 1.0f, 1f);
                glowIntensity = 3.5f;
                break;

            case ParticleType.Gamma:
                particleCharge = 0f;
                particleMass = 1.0f;
                particleSpeed = 22f;
                particleEnergy = 15f;
                particleColor = new Color(0.7f, 0.98f, 1.0f, 1f);
                glowIntensity = 2.8f;
                break;

            case ParticleType.Custom:
                particleColor = customColor;
                glowIntensity = customGlowIntensity;
                break;
        }
    }



    public void UpdateEmitterVisuals()
    {
        if (!Application.isPlaying) return;
        if (coloredRenderers == null || coloredRenderers.Length == 0) return;

        if (!affectBaseColor && !affectEmission)
        {
            ClearEmitterPropertyBlocks();
            return;
        }

        _meshMpb ??= new MaterialPropertyBlock();

        float dim = (dimMeshWhenInactive && !isActive) ? inactiveBrightness : 1f;
        float emissionMult = glowIntensity * meshGlowMultiplier * dim;

        for (int i = 0; i < coloredRenderers.Length; i++)
        {
            Renderer rend = coloredRenderers[i];
            if (rend == null) continue;


            rend.GetPropertyBlock(_meshMpb);

            if (affectBaseColor)
            {
                float alphaToKeep = fixedAlpha;
                if (useMaterialAlpha && rend.sharedMaterial != null && rend.sharedMaterial.HasProperty(BaseColorId))
                {
                    alphaToKeep = rend.sharedMaterial.GetColor(BaseColorId).a;
                }

                _meshMpb.SetColor(BaseColorId, new Color(
                    particleColor.r * dim,
                    particleColor.g * dim,
                    particleColor.b * dim,
                    alphaToKeep
                ));
            }

            if (affectEmission)
            {
                _meshMpb.SetColor(EmissionColorId, new Color(
                    particleColor.r * emissionMult,
                    particleColor.g * emissionMult,
                    particleColor.b * emissionMult,
                    1f
                ));
            }

            rend.SetPropertyBlock(_meshMpb);
        }
    }

    private void ClearEmitterPropertyBlocks()
    {
        if (coloredRenderers == null) return;
        for (int i = 0; i < coloredRenderers.Length; i++)
        {
            if (coloredRenderers[i] != null)
                coloredRenderers[i].SetPropertyBlock(null);
        }
    }



    private void FixedUpdate()
    {
        if (!isActive || RadiationCore.Instance == null || RadiationCore.Instance.IsPaused) return;

        _spawnAccumulator += particlesPerSecond * Time.fixedDeltaTime;

        while (_spawnAccumulator >= 1f)
        {
            _spawnAccumulator -= 1f;
            EmitOne();
        }
    }

    private void EmitOne()
    {
        Vector3 dir = GetDirection();
        float life = Mathf.Max(0.2f, baseLifetime + UnityEngine.Random.Range(-lifetimeSpread, lifetimeSpread));

        Color hdrColor = new Color(
            particleColor.r * glowIntensity,
            particleColor.g * glowIntensity,
            particleColor.b * glowIntensity,
            1f
        );

        RadiationCore.Instance.SpawnParticle(
            transform.position,
            dir * particleSpeed,
            life,
            particleCharge,
            particleMass,
            particleEnergy,
            hdrColor,
            particleType
        );
    }

    private Vector3 GetDirection()
    {
        switch (mode)
        {
            case EmissionMode.Omnidirectional:
                return UnityEngine.Random.onUnitSphere;

            case EmissionMode.Cone:
                float angleRad = coneHalfAngle * Mathf.Deg2Rad;
                float cosAngle = UnityEngine.Random.Range(Mathf.Cos(angleRad), 1f);
                float sinAngle = Mathf.Sqrt(1f - cosAngle * cosAngle);
                float phi = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                Vector3 localDir = new Vector3(sinAngle * Mathf.Cos(phi), sinAngle * Mathf.Sin(phi), cosAngle);
                return transform.TransformDirection(localDir);

            case EmissionMode.Beam:
            default:
                return transform.forward;
        }
    }
}