using BattleShip.Navigation;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class MapVisibilityController : MonoBehaviour
{
    [SerializeField, InspectorName("Объект карты")]
    private GameObject mapObject;

    [SerializeField, InspectorName("Корабль игрока")]
    private ShipMovementController playerShip;

    [SerializeField, InspectorName("Долгота начала координат"),
        Tooltip("Долгота точки X = 0, Z = 0. Положительное направление X соответствует востоку.")]
    private double originLongitude = -157.90;

    [SerializeField, InspectorName("Широта начала координат"),
        Tooltip("Широта точки X = 0, Z = 0. Положительное направление Z соответствует северу.")]
    private double originLatitude = 21.20;

    private void Start()
    {
        if (mapObject == null || gameObject.scene.name != "OpenOcean")
            return;

        NavigationChart chart = mapObject.GetComponentInChildren<NavigationChart>(true);
        if (chart == null)
            return;

        // В сохранённой сцене SHIP является корневым объектом корабля игрока.
        if (playerShip == null)
        {
            foreach (GameObject root in gameObject.scene.GetRootGameObjects())
            {
                if (root.name == "SHIP" && root.TryGetComponent(out playerShip))
                    break;
            }
        }

        if (playerShip != null)
        {
            ShipMapMarker shipMarker = playerShip.GetComponent<ShipMapMarker>();
            if (shipMarker == null)
                shipMarker = playerShip.gameObject.AddComponent<ShipMapMarker>();
            shipMarker.Initialize(chart, playerShip, originLongitude, originLatitude);
        }
    }

    private void Update()
    {
        if (mapObject != null && Input.GetKeyDown(KeyCode.M))
        {
            mapObject.SetActive(!mapObject.activeSelf);
        }
    }
}