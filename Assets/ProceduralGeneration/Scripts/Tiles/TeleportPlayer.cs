using UnityEngine;

public class TeleportPlayer : MonoBehaviour
{
    public Transform nextLocation;
    public Transform pointOfAparition;

    private void OnTriggerEnter(Collider other)
    {
        if (nextLocation != null && other.CompareTag("Player"))
        {
            other.gameObject.SetActive(false);
            other.transform.position= nextLocation.position;
            other.gameObject.SetActive(true);
        }
    }
}
