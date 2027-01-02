using UnityEngine;

[RequireComponent(typeof(ShipStatuses))]
public class ShipMovementController : MonoBehaviour
{
    private const float StationarySpeedEpsilon = 0.0001f;

    [Header("References")]
    [SerializeField] private ShipStatuses shipStatuses;

    [Header("Runtime Speed (Read Only)")]
    [SerializeField, ReadOnlyInspector] private float currentSpeedKnots;
    [SerializeField, ReadOnlyInspector] private float targetSpeedKnots;
    [SerializeField, ReadOnlyInspector] private float currentSpeedUnityUnitsPerSecond;
    [SerializeField, ReadOnlyInspector] private float targetSpeedUnityUnitsPerSecond;
    [SerializeField, ReadOnlyInspector] private float effectiveEngineOrderSpeedKnots;
    [SerializeField, ReadOnlyInspector] private float effectiveEngineOrderSpeedUnityUnitsPerSecond;
    [SerializeField, ReadOnlyInspector] private float appliedAccelerationKnotsPerSecond;
    [SerializeField, ReadOnlyInspector] private float rudderDragEffectiveness;
    [SerializeField, ReadOnlyInspector] private float rudderDragDecelerationKnotsPerSecond;
    [SerializeField, ReadOnlyInspector] private ShipPropulsionState propulsionState;
    [SerializeField, ReadOnlyInspector] private float knotsToUnityUnitsPerSecond;
    [SerializeField, ReadOnlyInspector] private ShipMovementDirection movementDirection;

    [Header("Runtime Steering (Read Only)")]
    [SerializeField, ReadOnlyInspector] private float actualRudderSignedValue;
    [SerializeField, ReadOnlyInspector] private float targetYawRateDegreesPerSecond;
    [SerializeField, ReadOnlyInspector] private float currentYawRateDegreesPerSecond;
    [SerializeField, ReadOnlyInspector] private float targetTurnRadius;
    [SerializeField, ReadOnlyInspector] private float speedEffectiveness;
    [SerializeField, ReadOnlyInspector] private float rudderEffectiveness;
    [SerializeField, ReadOnlyInspector] private float turnEffectiveness;

    [Header("Debug")]
    [SerializeField] private bool showDebugInfo = false;

    public float CurrentSpeedKnots => currentSpeedKnots;

    // В новой модели это не "целевая скорость корпуса", а скорость установившегося режима двигателя/телеграфа.
    public float TargetSpeedKnots => targetSpeedKnots;
    public float EngineOrderSpeedKnots => targetSpeedKnots;

    public float CurrentAbsSpeedKnots => Mathf.Abs(currentSpeedKnots);
    public float CurrentSpeedUnityUnitsPerSecond => currentSpeedUnityUnitsPerSecond;
    public float TargetSpeedUnityUnitsPerSecond => targetSpeedUnityUnitsPerSecond;
    public float EffectiveEngineOrderSpeedKnots => effectiveEngineOrderSpeedKnots;
    public float EffectiveEngineOrderSpeedUnityUnitsPerSecond => effectiveEngineOrderSpeedUnityUnitsPerSecond;
    public float CurrentAbsSpeedUnityUnitsPerSecond => Mathf.Abs(currentSpeedUnityUnitsPerSecond);
    public float CurrentSpeedNormalized => GetCurrentSpeedNormalized();
    public float AppliedAccelerationKnotsPerSecond => appliedAccelerationKnotsPerSecond;
    public float RudderDragEffectiveness => rudderDragEffectiveness;
    public float RudderDragDecelerationKnotsPerSecond => rudderDragDecelerationKnotsPerSecond;
    public ShipPropulsionState PropulsionState => propulsionState;

    public float CurrentYawRateDegreesPerSecond => currentYawRateDegreesPerSecond;
    public float TargetYawRateDegreesPerSecond => targetYawRateDegreesPerSecond;
    public float TargetTurnRadius => targetTurnRadius;
    public float SpeedEffectiveness => speedEffectiveness;
    public float RudderEffectiveness => rudderEffectiveness;
    public float TurnEffectiveness => turnEffectiveness;
    public double WorldPositionX { get; private set; }
    public double WorldPositionZ { get; private set; }
    public event System.Action<double, double> WorldPositionChanged;

    private Vector3 lastAppliedPosition;

    private ShipConfig Config => shipStatuses != null ? shipStatuses.ShipConfig : null;

    private float KnotsToUnityUnitsPerSecond => Config != null
        ? Config.KnotsToUnityUnitsPerSecond
        : 0f;

    private float MovementDirectionMultiplier => Config != null
        ? Config.MovementDirectionMultiplier
        : 1f;

    private void Awake()
    {
        lastAppliedPosition = transform.position;
        WorldPositionX = lastAppliedPosition.x;
        WorldPositionZ = lastAppliedPosition.z;
        ResolveReferences();
        RefreshRuntimeStatus();
    }

    private void OnEnable()
    {
        ResolveReferences();

        if (shipStatuses == null)
        {
            Debug.LogError("ShipMovementController: ShipStatuses не найден.", this);
            enabled = false;
            return;
        }

        if (shipStatuses.ShipConfig == null)
        {
            Debug.LogError("ShipMovementController: ShipConfig не назначен в ShipStatuses.", this);
            enabled = false;
            return;
        }

        shipStatuses.OnEngineTelegraphChanged += OnEngineTelegraphChanged;
        shipStatuses.OnEngineTelegraphReducerChanged += OnEngineTelegraphReducerChanged;
        RefreshTargetSpeedFromStatuses();
        PublishNavigationStatus();
        RefreshRuntimeStatus();
    }

    private void OnDisable()
    {
        if (shipStatuses != null)
        {
            shipStatuses.OnEngineTelegraphChanged -= OnEngineTelegraphChanged;
            shipStatuses.OnEngineTelegraphReducerChanged -= OnEngineTelegraphReducerChanged;
        }
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;

        double previousX = WorldPositionX;
        double previousZ = WorldPositionZ;
        Vector3 position = transform.position;
        // Учитываем внешнее перемещение корабля, например при смене точки спавна.
        if (position.x != lastAppliedPosition.x)
            WorldPositionX = position.x;
        if (position.z != lastAppliedPosition.z)
            WorldPositionZ = position.z;

        UpdateSpeed(deltaTime);
        UpdateSteering(deltaTime);
        MoveShip(position, deltaTime);
        if (WorldPositionX != previousX || WorldPositionZ != previousZ)
            WorldPositionChanged?.Invoke(WorldPositionX, WorldPositionZ);
        PublishNavigationStatus();
        RefreshRuntimeStatus();
    }

    private void ResolveReferences()
    {
        if (shipStatuses == null)
        {
            shipStatuses = GetComponent<ShipStatuses>();
        }
    }

    private void OnEngineTelegraphChanged(
        EngineTelegraphSector sector,
        EngineTelegraphSectorData sectorData
    )
    {
        RefreshTargetSpeedFromStatuses();
    }

    private void OnEngineTelegraphReducerChanged(int reducerPercent)
    {
        RefreshTargetSpeedFromStatuses();
    }

    private void RefreshTargetSpeedFromStatuses()
    {
        if (shipStatuses == null)
            return;

        EngineTelegraphConfig engineTelegraphConfig = shipStatuses.EngineTelegraphConfig;

        if (engineTelegraphConfig == null || !engineTelegraphConfig.HasSectors)
        {
            SetTargetSpeedKnots(0f);
            return;
        }

        EngineTelegraphSector currentSector = shipStatuses.CurrentEngineTelegraphSector;
        EngineTelegraphSectorData currentSectorData = shipStatuses.GetCurrentEngineTelegraphSectorData();

        if (currentSectorData == null)
        {
            SetTargetSpeedKnots(0f);
            return;
        }

        if (currentSector == EngineTelegraphSector.Stop)
        {
            SetTargetSpeedKnots(0f);
            return;
        }

        int currentSectorIndex = shipStatuses.GetEngineTelegraphSectorIndex(currentSector);
        EngineTelegraphSectorData previousSectorData = engineTelegraphConfig.GetSectorDataByIndex(currentSectorIndex - 1);

        float reducer01 = shipStatuses.EngineTelegraphReducerPercent / 100f;
        float fromSpeed = previousSectorData != null
            ? previousSectorData.speedKnots
            : currentSectorData.speedKnots;
        float toSpeed = currentSectorData.speedKnots;
        float effectiveSpeed = Mathf.Lerp(fromSpeed, toSpeed, reducer01);

        SetTargetSpeedKnots(effectiveSpeed);
    }

    private void SetTargetSpeedKnots(float newTargetSpeedKnots)
    {
        targetSpeedKnots = newTargetSpeedKnots;
        RefreshConvertedSpeeds();

        if (showDebugInfo)
        {
            Debug.Log(
                $"ShipMovementController: режим двигателя {targetSpeedKnots:F1} узл. " +
                $"({targetSpeedUnityUnitsPerSecond:F2} units/sec в установившемся режиме)",
                this
            );
        }
    }

    private void UpdateSpeed(float deltaTime)
    {
        ShipConfig config = Config;

        if (config == null)
            return;

        actualRudderSignedValue = shipStatuses != null
            ? shipStatuses.ActualRudderSignedValue
            : 0f;

        ShipPropulsionResult propulsionResult = ShipPropulsionModel.Calculate(
            config,
            currentSpeedKnots,
            targetSpeedKnots,
            actualRudderSignedValue,
            deltaTime
        );

        currentSpeedKnots = propulsionResult.NewSpeedKnots;
        effectiveEngineOrderSpeedKnots = propulsionResult.EffectiveEngineOrderSpeedKnots;
        appliedAccelerationKnotsPerSecond = propulsionResult.AppliedAccelerationKnotsPerSecond;
        rudderDragEffectiveness = propulsionResult.RudderDragEffectiveness;
        rudderDragDecelerationKnotsPerSecond = propulsionResult.RudderDragDecelerationKnotsPerSecond;
        propulsionState = propulsionResult.State;

        RefreshConvertedSpeeds();
    }

    private void UpdateSteering(float deltaTime)
    {
        ShipConfig config = Config;

        if (config == null || shipStatuses == null)
        {
            targetYawRateDegreesPerSecond = 0f;
            currentYawRateDegreesPerSecond = 0f;
            return;
        }

        actualRudderSignedValue = shipStatuses.ActualRudderSignedValue;

        ShipManeuveringResult maneuveringResult = ShipManeuveringModel.Calculate(
            config,
            currentSpeedKnots,
            currentSpeedUnityUnitsPerSecond,
            actualRudderSignedValue
        );

        targetYawRateDegreesPerSecond = maneuveringResult.TargetYawRateDegreesPerSecond;
        targetTurnRadius = maneuveringResult.TargetTurnRadius;
        speedEffectiveness = maneuveringResult.SpeedEffectiveness;
        rudderEffectiveness = maneuveringResult.RudderEffectiveness;
        turnEffectiveness = maneuveringResult.TurnEffectiveness;

        currentYawRateDegreesPerSecond = Mathf.MoveTowards(
            currentYawRateDegreesPerSecond,
            targetYawRateDegreesPerSecond,
            config.TurnAcceleration * deltaTime
        );

        if (Mathf.Abs(currentSpeedUnityUnitsPerSecond) <= StationarySpeedEpsilon)
        {
            currentYawRateDegreesPerSecond = 0f;
            return;
        }

        if (Mathf.Approximately(currentYawRateDegreesPerSecond, 0f))
            return;

        float yaw = currentYawRateDegreesPerSecond * deltaTime;
        Vector3 pivotOffset = transform.forward * (MovementDirectionMultiplier * config.TurnPivotForwardOffset);
        Vector3 rotatedOffset = Quaternion.AngleAxis(yaw, Vector3.up) * pivotOffset;
        WorldPositionX += (double)pivotOffset.x - rotatedOffset.x;
        WorldPositionZ += (double)pivotOffset.z - rotatedOffset.z;
        transform.Rotate(Vector3.up, yaw, Space.World);
    }

    private void MoveShip(Vector3 position, float deltaTime)
    {
        if (Mathf.Approximately(currentSpeedUnityUnitsPerSecond, 0f))
        {
            lastAppliedPosition = position;
            return;
        }

        Vector3 direction = transform.forward * MovementDirectionMultiplier;
        double distance = (double)currentSpeedUnityUnitsPerSecond * deltaTime;
        WorldPositionX += direction.x * distance;
        WorldPositionZ += direction.z * distance;

        transform.position = new Vector3((float)WorldPositionX, position.y + (float)(direction.y * distance),
            (float)WorldPositionZ);
        lastAppliedPosition = transform.position;
    }

    private void RefreshConvertedSpeeds()
    {
        float conversion = KnotsToUnityUnitsPerSecond;
        currentSpeedUnityUnitsPerSecond = currentSpeedKnots * conversion;
        targetSpeedUnityUnitsPerSecond = targetSpeedKnots * conversion;
        effectiveEngineOrderSpeedUnityUnitsPerSecond = effectiveEngineOrderSpeedKnots * conversion;
    }

    private float GetCurrentSpeedNormalized()
    {
        ShipConfig config = Config;

        if (config == null)
            return 0f;

        return Mathf.InverseLerp(
            0f,
            config.MaxEngineTelegraphSpeedKnots,
            Mathf.Abs(currentSpeedKnots)
        );
    }

    private void PublishNavigationStatus()
    {
        if (shipStatuses == null)
        {
            return;
        }

        shipStatuses.SetNavigationStatus(currentSpeedKnots, transform.eulerAngles.y);
    }

    private void RefreshRuntimeStatus()
    {
        knotsToUnityUnitsPerSecond = KnotsToUnityUnitsPerSecond;
        movementDirection = Config != null
            ? Config.MovementDirection
            : ShipMovementDirection.LocalForward;

        if (shipStatuses != null)
        {
            actualRudderSignedValue = shipStatuses.ActualRudderSignedValue;
        }

        RefreshConvertedSpeeds();
    }
}
