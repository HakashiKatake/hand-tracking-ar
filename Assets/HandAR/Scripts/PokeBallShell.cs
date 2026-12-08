using UnityEngine;

public sealed class PokeBallShell : MonoBehaviour
{
    [SerializeField] private Transform lid;

    private Vector3 closedPosition;
    private Quaternion closedRotation;

    private void Awake()
    {
        closedPosition = lid.localPosition;
        closedRotation = lid.localRotation;
    }

    public void SetOpening(float amount)
    {
        lid.SetLocalPositionAndRotation(closedPosition, closedRotation);
        Vector3 hinge = transform.TransformPoint(new Vector3(0f, 0f, 0.042f));
        lid.RotateAround(hinge, transform.right, 76f * amount);
    }
}
