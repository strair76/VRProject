using UnityEngine;

public class RadiationBarrier : MonoBehaviour
{
    public enum BarrierType { Solid, Configurable, Mirror }

    public BarrierType type = BarrierType.Solid;

    [Header("Настройка для Configurable-стены")]
    [Tooltip("Коэффициент поглощения материала (mu, м⁻¹)")]
    public float density = 1.5f;
    public Vector2 densityLimits = new Vector2(0f, 10f);

    public void SetDensity(float value)
    {
        if (type != BarrierType.Configurable) return;
        density = Mathf.Clamp(value, densityLimits.x, densityLimits.y);
    }
}