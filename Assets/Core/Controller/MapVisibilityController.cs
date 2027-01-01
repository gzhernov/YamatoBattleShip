using UnityEngine;

[DisallowMultipleComponent]
public sealed class MapVisibilityController : MonoBehaviour
{
    [SerializeField, InspectorName("Объект карты")]
    private GameObject mapObject;

    private void Update()
    {
        if (mapObject != null && Input.GetKeyDown(KeyCode.M))
        {
            mapObject.SetActive(!mapObject.activeSelf);
        }
    }
}