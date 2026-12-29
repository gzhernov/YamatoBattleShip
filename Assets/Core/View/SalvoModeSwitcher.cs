using System;
using UnityEngine;

[DisallowMultipleComponent]
public class SalvoModeSwitcher : MonoBehaviour
{
    private const string SingleModeId = "SINGLE";
    private const string SeriesModeId = "SERIES";
    private const string AutoModeId = "AUTO";

    [Header("Ссылки")]
    [Tooltip("Контроллер огня, которому передается выбранный режим залпа.")]
    [SerializeField] private FireControlController fireControlController;

    [Tooltip("Радиальный переключатель с положениями SINGLE, SERIES и AUTO.")]
    [SerializeField] private RadialSwitcher radialSwitcher;

    [Header("Настройки")]
    [Tooltip("Режим, который будет установлен, если текущий ID переключателя пустой или неизвестный.")]
    [SerializeField] private SalvoFireMode fallbackMode = SalvoFireMode.Single;

    [Tooltip("Если включено, компонент пишет ошибки конфигурации в лог.")]
    [SerializeField] private bool logConfigurationErrors = true;

    private bool isSubscribed;

    private void Awake()
    {
        TryAssignReferences();
        ValidateReferences();
    }

    private void OnEnable()
    {
        TryAssignReferences();
        Subscribe();
        ApplyCurrentSwitcherPosition();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    private void OnValidate()
    {
        TryAssignReferences();
    }

    public void HandlePositionChanged(string positionId)
    {
        if (!TryResolveMode(positionId, out SalvoFireMode mode))
        {
            mode = fallbackMode;
        }

        ApplyMode(mode);
    }

    private void Subscribe()
    {
        if (isSubscribed || !ValidateReferences())
        {
            return;
        }

        radialSwitcher.OnPositionChanged += HandlePositionChanged;
        isSubscribed = true;
    }

    private void Unsubscribe()
    {
        if (!isSubscribed)
        {
            return;
        }

        if (radialSwitcher != null)
        {
            radialSwitcher.OnPositionChanged -= HandlePositionChanged;
        }

        isSubscribed = false;
    }

    private void ApplyCurrentSwitcherPosition()
    {
        if (!ValidateReferences())
        {
            return;
        }

        if (TryResolveMode(radialSwitcher.CurrentPositionId, out SalvoFireMode mode))
        {
            ApplyMode(mode);
            return;
        }

        ApplyMode(fallbackMode);
    }

    private void ApplyMode(SalvoFireMode mode)
    {
        if (fireControlController == null)
        {
            return;
        }

        fireControlController.SetSalvoFireMode(mode);
    }

    private bool TryResolveMode(string positionId, out SalvoFireMode mode)
    {
        if (string.Equals(positionId, SingleModeId, StringComparison.OrdinalIgnoreCase))
        {
            mode = SalvoFireMode.Single;
            return true;
        }

        if (string.Equals(positionId, SeriesModeId, StringComparison.OrdinalIgnoreCase))
        {
            mode = SalvoFireMode.Series;
            return true;
        }

        if (string.Equals(positionId, AutoModeId, StringComparison.OrdinalIgnoreCase))
        {
            mode = SalvoFireMode.Auto;
            return true;
        }

        mode = fallbackMode;
        return false;
    }

    private void TryAssignReferences()
    {
        if (radialSwitcher == null)
        {
            radialSwitcher = GetComponent<RadialSwitcher>();
        }
    }

    private bool ValidateReferences()
    {
        bool hasAllReferences = true;

        if (fireControlController == null)
        {
            LogConfigurationError("SalvoModeSwitcher: не назначена ссылка на FireControlController.");
            hasAllReferences = false;
        }

        if (radialSwitcher == null)
        {
            LogConfigurationError("SalvoModeSwitcher: не назначена ссылка на RadialSwitcher.");
            hasAllReferences = false;
        }

        return hasAllReferences;
    }

    private void LogConfigurationError(string message)
    {
        if (logConfigurationErrors)
        {
            Debug.LogError(message, this);
        }
    }
}