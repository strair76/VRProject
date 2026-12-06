using System;
using System.Globalization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class SelectedObjectUI : MonoBehaviour
{
    [Header("Панели UI")]
    [SerializeField] private GameObject commonObjectPanel;
    [SerializeField] private GameObject emitterPanel;
    [SerializeField] private GameObject criticalPanel;
    [SerializeField] private GameObject singleParamPanel;
    [SerializeField] private GameObject separateScalePanel;
    [SerializeField] private TMP_Text objectTitleText;
    [SerializeField] private bool alwaysShowTransformPanel = false;

    [Header("Кнопки управления объектом в ObjectPanel")]
    [SerializeField] private Button actionOrDeleteButton;
    [SerializeField] private TMP_Text actionOrDeleteButtonText;
    [SerializeField] private Button hideShowButton;
    [SerializeField] private TMP_Text hideShowButtonText;

    [Header("Подписи кнопок (EN)")]
    [SerializeField] private string deleteLabel = "Delete";
    [SerializeField] private string resetChargeLabel = "Reset";
    [SerializeField] private string disableFlowLabel = "Disable Flow";
    [SerializeField] private string enableFlowLabel = "Enable Flow";
    [SerializeField] private string hideLabel = "Hide";
    [SerializeField] private string showLabel = "Show";

    [Header("Общая трансформация объекта (Transform)")]
    [SerializeField] private TMP_InputField heightYInput;
    [SerializeField] private TMP_InputField rotationYInput;
    [SerializeField] private TMP_InputField rotationXInput;
    [SerializeField] private TMP_InputField scaleInput;

    [Header("Раздельный масштаб стен/зон")]
    [SerializeField] private TMP_InputField scaleXInput;
    [SerializeField] private TMP_InputField scaleYInput;
    [SerializeField] private TMP_InputField scaleZInput;

    [Header("Панель главного Ядра (EmitterPanel)")]
    [SerializeField] private TMP_Dropdown particleTypeDropdown;
    [SerializeField] private TMP_Dropdown emissionModeDropdown;
    [SerializeField] private TMP_InputField rateInput;
    [SerializeField] private TMP_InputField coneAngleInput;
    [SerializeField] private TMP_InputField lifetimeInput;
    [SerializeField] private TMP_InputField lifetimeSpreadInput;
    [SerializeField] private TMP_InputField speedInput;
    [SerializeField] private TMP_InputField chargeInput;
    [SerializeField] private TMP_InputField massInput;
    [SerializeField] private TMP_InputField energyInput;

    [Header("Панель CriticalObject")]
    [SerializeField] private TMP_Dropdown criticalParticleTypeDropdown;
    [SerializeField] private TMP_Dropdown criticalEmissionModeDropdown;
    [SerializeField] private TMP_InputField criticalRateInput;
    [SerializeField] private TMP_InputField criticalLifetimeInput;
    [SerializeField] private TMP_InputField criticalLifetimeSpreadInput;
    [SerializeField] private TMP_InputField criticalDoseInput;
    [SerializeField] private TMP_Text criticalDoseProgressText;

    [Header("Единая панель (Магнит / Замедлитель / Барьер / Дозиметр)")]
    [SerializeField] private TMP_Text singleParamLabelText;
    [SerializeField] private TMP_InputField singleParamInput;
    [SerializeField] private TMP_Text singleParamInfoText;

     [Header("Доп. поля Дозиметра (внутри SingleParamPanel)")]
    [SerializeField] private TMP_InputField dosimeterSensitivityInput;
    [SerializeField] private TMP_InputField dosimeterDecayInput;

    private GridObject _currentObject;
    private RadiationEmitter _currentEmitter;
    private RadiationBarrier _currentBarrier;
    private RadiationFieldZone _currentZone;
    private DosimeterSphere _currentDosimeter;
    private CriticalObject _currentCritical;
    private bool _isCoreEmitter;

    private int _lastShownDoseInt = -1;
    private bool _lastShownActivated;
    private int _lastDosimeterReadout = -1;

    private bool IsCurrentObjectLockedByPause =>
        _currentObject != null &&
        _currentObject.IsEmitterOrCritical &&
        RadiationCore.Instance != null &&
        RadiationCore.Instance.IsPaused;

    private void HandlePauseChanged(bool _) => RefreshAllPanelsForCurrentObject();

    private void Start()
    {
        if (GridPlacementController.Instance != null)
            GridPlacementController.Instance.OnSelectionChanged += HandleSelectionChanged;

        if (RadiationCore.Instance != null)
        RadiationCore.Instance.OnPauseChanged += HandlePauseChanged;

        SetupActionButtons();
        SetupCommonInputs();
        SetupEmitterInputs();
        SetupCriticalInputs();
        SetupSingleParamInput();
        HandleSelectionChanged(null);
    }

    private void Update()
    {
        if (_currentDosimeter != null && singleParamInfoText != null)
        {
            int rounded = Mathf.RoundToInt(_currentDosimeter.currentDose);
            if (rounded != _lastDosimeterReadout)
            {
                _lastDosimeterReadout = rounded;
                singleParamInfoText.text = $"Dose: {rounded} / {Mathf.RoundToInt(_currentDosimeter.maxDose)} µSv";
            }
        }
    }

    private void OnDestroy()
    {
        if (GridPlacementController.Instance != null)
            GridPlacementController.Instance.OnSelectionChanged -= HandleSelectionChanged;

        if (RadiationCore.Instance != null)
        RadiationCore.Instance.OnPauseChanged -= HandlePauseChanged;

        if (_currentObject != null)
            _currentObject.OnTransformUpdated -= HandleObjectTransformUpdated;

        if (_currentEmitter != null)
            _currentEmitter.OnParametersChanged -= SyncActiveEmissionPanels;

        if (_currentCritical != null)
            _currentCritical.OnStateChanged -= HandleCriticalStateChanged;
    }

    private void SetupActionButtons()
    {
        if (actionOrDeleteButton != null)
        {
            if (actionOrDeleteButtonText == null)
                actionOrDeleteButtonText = actionOrDeleteButton.GetComponentInChildren<TMP_Text>();
            actionOrDeleteButton.onClick.AddListener(OnActionOrDeleteClicked);
        }

        if (hideShowButton != null)
        {
            if (hideShowButtonText == null)
                hideShowButtonText = hideShowButton.GetComponentInChildren<TMP_Text>();
            hideShowButton.onClick.AddListener(OnHideShowClicked);
        }
    }

    private void OnActionOrDeleteClicked()
    {
        if (_currentObject == null) return;

        if (_isCoreEmitter && _currentEmitter != null)
        {
            if (_currentObject.IsHidden) return;
            _currentEmitter.SetActive(!_currentEmitter.isActive);
            RefreshActionButtons();
        }
        else if (_currentCritical != null && _currentCritical.isActivated)
        {
            if (_currentObject.IsHidden) return;
            _currentCritical.ResetObject();
            RefreshAllPanelsForCurrentObject();
        }
        else if (GridPlacementController.Instance != null)
        {

            GridPlacementController.Instance.DeleteSelectedObject();
        }
    }

    private void OnHideShowClicked()
    {
        if (_currentObject == null) return;
        _currentObject.SetHidden(!_currentObject.IsHidden);
        RefreshAllPanelsForCurrentObject();
    }

    private void SetupCommonInputs()
    {
        BindFloatField(heightYInput, true,
            () => _currentObject != null ? _currentObject.HeightYLimits : new Vector2(0f, 5f),
            () => _currentObject != null ? _currentObject.CurrentCell.y : 0f,
            v => { if (_currentObject != null) _currentObject.SetCellY(v); });

        BindFloatField(rotationYInput, false,
            () => new Vector2(0f, 360f),
            () => _currentObject != null ? _currentObject.transform.eulerAngles.y : 0f,
            v => { if (_currentObject != null) _currentObject.SetYaw(v); });

        BindFloatField(rotationXInput, false,
            () => _currentObject != null ? _currentObject.pitchLimits : new Vector2(-85f, 85f),
            () =>
            {
                if (_currentObject == null) return 0f;
                float pitch = _currentObject.transform.eulerAngles.x;
                return pitch > 180f ? pitch - 360f : pitch;
            },
            v => { if (_currentObject != null) _currentObject.SetPitch(v); });

        BindFloatField(scaleInput, false,
            () => _currentObject != null ? _currentObject.GetUniformScaleLimits() : new Vector2(0.5f, 6f),
            () => _currentObject != null ? _currentObject.CurrentUniformScale : 1f,
            v => { if (_currentObject != null) _currentObject.SetUniformScale(v); });

        BindFloatField(scaleXInput, false,
            () => _currentObject != null ? _currentObject.GetAxisScaleLimits(0) : new Vector2(0.5f, 6f),
            () => _currentObject != null ? _currentObject.CurrentScaleMultiplier.x : 1f,
            v => { if (_currentObject != null) _currentObject.SetScaleAxis(0, v); });

        BindFloatField(scaleYInput, false,
            () => _currentObject != null ? _currentObject.GetAxisScaleLimits(1) : new Vector2(0.5f, 6f),
            () => _currentObject != null ? _currentObject.CurrentScaleMultiplier.y : 1f,
            v => { if (_currentObject != null) _currentObject.SetScaleAxis(1, v); });

        BindFloatField(scaleZInput, false,
            () => _currentObject != null ? _currentObject.GetAxisScaleLimits(2) : new Vector2(0.5f, 6f),
            () => _currentObject != null ? _currentObject.CurrentScaleMultiplier.z : 1f,
            v => { if (_currentObject != null) _currentObject.SetScaleAxis(2, v); });
    }

    private void SetupEmitterInputs()
    {
        if (particleTypeDropdown != null)
            particleTypeDropdown.onValueChanged.AddListener(idx => { if (_currentEmitter != null) _currentEmitter.SetParticleTypeByIndex(idx); });

        if (emissionModeDropdown != null)
            emissionModeDropdown.onValueChanged.AddListener(idx => { if (_currentEmitter != null) _currentEmitter.SetEmissionModeByIndex(idx); });

        BindFloatField(rateInput, true,
            () => _currentEmitter != null ? _currentEmitter.rateLimits : new Vector2(1f, 300f),
            () => _currentEmitter != null ? _currentEmitter.particlesPerSecond : 60f,
            v => { if (_currentEmitter != null) _currentEmitter.SetParticlesPerSecond(v); });

        BindFloatField(coneAngleInput, false,
            () => _currentEmitter != null ? _currentEmitter.coneAngleLimits : new Vector2(1f, 89f),
            () => _currentEmitter != null ? _currentEmitter.coneHalfAngle : 25f,
            v => { if (_currentEmitter != null) _currentEmitter.SetConeAngle(v); });

        BindFloatField(lifetimeInput, false,
            () => _currentEmitter != null ? _currentEmitter.lifetimeLimits : new Vector2(0.2f, 30f),
            () => _currentEmitter != null ? _currentEmitter.baseLifetime : 4f,
            v => { if (_currentEmitter != null) _currentEmitter.SetBaseLifetime(v); });

        BindFloatField(lifetimeSpreadInput, false,
            () => _currentEmitter != null ? _currentEmitter.spreadLimits : new Vector2(0f, 15f),
            () => _currentEmitter != null ? _currentEmitter.lifetimeSpread : 1f,
            v => { if (_currentEmitter != null) _currentEmitter.SetLifetimeSpread(v); });

        BindFloatField(speedInput, false,
            () => _currentEmitter != null ? _currentEmitter.speedLimits : new Vector2(0.5f, 50f),
            () => _currentEmitter != null ? _currentEmitter.particleSpeed : 14f,
            v => { if (_currentEmitter != null) _currentEmitter.SetCustomSpeed(v); });

        BindFloatField(chargeInput, false,
            () => _currentEmitter != null ? _currentEmitter.chargeLimits : new Vector2(-10f, 10f),
            () => _currentEmitter != null ? _currentEmitter.particleCharge : -1f,
            v => { if (_currentEmitter != null) _currentEmitter.SetCustomCharge(v); });

        BindFloatField(massInput, false,
            () => _currentEmitter != null ? _currentEmitter.massLimits : new Vector2(0.1f, 50f),
            () => _currentEmitter != null ? _currentEmitter.particleMass : 0.2f,
            v => { if (_currentEmitter != null) _currentEmitter.SetCustomMass(v); });

        BindFloatField(energyInput, false,
            () => _currentEmitter != null ? _currentEmitter.energyLimits : new Vector2(1f, 500f),
            () => _currentEmitter != null ? _currentEmitter.particleEnergy : 10f,
            v => { if (_currentEmitter != null) _currentEmitter.SetCustomEnergy(v); });
    }

    private void SetupCriticalInputs()
    {
        BindFloatField(criticalRateInput, true,
            () => _currentEmitter != null ? _currentEmitter.rateLimits : new Vector2(1f, 300f),
            () => _currentEmitter != null ? _currentEmitter.particlesPerSecond : 60f,
            v => { if (_currentEmitter != null) _currentEmitter.SetParticlesPerSecond(v); });

        BindFloatField(criticalLifetimeInput, false,
            () => _currentEmitter != null ? _currentEmitter.lifetimeLimits : new Vector2(0.2f, 30f),
            () => _currentEmitter != null ? _currentEmitter.baseLifetime : 4f,
            v => { if (_currentEmitter != null) _currentEmitter.SetBaseLifetime(v); });

        BindFloatField(criticalLifetimeSpreadInput, false,
            () => _currentEmitter != null ? _currentEmitter.spreadLimits : new Vector2(0f, 15f),
            () => _currentEmitter != null ? _currentEmitter.lifetimeSpread : 1f,
            v => { if (_currentEmitter != null) _currentEmitter.SetLifetimeSpread(v); });

        BindFloatField(criticalDoseInput, true,
            () => _currentCritical != null ? _currentCritical.criticalDoseLimits : new Vector2(10f, 999f),
            () => _currentCritical != null ? _currentCritical.criticalDose : 150f,
            v => { if (_currentCritical != null) _currentCritical.SetCriticalDose(v); });
    }

    private void SetupSingleParamInput()
    {
        BindFloatField(singleParamInput, false,
            GetSingleParamLimits,
            GetSingleParamValue,
            SetSingleParamValue);

        BindFloatField(dosimeterSensitivityInput, false,
            () => _currentDosimeter != null ? _currentDosimeter.sensitivityPowerLimits : new Vector2(0.2f, 1f),
            () => _currentDosimeter != null ? _currentDosimeter.sensitivityPower : 0.5f,
            v => { if (_currentDosimeter != null) _currentDosimeter.SetSensitivityPower(v); });

        BindFloatField(dosimeterDecayInput, false,
            () => _currentDosimeter != null ? _currentDosimeter.decayRateLimits : new Vector2(0f, 100f),
            () => _currentDosimeter != null ? _currentDosimeter.doseDecayPerSecond : 12f,
            v => { if (_currentDosimeter != null) _currentDosimeter.SetDecayRate(v); });
    }

    private Vector2 GetSingleParamLimits()
    {
        if (_currentZone != null)
        {
            return _currentZone.zoneType == RadiationFieldZone.ZoneType.MagneticField
                ? _currentZone.magneticStrengthLimits
                : _currentZone.gasDragLimits;
        }
        if (_currentBarrier != null) return _currentBarrier.densityLimits;
        if (_currentDosimeter != null) return _currentDosimeter.maxDoseLimits;
        return new Vector2(0f, 100f);
    }

    private float GetSingleParamValue()
    {
        if (_currentZone != null)
        {
            return _currentZone.zoneType == RadiationFieldZone.ZoneType.MagneticField
                ? _currentZone.magneticStrength
                : _currentZone.gasDragCoefficient;
        }
        if (_currentBarrier != null) return _currentBarrier.density;
        if (_currentDosimeter != null) return _currentDosimeter.maxDose;
        return 0f;
    }

    private void SetSingleParamValue(float val)
    {
        if (_currentZone != null)
        {
            if (_currentZone.zoneType == RadiationFieldZone.ZoneType.MagneticField)
                _currentZone.SetMagneticStrength(val);
            else
                _currentZone.SetGasDrag(val);
            SyncSingleParamUI();
        }
        else if (_currentBarrier != null)
        {
            _currentBarrier.SetDensity(val);
        }
        else if (_currentDosimeter != null)
        {
            _currentDosimeter.SetMaxDose(val);
            _lastDosimeterReadout = -1;
        }
    }

    private void BindFloatField(TMP_InputField field, bool isInteger,
        Func<Vector2> getLimits, Func<float> getter, Action<float> setter)
    {
        if (field == null) return;

        field.characterLimit = 3;
        field.contentType = isInteger
            ? TMP_InputField.ContentType.IntegerNumber
            : TMP_InputField.ContentType.DecimalNumber;

        field.onEndEdit.AddListener(rawText =>
        {
            if (!field.interactable)
            {
                SetFieldText(field, getter(), isInteger);
                return;
            }

            string normalized = rawText.Replace(',', '.').Trim();

            if (float.TryParse(normalized, NumberStyles.Float, CultureInfo.InvariantCulture, out float parsed))
            {
                Vector2 limits = getLimits();
                float clamped = Mathf.Clamp(parsed, limits.x, limits.y);
                if (isInteger) clamped = Mathf.Round(clamped);

                setter(clamped);
                SetFieldText(field, getter(), isInteger);
            }
            else
            {
                SetFieldText(field, getter(), isInteger);
            }
        });
    }

    private void HandleSelectionChanged(GridObject selected)
    {
        if (_currentObject != null)
            _currentObject.OnTransformUpdated -= HandleObjectTransformUpdated;

        if (_currentEmitter != null)
            _currentEmitter.OnParametersChanged -= SyncActiveEmissionPanels;

        if (_currentCritical != null)
            _currentCritical.OnStateChanged -= HandleCriticalStateChanged;

        _currentObject = selected;
        _currentEmitter = selected != null ? selected.GetComponent<RadiationEmitter>() : null;
        _currentBarrier = selected != null ? selected.GetComponent<RadiationBarrier>() : null;
        _currentZone = selected != null ? selected.GetComponent<RadiationFieldZone>() : null;
        _currentDosimeter = selected != null ? selected.GetComponent<DosimeterSphere>() : null;
        _currentCritical = selected != null ? selected.GetComponent<CriticalObject>() : null;

        _isCoreEmitter = _currentEmitter != null && _currentCritical == null;
        _lastShownDoseInt = -1;
        _lastDosimeterReadout = -1;

        bool hasSelection = selected != null;
        if (commonObjectPanel != null)
            commonObjectPanel.SetActive(alwaysShowTransformPanel || hasSelection);

        if (!hasSelection)
        {
            if (objectTitleText != null) objectTitleText.text = "None";
            SetTransformFieldsInteractable(false, false, false, false);
            if (actionOrDeleteButton != null) actionOrDeleteButton.interactable = false;
            if (hideShowButton != null) hideShowButton.interactable = false;
            if (separateScalePanel != null) separateScalePanel.SetActive(false);
            if (emitterPanel != null) emitterPanel.SetActive(false);
            if (criticalPanel != null) criticalPanel.SetActive(false);
            if (singleParamPanel != null) singleParamPanel.SetActive(false);
            return;
        }

        if (objectTitleText != null) objectTitleText.text = selected.displayName;

        _currentObject.OnTransformUpdated += HandleObjectTransformUpdated;
        if (_currentEmitter != null)
            _currentEmitter.OnParametersChanged += SyncActiveEmissionPanels;
        if (_currentCritical != null)
            _currentCritical.OnStateChanged += HandleCriticalStateChanged;

        RefreshAllPanelsForCurrentObject();
    }

    private void HandleCriticalStateChanged()
    {
        RefreshActionButtons();
        SyncCriticalUI();
    }

    private void RefreshAllPanelsForCurrentObject()
    {
        if (_currentObject == null) return;

        RefreshActionButtons();
        SyncCommonTransformUI();

        bool isCritical = _currentCritical != null;
        if (emitterPanel != null) emitterPanel.SetActive(_isCoreEmitter);
        if (criticalPanel != null) criticalPanel.SetActive(isCritical);

        if (_isCoreEmitter || isCritical)
            SyncActiveEmissionPanels();

        bool hasSingleParam = _currentZone != null || _currentBarrier != null || _currentDosimeter != null;
        if (singleParamPanel != null) singleParamPanel.SetActive(hasSingleParam);
        if (hasSingleParam) SyncSingleParamUI();
    }

    private void SyncActiveEmissionPanels()
    {
        RefreshActionButtons();
        if (_isCoreEmitter) SyncEmitterUI();
        else if (_currentCritical != null) SyncCriticalUI();
    }

    private void RefreshActionButtons()
    {
        if (_currentObject == null) return;
        bool hidden = _currentObject.IsHidden;
        bool lockedByPause = IsCurrentObjectLockedByPause;

        if (hideShowButton != null)
        {
            hideShowButton.interactable = true;
            if (hideShowButtonText != null)
                hideShowButtonText.text = hidden ? showLabel : hideLabel;
        }


        if (actionOrDeleteButton != null)
        {
            if (_isCoreEmitter && _currentEmitter != null)
            {
                actionOrDeleteButton.interactable = !hidden && !lockedByPause;
                if (actionOrDeleteButtonText != null)
                    actionOrDeleteButtonText.text = _currentEmitter.isActive ? disableFlowLabel : enableFlowLabel;
            }
            else if (_currentCritical != null && _currentCritical.isActivated)
            {
                actionOrDeleteButton.interactable = !hidden && !lockedByPause;
                if (actionOrDeleteButtonText != null)
                    actionOrDeleteButtonText.text = resetChargeLabel;
            }
            else
            {
                actionOrDeleteButton.interactable = !lockedByPause;
                if (actionOrDeleteButtonText != null)
                    actionOrDeleteButtonText.text = deleteLabel;
            }
        }
    }

    private void HandleObjectTransformUpdated(GridObject _) => SyncCommonTransformUI();

    private void SyncCommonTransformUI()
    {
        if (_currentObject == null) return;

        bool canEditTransform = !_currentObject.IsHidden && !IsCurrentObjectLockedByPause;

        bool showSeparateScale = _currentObject.canScale && _currentObject.allowSeparateAxisScale;
        if (separateScalePanel != null)
            separateScalePanel.SetActive(showSeparateScale);

        SetTransformFieldsInteractable(
            canEditTransform && _currentObject.canChangeY,
            canEditTransform && _currentObject.canRotate,
            canEditTransform && _currentObject.canScale,
            _currentObject.allowSeparateAxisScale
        );

        SetFieldText(heightYInput, _currentObject.CurrentCell.y, true);
        SetFieldText(rotationYInput, _currentObject.transform.eulerAngles.y, false);

        float pitch = _currentObject.transform.eulerAngles.x;
        if (pitch > 180f) pitch -= 360f;
        SetFieldText(rotationXInput, pitch, false);

        SetFieldText(scaleInput, _currentObject.CurrentUniformScale, false);
        SetFieldText(scaleXInput, _currentObject.CurrentScaleMultiplier.x, false);
        SetFieldText(scaleYInput, _currentObject.CurrentScaleMultiplier.y, false);
        SetFieldText(scaleZInput, _currentObject.CurrentScaleMultiplier.z, false);
    }

    private void SetTransformFieldsInteractable(bool allowY, bool allowRot, bool allowScale, bool separateAxes)
    {
        if (heightYInput != null)   heightYInput.interactable = allowY;
        if (rotationYInput != null) rotationYInput.interactable = allowRot;
        if (rotationXInput != null) rotationXInput.interactable = allowRot;
        if (scaleInput != null)     scaleInput.interactable = allowScale && !separateAxes;
        if (scaleXInput != null)    scaleXInput.interactable = allowScale && separateAxes;
        if (scaleYInput != null)    scaleYInput.interactable = allowScale && separateAxes;
        if (scaleZInput != null)    scaleZInput.interactable = allowScale && separateAxes;
    }

    private void SyncEmitterUI()
    {
        if (_currentEmitter == null || _currentObject == null) return;
        bool notHidden = !_currentObject.IsHidden && !IsCurrentObjectLockedByPause;

        if (particleTypeDropdown != null)
        {
            particleTypeDropdown.SetValueWithoutNotify((int)_currentEmitter.particleType);
            particleTypeDropdown.interactable = notHidden;
        }

        if (emissionModeDropdown != null)
        {
            emissionModeDropdown.SetValueWithoutNotify((int)_currentEmitter.mode);
            emissionModeDropdown.interactable = notHidden;
        }

        SetFieldText(rateInput, _currentEmitter.particlesPerSecond, true);
        SetFieldText(coneAngleInput, _currentEmitter.coneHalfAngle, false);
        SetFieldText(lifetimeInput, _currentEmitter.baseLifetime, false);
        SetFieldText(lifetimeSpreadInput, _currentEmitter.lifetimeSpread, false);

        SetFieldText(speedInput, _currentEmitter.particleSpeed, false);
        SetFieldText(chargeInput, _currentEmitter.particleCharge, false);
        SetFieldText(massInput, _currentEmitter.particleMass, false);
        SetFieldText(energyInput, _currentEmitter.particleEnergy, false);

        if (rateInput != null)           rateInput.interactable = notHidden;
        if (lifetimeInput != null)       lifetimeInput.interactable = notHidden;
        if (lifetimeSpreadInput != null) lifetimeSpreadInput.interactable = notHidden;
        if (coneAngleInput != null)      coneAngleInput.interactable = notHidden && (_currentEmitter.mode == RadiationEmitter.EmissionMode.Cone);

        bool allowCustomFields = notHidden && (_currentEmitter.particleType == RadiationEmitter.ParticleType.Custom);
        if (speedInput != null)  speedInput.interactable = allowCustomFields;
        if (chargeInput != null) chargeInput.interactable = allowCustomFields;
        if (massInput != null)   massInput.interactable = allowCustomFields;
        if (energyInput != null) energyInput.interactable = allowCustomFields;
    }

    private void SyncCriticalUI()
    {
        if (_currentEmitter == null || _currentObject == null || _currentCritical == null) return;
        bool notHidden = !_currentObject.IsHidden && !IsCurrentObjectLockedByPause;

        if (criticalParticleTypeDropdown != null)
        {
            criticalParticleTypeDropdown.SetValueWithoutNotify((int)_currentEmitter.particleType);
            criticalParticleTypeDropdown.interactable = false;
        }

        if (criticalEmissionModeDropdown != null)
        {
            criticalEmissionModeDropdown.SetValueWithoutNotify((int)_currentEmitter.mode);
            criticalEmissionModeDropdown.interactable = false;
        }

        SetFieldText(criticalRateInput, _currentEmitter.particlesPerSecond, true);
        SetFieldText(criticalLifetimeInput, _currentEmitter.baseLifetime, false);
        SetFieldText(criticalLifetimeSpreadInput, _currentEmitter.lifetimeSpread, false);
        SetFieldText(criticalDoseInput, _currentCritical.criticalDose, true);

        if (criticalRateInput != null)           criticalRateInput.interactable = notHidden;
        if (criticalLifetimeInput != null)       criticalLifetimeInput.interactable = notHidden;
        if (criticalLifetimeSpreadInput != null) criticalLifetimeSpreadInput.interactable = notHidden;
        if (criticalDoseInput != null)           criticalDoseInput.interactable = notHidden && !_currentCritical.isActivated;

        if (criticalDoseProgressText != null)
        {
            int curInt = Mathf.RoundToInt(_currentCritical.currentDose);
            int maxInt = Mathf.RoundToInt(_currentCritical.criticalDose);
            if (curInt != _lastShownDoseInt || _currentCritical.isActivated != _lastShownActivated)
            {
                _lastShownDoseInt = curInt;
                _lastShownActivated = _currentCritical.isActivated;
                criticalDoseProgressText.text = _currentCritical.isActivated
                    ? $"CHARGED ({maxInt} µSv)"
                    : $"{curInt} / {maxInt} µSv";
            }
        }
    }

    private void SyncSingleParamUI()
    {
        if (_currentObject == null || singleParamInput == null) return;
        bool notHidden = !_currentObject.IsHidden;
        bool isDosimeter = _currentDosimeter != null;

        if (dosimeterSensitivityInput != null) dosimeterSensitivityInput.gameObject.SetActive(isDosimeter);
        if (dosimeterDecayInput != null) dosimeterDecayInput.gameObject.SetActive(isDosimeter);
        
        if (_currentZone != null)
        {
            if (_currentZone.zoneType == RadiationFieldZone.ZoneType.MagneticField)
            {
                if (singleParamLabelText != null) singleParamLabelText.text = "MagnField (T)";
                singleParamInput.interactable = notHidden;
                SetFieldText(singleParamInput, _currentZone.magneticStrength, false);

                if (singleParamInfoText != null)
                    singleParamInfoText.text = "";
            }
            else
            {
                if (singleParamLabelText != null) singleParamLabelText.text = "Gas Drag (1/s)";
                singleParamInput.interactable = notHidden;
                SetFieldText(singleParamInput, _currentZone.gasDragCoefficient, false);

                if (singleParamInfoText != null)
                    singleParamInfoText.text = "";
            }
        }
        else if (_currentBarrier != null)
        {
            bool isConfigurable = _currentBarrier.type == RadiationBarrier.BarrierType.Configurable;
            if (singleParamLabelText != null) singleParamLabelText.text = "Density (1/m)";
            singleParamInput.interactable = notHidden && isConfigurable;
            SetFieldText(singleParamInput, isConfigurable ? _currentBarrier.density : 0f, false);

            if (singleParamInfoText != null)
                singleParamInfoText.text = "";
        }
        else if (_currentDosimeter != null)
        {
            if (singleParamLabelText != null) singleParamLabelText.text = "Max Dose (µSv)";
            singleParamInput.interactable = notHidden;
            SetFieldText(singleParamInput, _currentDosimeter.maxDose, false);

            if (dosimeterSensitivityInput != null)
            {
                dosimeterSensitivityInput.interactable = notHidden;
                SetFieldText(dosimeterSensitivityInput, _currentDosimeter.sensitivityPower, false);
            }

            if (dosimeterDecayInput != null)
            {
                dosimeterDecayInput.interactable = notHidden;
                SetFieldText(dosimeterDecayInput, _currentDosimeter.doseDecayPerSecond, false);
            }

            if (singleParamInfoText != null)
            {
                _lastDosimeterReadout = Mathf.RoundToInt(_currentDosimeter.currentDose);
                singleParamInfoText.text = $"Dose: {_lastDosimeterReadout} / {Mathf.RoundToInt(_currentDosimeter.maxDose)} µSv";
            }
        }
    }

    private void SetFieldText(TMP_InputField field, float value, bool isInteger)
    {
        if (field == null) return;

        string text = isInteger
            ? Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture)
            : value.ToString("0.#", CultureInfo.InvariantCulture);

        if (text.Length > 3)
            text = Mathf.RoundToInt(value).ToString(CultureInfo.InvariantCulture);

        field.SetTextWithoutNotify(text);
    }
}