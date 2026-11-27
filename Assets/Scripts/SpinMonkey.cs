using UnityEngine;

public class SpinMonkey : MonoBehaviour
{

    public float rotationSpeed = 50f;
    void Update()
    {
     transform.Rotate(Vector3.up * Time.deltaTime * rotationSpeed);
    }
}
