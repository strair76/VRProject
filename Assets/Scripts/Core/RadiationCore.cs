using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Pool;

public class RadiationCore : MonoBehaviour
{
    public static RadiationCore Instance { get; private set; }

    [Header("Настройки пула частиц")]
    [SerializeField] private GameObject particlePrefab;
    [SerializeField] private int maxParticles = 2000;
    [SerializeField] private int defaultPoolCapacity = 300;

    [Header("Закон обратных квадратов (1 / r^2)")]
    [Tooltip("Коэффициент затухания энергии с расстоянием")]
    [SerializeField] private float inverseSquareFactor = 0.15f;

    [Header("Ограничение симуляции")]
    [SerializeField] private float minSpeedToLive = 0.15f;


    private class ParticleData
    {
        public GameObject go;
        public Transform tr;
        public TrailRenderer trail;
        public Renderer rend;
        public RadiationEmitter.ParticleType particleType;
        public Color hdrColor;

        public Vector3 position;
        public Vector3 velocity;
        public float charge;
        public float mass;
        public float baseEnergy;
        public float currentEnergy;
        public float lifeRemaining;
        public float traveledDistance;
    }

    private readonly List<ParticleData> _activeParticles = new List<ParticleData>();
    private ObjectPool<ParticleData> _pool;

    public bool IsPaused { get; private set; }
    public event System.Action<bool> OnPauseChanged;


    private readonly RaycastHit[] _rayHits = new RaycastHit[32];
    private readonly Collider[] _zoneHits = new Collider[16];

    private MaterialPropertyBlock _particleMpb;
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        _particleMpb = new MaterialPropertyBlock();


        _pool = new ObjectPool<ParticleData>(
            createFunc: CreateParticle,
            actionOnGet: OnTakeFromPool,
            actionOnRelease: OnReturnedToPool,
            actionOnDestroy: OnDestroyPoolObject,
            collectionCheck: true,
            defaultCapacity: defaultPoolCapacity,
            maxSize: maxParticles
        );
    }

    private ParticleData CreateParticle()
    {
        GameObject go = Instantiate(particlePrefab, transform);
        return new ParticleData
        {
            go = go,
            tr = go.transform,
            trail = go.GetComponent<TrailRenderer>(),
            rend = go.GetComponent<Renderer>()
        };
    }

    private void OnTakeFromPool(ParticleData p)
    {
        p.go.SetActive(true);
    }

    private void OnReturnedToPool(ParticleData p)
    {
        p.go.SetActive(false);
    }

    private void OnDestroyPoolObject(ParticleData p)
    {
        if (p.go != null) Destroy(p.go);
    }

    public void SpawnParticle(Vector3 pos, Vector3 vel, float lifetime, float charge, float mass,
        float energy, Color hdrColor, RadiationEmitter.ParticleType particleType = RadiationEmitter.ParticleType.Beta)
    {
        if (particlePrefab == null || _activeParticles.Count >= maxParticles) return;

        ParticleData p = _pool.Get();
        p.position = pos;
        p.velocity = vel;
        p.lifeRemaining = lifetime;
        p.charge = charge;
        p.mass = Mathf.Max(0.01f, mass);
        p.baseEnergy = energy;
        p.currentEnergy = energy;
        p.traveledDistance = 0f;
        p.particleType = particleType;
        p.hdrColor = hdrColor;

        p.tr.position = pos;


        if (p.rend != null)
        {
            _particleMpb.SetColor(ColorId, hdrColor);
            _particleMpb.SetColor(BaseColorId, hdrColor);
            p.rend.SetPropertyBlock(_particleMpb);
        }


        if (p.trail != null)
        {
            p.trail.Clear();
            p.trail.startColor = hdrColor;
            p.trail.endColor = new Color(hdrColor.r, hdrColor.g, hdrColor.b, 0f);
        }

        _activeParticles.Add(p);
    }

    public void ClearAllParticles()
    {
        for (int i = _activeParticles.Count - 1; i >= 0; i--)
        {
            _pool.Release(_activeParticles[i]);
        }
        _activeParticles.Clear();
    }

    private void FixedUpdate()
    {
        if (IsPaused) return;
        float dt = Time.fixedDeltaTime;

        for (int i = _activeParticles.Count - 1; i >= 0; i--)
        {
            ParticleData p = _activeParticles[i];


            p.lifeRemaining -= dt;
            if (p.lifeRemaining <= 0f)
            {
                RemoveParticleAt(i);
                continue;
            }


            ApplyFieldZones(p, dt);

            float speed = p.velocity.magnitude;
            if (speed < minSpeedToLive)
            {
                RemoveParticleAt(i);
                continue;
            }


            Vector3 dir = p.velocity / speed;
            float stepDist = speed * dt;

            int hitCount = Physics.RaycastNonAlloc(p.position, dir, _rayHits, stepDist, ~0, QueryTriggerInteraction.Collide);
            SortHitsByDistance(hitCount);

            bool destroyed = false;
            bool bounced = false;

            for (int h = 0; h < hitCount; h++)
            {
                RaycastHit hit = _rayHits[h];
                Collider col = hit.collider;


                if (col.TryGetComponent(out DosimeterSphere dosimeter) && dosimeter.enabled)
                {
                    float dist = p.traveledDistance + hit.distance;
                    dosimeter.RegisterHit(CalculateEffectiveDose(p.currentEnergy, dist));
                    continue;
                }


                if (col.TryGetComponent(out CriticalObject criticalObj) && criticalObj.enabled)
                {
                    float dist = p.traveledDistance + hit.distance;
                    float dose = CalculateEffectiveDose(p.currentEnergy, dist);
                    criticalObj.RegisterHit(dose, p.particleType, p.charge, p.mass, speed, p.baseEnergy, p.hdrColor);

                    if (criticalObj.BlocksParticles)
                    {
                        destroyed = true;
                        break;
                    }
                    continue;
                }


                if (col.TryGetComponent(out RadiationBarrier barrier) && barrier.enabled)
                {
                    if (barrier.type == RadiationBarrier.BarrierType.Solid)
                    {
                        p.position = hit.point;
                        destroyed = true;
                        break;
                    }
                    else if (barrier.type == RadiationBarrier.BarrierType.Mirror)
                    {

                        if (p.trail != null)
                        {
                            p.trail.AddPosition(hit.point);
                        }


                        Vector3 reflectedVel = Vector3.Reflect(p.velocity, hit.normal);
                        Vector3 reflectedDir = reflectedVel.normalized;


                        float remainingDist = Mathf.Max(0f, stepDist - hit.distance);
                        p.velocity = reflectedVel;
                        p.position = hit.point + hit.normal * 0.005f + reflectedDir * remainingDist;
                        p.traveledDistance += stepDist;

                        bounced = true;
                        break;
                    }
                    else if (barrier.type == RadiationBarrier.BarrierType.Configurable)
                    {
                        float thickness = MeasureThicknessThroughCollider(col, hit.point, dir);
                        float attenuation = Mathf.Exp(-barrier.density * thickness);

                        if (Random.value > attenuation)
                        {
                            p.position = hit.point + dir * Random.Range(0f, thickness);
                            destroyed = true;
                            break;
                        }

                        p.currentEnergy *= attenuation;
                        continue;
                    }
                }
            }

            if (destroyed)
            {
                RemoveParticleAt(i);
                continue;
            }

            if (!bounced)
            {
                p.position += p.velocity * dt;
                p.traveledDistance += stepDist;
            }

            p.tr.position = p.position;
        }
    }

    private void ApplyFieldZones(ParticleData p, float dt)
    {
        int count = Physics.OverlapSphereNonAlloc(p.position, 0.05f, _zoneHits, ~0, QueryTriggerInteraction.Collide);

        for (int i = 0; i < count; i++)
        {
            if (!_zoneHits[i].TryGetComponent(out RadiationFieldZone zone) || !zone.enabled) continue;

            if (zone.zoneType == RadiationFieldZone.ZoneType.MagneticField)
            {
                if (Mathf.Abs(p.charge) > 0.001f)
                {
                    Vector3 bVec = zone.GetMagneticVector();
                    float bMag = bVec.magnitude;
                    if (bMag > 0.0001f)
                    {

                        float angleDeg = (p.charge * bMag / p.mass) * dt * Mathf.Rad2Deg;
                        p.velocity = Quaternion.AngleAxis(-angleDeg, bVec / bMag) * p.velocity;
                    }
                }
            }
            else if (zone.zoneType == RadiationFieldZone.ZoneType.GasModerator)
            {
                float currentSpeed = p.velocity.magnitude;
                if (currentSpeed > zone.minResidualSpeed)
                {
                    float newSpeed = currentSpeed * Mathf.Exp(-zone.gasDragCoefficient * dt);
                    newSpeed = Mathf.Max(zone.minResidualSpeed, newSpeed);
                    p.velocity = (p.velocity / currentSpeed) * newSpeed;
                }
            }
        }
    }

    private float CalculateEffectiveDose(float energy, float distance)
    {
        return energy / (1f + inverseSquareFactor * distance * distance);
    }

    private float MeasureThicknessThroughCollider(Collider col, Vector3 enterPoint, Vector3 dir)
    {
        float maxBounds = col.bounds.size.magnitude + 1f;
        Vector3 farPoint = enterPoint + dir * maxBounds;
        if (col.Raycast(new Ray(farPoint, -dir), out RaycastHit exitHit, maxBounds + 1f))
        {
            return Vector3.Distance(enterPoint, exitHit.point);
        }
        return 0.1f;
    }

    private void SortHitsByDistance(int count)
    {
        for (int i = 1; i < count; i++)
        {
            RaycastHit key = _rayHits[i];
            int j = i - 1;
            while (j >= 0 && _rayHits[j].distance > key.distance)
            {
                _rayHits[j + 1] = _rayHits[j];
                j--;
            }
            _rayHits[j + 1] = key;
        }
    }

    public void SetPaused(bool paused)
    {
        if (IsPaused == paused) return;
        IsPaused = paused;
        Time.timeScale = paused ? 0f : 1f;
        OnPauseChanged?.Invoke(IsPaused);
    }

    public void TogglePause() => SetPaused(!IsPaused);


    public void ClearAndDestroyPool()
    {
        ClearAllParticles();
        _pool?.Clear();
    }


    public void RestartSimulation()
    {

        SetPaused(false);


        ClearAndDestroyPool();


        CriticalObject[] criticals = FindObjectsByType<CriticalObject>(FindObjectsSortMode.None);
        for (int i = 0; i < criticals.Length; i++)
            criticals[i].ResetObject();


        RadiationEmitter[] emitters = FindObjectsByType<RadiationEmitter>(FindObjectsSortMode.None);
        for (int i = 0; i < emitters.Length; i++)
            emitters[i].ResetToInitialParameters(turnOffFlow: true);


        DosimeterSphere[] dosimeters = FindObjectsByType<DosimeterSphere>(FindObjectsSortMode.None);
        for (int i = 0; i < dosimeters.Length; i++)
            dosimeters[i].ResetDose();
    }

    private void RemoveParticleAt(int index)
    {
        _pool.Release(_activeParticles[index]);
        _activeParticles.RemoveAt(index);
    }

    private void OnDestroy()
    {
         Time.timeScale = 1f;
        _pool?.Clear();
    }
}